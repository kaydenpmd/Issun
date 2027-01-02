"""Issun's GNOME window, for every desktop but KDE Plasma and LXQt, which the launcher
picks (src/Issun.Linux/issun).

Issun runs once per user, by its application ID, as GNOME's own apps do: opening it
again shows the window of the one running. Closing the window leaves Issun running,
and GNOME Shell lists it under Background Apps, whose Quit runs the app's quit action.
At login, the Background portal starts it with --background, which opens no window.

Options for tests and pictures, as on Windows (StartupOptions.cs):
  --background            start without opening the window, as at login
  --demo                  made-up data from the receiver's demo host, which receives
                          nothing, sends nothing to Discord and writes no settings
  --demo-phase N          start the demo's script at step N
  --demo-tailscale N      0 not installed, 1 not signed in, 2 Funnel off, 3 on
  --demo-sources N        how many sources are connected, 1 to 6
  --screenshot PNG        draw the window to PNG and quit; always the demo
  --theme light|dark      light or dark instead of the desktop's choice
  --expanded              open the QR code before the picture
  --setup-page N          with --screenshot, setup's page N, 0 to 2
"""

import argparse
import os
import signal
import sys

import gi

gi.require_version("Gdk", "4.0")
gi.require_version("Gsk", "4.0")
gi.require_version("Graphene", "1.0")
gi.require_version("Gtk", "4.0")
gi.require_version("Adw", "1")
gi.require_version("Pango", "1.0")

from gi.repository import Adw, Gio, GLib, Gtk  # noqa: E402

from . import portal, prefs, text  # noqa: E402
from .receiver import Receiver, in_flatpak  # noqa: E402
from .welcome import Setup  # noqa: E402
from .widgets import PICTURE_SCALE, render_png  # noqa: E402
from .window import Window  # noqa: E402

APP_ID = "io.github.kaydenpmd.Issun"
VERSION_FILE = "/app/share/issun/version.env"
SCREENSHOT_WAIT = 15


def parse(arguments):
    parser = argparse.ArgumentParser(prog="issun", allow_abbrev=False,
                                     description="Shows what a source plays on Discord.")
    parser.add_argument("--background", action="store_true", help="start without opening the window, as at login")
    parser.add_argument("--demo", action="store_true", help="show made-up data, for pictures")
    parser.add_argument("--demo-phase", type=int, metavar="N", help="start the demo's script at step N")
    parser.add_argument("--demo-tailscale", type=int, choices=range(4), metavar="N",
                        help="the demo's Tailscale: 0 not installed, 1 not signed in, 2 Funnel off, 3 on")
    parser.add_argument("--demo-sources", type=int, choices=range(1, 7), metavar="N",
                        help="how many sources the demo has connected, 1 to 6")
    parser.add_argument("--screenshot", metavar="PNG", help="draw the window to PNG and quit, on the demo's data")
    parser.add_argument("--theme", choices=["light", "dark"], help="light or dark instead of the desktop's choice")
    parser.add_argument("--expanded", action="store_true", help="open the QR code before the picture")
    parser.add_argument("--setup-page", type=int, choices=range(3), metavar="N", help="with --screenshot, setup's page N, 0 to 2")
    options = parser.parse_args(arguments)
    if options.screenshot:
        options.demo = True
    return options


def receiver_arguments(options):
    """What the receiver is started with: the demo and its state, as on the Mac. A
    picture is always of the demo, whose receiver binds no port, opens no Discord
    socket and writes no settings."""
    if not options.demo:
        return []
    arguments = ["--demo"]
    if options.demo_phase is not None:
        arguments += ["--demo-phase", str(options.demo_phase)]
    if options.demo_tailscale is not None:
        arguments += ["--demo-tailscale", str(options.demo_tailscale)]
    if options.demo_sources is not None:
        arguments += ["--demo-sources", str(options.demo_sources)]
    return arguments


def version():
    """The build's version, which CI writes into the Flatpak, or None outside it."""
    try:
        with open(VERSION_FILE, encoding="utf-8") as file:
            for line in file:
                name, _, value = line.strip().partition("=")
                if name == "VERSION" and value:
                    return value.strip("\"'")
    except OSError:
        pass
    return None


class Application(Adw.Application):
    def __init__(self, options, arguments):
        # A demo is a program of its own, which never takes the running Issun's place.
        flags = Gio.ApplicationFlags.NON_UNIQUE if options.demo else Gio.ApplicationFlags.DEFAULT_FLAGS
        super().__init__(application_id=APP_ID, flags=flags)
        self.options = options
        self.arguments = arguments
        self.receiver = None
        self.window = None
        self.setup = None
        self.prefs = dict(prefs.DEFAULTS)
        self.background = None
        self._activated = False
        self._quitting = False
        self._setup_shown = False

    def do_startup(self):
        Adw.Application.do_startup(self)
        self.receiver = Receiver(receiver_arguments(self.options))
        log = self.receiver.log
        reason = os.environ.get("ISSUN_WINDOW_REASON") or "it was started directly"
        log(f"[ui] the GNOME window, {version() or 'outside the Flatpak'}, because {reason}; "
            f"arguments: {' '.join(self.arguments) or 'none'}")
        if self.options.theme:
            scheme = Adw.ColorScheme.FORCE_DARK if self.options.theme == "dark" else Adw.ColorScheme.FORCE_LIGHT
            Adw.StyleManager.get_default().set_color_scheme(scheme)
        style = Adw.StyleManager.get_default()
        style.connect("notify::dark", lambda manager, _: log(f"[ui] the desktop's style is now {'dark' if manager.get_dark() else 'light'}"))
        log(f"[ui] the style is {'dark' if style.get_dark() else 'light'}")

        if not self.options.demo:
            self.prefs = prefs.load(log)
        for name, handler in (("quit", self._quit_action), ("about", self._about), ("setup", self._setup_again),
                              ("shortcuts", self._shortcuts)):
            action = Gio.SimpleAction.new(name, None)
            action.connect("activate", handler)
            self.add_action(action)
        self.set_accels_for_action("app.quit", ["<Control>q"])
        self.set_accels_for_action("window.close", ["<Control>w"])
        # Ctrl+? opens the keyboard shortcuts, as in GNOME's own apps (libadwaita 1.10's
        # adw-application.c).
        self.set_accels_for_action("app.shortcuts", ["<Control>question"])

        # Issun keeps running with its window closed.
        self.hold()
        # Why there's no Background portal to ask, or None when there is one.
        if self.options.demo:
            no_portal = "the demo, which doesn't ask the Background portal"
        elif not in_flatpak():
            no_portal = "not in a Flatpak, so there's no Background portal to ask"
        else:
            no_portal = None
        self.background = portal.Background(log, no_portal)
        self.clock = portal.ClockFormat(log, self._update_status)
        # The status line's time gains its date once the day changes, but the receiver
        # sends nothing then, because its snapshot stays the same. Windows writes its tray
        # tooltip again at each change from the host, whose heartbeat makes one every 5
        # seconds (IssunHost.cs). A timer for midnight would fire late after the computer
        # sleeps, because GLib's timers run on the monotonic clock.
        GLib.timeout_add_seconds(60, lambda: self._update_status() or GLib.SOURCE_CONTINUE)
        self.window = Window(self, self.receiver)
        self.window.connect("notify::visible", self._window_visible)
        self.receiver.listen(self._receiver_changed)
        self.receiver.start()
        for number, name in ((signal.SIGTERM, "SIGTERM"), (signal.SIGINT, "SIGINT"), (signal.SIGHUP, "SIGHUP")):
            GLib.unix_signal_add(GLib.PRIORITY_DEFAULT, number, self._signaled, name)
        if not self.options.demo:
            self.background.request(self.prefs["startAtLogin"], self._background_answered)

    def do_activate(self):
        first = not self._activated
        self._activated = True
        if first and self.options.background:
            self.receiver.log("[ui] started in the background, with no window")
            return
        self.receiver.log("[ui] window shown" if first else "[ui] opened again, so the window is shown")
        self.window.present()
        if first:
            renderer = self.window.get_renderer()
            self.receiver.log(f"[ui] GTK draws the window with {renderer.__gtype__.name if renderer else 'no renderer'}")
        if first and self.options.screenshot:
            self._take_screenshot()

    def _window_visible(self, window, _param):
        if not window.get_visible() and not self._quitting:
            self.receiver.log("[ui] window closed; Issun keeps running in the background")

    def _update_status(self):
        problem = self.receiver.problem
        self.background.set_status(text.status_line(self.receiver.snapshot, problem.summary if problem else None,
                                                    self.clock.twelve_hour))

    def _receiver_changed(self, kind):
        self._update_status()
        hello = self.receiver.hello or {}
        if kind == "hello" and hello.get("firstRun") and not self._setup_shown and not self.options.screenshot:
            self.receiver.log("[setup] the first run, so setup opens")
            self._open_setup(0, start_at_login=True)

    def _open_setup(self, page, start_at_login):
        self._setup_shown = True
        if self.setup is None:
            self.setup = Setup(self.window)
        if not self.window.get_visible():
            self.window.present()
        self.setup.open(page, start_at_login)

    def _setup_again(self, _action, _parameter):
        self.receiver.log("[ui] menu: Set Up Again…")
        self._open_setup(0, start_at_login=self.prefs["startAtLogin"])

    def _about(self, _action, _parameter):
        self.receiver.log("[ui] menu: About Issun")
        shown = version() or (self.receiver.hello or {}).get("version") or "unknown"
        Adw.AboutDialog(application_name="Issun", application_icon=APP_ID, version=shown, copyright="© 2026 kaydenpmd",
                        license_type=Gtk.License.GPL_3_0_ONLY).present(self.window)

    def _shortcuts(self, _action, _parameter):
        """GNOME's keyboard shortcuts dialog, with the shortcuts the window has. The items
        and their words are Loupe's, Snapshot's and Pika Backup's (design library,
        templates/app-parts/NOTES.md, GNOME)."""
        self.receiver.log("[ui] menu: Keyboard Shortcuts")
        section = Adw.ShortcutsSection(title="General")
        section.add(Adw.ShortcutsItem.new_from_action("Show Keyboard Shortcuts", "app.shortcuts"))
        # GTK's and libadwaita's own keys: F10 opens a primary menu, and Alt+Left goes back
        # from Diagnostics.
        section.add(Adw.ShortcutsItem.new("Main Menu", "F10"))
        section.add(Adw.ShortcutsItem.new("Back", "<Alt>Left"))
        section.add(Adw.ShortcutsItem.new_from_action("Close Window", "window.close"))
        section.add(Adw.ShortcutsItem.new_from_action("Quit", "app.quit"))
        dialog = Adw.ShortcutsDialog()
        dialog.add(section)
        dialog.present(self.window)

    def set_start_at_login(self, wanted):
        """Turns starting at login on or off through the Background portal, and keeps
        what the portal allowed, which the window's switch then shows."""
        log = self.receiver.log
        log(f"[ui] settings: Start at Login {'on' if wanted else 'off'}")

        def answered(background, autostart):
            if background is None:
                self.window.toast("Couldn’t change Start at Login")
                autostart = self.prefs["startAtLogin"]
            elif autostart != wanted:
                self.window.toast("Issun isn’t allowed to run in the background")
            self._keep_start_at_login(bool(autostart))

        self.background.request(wanted, answered)

    def _keep_start_at_login(self, on):
        if on != self.prefs["startAtLogin"]:
            self.prefs["startAtLogin"] = on
            prefs.save(self.prefs, self.receiver.log)
        self.window.show_start_at_login(on)

    def keep_sources_expanded(self, expanded):
        self.receiver.log(f"[ui] the list under Status {'opened' if expanded else 'closed'}")
        self.prefs["sourcesExpanded"] = expanded
        if not self.options.demo:
            prefs.save(self.prefs, self.receiver.log)

    def _background_answered(self, background, autostart):
        """At startup, the portal's answer says whether Issun still starts at login,
        which GNOME Settings can turn off too."""
        if background is not None and autostart is not None and bool(autostart) != self.prefs["startAtLogin"]:
            self.receiver.log(f"[portal] start at login is {'on' if autostart else 'off'}, so the setting follows")
            self._keep_start_at_login(bool(autostart))

    def _quit_action(self, _action, _parameter):
        self.receiver.log("[ui] the quit action, from Ctrl+Q or GNOME Shell's Background Apps")
        self.stop()

    def _signaled(self, name):
        self.receiver.log(f"[ui] {name}, so Issun is quitting")
        self.stop()
        return GLib.SOURCE_REMOVE

    def stop(self):
        """Stops the receiver, then quits."""
        if self._quitting:
            return
        self._quitting = True
        self.window.set_visible(False)

        def stopped():
            print("[ui] the receiver has stopped, so the window quits", file=sys.stderr, flush=True)
            self.release()
            self.quit()

        self.receiver.stop(stopped)

    def _take_screenshot(self):
        """Waits for the demo's first snapshot and for a cover being fetched, then for
        the window to draw, then draws it to the file and quits."""
        options = self.options
        self.window.playing.cover.picture_scale = PICTURE_SCALE
        if options.expanded:
            self.window.source.code_row.set_expanded(True)
        waited = 0

        def ready():
            nonlocal waited
            waited += 1
            settled = self.receiver.snapshot is not None and not self.window.covers.loading
            if not settled and waited < SCREENSHOT_WAIT * 10:
                return GLib.SOURCE_CONTINUE
            if options.setup_page is not None and self.setup is None:
                self._open_setup(options.setup_page, start_at_login=True)
                return GLib.SOURCE_CONTINUE
            # Half a second more, for the banners' and the dialog's own motion.
            GLib.timeout_add(500, draw)
            return GLib.SOURCE_REMOVE

        def draw():
            path = os.path.abspath(options.screenshot)
            try:
                width, height = render_png(self.window, path)
                self.receiver.log(f"[ui] drew the window to {path}, {width} by {height} px")
            except GLib.Error as error:
                self.receiver.log(f"[ui] couldn't draw the window to {path}: {error.message}")
                self.exit_code = 1
            self.stop()
            return GLib.SOURCE_REMOVE

        GLib.timeout_add(100, ready)


def main(argv):
    arguments = argv[1:]
    options = parse(arguments)
    app = Application(options, arguments)
    app.exit_code = 0
    if options.background and not options.demo:
        # At login, a running Issun has nothing to do, and its window stays closed.
        app.register(None)
        if app.get_is_remote():
            print("Issun is already running.", file=sys.stderr)
            return 0
    status = app.run([argv[0]])
    return status or app.exit_code
