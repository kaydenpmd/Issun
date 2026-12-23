"""The QR code's modules, from libqrencode, the library GNOME Settings draws its
own QR codes with (cc-qr-code.c), which KDE's runtime has. Error correction is M,
as on Windows and the Mac, and the code has the standard quiet zone of four
modules. Nothing here needs GTK.
"""

import ctypes
import ctypes.util

QUIET_ZONE = 4
_EC_LEVEL_M = 1


class _QRcode(ctypes.Structure):
    _fields_ = [("version", ctypes.c_int), ("width", ctypes.c_int), ("data", ctypes.POINTER(ctypes.c_ubyte))]


_library = None


def _qrencode():
    global _library
    if _library is None:
        name = ctypes.util.find_library("qrencode") or "libqrencode.so.4"
        library = ctypes.CDLL(name)
        library.QRcode_encodeString8bit.restype = ctypes.POINTER(_QRcode)
        library.QRcode_encodeString8bit.argtypes = [ctypes.c_char_p, ctypes.c_int, ctypes.c_int]
        library.QRcode_free.argtypes = [ctypes.POINTER(_QRcode)]
        _library = library
    return _library


def modules(text):
    """The code for text as rows of booleans, True for a dark module, with the quiet
    zone round it. The whole text is one block of bytes, as QRCoder writes the same
    JSON on Windows."""
    library = _qrencode()
    code = library.QRcode_encodeString8bit(text.encode("utf-8"), 0, _EC_LEVEL_M)
    if not code:
        raise ValueError("libqrencode couldn't make a code for this text")
    try:
        width = code.contents.width
        data = code.contents.data
        size = width + 2 * QUIET_ZONE
        rows = [[False] * size for _ in range(size)]
        for y in range(width):
            for x in range(width):
                rows[y + QUIET_ZONE][x + QUIET_ZONE] = bool(data[y * width + x] & 1)
        return rows
    finally:
        library.QRcode_free(code)


def rgba(rows, dark):
    """One pixel a module, black on white, or white on black for the dark style, as
    Windows draws it (the owner, Nov 12, 2026). Bytes for a GdkMemoryTexture in
    R8G8B8A8 order."""
    ink, paper = (b"\xff\xff\xff\xff", b"\x00\x00\x00\xff") if dark else (b"\x00\x00\x00\xff", b"\xff\xff\xff\xff")
    return b"".join(ink if module else paper for row in rows for module in row)
