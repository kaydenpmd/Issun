"""The GNOME window's own widgets: the cover with its hairline, the QR code drawn with
square modules, the text with links that dialogs show, and the PNG that --screenshot
writes.
"""

import html
import re

from gi.repository import Adw, Gdk, GLib, Graphene, Gsk, Gtk, Pango

from . import qr

# The cover's size in the Now Playing row, and its corners. libadwaita has no picture
# in a row, so these follow GNOME Settings' rows, whose 32 px icons sit in 54 px rows;
# a 48 px cover keeps the row's 12 px padding above and below it.
COVER_SIZE = 48
COVER_RADIUS = 6
# libadwaita's --border-color is the text color at 15%.
STROKE_ALPHA = 0.15
PLACEHOLDER_ALPHA = 0.08
QR_SIZE = 200


def _rounded(width, height, radius):
    rect = Graphene.Rect().init(0, 0, width, height)
    return rect, Gsk.RoundedRect().init_from_rect(rect, radius)


def _alpha(color, alpha):
    shade = color.copy()
    shade.alpha = color.alpha * alpha
    return shade


class Cover(Gtk.Widget):
    """A cover, square, with a hairline in GNOME's border color round its edge. With
    no cover, a plain square in the same place, with no hairline, because it isn't a
    picture (global CLAUDE.md, the exception for pictures)."""

    __gtype_name__ = "IssunCover"

    def __init__(self):
        super().__init__(accessible_role=Gtk.AccessibleRole.IMG)
        self._texture = None
        self.set_size_request(COVER_SIZE, COVER_SIZE)
        self.set_valign(Gtk.Align.CENTER)

    def set_texture(self, texture):
        self._texture = texture
        self.queue_draw()

    def do_snapshot(self, snapshot):
        width, height = self.get_width(), self.get_height()
        rect, rounded = _rounded(width, height, COVER_RADIUS)
        color = self.get_color()
        if self._texture is None:
            snapshot.push_rounded_clip(rounded)
            snapshot.append_color(_alpha(color, PLACEHOLDER_ALPHA), rect)
            snapshot.pop()
            return
        snapshot.push_rounded_clip(rounded)
        snapshot.append_scaled_texture(self._texture, Gsk.ScalingFilter.TRILINEAR, rect)
        snapshot.pop()
        stroke = _alpha(color, STROKE_ALPHA)
        snapshot.append_border(rounded, [1, 1, 1, 1], [stroke, stroke, stroke, stroke])


class QrCode(Gtk.Widget):
    """The QR code, black on white or white on black in the dark style, as Windows and
    the Mac draw it, with every module the same whole number of pixels."""

    __gtype_name__ = "IssunQrCode"

    def __init__(self):
        super().__init__(accessible_role=Gtk.AccessibleRole.IMG)
        self.update_property([Gtk.AccessibleProperty.LABEL], ["QR code with the endpoint and key"])
        self.set_size_request(QR_SIZE, QR_SIZE)
        self.set_halign(Gtk.Align.CENTER)
        self._payload = None
        self._rows = None
        self._texture = None
        Adw.StyleManager.get_default().connect("notify::dark", lambda *_: self._draw_texture())

    def set_text(self, payload):
        """Makes the code for payload, or none for None. Returns an error's text, or None."""
        if payload == self._payload:
            return None
        self._payload = payload
        try:
            self._rows = qr.modules(payload) if payload else None
            error = None
        except (OSError, ValueError) as failure:
            self._rows = None
            error = str(failure)
        self._draw_texture()
        return error

    def _draw_texture(self):
        if self._rows is None:
            self._texture = None
        else:
            size = len(self._rows)
            data = qr.rgba(self._rows, Adw.StyleManager.get_default().get_dark())
            self._texture = Gdk.MemoryTexture.new(size, size, Gdk.MemoryFormat.R8G8B8A8, GLib.Bytes.new(data), size * 4)
        self.queue_draw()

    def do_snapshot(self, snapshot):
        if self._texture is None:
            return
        modules = self._texture.get_width()
        side = (min(self.get_width(), self.get_height()) // modules) * modules
        left = (self.get_width() - side) // 2
        top = (self.get_height() - side) // 2
        snapshot.append_scaled_texture(self._texture, Gsk.ScalingFilter.NEAREST,
                                       Graphene.Rect().init(left, top, side, side))


_ADDRESS = re.compile(r"(https?://[^\s<>()]+[^\s<>().,;:!?]|(?:login\.)?tailscale\.com/[^\s<>()]*[^\s<>().,;:!?])")


def link_markup(text):
    """Pango markup for text, with each web address in it a link, as Windows'
    LinkTextBlock makes them."""
    pieces = []
    last = 0
    for match in _ADDRESS.finditer(text):
        pieces.append(html.escape(text[last:match.start()], quote=False))
        shown = match.group(0)
        target = shown if shown.startswith("http") else "https://" + shown
        pieces.append(f'<a href="{html.escape(target)}">{html.escape(shown, quote=False)}</a>')
        last = match.end()
    pieces.append(html.escape(text[last:], quote=False))
    return "".join(pieces)


def text_label(text, links=True):
    """A label for an explanation: wrapped, selectable, with links."""
    label = Gtk.Label(wrap=True, wrap_mode=Pango.WrapMode.WORD_CHAR, selectable=True, xalign=0)
    if links:
        label.set_markup(link_markup(text))
    else:
        label.set_text(text)
    return label


def render_png(window, path, scale=2):
    """Renders the window, as it's laid out now, to a PNG at scale times its size, for
    --screenshot. Returns the picture's size."""
    width, height = window.get_width(), window.get_height()
    paintable = Gtk.WidgetPaintable.new(window)
    snapshot = Gtk.Snapshot.new()
    snapshot.scale(scale, scale)
    paintable.snapshot(snapshot, width, height)
    node = snapshot.to_node()
    renderer = window.get_renderer()
    texture = renderer.render_texture(node, Graphene.Rect().init(0, 0, width * scale, height * scale))
    texture.save_to_png(path)
    return texture.get_width(), texture.get_height()
