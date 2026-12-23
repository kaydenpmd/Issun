"""python3 -m issun_gnome, from src/Issun.Linux/gnome, runs the window outside the Flatpak."""

import sys

from .app import main

sys.exit(main(sys.argv))
