#!/bin/bash
# Runs as root in an Arch Linux container: lab/container.sh gnome|kde, with the desktop's
# packages in PACKAGES. It installs the desktop, then runs lab/run.sh.
set -euo pipefail
desktop=$1
# The image leaves out locales and documentation, and the desktops need the locales.
sed -i '/^NoExtract/d' /etc/pacman.conf
# PACKAGES is a list of package names, split on spaces.
# shellcheck disable=SC2086
pacman -Syu --noconfirm --needed git python python-gobject at-spi2-core dbus mesa xorg-xwayland libcap $PACKAGES
pacman -S --noconfirm glibc
sed -i 's/^#\(en_US.UTF-8 UTF-8\)/\1/' /etc/locale.gen
locale-gen
exec bash lab/run.sh "$desktop"
