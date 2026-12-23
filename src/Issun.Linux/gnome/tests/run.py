"""Runs the GNOME window's tests in the Flatpak, where PyGObject is in /app's own
site-packages, as the issun-gnome program finds it. CI runs it with
flatpak run --command=python3 (.github/workflows/linux.yml)."""

import os
import sys
import sysconfig
import unittest

for kind in ("platlib", "purelib"):
    folder = sysconfig.get_path(kind, vars={"base": "/app", "platbase": "/app"})
    if os.path.isdir(folder) and folder not in sys.path:
        sys.path.insert(0, folder)
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(here))

suite = unittest.defaultTestLoader.discover(here)
result = unittest.TextTestRunner(verbosity=2).run(suite)
sys.exit(0 if result.wasSuccessful() else 1)
