"""The window's own settings, which the receiver's settings.json doesn't hold, in
desktop.json beside it: whether Issun starts at login, on KDE whether it shows a tray
icon, and whether the list under Status is open, once someone has opened or closed it.
Both windows read and write the same file. In the Flatpak, the folder is the app's own,
~/.var/app/io.github.kaydenpmd.Issun/config/issun.
"""

import json
import os
from pathlib import Path

DEFAULTS = {"startAtLogin": False, "trayIcon": False, "sourcesExpanded": None}


def folder():
    if os.environ.get("ISSUN_HOME"):
        return Path(os.environ["ISSUN_HOME"])
    base = os.environ.get("XDG_CONFIG_HOME") or os.path.join(os.path.expanduser("~"), ".config")
    return Path(base) / "issun"


def path():
    return folder() / "desktop.json"


def load(log):
    """The settings, with the defaults for any missing. A file that can't be read is
    logged and treated as empty, so the window still opens."""
    values = dict(DEFAULTS)
    try:
        with open(path(), encoding="utf-8") as file:
            stored = json.load(file)
        values.update({key: stored[key] for key in DEFAULTS if isinstance(stored.get(key), bool)})
    except FileNotFoundError:
        pass
    except (OSError, ValueError) as error:
        log(f"[ui] couldn't read {path()}, so the window's settings are the defaults: {error}")
    return values


def save(values, log):
    """Writes the settings through a temporary file, so a crash never leaves half a file."""
    target = path()
    try:
        target.parent.mkdir(parents=True, exist_ok=True)
        temporary = target.with_suffix(".json.tmp")
        with open(temporary, "w", encoding="utf-8") as file:
            json.dump({key: values[key] for key in DEFAULTS}, file, indent=2)
            file.write("\n")
        os.replace(temporary, target)
        log(f"[ui] saved the window's settings to {target}: {json.dumps({key: values[key] for key in DEFAULTS})}")
        return True
    except OSError as error:
        log(f"[ui] couldn't save the window's settings to {target}: {error}")
        return False
