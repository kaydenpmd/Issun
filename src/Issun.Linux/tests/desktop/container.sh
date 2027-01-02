#!/bin/bash
# Runs as root in an Arch Linux container, from the repository's root: container.sh gnome|kde,
# with the Flatpak CI built at issun.flatpak and the demo's songs in demo-songs. It installs
# the desktop and Flatpak, installs Issun for a user of its own as a person installs it,
# and runs session.sh in dark and in light, each in a D-Bus session of its own. It's the
# lab's container from the branch linux-lab, with Issun in place of the desktops' own screens.
set -euo pipefail
desktop=$1
here=$(cd "$(dirname "$0")" && pwd)
out=$PWD/out/$desktop
mkdir -p "$out"
log() { echo "$(date -u +%H:%M:%S.%3N) $*" | tee -a "$out/events.txt"; }

case $desktop in
  gnome)
    packages=(gnome-shell xdg-desktop-portal-gnome adwaita-fonts adwaita-icon-theme gnome-backgrounds)
    session_env=(XDG_CURRENT_DESKTOP=GNOME XDG_SESSION_DESKTOP=gnome) ;;
  kde)
    # Discover, Dolphin and Firefox are three of the four apps Plasma 6.8.4's panel pins by
    # default (applets/taskmanager/main.xml), with System Settings. Without them, the site's
    # picture had a blank page in the panel. The last three make the test's keyboard.
    packages=(kwin spectacle breeze breeze-icons plasma-integration plasma-workspace plasma-desktop noto-fonts
      qt6-wayland xdg-desktop-portal-kde libkscreen discover dolphin firefox
      python-pywayland pkgconf plasma-wayland-protocols)
    session_env=(XDG_CURRENT_DESKTOP=KDE XDG_SESSION_DESKTOP=KDE KDE_FULL_SESSION=true KDE_SESSION_VERSION=6
      QT_QPA_PLATFORMTHEME=kde QT_LINUX_ACCESSIBILITY_ALWAYS_ON=1 QT_FORCE_STDERR_LOGGING=1) ;;
  *)
    echo "container.sh takes gnome or kde" >&2
    exit 2 ;;
esac

# The image leaves out locales, which the desktops need.
sed -i '/^NoExtract/d' /etc/pacman.conf
pacman -Syu --noconfirm --needed python python-gobject python-pillow at-spi2-core dbus mesa xorg-xwayland \
  libcap flatpak xdg-desktop-portal "${packages[@]}" >"$out/pacman.log" 2>&1
pacman -S --noconfirm glibc >>"$out/pacman.log" 2>&1
sed -i 's/^#\(en_US.UTF-8 UTF-8\)/\1/' /etc/locale.gen
locale-gen >/dev/null
pacman -Q >"$out/packages.txt"
log "kernel $(uname -r), $(pacman -Q flatpak xdg-desktop-portal "${packages[0]}" | tr '\n' ' ')"

useradd -m -u 1000 lab
install -d -o lab -g lab -m 700 /run/user/1000
[ -s /etc/machine-id ] || dbus-uuidgen >/etc/machine-id
mkdir -p /run/dbus /var/lib/dbus
ln -sf /etc/machine-id /var/lib/dbus/machine-id
# Before Flatpak installs an app for a user other than root, it asks AccountsService on the
# system bus for the user's parental controls, and with no such service it skips the check.
# The service didn't start in this container, which failed the install (CI run 51237366642:
# "Failed to execute program org.freedesktop.Accounts: Permission denied").
rm -f /usr/share/dbus-1/system-services/org.freedesktop.Accounts.service
dbus-daemon --system --fork || log "the system bus didn't start"
# The PC's name, where GNOME's settings keep it, for the receiver to tell a source.
# systemd-hostnamed ends once nobody has asked it for 30 seconds, and the system bus can't
# start it again here, for the reason above. With this variable, which systemd has since 257,
# it stays. Before that a loop started it again, and Issun once asked in between (CI run
# 52868692496).
echo 'PRETTY_HOSTNAME="Example’s PC"' >/etc/machine-info
SYSTEMD_EXIT_ON_IDLE=0 /usr/lib/systemd/systemd-hostnamed >"$out/hostnamed.log" 2>&1 &
# KWin renders without a GPU through /dev/udmabuf, which the desktop's user opens.
if [ -e /dev/udmabuf ]; then chmod 666 /dev/udmabuf; else log "no /dev/udmabuf"; fi
# GNOME Shell takes systemd's seats folder to mean that logind runs, which a container
# doesn't have, and then it doesn't start.
rm -rf /run/systemd/seats
# A container can't run a file with a capability it lacks, and Arch gives kwin_wayland
# CAP_SYS_NICE.
if [ -e /usr/bin/kwin_wayland ]; then setcap -r /usr/bin/kwin_wayland || true; fi
# KWin's protocol for made-up input, as the Python module desktop_test.py's keyboard uses.
if [ "$desktop" = kde ]; then
  pywayland-scanner -i /usr/share/plasma-wayland-protocols/fake-input.xml -o /opt/wayland
fi

as_lab() {
  runuser -u lab -- env -i HOME=/home/lab USER=lab LOGNAME=lab SHELL=/bin/bash LANG=en_US.UTF-8 \
    PATH=/usr/local/bin:/usr/bin XDG_RUNTIME_DIR=/run/user/1000 \
    XDG_DATA_DIRS=/home/lab/.local/share/flatpak/exports/share:/usr/local/share:/usr/share "$@"
}
# Issun, as a person installs the file from its release. The bundle names Flathub for its
# runtime, so Flatpak adds Flathub and installs KDE's runtime from it. The desktops find
# Issun's .desktop file in Flatpak's exports, which XDG_DATA_DIRS names.
as_lab flatpak install --user -y --noninteractive "$PWD/issun.flatpak" >"$out/flatpak-install.log" 2>&1
log "$(as_lab flatpak remotes --user --columns=name,url | tr -s ' ' | tr '\n' ';')"
log "$(as_lab flatpak info --user io.github.kaydenpmd.Issun | grep -E 'Version|Commit|Runtime' | tr -s ' ' | tr '\n' ' ')"
apphome=/home/lab/.var/app/io.github.kaydenpmd.Issun
install -d -o lab -g lab /home/lab/.var /home/lab/.var/app "$apphome"
cp -r demo-songs "$apphome/demo-songs"
chown -R lab:lab "$apphome" "$out"

failed=0
for scheme in dark light; do
  log "the $scheme session starts"
  code=0
  as_lab "${session_env[@]}" timeout 900 dbus-run-session -- bash "$here/session.sh" "$desktop" "$scheme" \
    "$out/$scheme" >"$out/session-$scheme.log" 2>&1 || code=$?
  log "the $scheme session ended with exit code $code"
  pkill -u lab || true
  sleep 2
  if [ "$code" != 0 ] || ! grep -qx done "$out/$scheme/results.txt" 2>/dev/null; then failed=1; fi
done
grep -h '^FAIL' "$out"/*/results.txt || true
exit "$failed"
