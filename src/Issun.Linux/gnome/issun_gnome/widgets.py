"""The GNOME window's own widgets: the cover with its hairline, the QR code drawn with
square modules, the text with links that dialogs show, and the PNG that --screenshot
writes.
"""

import html
import re

from gi.repository import Adw, Gdk, Graphene, Gsk, Gtk, Pango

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
# The QR code's two colors, black on white, or white on black in the dark style, as
# Windows draws it (the owner, Nov 12, 2026).
BLACK = Gdk.RGBA(red=0, green=0, blue=0, alpha=1)
WHITE = Gdk.RGBA(red=1, green=1, blue=1, alpha=1)


def _rounded(x, y, width, height, radius):
    rect = Graphene.Rect().init(x, y, width, height)
    # GskRoundedRect has no GType, so init_from_rect() returns the struct it was called
    # on, which PyGObject frees with the temporary Gsk.RoundedRect(). Using that return
    # value read freed memory: no cover, and parts of the page blank, in CI runs
    # 51226636477 to 51245179990.
    rounded = Gsk.RoundedRect()
    rounded.init_from_rect(rect, radius)
    return rect, rounded


def _alpha(color, alpha):
    shade = color.copy()
    shade.alpha = color.alpha * alpha
    return shade


class Cover(Gtk.Widget):
    """A cover in a square, with a hairline in GNOME's border color round its edge. One
    that isn't square shows whole, in the middle of the square, with its corners and
    hairline at its own edges, as GNOME Music draws one (coverpaintable.py, be3c566).
    With no cover, a plain square in the same place, with no hairline, because it isn't
    a picture (global CLAUDE.md, the exception for pictures)."""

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
        color = self.get_color()
        if self._texture is None:
            rect, rounded = _rounded(0, 0, width, height, COVER_RADIUS)
            snapshot.push_rounded_clip(rounded)
            snapshot.append_color(_alpha(color, PLACEHOLDER_ALPHA), rect)
            snapshot.pop()
            return
        # At whole points, so the hairline stays sharp.
        scale = min(width / self._texture.get_width(), height / self._texture.get_height())
        shown_width = round(self._texture.get_width() * scale)
        shown_height = round(self._texture.get_height() * scale)
        rect, rounded = _rounded((width - shown_width) // 2, (height - shown_height) // 2,
                                 shown_width, shown_height, COVER_RADIUS)
        # A plain texture node, as Gtk.Picture draws one, which GTK mipmaps itself when
        # it's shrunk to less than half.
        snapshot.push_rounded_clip(rounded)
        snapshot.append_texture(self._texture, rect)
        snapshot.pop()
        stroke = _alpha(color, STROKE_ALPHA)
        snapshot.append_border(rounded, [1, 1, 1, 1], [stroke, stroke, stroke, stroke])


class QrCode(Gtk.Widget):
    """The QR code, black on white or white on black in the dark style, as Windows and
    the Mac draw it, with every module the same whole number of pixels. Each run of
    dark modules is a rectangle, which stays sharp at any scale. A texture drawn
    with nearest filtering came out soft at 2x, because GTK 4.24.2 draws a scaled
    texture under a scale at 1x and then scales that up."""

    __gtype_name__ = "IssunQrCode"

    def __init__(self):
        super().__init__(accessible_role=Gtk.AccessibleRole.IMG)
        self.update_property([Gtk.AccessibleProperty.LABEL], ["QR code with the endpoint and key"])
        self.set_size_request(QR_SIZE, QR_SIZE)
        self.set_halign(Gtk.Align.CENTER)
        self._payload = None
        self._size = 0
        self._runs = None
        Adw.StyleManager.get_default().connect("notify::dark", lambda *_: self.queue_draw())

    def set_text(self, payload):
        """Makes the code for payload, or none for None. Returns an error's text, or None."""
        if payload == self._payload:
            return None
        self._payload = payload
        try:
            rows = qr.modules(payload) if payload else None
            error = None
        except (OSError, ValueError) as failure:
            rows = None
            error = str(failure)
        self._size = len(rows) if rows else 0
        self._runs = qr.runs(rows) if rows else None
        self.queue_draw()
        return error

    def do_snapshot(self, snapshot):
        if self._runs is None:
            return
        module = min(self.get_width(), self.get_height()) // self._size
        side = module * self._size
        left = (self.get_width() - side) // 2
        top = (self.get_height() - side) // 2
        dark = Adw.StyleManager.get_default().get_dark()
        ink, paper = (WHITE, BLACK) if dark else (BLACK, WHITE)
        snapshot.append_color(paper, Graphene.Rect().init(left, top, side, side))
        for y, x, length in self._runs:
            snapshot.append_color(ink, Graphene.Rect().init(left + x * module, top + y * module, length * module, module))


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
    """Renders the window's last frame to a PNG at scale times its size, for --screenshot.
    Returns the picture's size. The frame is drawn at its own size, which can be larger
    than the window's. Drawn at get_width() by get_height(), 590 by 810, it was squeezed,
    and the QR code's modules came out 5.93 pixels high at 2x, not 6 (CI run
    51231680996)."""
    image = Gtk.WidgetPaintable.new(window).get_current_image()
    width, height = image.get_intrinsic_width(), image.get_intrinsic_height()
    snapshot = Gtk.Snapshot.new()
    snapshot.scale(scale, scale)
    image.snapshot(snapshot, width, height)
    node = snapshot.to_node()
    renderer = window.get_renderer()
    texture = renderer.render_texture(node, Graphene.Rect().init(0, 0, width * scale, height * scale))
    texture.save_to_png(path)
    return texture.get_width(), texture.get_height()
