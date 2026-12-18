#!/bin/bash
# Runs as root in an Arch Linux container: lab/run.sh gnome|kde.
# It makes a user for the desktop, starts the system bus and runs the desktop's
# session script once in light and once in dark, each in a D-Bus session of its own.
set -uo pipefail
desktop=$1
lab=$(cd "$(dirname "$0")" && pwd)
out=$PWD/out/$desktop
mkdir -p "$out/light" "$out/dark"

log() { echo "$(date -u +%H:%M:%S.%3N) $*" | tee -a "$out/events.txt"; }

log "lab run for $desktop, kernel $(uname -r)"
useradd -m -u 1000 lab
install -d -o lab -g lab -m 700 /run/user/1000
[ -s /etc/machine-id ] || dbus-uuidgen >/etc/machine-id
mkdir -p /run/dbus /var/lib/dbus
ln -sf /etc/machine-id /var/lib/dbus/machine-id
if dbus-daemon --system --fork; then log "system bus started"; else log "system bus failed to start"; fi

# KWin 6.8.4 makes a software render device from /dev/udmabuf when it can open it
# (src/core/gpumanager.cpp), and the desktop's user has to open it.
if [ -e /dev/udmabuf ]; then
  chmod 666 /dev/udmabuf
  log "udmabuf: $(ls -l /dev/udmabuf)"
else
  log "no /dev/udmabuf"
fi

# The package install leaves systemd's seats folder, and GNOME Shell takes that folder
# to mean logind runs, which a container doesn't have. Without it the shell uses its
# stand-in login manager (js/misc/loginManager.js, haveSystemd()).
if [ -d /run/systemd/seats ]; then
  rm -rf /run/systemd/seats
  log "removed /run/systemd/seats"
fi

# Arch gives kwin_wayland the CAP_SYS_NICE file capability, and a container without that
# capability can't run such a file, which fails with "Operation not permitted".
if [ -e /usr/bin/kwin_wayland ]; then
  log "kwin_wayland capability: $(getcap /usr/bin/kwin_wayland)"
  if setcap -r /usr/bin/kwin_wayland 2>>"$out/events.txt"; then log "removed kwin_wayland's file capability"; fi
fi
pacman -Q > "$out/packages.txt"
chown -R lab:lab "$out"

for scheme in light dark; do
  log "session $scheme starts"
  runuser -u lab -- env -i HOME=/home/lab USER=lab LOGNAME=lab SHELL=/bin/bash LANG=en_US.UTF-8 \
    PATH=/usr/local/bin:/usr/bin XDG_RUNTIME_DIR=/run/user/1000 \
    timeout 900 dbus-run-session -- bash "$lab/$desktop-session.sh" "$scheme" "$out/$scheme" "$lab" \
    >> "$out/session-$scheme.log" 2>&1
  log "session $scheme ended with exit code $?"
  pkill -u lab
  sleep 2
done
log "lab run done"
