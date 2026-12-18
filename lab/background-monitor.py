#!/usr/bin/env python3
# Stands in for xdg-desktop-portal's background monitor: lab/background-monitor.py APP_ID MESSAGE.
# GNOME Shell lists the apps this service names under Background Apps in its system
# menu, with each app's status line. The lab has no sandboxed app running in the
# background, so this service names one, with a status line the app itself sets.
# The interface is GNOME Shell 51.2's data/dbus-interfaces/org.freedesktop.background.Monitor.xml.
import sys
from datetime import datetime, timezone

from gi.repository import Gio, GLib

XML = """<node>
  <interface name="org.freedesktop.background.Monitor">
    <property name="BackgroundApps" type="aa{sv}" access="read"/>
    <property name="version" type="u" access="read"/>
  </interface>
</node>"""


def log(text):
    print(f"{datetime.now(timezone.utc):%H:%M:%S.%f} {text}", flush=True)


app_id, message = sys.argv[1], sys.argv[2]
apps = GLib.Variant("aa{sv}", [{
    "app_id": GLib.Variant("s", app_id),
    "instance": GLib.Variant("s", "1"),
    "message": GLib.Variant("s", message),
}])
interface = Gio.DBusNodeInfo.new_for_xml(XML).interfaces[0]


def get_property(connection, sender, path, interface_name, name):
    log(f"{sender} read {name}")
    return apps if name == "BackgroundApps" else GLib.Variant("u", 1)


def on_bus(connection, name):
    connection.register_object("/org/freedesktop/background/monitor", interface, None, get_property, None)
    log(f"registered the monitor for {app_id}, status line {message!r}")


def on_name(connection, name):
    log(f"owns {name}")


def on_lost(connection, name):
    log(f"lost {name}")
    loop.quit()


loop = GLib.MainLoop()
Gio.bus_own_name(Gio.BusType.SESSION, "org.freedesktop.background.Monitor",
                 Gio.BusNameOwnerFlags.NONE, on_bus, on_name, on_lost)
loop.run()
