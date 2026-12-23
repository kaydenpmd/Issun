#!/usr/bin/env python3
"""Issun's window on a real desktop: desktop_test.py gnome|kde light|dark OUT.

session.sh runs it once GNOME Shell or KWin has started without a display, in CI's
throwaway Arch Linux container, with the Flatpak CI built installed for the test's user.
It drives the window through the accessibility bus:

1. Pictures of the demo, taken by the desktop's own screenshot tool: setup's first step,
   and the main page with the QR code open. On GNOME, the window's own --screenshot too.
2. Setup opens on the first run and closes after Finish.
3. A fake source pushes a song, and the window and a fake Discord get it.
4. With Discord gone, the window says so, and the message goes when Discord is back.
5. Closing the window leaves the receiver running. On GNOME, Shell lists Issun under
   Background Apps, and Issun quits from there. On KDE, opening Issun again shows the
   window, and Issun quits from its menu.
6. issun.log has the window's lines, the song and the quit.

It keeps Issun's rules. The receiver listens on a free port, never 8787. The only Discord
is this test's fake, and no Tailscale runs here.

Each check adds PASS or FAIL to OUT/results.txt, and the last line is "done".
"""
import json
import os
import shutil
import socket
import subprocess
import sys
import time
import traceback
import urllib.error
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path[:0] = [str(HERE), str(HERE.parent)]
import atspi  # noqa: E402
from gi.repository import Gio, GLib  # noqa: E402
from sandbox_test import FakeDiscord  # noqa: E402

APP = "io.github.kaydenpmd.Issun"
APP_HOME = Path.home() / ".var" / "app" / APP
SONGS = APP_HOME / "demo-songs"
DISCORD_SOCKET = Path(os.environ["XDG_RUNTIME_DIR"]) / "discord-ipc-0"
# Part of the window's name on the accessibility bus, in both windows.
WINDOW = "issun"
# The demo's explicit song from Apple's catalog (DemoHost.cs), pushed as Ammy pushes it.
SONG = {"playing": True, "title": "Don't Chart", "artist": "Cardi B", "album": "Grand Theft Auto VI: The Album",
        "duration": 164, "elapsed": 12, "store_id": "6812477308", "explicit": True,
        "activity_name": "Apple Music", "app_version": "desktop test"}
STARTED = time.monotonic()
BUS = Gio.bus_get_sync(Gio.BusType.SESSION)


def say(line):
    print(f"{time.monotonic() - STARTED:7.2f} {line}", flush=True)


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


def wait_until(test, seconds):
    """test()'s first true value within seconds, or its last value."""
    deadline = time.monotonic() + seconds
    while True:
        value = test()
        if value or time.monotonic() >= deadline:
            return value
        time.sleep(0.5)


def call(name, path, interface, method, args=None):
    reply = BUS.call_sync(name, path, interface, method, args, None, Gio.DBusCallFlags.NONE, 30000, None)
    return reply.unpack() if reply is not None else ()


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


def shows(text):
    app = window_app()
    return app is not None and atspi.holds(app, text) is not None


def wait_text(text, seconds, present=True):
    return wait_until(lambda: shows(text) == present, seconds)


def window_showing():
    app = window_app()
    return app is not None and atspi.showing(app)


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


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        port = s.getsockname()[1]
    if port == 8787:
        raise SystemExit("the system offered port 8787, which tests never use")
    return port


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


def save_log(out, name):
    """Copies issun.log to OUT and returns its text."""
    text = "\n".join(p.read_text(errors="replace") for p in sorted(APP_HOME.rglob("issun.log")))
    (out / f"issun-{name}.log").write_text(text)
    return text


def brightness(path):
    """The mean gray of a picture's opaque pixels, from 0 to 255, or None without Pillow."""
    try:
        from PIL import Image, ImageStat
    except ImportError:
        return None
    with Image.open(path) as image:
        rgba = image.convert("RGBA")
        opaque = rgba.getchannel("A").point(lambda a: 255 if a > 200 else 0)
        return round(ImageStat.Stat(rgba.convert("L"), mask=opaque).mean[0])


def check_picture(results, path, scheme, what):
    if not results.check(path.exists(), f"a picture of {what}", path.name):
        return
    gray = brightness(path)
    if gray is not None:
        dark = gray < 128
        results.check(dark == (scheme == "dark"), f"{what} follows the desktop's {scheme} style", f"mean gray {gray}")


class Gnome:
    name = "gnome"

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

    def prepare(self):
        """Hides the overview Shell starts in, and puts the monitor at 200%, as on a
        laptop's display, so the pictures have twice the window's pixels."""
        say(f"overview: {self.js('(Main.overview.hide(), Main.overview.visible)')}")
        try:
            serial, monitors, _, _ = call("org.gnome.Mutter.DisplayConfig", "/org/gnome/Mutter/DisplayConfig",
                                          "org.gnome.Mutter.DisplayConfig", "GetCurrentState")
            (connector, *_), modes, _ = monitors[0]
            mode = next(m for m in modes if m[6].get("is-current"))
            if 2.0 not in mode[5]:
                return f"200% isn't offered at {mode[1]} by {mode[2]}: {mode[5]}"
            config = GLib.Variant("(uua(iiduba(ssa{sv}))a{sv})",
                                  (serial, 1, [(0, 0, 2.0, 0, True, [(connector, mode[0], {})])], {}))
            call("org.gnome.Mutter.DisplayConfig", "/org/gnome/Mutter/DisplayConfig",
                 "org.gnome.Mutter.DisplayConfig", "ApplyMonitorsConfig", config)
            return f"{connector} at 200%, {mode[1]} by {mode[2]} pixels"
        except (GLib.Error, StopIteration, IndexError, ValueError) as error:
            return f"the monitor stays at 100%: {error}"

    def picture(self, path):
        say(f"focus: {self.js(f'(() => {{ Main.overview.hide(); const w = global.display.list_all_windows().find(w => w.get_wm_class() === {APP!r}); if (!w) return null; Main.activateWindow(w); return w.get_title(); }})()')}")
        time.sleep(1)
        try:
            say(f"window picture: {call('org.gnome.Shell.Screenshot', '/org/gnome/Shell/Screenshot', 'org.gnome.Shell.Screenshot', 'ScreenshotWindow', GLib.Variant('(bbbs)', (True, False, False, str(path))))}")
        except GLib.Error as error:
            say(f"window picture failed: {error}")

    def screen(self, path):
        try:
            call("org.gnome.Shell.Screenshot", "/org/gnome/Shell/Screenshot", "org.gnome.Shell.Screenshot",
                 "Screenshot", GLib.Variant("(bbs)", (False, False, str(path))))
        except GLib.Error as error:
            say(f"screen picture failed: {error}")

    def close_window(self):
        say(f"closed: {self.js(f'(() => {{ const ws = global.display.list_all_windows().filter(w => w.get_wm_class() === {APP!r}); ws.forEach(w => w.delete(global.get_current_time())); return ws.map(w => w.get_title()); }})()')}")

    # Background Apps in Quick Settings, from GNOME Shell 51.2's js/ui/status/backgroundApps.js.
    ITEM = (f"Main.panel.statusArea.quickSettings._backgroundApps.quickSettingsItems[0]._appsSection"
            f"._getMenuItems().find(i => i.app?.get_id() === '{APP}.desktop')")

    def quit(self, out, results, app):
        """Issun's line under Background Apps, then its close button, which asks the app
        to run its quit action."""
        status = wait_until(lambda: self.js(f"(() => {{ const i = {self.ITEM}; return i ? [i.message ?? ''] : null; }})()"), 60)
        results.check(isinstance(status, list), "GNOME Shell lists Issun under Background Apps", f"status line {status!r}")
        clicked = self.js(f"(() => {{ const i = {self.ITEM}; if (!i) return 'not listed'; const b = i.get_children().find(c => c.has_style_class_name?.('icon-button')); if (!b) return 'no close button'; b.emit('clicked', 1); return 'clicked'; }})()")
        results.check(clicked == "clicked", "Background Apps' close button", clicked)
        return "[ui] the quit action, from Ctrl+Q or GNOME Shell's Background Apps"


class Kde:
    name = "kde"

    def __init__(self, out):
        self.out = out
        self.scripts = 0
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

    def prepare(self):
        """KWin's outputs, with their scale, which session.sh sets to 200%."""
        try:
            (info,) = call("org.kde.KWin", "/KWin", "org.kde.KWin", "supportInformation")
            return "; ".join(line.strip() for line in info.splitlines() if line.strip().startswith(("Scale", "Geometry")))
        except GLib.Error as error:
            return f"no support information from KWin: {error}"

    def picture(self, path):
        say(f"focus: {self.kwin(f'for (const w of workspace.windowList()) if ({self.match}(w)) workspace.activeWindow = w;')}")
        time.sleep(1)
        done = subprocess.run(["spectacle", "--background", "--nonotify", "--activewindow", "--output", str(path)],
                              capture_output=True, text=True, timeout=60)
        say(f"window picture: exit code {done.returncode} {done.stderr.strip()[-300:]}")

    def screen(self, path):
        subprocess.run(["spectacle", "--background", "--nonotify", "--fullscreen", "--output", str(path)],
                       capture_output=True, timeout=60)

    def close_window(self):
        say(f"closed: {self.kwin(f'for (const w of workspace.windowList()) if ({self.match}(w)) w.closeWindow();')}")

    def quit(self, out, results, app):
        """A closed KDE window keeps Issun running. Opening Issun again shows the window,
        and Quit in its menu ends it."""
        again = App(out, "again")
        results.check(wait_until(window_showing, 30), "opening Issun again shows its window")
        say(f"the second start ended with exit code {again.wait(30)}")
        dump(out, "menu-closed")
        if not press("Quit", seconds=2):
            for name in ("Open Menu", "Open menu", "Menu", "Open drawer", "Open Sidebar"):
                if press(name, seconds=2):
                    break
            time.sleep(1)
            dump(out, "menu-open")
            results.check(press("Quit", seconds=5) is not None, "the menu's Quit")
        return "[ui] Quit, from the main menu"


def pictures(desktop, results, out, scheme):
    """The demo's setup and main page, as the site shows them."""
    clear_state()
    songs = f"ISSUN_DEMO_SONGS={SONGS}"
    app = App(out, "demo-setup", "--demo", "--demo-tailscale", "2", env=[songs])
    try:
        results.need(wait_text("Set Up Issun", 90), "the demo opens setup")
        time.sleep(2)
        path = out / f"{desktop.name}-setup-{scheme}.png"
        desktop.picture(path)
        check_picture(results, path, scheme, "setup's first step")
        dump(out, "demo-setup")
    finally:
        app.kill()

    app = App(out, "demo", "--demo", env=[songs])
    try:
        results.need(wait_text("Set Up Issun", 90), "the demo opens setup again")
        for button in ("Next", "Next", "Finish"):
            results.need(press(button) is not None, f"setup's {button}")
            time.sleep(1.5)
        results.need(wait_text("Set Up Issun", 20, present=False), "the demo's setup closes")
        results.check(press("QR Code") is not None, "the QR Code row opens")
        time.sleep(3)
        path = out / f"{desktop.name}-{scheme}.png"
        desktop.picture(path)
        check_picture(results, path, scheme, "the main page")
        dump(out, "demo")
    finally:
        app.kill()
    save_log(out, "pictures")

    if desktop.name == "gnome":
        # The window's own picture, drawn by GTK's renderer on a real desktop, to compare
        # with the one Xvfb gave in CI run 51231680996, which had no cover.
        path = APP_HOME / "pictures" / f"render-{scheme}.png"
        path.parent.mkdir(parents=True, exist_ok=True)
        app = App(out, "render", "--screenshot", str(path), "--expanded", env=[songs])
        code = app.wait(90)
        if code is None:
            app.kill()
        results.check(code == 0 and path.exists(), "--screenshot draws the window", f"exit code {code}")
        if path.exists():
            shutil.copy(path, out / f"gnome-render-{scheme}.png")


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
        results.need(wait_text("Set Up Issun", 90), "setup opens on the first run")
        for button in ("Next", "Next", "Finish"):
            results.need(press(button) is not None, f"setup's {button}")
            time.sleep(1.5)
        results.need(wait_text("Set Up Issun", 20, present=False), "setup closes after Finish")
        say(f"autostart: {sorted(p.name for p in (Path.home() / '.config' / 'autostart').glob('*'))}")
        results.need(wait_until(lambda: health(port) == "ok", 30), f"the receiver answers on port {port}")

        key = json.loads(settings.read_text()).get("key", "")
        status = push(port, key)
        results.need(status == 204, "a pushed song is accepted", f"HTTP {status}")
        results.check(wait_text("Chart", 20), "the window shows the song")
        sent = wait_until(lambda: [a for a in discord.activities if "Chart" in json.dumps(a)], 20)
        results.check(bool(sent), "Discord gets the song")
        time.sleep(2)
        path = out / f"{desktop.name}-song-{scheme}.png"
        desktop.picture(path)

        discord.stop()
        results.check(wait_text("Discord isn", 40), "the window says when Discord isn't connected")
        discord = FakeDiscord(DISCORD_SOCKET, "fake Discord 2")
        results.check(wait_text("Discord isn", 90, present=False), "the message goes when Discord is back")
        # The window started a new receiver for the new socket, which has no song yet.
        status = push(port, key)
        results.check(status == 204, "the new receiver accepts a song", f"HTTP {status}")
        results.check(bool(wait_until(lambda: discord.activities, 20)), "Discord gets the song again")

        desktop.close_window()
        results.check(wait_until(lambda: not window_showing(), 15), "closing the window hides it")
        results.check(health(port) == "ok", "the receiver keeps running with the window closed")
        quit_line = desktop.quit(out, results, app)
        results.check(app.wait(30) is not None, "Issun quits", f"exit code {app.process.returncode}")
        results.check(wait_until(lambda: health(port) is None, 15), "the receiver stops with it")

        text = save_log(out, "behavior")
        for line, what in ((f"the {'GNOME' if desktop.name == 'gnome' else 'KDE'} window", "the window's start"),
                           ("Chart", "the song"), (quit_line, "the quit")):
            results.check(line in text, f"issun.log has {what}", line)
    finally:
        discord.stop()
        app.kill()
        save_log(out, "behavior")


def main():
    name, scheme, out = sys.argv[1], sys.argv[2], Path(sys.argv[3])
    out.mkdir(parents=True, exist_ok=True)
    results = Results(out)
    desktop = Gnome(out) if name == "gnome" else Kde(out)
    say(f"{name}, {scheme}: {desktop.prepare()}")
    # A Flatpak app asks the background portal to start at login. The answer is stored
    # first, so no dialog asks, as for someone who said yes before.
    done = subprocess.run(["flatpak", "permission-set", "background", "background", APP, "yes"], capture_output=True, text=True)
    say(f"background permission: exit code {done.returncode} {done.stderr.strip()}")
    for part in (pictures, behavior):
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
