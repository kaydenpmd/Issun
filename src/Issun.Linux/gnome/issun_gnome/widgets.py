"""The GNOME window's own widgets: the card for what's playing, the cover with its
hairline, the QR code drawn with square modules, the text with links that dialogs show,
and the PNG that --screenshot writes.
"""

import html
import re

from gi.repository import Adw, Gdk, GdkPixbuf, Graphene, Gsk, Gtk, Pango

from . import qr

# The card for what's playing in GNOME Shell 51.2's menu under the clock, which this
# window's card copies. The Shell's theme isn't libadwaita's, so its numbers are here,
# each with its line in data/theme/gnome-shell-sass/widgets/_message-list.scss, and each
# was measured on the Shell itself.
COVER_SIZE = 48  # :171
# The square that stands for a missing cover: its corners (:262) and its fill, 7% of the
# text's color (:176). A cover has square corners in the Shell, which rounds only what's
# behind it.
EMPTY_RADIUS = 8
EMPTY_ALPHA = 0.07
# The gap between the cover and the text (:163, :167).
CARD_GAP = 12
# The gap between the lines. The Shell's is 4 (:190) between lines 19 px high, and GTK's
# lines are 18 px.
CARD_LINES_GAP = 5
# The card's padding is its own 6 px (:83) and its box's (:161), inside a border of 1 px
# (_common.scss:144). Its corners are the ones it has inside that menu (:39).
#
# Its fill, its text color and its shadow aren't the Shell's. They're libadwaita's own, from
# the style class "card", so the card matches the lists under it. The owner asked for that
# on Dec 30, 2026: "darken gnome's card to the regular secondary color used in the rest of
# issun". The Shell's own fill is #54545a in the dark style.
CARD_STYLE = """
.now-playing-card {
  padding: 13px;
  border-radius: 18px;
}
"""
# libadwaita's --border-color is the text color at 15%.
STROKE_ALPHA = 0.15
# --screenshot's picture has this many pixels for each point, as a screen at 200% has.
PICTURE_SCALE = 2
QR_SIZE = 200
# The QR code's two colors, black on white, or white on black in the dark style, as
# Windows draws it (the owner, Nov 12, 2026).
BLACK = Gdk.RGBA(red=0, green=0, blue=0, alpha=1)
WHITE = Gdk.RGBA(red=1, green=1, blue=1, alpha=1)


def _alpha(color, alpha):
    shade = color.copy()
    shade.alpha = color.alpha * alpha
    return shade


def _shrunk(texture, width, height):
    """TEXTURE at width by height pixels, as GNOME Shell shrinks a cover: GdkPixbuf's
    bilinear scaling, where each pixel is the average of the ones it stands for
    (src/st/st-icon-theme.c, 51.2, and gdk-pixbuf/pixops/pixops.c)."""
    downloader = Gdk.TextureDownloader.new(texture)
    downloader.set_format(Gdk.MemoryFormat.R8G8B8A8)
    pixels, stride = downloader.download_bytes()
    whole = GdkPixbuf.Pixbuf.new_from_bytes(pixels, GdkPixbuf.Colorspace.RGB, True, 8,
                                            texture.get_width(), texture.get_height(), stride)
    small = whole.scale_simple(width, height, GdkPixbuf.InterpType.BILINEAR)
    return Gdk.MemoryTexture.new(width, height, Gdk.MemoryFormat.R8G8B8A8, small.read_pixel_bytes(), small.get_rowstride())


class Cover(Gtk.Widget):
    """A cover in a square, with a hairline in GNOME's border color over its outermost
    pixels, one pixel of the screen wide. One that isn't square shows whole, in the middle
    of the square, with the hairline at its own edges, where GNOME Shell squeezes it into
    the square. With no cover, a plain square in the same place, with no hairline, because
    it isn't a picture (global CLAUDE.md, the exception for pictures).

    The cover is shrunk to the screen's own pixels and drawn one to one, so it's as
    sharp at 150% as at 200%. GNOME Shell shrinks it to a whole scale, 200% for a screen
    at 150%, and the graphics card shrinks that again."""

    __gtype_name__ = "IssunCover"
    # The pixels for each point in --screenshot's picture, which aren't the screen's.
    picture_scale = None

    def __init__(self):
        super().__init__(accessible_role=Gtk.AccessibleRole.IMG)
        self._texture = self._drawn = None
        self.set_size_request(COVER_SIZE, COVER_SIZE)
        self.set_valign(Gtk.Align.START)

    def do_realize(self):
        Gtk.Widget.do_realize(self)
        # GTK draws a widget again by itself when its scale changes by a whole number.
        self.get_native().get_surface().connect("notify::scale", lambda *_: self.queue_draw())

    def set_texture(self, texture):
        self._texture, self._drawn = texture, None
        self.queue_draw()

    def do_snapshot(self, snapshot):
        color = self.get_color()
        # Every edge on a whole pixel, wherever the scale and the scrolling put the cover.
        snapshot.set_snap(Gsk.RECT_SNAP_ROUND)
        if self._texture is None:
            square = Graphene.Rect().init(0, 0, COVER_SIZE, COVER_SIZE)
            # GskRoundedRect has no GType, so init_from_rect() returns the struct it was
            # called on, which PyGObject frees with the temporary Gsk.RoundedRect(). Using
            # that return value read freed memory: no cover, and parts of the page blank, in
            # CI runs 51226636477 to 51245179990.
            rounded = Gsk.RoundedRect()
            rounded.init_from_rect(square, EMPTY_RADIUS)
            snapshot.push_rounded_clip(rounded)
            snapshot.append_color(_alpha(color, EMPTY_ALPHA), square)
            snapshot.pop()
            return
        scale = self.picture_scale or self.get_native().get_surface().get_scale()
        side = round(COVER_SIZE * scale)
        longer = max(self._texture.get_width(), self._texture.get_height())
        # The Shell's rounding, which adds a half and cuts the rest off.
        width, height = (max(1, int(n * side / longer + 0.5)) for n in (self._texture.get_width(), self._texture.get_height()))
        if self._drawn is None or (self._drawn.get_width(), self._drawn.get_height()) != (width, height):
            self._drawn = _shrunk(self._texture, width, height)
        left, top = (side - width) // 2, (side - height) // 2

        def pixels(x, y, across, down):
            return Graphene.Rect().init((left + x) / scale, (top + y) / scale, across / scale, down / scale)

        snapshot.append_texture(self._drawn, pixels(0, 0, width, height))
        # The hairline is four rectangles, because append_border() doesn't put a border on
        # whole pixels (gtksnapshot.c, GTK 4.24.2).
        stroke = _alpha(color, STROKE_ALPHA)
        for edge in (pixels(0, 0, width, 1), pixels(0, height - 1, width, 1),
                     pixels(0, 1, 1, height - 2), pixels(width - 1, 1, 1, height - 2)):
            snapshot.append_color(stroke, edge)


class NowPlayingCard(Gtk.Box):
    """What's playing, as the media card in GNOME Shell's menu under the clock shows it: the
    cover, and the title in bold over the artist, each on one line that ends in an
    ellipsis when it's long (js/ui/messageList.js, Message and MediaMessage). The Shell
    starts the text at the cover's top. Its header with the player's name and its
    buttons are left out, because Issun can't control what plays, and the card keeps the
    padding it has at its other three sides at its top. It takes the keyboard's focus, as
    the Shell's does and as the rows under it do, and a screen reader then reads the song."""

    __gtype_name__ = "IssunNowPlayingCard"

    def __init__(self):
        super().__init__(spacing=CARD_GAP, css_classes=["card", "now-playing-card"],
                         accessible_role=Gtk.AccessibleRole.GROUP, focusable=True)
        provider = Gtk.CssProvider()
        provider.load_from_string(CARD_STYLE)
        Gtk.StyleContext.add_provider_for_display(self.get_display(), provider, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        self.cover = Cover()
        self.cover.update_property([Gtk.AccessibleProperty.LABEL], ["Cover"])
        self.append(self.cover)
        self._title = Gtk.Label(xalign=0, ellipsize=Pango.EllipsizeMode.END)
        self._title.add_css_class("heading")
        self._artist = Gtk.Label(xalign=0, ellipsize=Pango.EllipsizeMode.END)
        lines = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=CARD_LINES_GAP, valign=Gtk.Align.START, hexpand=True)
        lines.append(self._title)
        lines.append(self._artist)
        self.append(lines)

    def do_focus(self, _direction):
        # GtkBox offers the focus only to its children (gtkbox.c:257), and none here takes it.
        return not self.is_focus() and self.grab_focus()

    def set_song(self, title, artist=""):
        self._title.set_text(title)
        self._artist.set_text(artist)
        self.update_property([Gtk.AccessibleProperty.LABEL, Gtk.AccessibleProperty.DESCRIPTION], [title, artist])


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


def render_png(window, path):
    """Renders the window's last frame to a PNG at PICTURE_SCALE, for --screenshot.
    Returns the picture's size. The frame is drawn at its own size, which can be larger
    than the window's. Drawn at get_width() by get_height(), 590 by 810, it was squeezed,
    and the QR code's modules came out 5.93 pixels high at 2x, not 6 (CI run
    51231680996)."""
    image = Gtk.WidgetPaintable.new(window).get_current_image()
    width, height = image.get_intrinsic_width(), image.get_intrinsic_height()
    snapshot = Gtk.Snapshot.new()
    snapshot.scale(PICTURE_SCALE, PICTURE_SCALE)
    image.snapshot(snapshot, width, height)
    node = snapshot.to_node()
    renderer = window.get_renderer()
    texture = renderer.render_texture(node, Graphene.Rect().init(0, 0, width * PICTURE_SCALE, height * PICTURE_SCALE))
    texture.save_to_png(path)
    return texture.get_width(), texture.get_height()
