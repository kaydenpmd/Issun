#!/usr/bin/env python3
"""Issun's window on a real desktop: desktop_test.py gnome|kde light|dark OUT.

session.sh runs it once GNOME Shell or KWin has started without a display, in CI's
throwaway Arch Linux container, with the Flatpak CI built installed for the test's user.
It drives the window through the accessibility bus:

1. Pictures of the demo, taken by the desktop's own screenshot tool: setup's first step,
   setup's second step with the Port row, as the main page has it, and the main page
   with the QR code open, which says nothing about Tailscale's Funnel being off. On
   GNOME, the main menu with Keyboard Shortcuts in it, and the dialog that Ctrl+?
   opens, and Tab reaches what's playing. On KDE, the passive notification after Copy
   Endpoint to Clipboard. Then the window's own --screenshot. Each GNOME picture's cover
   is checked for a picture of its own.
2. A square cover is as large as in the desktop's own media player. A wide one and a tall
   one show whole, in the middle of its place. Each one's hairline is a pixel wide.
3. Setup opens on the first run and closes after Finish. Once the person turns Start at
   login off, Set Up Again leaves it off, in the same session.
4. A fake source pushes a song, and the window and a fake Discord get it. KDE's window
   shows its album too. The source hears the PC's name.
5. With Discord gone, the window says so, and the message goes when Discord is back.
   The window says nothing about Tailscale, which doesn't run.
6. Closing the window leaves the receiver running. The source goes quiet, and the
   status line says since when. On GNOME, Shell lists Issun under Background Apps with
   that line, in a picture of the menu, and Issun quits from there. On KDE, there's no
   tray icon while only Tailscale is missing. With Discord gone too, the icon shows with
   that line, opening Issun again shows the window, and Issun quits from the icon's menu.
7. issun.log has the window's lines, the song and the quit.
8. In dark mode, the site's picture: the whole desktop, with the demo's main page. The KDE window
   gets taller first, so that its bottom edge falls between two rows.

It keeps Issun's rules. The receiver listens on a free port, never 8787. The only Discord
is this test's fake, and no Tailscale runs here.

Each check adds PASS or FAIL to OUT/results.txt, and the last line is "done".
"""
import atexit
import json
import shutil
import subprocess
import sys
import threading
import time
import traceback
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

from PIL import Image, ImageChops, ImageStat

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent)]
import atspi  # noqa: E402
from gi.repository import Gio, GLib  # noqa: E402
from sandbox_test import APP, DISCORD_SOCKET, FakeDiscord, free_port, say, wait_until  # noqa: E402

APP_HOME = Path.home() / ".var" / "app" / APP
SONGS = APP_HOME / "demo-songs"
DEMO_SONGS = f"ISSUN_DEMO_SONGS={SONGS}"
# The covers the test draws: each shape with its size in pixels. A band of its own color
# crosses each of a cover's two ends, an eighth of its length, which a crop to a square
# would cut away.
COVERS = {"square": (360, 360), "wide": (640, 360), "tall": (360, 640)}
BANDS = ((255, 0, 255), (0, 255, 0))
# Setup's title, which shows while setup is open.
SETUP = "Set Up Issun"
# Part of the window's name on the accessibility bus, in both windows.
WINDOW = "issun"
# The demo's explicit song from Apple's catalog (DemoHost.cs), pushed as Ammy pushes it.
SONG = {"app_name": "Ammy", "device_name": "Kitchen iPad", "playing": True, "title": "Don't Chart", "artist": "Cardi B", "album": "Grand Theft Auto VI: The Album",
        "duration": 164, "elapsed": 12, "store_id": "6812477308", "explicit": True,
        "activity_name": "Apple Music", "app_version": "desktop test"}
# The receiver's words for a Discord it can't reach (PresenceWorker.cs): Discord gone, the
# connection lost, the socket refusing, or Discord turning the handshake down. GNOME's
# banner shows each one's first sentence.
DISCORD_PROBLEMS = ("Discord isn't running", "Lost the connection to Discord", "Discord isn't responding",
                    "Discord refused")
BUS = Gio.bus_get_sync(Gio.BusType.SESSION)


class Stop(Exception):
    """A check that the rest of a part needs failed, so the rest of the part is skipped."""


class Results:
    def __init__(self, out):
        self.file = (out / "results.txt").open("a", encoding="utf-8")
        self.failed = 0

    def check(self, ok, what, detail=""):
        line = f"{'PASS' if ok else 'FAIL'} {what}" + (f" ({detail})" if detail else "")
        say(line)
        self.file.write(line + "\n")
        self.file.flush()
        self.failed += not ok
        return ok

    def need(self, ok, what, detail=""):
        if not self.check(ok, what, detail):
            raise Stop(what)


def call(name, path, interface, method, args=None):
    return BUS.call_sync(name, path, interface, method, args, None, Gio.DBusCallFlags.NONE, 30000, None).unpack()


def bus_has(name):
    """Whether NAME has an owner on the session bus."""
    try:
        return call("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameHasOwner",
                    GLib.Variant("(s)", (name,)))[0]
    except GLib.Error:
        return False


def send(name, path, interface, method, args):
    """A method call that gets no reply, such as dbusmenu's Event, which libdbusmenu-qt
    declares Q_NOREPLY."""
    message = Gio.DBusMessage.new_method_call(name, path, interface, method)
    message.set_body(args)
    message.set_flags(Gio.DBusMessageFlags.NO_REPLY_EXPECTED)
    BUS.send_message(message, Gio.DBusSendMessageFlags.NONE)


# The window, through the accessibility bus.
def window_app():
    """Issun on the accessibility bus: the app named for it, or else the app with a window
    named for it, because a GTK app in Python can take python3 as its name."""
    app = atspi.find_app(WINDOW)
    if app is not None:
        return app
    for candidate in atspi.apps():
        if any(WINDOW in (atspi.safe(w.get_name, "") or "").lower() for w in atspi.children(candidate)):
            return candidate
    return None


def shows(texts, on_screen=False):
    app = window_app()
    return app is not None and atspi.holds(app, texts, on_screen) is not None


def wait_text(texts, seconds, present=True, on_screen=False):
    return wait_until(lambda: shows(texts, on_screen) == present, seconds)


def window_showing():
    app = window_app()
    return app is not None and bool(atspi.showing_windows(app))


def check_no_tailscale(results, state):
    """Tailscale shows in setup alone. STATE is what's wrong with it at the time."""
    results.check(window_showing() and not shows(("Tailscale", "Funnel"), on_screen=True),
                  f"the window says nothing about Tailscale, {state}")


def press(name, seconds=15):
    """Runs the click action of the element named NAME and returns its role, or None. It
    waits for one that's on screen and enabled, then takes any it finds."""
    deadline = time.monotonic() + seconds
    while True:
        app = window_app()
        late = time.monotonic() >= deadline
        for node in atspi.find_all(app, name) if app is not None else []:
            states = atspi.states_of(node)
            index = atspi.click_index(node)
            if index is None or not (late or ("showing" in states and "sensitive" in states)):
                continue
            if atspi.safe(lambda: atspi.Atspi.Action.do_action(node, index), False):
                role = atspi.safe(node.get_role_name, "")
                say(f"pressed the {role} {atspi.safe(node.get_name, '')!r}, {' '.join(states)}")
                return role
        if late:
            say(f"found nothing named {name!r} to press")
            return None
        time.sleep(0.5)


def rows_showing(name):
    """How many rows named NAME are on show. On GNOME that counts the main window's rows
    behind setup's dialog too."""
    app = window_app()
    nodes = atspi.named(app, name, role="list item") if app else []
    return len([n for n in nodes if atspi.is_showing(n)])


def dump(out, name):
    app = window_app()
    if app is None:
        say(f"no window to write the tree of, for {name}")
        return
    say(f"tree {name}: {atspi.write_tree(app, str(out / f'tree-{name}'))} elements of {atspi.safe(app.get_name, '')!r}")


class App:
    """Issun, started as the desktop starts it, with flatpak run."""

    def __init__(self, out, name, *args, env=()):
        self.name = name
        self.log = (out / f"app-{name}.log").open("w")
        command = ["flatpak", "run", *(f"--env={e}" for e in env), APP, *args]
        self.process = subprocess.Popen(command, stdout=self.log, stderr=subprocess.STDOUT)
        say(f"{name}: {' '.join(command)}, process {self.process.pid}")

    def wait(self, seconds):
        try:
            return self.process.wait(timeout=seconds)
        except subprocess.TimeoutExpired:
            return None

    def kill(self):
        if self.process.poll() is None:
            subprocess.run(["flatpak", "kill", APP], capture_output=True)
            if self.wait(10) is None:
                self.process.kill()
                self.wait(5)
        say(f"{self.name}: ended with exit code {self.process.returncode}")


def health(port):
    try:
        with urllib.request.urlopen(f"http://127.0.0.1:{port}/health", timeout=5) as response:
            return response.read().decode()
    except OSError:
        return None


def push(port, key):
    body = json.dumps(dict(SONG, seq=int(time.time() * 1000))).encode()
    request = urllib.request.Request(f"http://127.0.0.1:{port}/now-playing", data=body, method="POST",
                                     headers={"Content-Type": "application/json", "X-Relay-Key": key})
    try:
        with urllib.request.urlopen(request, timeout=10) as response:
            return response.status
    except urllib.error.HTTPError as error:
        return error.code
    except OSError as error:
        return str(error)


def device_name(port, key):
    """The PC's name on the receiver's answer to a request with the key (RelayServer.DeviceNameHeader)."""
    request = urllib.request.Request(f"http://127.0.0.1:{port}/status", headers={"X-Relay-Key": key})
    with urllib.request.urlopen(request, timeout=10) as response:
        return urllib.parse.unquote(response.headers.get("X-Relay-Device-Name", ""))


def clear_state():
    """Everything Issun keeps goes, so the next run is a first run. The demo's songs stay."""
    for child in APP_HOME.iterdir() if APP_HOME.exists() else []:
        if child.name == SONGS.name:
            continue
        if child.is_dir():
            shutil.rmtree(child)
        else:
            child.unlink()
    shutil.rmtree(Path.home() / ".config" / "autostart", ignore_errors=True)


def log_text():
    return "\n".join(p.read_text(errors="replace") for p in sorted(APP_HOME.rglob("issun.log")))


def starts_at_login():
    """Whether Start at login is on in the window's own settings (prefs.py), or None before
    the window has saved any."""
    path = APP_HOME / "config" / "issun" / "desktop.json"
    return json.loads(path.read_text())["startAtLogin"] if path.exists() else None


def save_log(out, name):
    """Copies issun.log to OUT and returns its text."""
    text = log_text()
    (out / f"issun-{name}.log").write_text(text)
    return text


def brightness(path):
    """The mean gray of a picture's opaque pixels, from 0 to 255."""
    with Image.open(path) as image:
        rgba = image.convert("RGBA")
        opaque = rgba.getchannel("A").point(lambda a: 255 if a > 200 else 0)
        return round(ImageStat.Stat(rgba.convert("L"), mask=opaque).mean[0])


def spread(path, box=None):
    """How much part of a picture varies: the standard deviation of its gray, from 0 to
    255. BOX is the part in pixels, and by default it's the middle. A page that drew
    nothing below its banner is one flat color, 0, as GNOME's was in CI run 51239039860."""
    with Image.open(path) as image:
        width, height = image.size
        part = image.convert("L").crop(box or (width // 10, height * 35 // 100, width * 9 // 10, height * 85 // 100))
        return round(ImageStat.Stat(part).stddev[0], 1)


def width_of(path):
    with Image.open(path) as image:
        return image.size[0]


def cover_rect():
    """Where the cover is in the window, in points, and the window's width in points, from
    the accessibility bus, or None."""
    app = window_app()
    windows = atspi.showing_windows(app) if app else []
    for node in atspi.find_all(app, "Cover", "image") if windows else []:
        rect = atspi.rect_of(node)
        if atspi.sane(rect) and atspi.is_showing(node):
            return rect, atspi.rect_of(windows[0])[2]
    return None


def check_cover(results, path, cover, frame, what):
    """The cover in a picture is a picture, not the flat page behind it. FRAME is where the
    window starts in the picture and how wide it is there, in pixels."""
    if cover is None or frame is None or not path.exists():
        results.check(False, f"{what} has its cover", f"cover {cover}, window {frame}")
        return
    (x, y, width, height), points = cover
    left, top, pixels = frame
    scale = pixels / points
    # 4 points in from each edge leaves out the hairline.
    box = tuple(round(v) for v in (left + (x + 4) * scale, top + (y + 4) * scale,
                                   left + (x + width - 4) * scale, top + (y + height - 4) * scale))
    value = spread(path, box)
    results.check(value > 8, f"{what} has its cover", f"spread {value} in {box}")


def draw_cover(path, size):
    """A gray cover with one of BANDS across each of its ends."""
    width, height = size
    image = Image.new("RGB", size, (128, 128, 128))
    across, down = (width // 8, height) if width >= height else (width, height // 8)
    image.paste(BANDS[0], (0, 0, across, down))
    image.paste(BANDS[1], (width - across, height - down, width, height))
    # The demo's covers are JPEGs, and without subsampling each band is one even color.
    image.save(path, quality=95, subsampling=0)


def cover_box(path):
    """Where one of draw_cover()'s covers is in a picture, inside its hairline, as its left,
    top, right and bottom in pixels, or None when it doesn't show both its ends."""
    with Image.open(path) as picture:
        image = picture.convert("RGB")
    ends = []
    for color in BANDS:
        red, green, blue = ImageChops.difference(image, Image.new("RGB", image.size, color)).split()
        furthest = ImageChops.lighter(ImageChops.lighter(red, green), blue)
        # The hairline over a band is 30 away or more, and so are the bands of the darkened
        # copy of the cover on KDE.
        ends.append(furthest.point(lambda v: 255 if v < 24 else 0).getbbox())
    return (*ends[0][:2], *ends[1][2:]) if all(ends) else None


def hairline(path, box):
    """How many pixels wide the hairline is at the left, top, right and bottom of the cover
    that cover_box() found at BOX: the pixels of one color, going out from the cover. It
    looks near the corners, where each edge has one of the two bands."""
    with Image.open(path) as picture:
        image = picture.convert("RGB")
    left, top, right, bottom = box

    def width(x, y, across, down):
        color, count = image.getpixel((x, y)), 1
        while count < 9 and image.getpixel((x + across * count, y + down * count)) == color:
            count += 1
        return count

    return [width(left - 1, top + 2, -1, 0), width(left + 2, top - 1, 0, -1),
            width(right, bottom - 3, 1, 0), width(right - 3, bottom, 0, 1)]


def check_picture(results, path, scheme, what, page=False):
    """The picture is there and follows the desktop's style. With page, its page drew too."""
    if not results.check(path.exists(), f"a picture of {what}", path.name):
        return
    gray = brightness(path)
    results.check((gray < 128) == (scheme == "dark"), f"{what} follows the desktop's {scheme} style", f"mean gray {gray}")
    if page:
        value = spread(path)
        results.check(value > 2, f"{what} draws its page", f"spread {value}")


class Gnome:
    name = "gnome"
    # GNOME Shell's own card: the side of a square cover, 48 points, in --screenshot's
    # picture at 2 pixels a point, and whether there's an album.
    cover_side, album = 96, False

    def __init__(self, out):
        self.out = out

    def js(self, code):
        """Runs code in GNOME Shell, which --unsafe-mode allows, and returns its JSON value."""
        try:
            ok, value = call("org.gnome.Shell", "/org/gnome/Shell", "org.gnome.Shell", "Eval", GLib.Variant("(s)", (code,)))
            if not ok:
                return f"error: {value}"
            return json.loads(value) if value else None
        except (GLib.Error, ValueError) as error:
            return f"error: {error}"

    # GNOME Shell's seat, which makes the test's pointer and keyboard.
    SEAT = "global.stage.context.get_backend().get_default_seat()"
    # The pointer that open_row() clicks with. The session has no pointer until it exists,
    # and GTK takes the pointer only when it's offered one, so it's made before any window
    # starts. Clutter's device type 0 is a pointer.
    POINTER = f"(globalThis.issunPointer ??= {SEAT}.create_virtual_device(0))"
    # The keyboard that keys() types with, made before any window starts as the pointer
    # is. The session has no keyboard until it exists, and an Escape sent on the keyboard's
    # first call didn't reach the open menu (run 51334596587). Clutter's device type 1 is
    # a keyboard.
    KEYBOARD = f"(globalThis.issunKeyboard ??= {SEAT}.create_virtual_device(1))"
    # X11's key values, which Clutter takes.
    ESCAPE, CONTROL, QUESTION, TAB = 0xFF1B, 0xFFE3, 0x3F, 0xFF09

    # Issun's windows, in GNOME Shell's JavaScript.
    WINDOWS = f"global.display.list_all_windows().filter(w => w.get_wm_class() === {APP!r})"

    def window_js(self, script):
        """Runs script in GNOME Shell with w as Issun's window, or returns 'no window'."""
        return self.js(f"(() => {{ const w = {self.WINDOWS}[0]; if (!w) return 'no window'; {script} }})()")

    def focus(self):
        """Leaves the overview and brings Issun's window to the front."""
        say(f"focus: {self.window_js('Main.overview.hide(); Main.activateWindow(w); return w.get_title();')}")
        time.sleep(1)

    def move(self, x, y):
        """Moves the pointer to x, y in the stage's points, across and then down, and returns
        where it was. The pointer starts in the top-left corner, on the two barriers of GNOME
        Shell 51.2's hot corner (js/ui/layout.js), which let it leave only straight right or
        straight down. Mutter 51.2 stops a move both ways at once at the first barrier it
        finds (meta-barrier-native.c), so in CI run 51251255488 the pointer stopped at
        (720, 0) in dark and at (0, 412) in light, short of the QR Code row."""
        return self.js(f"(() => {{ const p = {self.POINTER}, [px, py] = global.get_pointer(); "
                       f"p.notify_absolute_motion(0, {x}, py); p.notify_absolute_motion(0, {x}, {y}); return [px, py]; }})()")

    def prepare(self):
        """Hides the overview Shell starts in, makes the pointer and the keyboard, and puts
        the monitor at 200%, as on a laptop's display, so the pictures have twice the
        window's pixels."""
        say(f"overview: {self.js('(Main.overview.hide(), Main.overview.visible)')}")
        say(f"pointer: {self.js(f'String({self.POINTER})')}")
        say(f"keyboard: {self.js(f'String({self.KEYBOARD})')}")
        try:
            serial, monitors, _, _ = call("org.gnome.Mutter.DisplayConfig", "/org/gnome/Mutter/DisplayConfig",
                                          "org.gnome.Mutter.DisplayConfig", "GetCurrentState")
            (connector, *_), modes, _ = monitors[0]
            mode = next(m for m in modes if m[6].get("is-current"))
            if 2.0 not in mode[5]:
                return False, f"200% isn't offered at {mode[1]} by {mode[2]}: {mode[5]}"
            config = GLib.Variant("(uua(iiduba(ssa{sv}))a{sv})",
                                  (serial, 1, [(0, 0, 2.0, 0, True, [(connector, mode[0], {})])], {}))
            call("org.gnome.Mutter.DisplayConfig", "/org/gnome/Mutter/DisplayConfig",
                 "org.gnome.Mutter.DisplayConfig", "ApplyMonitorsConfig", config)
            return True, f"{connector} at 200%, {mode[1]} by {mode[2]} pixels"
        except (GLib.Error, StopIteration, IndexError, ValueError) as error:
            return False, f"the monitor stays at 100%: {error}"

    def picture(self, path):
        """Takes Shell's picture of the window, which has its shadow round it, and returns
        where the window starts in it and how wide it is there, in pixels, or None."""
        self.focus()
        if not self.shot("window", "ScreenshotWindow", "(bbbs)", True, False, False, str(path)):
            return None
        # The picture is the window's buffer, and the frame is the window without its shadow.
        rects = self.window_js("const f = w.get_frame_rect(), b = w.get_buffer_rect(); return [f.x - b.x, f.y - b.y, f.width, b.width];")
        if not isinstance(rects, list) or not path.exists():
            say(f"the window's place in the picture: {rects}")
            return None
        k = width_of(path) / rects[3]
        return rects[0] * k, rects[1] * k, rects[2] * k

    def shot(self, what, method, signature, *args):
        """Calls METHOD of GNOME Shell's Screenshot interface and logs its answer as the
        picture of WHAT. Returns whether Shell answered."""
        try:
            answer = call("org.gnome.Shell.Screenshot", "/org/gnome/Shell/Screenshot", "org.gnome.Shell.Screenshot",
                          method, GLib.Variant(signature, args))
            say(f"{what} picture: {answer}")
            return True
        except GLib.Error as error:
            say(f"{what} picture failed: {error}")
            return False

    def screen(self, path):
        self.shot("screen", "Screenshot", "(bbs)", False, False, str(path))

    def area(self, path):
        """A picture of the part of the screen that Issun's windows cover. An open menu is a
        window of its own, which ScreenshotWindow leaves out, so this takes them together."""
        rects = self.window_js("return global.get_window_actors().map(a => a.meta_window).filter(o => o.get_pid() === w.get_pid())"
                               ".map(o => { const f = o.get_frame_rect(); return [f.x, f.y, f.width, f.height]; });")
        if not isinstance(rects, list) or not rects:
            say(f"can't take the windows' picture: their places are {rects}")
            return
        x, y = min(r[0] for r in rects), min(r[1] for r in rects)
        width, height = max(r[0] + r[2] for r in rects) - x, max(r[1] + r[3] for r in rects) - y
        self.shot(f"the area of {len(rects)} windows at {[x, y, width, height]}", "ScreenshotArea", "(iiiibs)",
                  x, y, width, height, False, str(path))

    def keys(self, *keyvals):
        """Presses KEYVALS in order and lets them go in reverse, as a hand would. A key's
        state is 1 while pressed and 0 once released, and Mutter presses Shift itself for
        a key such as ?."""
        steps = [f"k.notify_keyval(0, {v}, 1)" for v in keyvals] + [f"k.notify_keyval(0, {v}, 0)" for v in reversed(keyvals)]
        code = f"(() => {{ const k = {self.KEYBOARD}; {'; '.join(steps)}; return true; }})()"
        say(f"keys {[hex(v) for v in keyvals]}: {self.js(code)}")

    def more_pictures(self, results, scheme):
        """The main menu with Keyboard Shortcuts in it, and the dialog that Ctrl+? opens.
        GTK gives a menu's items no action on the accessibility bus, as it gives an
        expander row's header none, so the keyboard opens the dialog. The window still has
        the focus that picture() gave it."""
        results.check(press("Main Menu") is not None, "the main menu button")
        if results.check(wait_text("Keyboard Shortcuts", 10, on_screen=True), "the main menu has Keyboard Shortcuts"):
            path = self.out / f"gnome-menu-{scheme}.png"
            self.area(path)
            check_picture(results, path, scheme, "the main menu")
        self.keys(self.ESCAPE)
        results.check(wait_text("Keyboard Shortcuts", 10, present=False, on_screen=True), "Escape closes the main menu")
        # The window takes the keyboard back from the menu.
        time.sleep(1)
        self.keys(self.CONTROL, self.QUESTION)
        if results.check(wait_text("Show Keyboard Shortcuts", 10, on_screen=True), "Ctrl+? opens the keyboard shortcuts"):
            path = self.out / f"gnome-shortcuts-{scheme}.png"
            self.picture(path)
            check_picture(results, path, scheme, "the keyboard shortcuts", page=True)
            dump(self.out, "shortcuts")
            self.keys(self.ESCAPE)
            time.sleep(1)
        song = self.tab_to_song()
        results.check(bool(song), "Tab reaches what's playing, for a screen reader", repr(song))

    def tab_to_song(self):
        """Presses Tab until the card for what's playing has the focus, and returns the name
        that a screen reader reads there. The card is the parent of its cover."""
        covers = atspi.named(window_app(), "Cover", role="image")
        card = covers[0].get_parent() if covers else None
        for _ in range(30 if card else 0):
            self.keys(self.TAB)
            time.sleep(0.3)
            if "focused" in atspi.states_of(card):
                return atspi.safe(card.get_name, "")
        return None

    def close_window(self):
        say(f"closed: {self.js(f'(() => {{ const ws = {self.WINDOWS}; ws.forEach(w => w.delete(global.get_current_time())); return ws.map(w => w.get_title()); }})()')}")

    def start_shell(self):
        """GNOME Shell draws its top bar and wallpaper already."""
        return None

    def fit_listing(self, results):
        """GNOME's window shows its whole page at the size it opens at."""

    def whole_screen(self, path):
        """The site's picture, as a person sees the screen: the pointer over the wallpaper,
        where it highlights nothing, and no icon for --unsafe-mode, which only a test's
        session has (UnsafeModeIndicator in GNOME Shell 51.2's js/ui/panel.js)."""
        self.focus()
        say(f"pointer: from {self.move(1400, 860)} to the wallpaper")
        indicator = "Main.panel.statusArea.quickSettings._unsafeMode"
        say(f"unsafe mode's icon shown: {self.js(f'({indicator}._indicator.visible = false, {indicator}.visible)')}")
        time.sleep(1)
        self.screen(path)

    def open_row(self, name):
        """Clicks the middle of the row named NAME with a pointer GNOME Shell makes, because
        GTK gives an expander row's header no action on the accessibility bus (CI run
        51239039860). The row's place comes from the bus, in the window's points, and the
        window's from Shell, which may count in pixels, hence the ratio of the two widths."""
        app = window_app()
        windows = atspi.showing_windows(app) if app else []
        rows = [n for n in atspi.find_all(app, name) if atspi.sane(atspi.rect_of(n))] if app else []
        if not windows or not rows:
            say(f"can't click {name!r}: nothing by that name is on screen")
            return
        frame = atspi.rect_of(windows[0])
        x, y, width, height = atspi.rect_of(rows[0])
        self.focus()
        at = self.window_js(f"const f = w.get_frame_rect(), k = f.width / {frame[2]}; "
                            f"return [f.x + ({x} + {width} / 2) * k, f.y + ({y} + {height} / 2) * k, k];")
        if not isinstance(at, list):
            say(f"can't click {name!r}: the window's place is {at}")
            return
        moved = self.move(at[0], at[1])
        time.sleep(0.5)
        # What's under the pointer: the window's actor, if the click can reach the window.
        under = self.js("(() => { const [x, y] = global.get_pointer(); return [x, y, String(global.stage.get_actor_at_pos(1, x, y))]; })()")
        # Clutter's numbers: time 0 is now, button 1 is the primary one, and its state is 1
        # while pressed and 0 once released. Each step waits for the one before, as a hand's would.
        self.js(f"{self.POINTER}.notify_button(0, 1, 1)")
        time.sleep(0.1)
        self.js(f"{self.POINTER}.notify_button(0, 1, 0)")
        say(f"clicked {name!r} at {at}, the row at {[x, y, width, height]} in a window of {frame}; the pointer from {moved} to {under}")

    LOGIN = "Start at Login"

    def setup_again(self):
        """Runs the main menu's Set Up Again…, through the action GApplication has on the
        session bus, because GTK gives a menu's items no action on the accessibility bus."""
        call(APP, "/" + APP.replace(".", "/"), "org.freedesktop.Application", "ActivateAction",
             GLib.Variant("(sava{sv})", ("setup", [], {})))

    def before_close(self, results):
        return []

    # Background Apps in Quick Settings, from GNOME Shell 51.2's js/ui/status/backgroundApps.js.
    TOGGLE = "Main.panel.statusArea.quickSettings._backgroundApps.quickSettingsItems[0]"
    ITEM = f"{TOGGLE}._appsSection._getMenuItems().find(i => i.app?.get_id() === '{APP}.desktop')"

    def quit(self, results, scheme, discord):
        """Issun's line under Background Apps, in a picture of the menu as a person opens
        it from Quick Settings, then its close button, which asks the app to run its quit
        action."""
        status = wait_until(lambda: self.js(f"(() => {{ const i = {self.ITEM}; return i ? [i.message ?? ''] : null; }})()"), 60)
        results.check(isinstance(status, list) and status[0].startswith("Source quiet since"),
                      "GNOME Shell lists Issun under Background Apps, quiet since when", f"status line {status!r}")
        opened = self.js(f"(() => {{ Main.panel.statusArea.quickSettings.menu.open(false); {self.TOGGLE}.menu.open(false); return {self.TOGGLE}.menu.isOpen; }})()")
        say(f"Background Apps' menu open: {opened}")
        if results.check(opened is True, "Quick Settings opens Background Apps"):
            time.sleep(1)
            path = self.out / f"gnome-background-{scheme}.png"
            self.screen(path)
            # The whole screen is mostly wallpaper, whose gray says nothing about the
            # menu's style, so only check_picture's first check applies.
            results.check(path.exists(), "a picture of Background Apps", path.name)
        self.js("Main.panel.statusArea.quickSettings.menu.close(false)")
        clicked = self.js(f"(() => {{ const i = {self.ITEM}; if (!i) return 'not listed'; const b = i.get_children().find(c => c.has_style_class_name?.('icon-button')); if (!b) return 'no close button'; b.emit('clicked', 1); return 'clicked'; }})()")
        results.check(clicked == "clicked", "Background Apps' close button", clicked)
        return "[ui] the quit action, from Ctrl+Q or GNOME Shell's Background Apps"


class Kde:
    name = "kde"
    # The popup of Plasma's Media Player: its cover is 193 points, at 4 pixels a point.
    cover_side, album = 772, True

    def __init__(self, out):
        self.out = out
        self.scripts = 0
        self.keyboard = None
        self.match = f"(w => w.desktopFileName === {APP!r} || String(w.resourceClass).toLowerCase().includes('kaydenpmd'))"

    def kwin(self, code):
        """Runs code as a KWin script, through KWin's own D-Bus interface for scripts."""
        self.scripts += 1
        path = self.out / f"kwin-script-{self.scripts}.js"
        path.write_text(code)
        try:
            (number,) = call("org.kde.KWin", "/Scripting", "org.kde.kwin.Scripting", "loadScript",
                             GLib.Variant("(ss)", (str(path), path.stem)))
            call("org.kde.KWin", f"/Scripting/Script{number}", "org.kde.kwin.Script", "run")
            time.sleep(0.5)
            call("org.kde.KWin", "/Scripting", "org.kde.kwin.Scripting", "unloadScript", GLib.Variant("(s)", (path.stem,)))
            return f"script {number}"
        except GLib.Error as error:
            return f"error: {error}"

    def window_js(self, script):
        """Runs script in KWin with w as each of Issun's windows."""
        return self.kwin(f"for (const w of workspace.windowList()) if ({self.match}(w)) {{ {script} }}")

    def prepare(self):
        """Makes the keyboard that key() types with, before any window starts, as on GNOME, and
        returns KWin's outputs with their scale, which session.sh sets to 200%. The keyboard
        is KWin's own, from its protocol for made-up input, which container.sh makes a
        module of. KWin keeps the protocol from programs it doesn't know, unless its
        permission checks are off, as they are here (session.sh).

        It also moves the pointer, which starts in the middle of the screen, to the wallpaper
        on the right. In CI run 53249671133 it lay over the Status row, which was highlighted
        in the site's picture."""
        sys.path.append("/opt/wayland")
        from fake_input import OrgKdeKwinFakeInput
        from pywayland.client import Display

        def bind(registry, number, interface, version):
            if interface == OrgKdeKwinFakeInput.name:
                self.keyboard = registry.bind(number, OrgKdeKwinFakeInput, version)
        self.display = Display()
        self.display.connect()
        # Python would otherwise close the connection ahead of the objects that use it, and
        # crash as it exits.
        atexit.register(self.display.disconnect)
        registry = self.display.get_registry()
        registry.dispatcher["global"] = bind
        self.display.roundtrip()
        self.keyboard.authenticate("desktop_test.py", "types as a person would")
        # In points, on a screen of 1440 by 900 with the windows in its middle.
        self.keyboard.pointer_motion_absolute(1400, 450)
        self.display.roundtrip()
        try:
            (info,) = call("org.kde.KWin", "/KWin", "org.kde.KWin", "supportInformation")
            lines = [line.strip() for line in info.splitlines() if line.strip().startswith(("Scale", "Geometry"))]
            scales = [float(line.split(":")[-1]) for line in lines if line.startswith("Scale")]
            return 2.0 in scales, "; ".join(lines)
        except (GLib.Error, ValueError) as error:
            return False, f"no support information from KWin: {error}"

    def picture(self, path):
        say(f"focus: {self.window_js('workspace.activeWindow = w;')}")
        time.sleep(1)
        self._spectacle("--activewindow", path)
        # The KDE window's cover isn't looked for here. covers() checks it in the window's
        # own picture.
        return None

    def screen(self, path):
        self._spectacle("--fullscreen", path)

    @staticmethod
    def _spectacle(mode, path):
        """Spectacle's picture of the active window or the whole screen, as MODE says."""
        done = subprocess.run(["spectacle", "--background", "--nonotify", mode, "--output", str(path)],
                              capture_output=True, text=True, timeout=60)
        say(f"spectacle {mode}: exit code {done.returncode} {done.stderr.strip()[-300:]}")

    def close_window(self):
        say(f"closed: {self.window_js('w.closeWindow();')}")

    def start_shell(self):
        """Plasma's shell, for its panel and wallpaper, which KWin alone doesn't draw. It starts
        only for the site's picture, after the tray's test, because its tray would take the
        name of the test's stand-in."""
        log = (self.out / "plasmashell.log").open("w")
        shell = subprocess.Popen(["plasmashell", "--no-respawn"], stdout=log, stderr=subprocess.STDOUT)
        ready = wait_until(lambda: bus_has("org.kde.plasmashell"), 60)
        say(f"plasmashell: process {shell.pid}, on the bus: {ready}")
        # Its panel and wallpaper draw after it takes its name.
        time.sleep(10)
        return shell

    def whole_screen(self, path):
        self.screen(path)

    # The space bar, in linux/input-event-codes.h.
    SPACE = 57

    def key(self, code):
        """Presses a key and lets it go. Its state is 1 while pressed and 0 once released."""
        self.keyboard.keyboard_key(code, 1)
        self.keyboard.keyboard_key(code, 0)
        self.display.roundtrip()

    def setup_again(self):
        """Opens the main menu with the space bar and presses Set Up Again… there. Kirigami's
        button for the menu has no name, and the accessibility bus can only give it the focus."""
        say(f"focus: {self.window_js('workspace.activeWindow = w;')}")
        for button in atspi.find_all(window_app(), "", "push button menu")[:1]:
            say(f"the menu's button gets the focus: {atspi.Atspi.Component.grab_focus(button)}")
        self.key(self.SPACE)
        press("Set Up Again…")

    # The last row of the relay's card and the Settings card's rows, in the page's order, with
    # what comes after each card.
    # The KDE window is as tall as KDE Connect's, and its page scrolls. In the site's picture
    # of Dec 23, 2026, the window's bottom edge cut through a row's second line.
    LOGIN = "Start at login"
    TRAY = "Show icon in system tray"
    LISTING_ROWS = (("Port", "list item"), ("Settings", "heading"), (LOGIN, "check box"), (TRAY, "check box"), ("Diagnostics", "button"))

    def fit_listing(self, results):
        """For the site's picture alone, makes the window as tall as the lowest row end that
        fits above the panel, centers it there, and checks that the new bottom edge goes
        through no element on show. A row ends halfway to what comes after it: right after
        the row where a separator follows, and in the gap between cards after a card's last
        row. The window still opens at its own size."""
        what = "the KDE window ends between two rows for the site's picture"
        app = window_app()
        windows = atspi.showing_windows(app) if app else []
        before = atspi.rect_of(windows[0]) if windows else None
        rects = []
        for name, role in self.LISTING_ROWS:
            nodes = atspi.named(app, name, role) if app else []
            rects.append(atspi.rect_of(nodes[0]) if nodes else None)
        if not all(map(atspi.sane, [before, *rects])):
            results.check(False, what, f"window {before}, rows {rects}")
            return
        # Where each row ends, in the window's coordinates, which start under its title bar.
        ends = {name: (rect[1] + rect[3] + following[1]) // 2
                for (name, role), rect, following in zip(self.LISTING_ROWS, rects, rects[1:]) if role != "heading"}
        say(f"listing window: {before[2]} by {before[3]} points, the rows end at {ends}")
        # KWin's frame has the title bar too, and its area for maximized windows ends above
        # the panel.
        script = (f"const area = workspace.clientArea(KWin.MaximizeArea, w), frame = w.frameGeometry;\n"
                  f"const height = {list(ends.values())}.map(end => end + frame.height - {before[3]}).filter(h => h <= area.height).pop();\n"
                  "if (height !== undefined)\n"
                  "    w.frameGeometry = {x: frame.x, y: area.y + Math.floor((area.height - height) / 2), width: frame.width, height: height};\n")
        say(f"listing window: {self.window_js(script)}")

        def fitted():
            rect = atspi.rect_of(windows[0])
            return next((name for name, end in ends.items() if atspi.sane(rect) and abs(rect[3] - end) <= 1), None)
        row = wait_until(fitted, 10)
        # A second for Qt to draw the window at its new size.
        time.sleep(1)
        height = (atspi.rect_of(windows[0]) or before)[3]
        cut = [atspi.safe(n.get_name, "") or atspi.safe(n.get_role_name, "") for _, n in atspi.walk(windows[0])
               if not atspi.safe(n.get_child_count, 0) and atspi.is_showing(n)
               and atspi.sane(extent := atspi.rect_of(n)) and extent[1] + 1 < height < extent[1] + extent[3] - 1]
        results.check(row is not None and not cut, what,
                      f"{before[3]} points tall before and {height} after, which ends after {row!r} and cuts through {cut}")

    @staticmethod
    def open_row(name):
        """Presses the row named NAME. A row out of view gets the focus first, which makes
        Kirigami Addons' FormCardPage scroll to it (FormCardPage.qml at 3adffef), so the
        next picture shows it."""
        app = window_app()
        rows = atspi.named(app, name) if app else []
        if rows and not any(atspi.is_showing(n) for n in rows):
            focused = any(atspi.safe(lambda n=n: atspi.Atspi.Component.grab_focus(n), False) for n in rows)
            say(f"{name!r} is out of view, so it gets the focus: {focused}")
            time.sleep(1)
        press(name)

    def more_pictures(self, results, scheme):
        """The passive notification after Copy Endpoint to Clipboard, taken at once, because
        it goes after a few seconds."""
        results.check(press("Copy Endpoint to Clipboard") is not None, "Copy Endpoint to Clipboard")
        if results.check(wait_text("Endpoint copied to clipboard", 10, on_screen=True), "the window says it copied the endpoint"):
            path = self.out / f"kde-copied-{scheme}.png"
            self._spectacle("--activewindow", path)
            check_picture(results, path, scheme, "the copied endpoint's notification", page=True)

    def before_close(self, results):
        """Turns the tray icon on, which shows while something's wrong and the window is
        closed. Returns the lines issun.log gets."""
        self.tray = FakeTray()
        results.check(press(self.TRAY, seconds=3) is not None, "the tray icon setting")
        return [f"[ui] settings: {self.TRAY} on"]

    def quit(self, results, scheme, discord):
        """The closed window has no tray icon while only Tailscale is missing. Once DISCORD
        is gone, its icon registers with the test's stand-in for Plasma's tray. Opening
        Issun again shows the window and takes the icon away, and once the window is closed
        again, Quit in the icon's menu ends Issun."""
        results.check(not self.tray.items, "no tray icon shows while only Tailscale is missing")
        discord.stop()
        item = self.tray.wait_item(1, 40)
        if results.check(item is not None, "the tray icon shows while the window is closed and Discord is gone"):
            values = tray_icon(item)
            tip = values.get("ToolTip") or ("", [], "", "")
            results.check(values.get("Title") == "Issun" and values.get("Status") == "NeedsAttention",
                          "the tray icon says Issun needs attention",
                          f"title {values.get('Title')!r}, status {values.get('Status')!r}, tooltip {tip[2]!r} {tip[3]!r}")
            results.check(tip[3].startswith("Source quiet since"), "the tray icon's tooltip says since when the source is quiet", tip[3])
        again = App(self.out, "again")
        results.check(wait_until(window_showing, 30), "opening Issun again shows its window")
        say(f"the second start ended with exit code {again.wait(30)}")
        self.close_window()
        results.check(wait_until(lambda: not window_showing(), 15), "closing the window again hides it")
        item = self.tray.wait_item(2, 30)
        clicked = menu_click(item, "Quit") if item else "no tray icon"
        results.check(clicked == "clicked", "the tray icon's Quit", clicked)
        return "[ui] Quit, from the tray icon's menu"


WATCHER = Gio.DBusNodeInfo.new_for_xml("""<node>
  <interface name="org.kde.StatusNotifierWatcher">
    <method name="RegisterStatusNotifierItem"><arg name="service" type="s" direction="in"/></method>
    <method name="RegisterStatusNotifierHost"><arg name="service" type="s" direction="in"/></method>
    <property name="RegisteredStatusNotifierItems" type="as" access="read"/>
    <property name="IsStatusNotifierHostRegistered" type="b" access="read"/>
    <property name="ProtocolVersion" type="i" access="read"/>
    <signal name="StatusNotifierItemRegistered"><arg type="s"/></signal>
    <signal name="StatusNotifierItemUnregistered"><arg type="s"/></signal>
    <signal name="StatusNotifierHostRegistered"/>
  </interface>
</node>""").interfaces[0]


class FakeTray:
    """Plasma's system tray, as a tray icon sees it: the StatusNotifierWatcher that icons
    register with, saying a tray is there to show them. KStatusNotifierItem falls back to
    an X11 tray icon when no tray says so. Each icon that registers is kept as its bus name
    and object path."""

    def __init__(self):
        self.items = []
        ready = threading.Event()
        threading.Thread(target=self._serve, args=(ready,), daemon=True).start()
        ready.wait(10)

    def _serve(self, ready):
        # The test waits with sleep, so the watcher answers from a main loop of its own.
        context = GLib.MainContext()
        context.push_thread_default()
        BUS.register_object("/StatusNotifierWatcher", WATCHER, self._call, self._get, None)
        (owned,) = call("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "RequestName",
                        GLib.Variant("(su)", ("org.kde.StatusNotifierWatcher", 4)))
        say(f"fake tray: RequestName for the watcher answered {owned}")
        ready.set()
        GLib.MainLoop(context).run()

    def _call(self, connection, sender, path, interface, method, parameters, invocation):
        if method == "RegisterStatusNotifierItem":
            (service,) = parameters.unpack()
            # An icon gives its bus name, or only its object path on the caller's connection.
            item = (sender, service) if service.startswith("/") else (service, "/StatusNotifierItem")
            self.items.append(item)
            say(f"fake tray: an icon registered, {item[0]} {item[1]}")
            connection.emit_signal(None, path, interface, "StatusNotifierItemRegistered",
                                   GLib.Variant("(s)", (item[0] + item[1],)))
        invocation.return_value(None)

    def _get(self, connection, sender, path, interface, name):
        return {"RegisteredStatusNotifierItems": GLib.Variant("as", [n + p for n, p in self.items]),
                "IsStatusNotifierHostRegistered": GLib.Variant("b", True),
                "ProtocolVersion": GLib.Variant("i", 0)}[name]

    def wait_item(self, count, seconds):
        """The icon that registered COUNTth, or None when fewer have within seconds."""
        return self.items[count - 1] if wait_until(lambda: len(self.items) >= count, seconds) else None


def tray_icon(item):
    """The tray icon's properties, as Plasma's tray reads them."""
    name, path = item
    try:
        (values,) = call(name, path, "org.freedesktop.DBus.Properties", "GetAll",
                         GLib.Variant("(s)", ("org.kde.StatusNotifierItem",)))
    except GLib.Error as error:
        say(f"the tray icon's properties: {error}")
        return {}
    say(f"the tray icon: {({k: values.get(k) for k in ('Id', 'Category', 'Title', 'Status', 'Menu', 'ItemIsMenu')})}")
    return values


def menu_click(item, label):
    """Clicks the entry labeled LABEL in the tray icon's menu, as Plasma's tray does,
    through the menu's com.canonical.dbusmenu interface. Returns "clicked" or what failed."""
    name, path = item
    try:
        (menu,) = call(name, path, "org.freedesktop.DBus.Properties", "Get",
                       GLib.Variant("(ss)", ("org.kde.StatusNotifierItem", "Menu")))
        call(name, menu, "com.canonical.dbusmenu", "AboutToShow", GLib.Variant("(i)", (0,)))
        _, (_, _, entries) = call(name, menu, "com.canonical.dbusmenu", "GetLayout", GLib.Variant("(iias)", (0, -1, [])))
    except GLib.Error as error:
        return f"error: {error}"
    # KDE adds an accelerator to each entry, which dbusmenu marks with an underscore.
    labels = {entry: props.get("label", "").replace("_", "").replace("&", "") for entry, props, _ in entries}
    say(f"the tray icon's menu: {labels}")
    found = [entry for entry, text in labels.items() if text == label]
    if not found:
        return f"no {label!r} in the menu"
    send(name, menu, "com.canonical.dbusmenu", "Event", GLib.Variant("(isvu)", (found[0], "clicked", GLib.Variant("i", 0), 0)))
    return "clicked"


def finish_setup(results, opened, closed):
    """Waits for setup to open, takes it through Next, Next and Finish, and waits for it to
    close. OPENED and CLOSED are the two checks' names."""
    results.need(wait_text(SETUP, 90), opened)
    for button in ("Next", "Next", "Finish"):
        results.need(press(button) is not None, f"setup's {button}")
        time.sleep(1.5)
    results.need(wait_text(SETUP, 20, present=False), closed)


def render(desktop, results, out, scheme, name, songs, *options):
    """The window's own picture, with nothing round it, which GTK draws on GNOME at 2 pixels
    a point and Qt Quick on KDE at 4. SONGS is the folder of the demo's songs. Returns its
    copy in OUT, or None when --screenshot failed."""
    path = APP_HOME / "pictures" / f"{name}-{scheme}.png"
    path.parent.mkdir(parents=True, exist_ok=True)
    app = App(out, name, "--screenshot", str(path), *options, env=[f"ISSUN_DEMO_SONGS={songs}"])
    code = app.wait(90)
    if code is None:
        app.kill()
    if not results.check(code == 0 and path.exists(), f"--screenshot draws the window, {name}", f"exit code {code}"):
        return None
    return shutil.copy(path, out / f"{desktop.name}-{name}-{scheme}.png")


def pictures(desktop, results, out, scheme):
    """The demo's setup and main page, as the site shows them."""
    clear_state()
    app = App(out, "demo-setup", "--demo", "--demo-tailscale", "2", env=[DEMO_SONGS])
    try:
        results.need(wait_text(SETUP, 90), "the demo opens setup")
        time.sleep(2)
        path = out / f"{desktop.name}-setup-{scheme}.png"
        desktop.picture(path)
        check_picture(results, path, scheme, "setup's first step")
        dump(out, "demo-setup")
        # Setup's second step has the main page's rows, as Windows' setup has.
        before = rows_showing("Port")
        results.need(press("Next") is not None, "setup's Next")
        time.sleep(2)
        after = rows_showing("Port")
        results.check(after > before, "setup's second step has the Port row", f"{before} Port rows before, {after} after")
        path = out / f"{desktop.name}-setup-relay-{scheme}.png"
        desktop.picture(path)
        check_picture(results, path, scheme, "setup's second step")
        dump(out, "demo-setup-relay")
    finally:
        app.kill()

    app = App(out, "demo", "--demo", env=[DEMO_SONGS])
    try:
        finish_setup(results, "the demo opens setup again", "the demo's setup closes")
        desktop.open_row("QR Code")
        results.check(wait_text("QR code with the endpoint", 10, on_screen=True), "the QR Code row opens")
        time.sleep(3)
        path = out / f"{desktop.name}-{scheme}.png"
        frame = desktop.picture(path)
        check_picture(results, path, scheme, "the main page", page=True)
        check_no_tailscale(results, "with Funnel off")
        dump(out, "demo")
        if desktop.name == "gnome":
            cover = cover_rect()
            check_cover(results, path, cover, frame, "the main page")
        desktop.more_pictures(results, scheme)
    finally:
        app.kill()
    save_log(out, "pictures")

    path = render(desktop, results, out, scheme, "render", SONGS, "--expanded")
    if path:
        check_picture(results, path, scheme, "--screenshot's main page", page=True)
        if desktop.name == "gnome":
            check_cover(results, path, cover, (0, 0, width_of(path)), "--screenshot's main page")


def covers(desktop, results, out, scheme):
    """A square cover is as large as in the desktop's own media player, and one that isn't
    square shows whole, in the middle of its place. Each has a hairline of one pixel."""
    clear_state()
    places = {}
    for shape, size in COVERS.items():
        songs = APP_HOME / f"{shape}-cover"
        (songs / "covers").mkdir(parents=True)
        draw_cover(songs / "covers" / "cover.jpg", size)
        (songs / "songs.json").write_text(json.dumps([{"title": f"A {shape} cover", "artist": "The desktop test", "cover": "cover.jpg"}]))
        path = render(desktop, results, out, scheme, f"{shape}-cover", songs, "--expanded")
        place = places[shape] = path and cover_box(path)
        lines = place and hairline(path, place)
        results.check(lines == [1, 1, 1, 1], f"a {shape} cover's hairline is one pixel wide", f"{lines} at its left, top, right and bottom")
    results.need(places["square"], "a square cover shows", str(places["square"]))
    left, top, right, bottom = places.pop("square")
    side = right - left
    # The hairline is over the cover's outermost pixels, one at each side.
    results.check(side == bottom - top == desktop.cover_side - 2, "and is as large as in the desktop's own player",
                  f"{side + 2} by {bottom - top + 2} pixels, and {desktop.cover_side} expected")
    for shape, place in places.items():
        width, height = (side * n / max(COVERS[shape]) for n in COVERS[shape])
        x, y = left + (side - width) / 2, top + (side - height) / 2
        expected = (x, y, x + width, y + height)
        # 2 pixels, for the hairline and for whole pixels.
        results.check(place and max(abs(a - b) for a, b in zip(place, expected)) <= 2,
                      f"a {shape} cover shows whole, in the middle", f"{place}, and {expected} expected")


def sources(desktop, results, out, scheme):
    """The list under Status: pictures with one source, two and four, its words, and that
    it starts open and closes with a press on its row."""
    for count in (1, 2, 4):
        path = render(desktop, results, out, scheme, f"sources-{count}", SONGS, "--demo-sources", str(count))
        if path:
            check_picture(results, path, scheme, f"the list with {count}", page=True)
    clear_state()
    app = App(out, "sources", "--demo", "--demo-sources", "2", env=[DEMO_SONGS])
    try:
        finish_setup(results, "the demo opens setup before the list", "and its setup closes")
        results.check(wait_text("Connected to 2 devices", 10, on_screen=True), "Status counts its sources")
        results.check(wait_text("Ammy on iPad", 10, on_screen=True), "the list of them starts open")
        dump(out, "sources")
        desktop.picture(out / f"{desktop.name}-sources-open-{scheme}.png")
        desktop.open_row("Status")
        results.check(wait_text("Ammy on iPad", 10, present=False, on_screen=True), "a press on Status closes it")
        desktop.picture(out / f"{desktop.name}-sources-closed-{scheme}.png")
        desktop.open_row("Status")
        results.check(wait_text("Ammy on iPad", 10, on_screen=True), "another press opens it")
    finally:
        app.kill()


def behavior(desktop, results, out, scheme):
    """The first run, a song, Discord leaving and coming back, closing and quitting."""
    clear_state()
    port = free_port()
    settings = APP_HOME / "config" / "issun" / "settings.json"
    settings.parent.mkdir(parents=True)
    settings.write_text(json.dumps({"port": port}))
    say(f"the receiver listens on port {port}")
    DISCORD_SOCKET.unlink(missing_ok=True)
    discord = FakeDiscord(DISCORD_SOCKET, "fake Discord 1")
    app = App(out, "issun")
    try:
        finish_setup(results, "setup opens on the first run", "setup closes after Finish")
        say(f"autostart: {sorted(p.name for p in (Path.home() / '.config' / 'autostart').glob('*'))}")
        results.check(wait_until(starts_at_login, 15), "setup turns Start at login on")
        desktop.open_row(desktop.LOGIN)
        results.check(wait_until(lambda: starts_at_login() is False, 15), "the person turns Start at login off")
        desktop.setup_again()
        finish_setup(results, "Set Up Again opens setup", "setup closes after Finish again")
        results.check(starts_at_login() is False, "Set Up Again leaves Start at login off")
        results.need(wait_until(lambda: health(port) == "ok", 30), f"the receiver answers on port {port}")

        key = json.loads(settings.read_text()).get("key", "")
        status = push(port, key)
        results.need(status == 204, "a pushed song is accepted", f"HTTP {status}")
        name = device_name(port, key)
        # container.sh gives the PC this name.
        results.check(name == "Example’s PC", "the source hears the PC's name from its settings", repr(name))
        results.check(wait_text("Chart", 20), "the window shows the song")
        results.check(wait_text("Ammy on Kitchen iPad", 10), "and which app and device it's from")
        results.check(bool(atspi.named(window_app(), SONG["album"])) == desktop.album, "and its album, if the desktop's own player shows one")
        sent = wait_until(lambda: [a for a in discord.activities if "Chart" in json.dumps(a)], 20)
        results.check(bool(sent), "Discord gets the song")
        time.sleep(2)
        path = out / f"{desktop.name}-song-{scheme}.png"
        desktop.picture(path)
        check_picture(results, path, scheme, "the window with the song", page=True)

        discord.stop()
        results.check(wait_text(DISCORD_PROBLEMS, 40, on_screen=True), "the window says when Discord isn't connected")
        discord = FakeDiscord(DISCORD_SOCKET, "fake Discord 2")
        # The receiver's sandbox has the first socket, which is gone, so the window starts a
        # new receiver once a new sandbox sees the second one (FlatpakSandbox.Unix.cs).
        results.check(wait_text(DISCORD_PROBLEMS, 90, present=False, on_screen=True), "the message goes when Discord is back")
        results.check(bool(wait_until(lambda: discord.handshakes, 30)), "the new receiver connects to Discord")
        # The new receiver has no song until the source pushes again, as a phone does.
        status = push(port, key)
        results.check(status == 204, "the new receiver accepts a song", f"HTTP {status}")
        results.check(bool(wait_until(lambda: discord.activities, 20)), "Discord gets the song again")
        # That was the last push. What follows runs while the source goes quiet.

        check_no_tailscale(results, "which doesn't run here")
        lines = desktop.before_close(results)
        desktop.close_window()
        results.check(wait_until(lambda: not window_showing(), 15), "closing the window hides it")
        results.check(health(port) == "ok", "the receiver keeps running with the window closed")
        # The track goes stale and the source quiet 90 seconds after the last push
        # (Timing.IdleTimeout and GapThreshold), and the status line says since when.
        quiet = wait_until(lambda: "status line: Source quiet since" in log_text(), 150)
        results.check(bool(quiet), "the status line says since when the source is quiet")
        quit_line = desktop.quit(results, scheme, discord)
        results.check(app.wait(30) is not None, "Issun quits", f"exit code {app.process.returncode}")
        results.check(wait_until(lambda: health(port) is None, 15), "the receiver stops with it")

        text = save_log(out, "behavior")
        for line, what in ((f"the {desktop.name.upper()} window", "the window's start"),
                           ("Chart", "the song"), (quit_line, "the quit"), *((line, "the setting") for line in lines)):
            results.check(line in text, f"issun.log has {what}", line)
    finally:
        discord.stop()
        app.kill()
        save_log(out, "behavior")


def listing(desktop, results, out, scheme):
    """The site's picture: the whole desktop in dark mode, with the demo's main page and
    Tailscale all on, as Issun's Windows and Mac pictures on apps.kaydenpmd.net have."""
    if scheme != "dark":
        return
    shell = desktop.start_shell()
    clear_state()
    app = App(out, "listing", "--demo", "--demo-tailscale", "3", env=[DEMO_SONGS])
    try:
        finish_setup(results, "the demo opens setup for the site's picture", "the demo's setup closes")
        time.sleep(3)
        desktop.fit_listing(results)
        path = out / f"listing-{desktop.name}.png"
        desktop.whole_screen(path)
        check_picture(results, path, scheme, "the whole desktop for the site")
    finally:
        app.kill()
        if shell:
            shell.terminate()
            shell.wait(15)


def main():
    name, scheme, out = sys.argv[1], sys.argv[2], Path(sys.argv[3])
    out.mkdir(parents=True, exist_ok=True)
    results = Results(out)
    desktop = Gnome(out) if name == "gnome" else Kde(out)
    ok, detail = desktop.prepare()
    results.check(ok, "the screen is at 200%", f"{name}, {scheme}: {detail}")
    # A Flatpak app asks the background portal to start at login. The answer is stored
    # first, so no dialog asks, as for someone who said yes before.
    done = subprocess.run(["flatpak", "permission-set", "background", "background", APP, "yes"], capture_output=True, text=True)
    say(f"background permission: exit code {done.returncode} {done.stderr.strip()}")
    for part in (pictures, covers, sources, behavior, listing):
        try:
            part(desktop, results, out, scheme)
        except Stop as stop:
            say(f"{part.__name__} stopped after: {stop}")
            desktop.screen(out / f"screen-{part.__name__}.png")
        except Exception as error:  # noqa: BLE001
            traceback.print_exc()
            results.check(False, f"{part.__name__} runs to its end", f"{type(error).__name__}: {error}")
            desktop.screen(out / f"screen-{part.__name__}.png")
    with (out / "apps.txt").open("w") as handle:
        for app in atspi.apps():
            handle.write(f"{atspi.safe(app.get_name, '')}\n")
    results.file.write("done\n")
    results.file.close()
    return 1 if results.failed else 0


if __name__ == "__main__":
    sys.exit(main())
