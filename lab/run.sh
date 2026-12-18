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
mkdir -p /run/dbus
if dbus-daemon --system --fork; then log "system bus started"; else log "system bus failed to start"; fi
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
