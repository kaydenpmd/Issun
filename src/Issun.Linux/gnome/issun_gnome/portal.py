"""Flatpak's Background portal, org.freedesktop.portal.Background, which lets Issun run
with its window closed, starts it at login, and sets the line GNOME Shell shows under
it in Background Apps (design library, linux/background-apps/). GNOME's portal 51.0
allows running in the background without asking, and writes the login entry to
~/.config/autostart/ with the command Issun gives, which the portal runs with
flatpak run. Outside a Flatpak there's no portal to ask, the demo doesn't ask it, and
the log says which.
"""

import locale
import secrets

from gi.repository import Gio, GLib

BUS_NAME = "org.freedesktop.portal.Desktop"
OBJECT_PATH = "/org/freedesktop/portal/desktop"
INTERFACE = "org.freedesktop.portal.Background"
REQUEST_INTERFACE = "org.freedesktop.portal.Request"
SETTINGS_INTERFACE = "org.freedesktop.portal.Settings"
CLOCK_FORMAT = ("org.gnome.desktop.interface", "clock-format")
REASON = "Issun keeps showing what’s playing on Discord while its window is closed"
COMMAND = ["issun", "--background"]


def session_bus(log, purpose):
    """The session bus, which GLib connects to once for the whole process, or None after
    a line in the log."""
    try:
        return Gio.bus_get_sync(Gio.BusType.SESSION, None)
    except GLib.Error as error:
        log(f"[portal] couldn't reach the session bus for {purpose}: {error.message}")
        return None


class Background:
    def __init__(self, log, unavailable=None):
        """unavailable is why there's no portal to ask, for the log, or None when there's one."""
        self._log = log
        self._unavailable = unavailable
        self._last_status = None

    @property
    def _available(self):
        return self._unavailable is None

    def request(self, autostart, done=None):
        """Asks to run in the background, and to start at login when autostart is
        true, then calls done(background, autostart) with what the portal allowed,
        or done(None, None) when it didn't answer. With no portal to ask, outside a
        Flatpak or in the demo, nothing can refuse, so the answer is what was asked.
        The demo's picture in CI run 51239039860 showed a toast when the window took
        that case for a portal that didn't answer."""
        done = done or (lambda background, start: None)
        if not self._available:
            self._log(f"[portal] {self._unavailable}")
            GLib.idle_add(lambda: done(True, autostart) and False)
            return
        bus = session_bus(self._log, "RequestBackground")
        if bus is None:
            GLib.idle_add(lambda: done(None, None) and False)
            return
        token = "issun_" + secrets.token_hex(8)
        sender = bus.get_unique_name()[1:].replace(".", "_")
        handle = f"/org/freedesktop/portal/desktop/request/{sender}/{token}"
        subscription = None

        def answered(_bus, _sender, _path, _interface, _signal, parameters):
            bus.signal_unsubscribe(subscription)
            response, results = parameters.unpack()
            background = results.get("background")
            start = results.get("autostart")
            self._log(f"[portal] RequestBackground answered {response}: background {background}, autostart {start}")
            done(background, start) if response == 0 else done(None, None)

        subscription = bus.signal_subscribe(BUS_NAME, REQUEST_INTERFACE, "Response", handle, None,
                                            Gio.DBusSignalFlags.NO_MATCH_RULE, answered)
        options = {
            "handle_token": GLib.Variant("s", token),
            "reason": GLib.Variant("s", REASON),
            "autostart": GLib.Variant("b", autostart),
            "commandline": GLib.Variant("as", COMMAND),
            "dbus-activatable": GLib.Variant("b", False),
        }
        self._log(f"[portal] RequestBackground with autostart {autostart} and the command {' '.join(COMMAND)}")

        def called(source, result):
            try:
                source.call_finish(result)
            except GLib.Error as error:
                bus.signal_unsubscribe(subscription)
                self._log(f"[portal] RequestBackground failed: {error.message}")
                done(None, None)

        bus.call(BUS_NAME, OBJECT_PATH, INTERFACE, "RequestBackground",
                 GLib.Variant("(sa{sv})", ("", options)), GLib.VariantType("(o)"),
                 Gio.DBusCallFlags.NONE, -1, None, called)

    def set_status(self, line):
        """The line under Issun in GNOME Shell's Background Apps. Sent only when it
        changes. KDE shows no such list, and its portal takes the line all the same."""
        if not self._available or line == self._last_status:
            return
        self._last_status = line
        bus = session_bus(self._log, "SetStatus")
        if bus is None:
            return

        def called(source, result):
            try:
                source.call_finish(result)
                self._log(f"[portal] status line: {line}")
            except GLib.Error as error:
                self._log(f"[portal] SetStatus failed: {error.message}")

        bus.call(BUS_NAME, OBJECT_PATH, INTERFACE, "SetStatus",
                 GLib.Variant("(a{sv})", ({"message": GLib.Variant("s", line)},)), None,
                 Gio.DBusCallFlags.NONE, -1, None, called)


class ClockFormat:
    """Whether the desktop's clock shows 12 hours, from GNOME's clock-format setting,
    which the Settings portal reads for an app in a Flatpak, as Fractal and Pika Backup
    read it. Until the portal answers, or when it can't, the locale's time format
    decides, as in Fractal. changed() runs when the answer changes."""

    def __init__(self, log, changed):
        self._log = log
        self._changed = changed
        pattern = locale.nl_langinfo(locale.T_FMT)
        self.twelve_hour = "%p" in pattern or "%r" in pattern
        bus = session_bus(log, "clock-format")
        if bus is None:
            return
        bus.signal_subscribe(BUS_NAME, SETTINGS_INTERFACE, "SettingChanged", OBJECT_PATH, CLOCK_FORMAT[0],
                             Gio.DBusSignalFlags.NONE, self._setting_changed)

        def read(source, result):
            try:
                (value,) = source.call_finish(result).unpack()
            except GLib.Error as error:
                log(f"[portal] no clock-format, so the locale's {pattern!r} decides: {error.message}")
                return
            self._set(value)

        bus.call(BUS_NAME, OBJECT_PATH, SETTINGS_INTERFACE, "ReadOne", GLib.Variant("(ss)", CLOCK_FORMAT),
                 GLib.VariantType("(v)"), Gio.DBusCallFlags.NONE, -1, None, read)

    def _setting_changed(self, _bus, _sender, _path, _interface, _signal, parameters):
        namespace, key, value = parameters.unpack()
        if (namespace, key) == CLOCK_FORMAT:
            self._set(value)

    def _set(self, value):
        self._log(f"[portal] clock-format: {value}")
        twelve_hour = value == "12h"
        if twelve_hour != self.twelve_hour:
            self.twelve_hour = twelve_hour
            self._changed()
