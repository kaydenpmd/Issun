#!/bin/bash
# Runs inside a D-Bus session as the test's user: session.sh gnome|kde light|dark OUT.
# It starts the desktop without a display, as the lab on the branch linux-lab did, at
# 200%, then runs desktop_test.py.
set -uo pipefail
desktop=$1
scheme=$2
out=$3
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$out"
log() { echo "$(date -u +%H:%M:%S.%3N) $*"; }

if [ "$desktop" = gnome ]; then
  if [ "$scheme" = dark ]; then
    gsettings set org.gnome.desktop.interface color-scheme prefer-dark
  else
    gsettings set org.gnome.desktop.interface color-scheme default
  fi
  gsettings set org.gnome.desktop.interface enable-animations false
  log "color-scheme $(gsettings get org.gnome.desktop.interface color-scheme), font $(gsettings get org.gnome.desktop.interface font-name)"
  log "$(gnome-shell --version)"
  # desktop_test.py puts the monitor at 200%, which makes it 1280 by 1100 points, the lab's.
  gnome-shell --headless --unsafe-mode --virtual-monitor 2560x2200 >"$out/gnome-shell.log" 2>&1 &
  for _ in $(seq 120); do
    case "$(gdbus call --session --dest org.gnome.Shell --object-path /org/gnome/Shell \
      --method org.gnome.Shell.Eval '(global.display ? "up" : "down")' 2>&1)" in "(true,"*) break ;; esac
    sleep 1
  done
  export WAYLAND_DISPLAY=wayland-0
else
  if [ "$scheme" = dark ]; then
    look=org.kde.breezedark.desktop colors=BreezeDark
  else
    look=org.kde.breeze.desktop colors=BreezeLight
  fi
  # These only write KDE's settings files, so they need no display.
  QT_QPA_PLATFORM=offscreen lookandfeeltool --apply "$look" >>"$out/theme.log" 2>&1
  QT_QPA_PLATFORM=offscreen plasma-apply-colorscheme "$colors" >>"$out/theme.log" 2>&1
  log "color scheme $(kreadconfig6 --group General --key ColorScheme), font $(kreadconfig6 --group General --key font)"
  log "$(kwin_wayland --version 2>&1)"
  # The runner has no GPU. KWin renders with Mesa's software device through /dev/udmabuf.
  export LIBGL_ALWAYS_SOFTWARE=1
  KWIN_SCREENSHOT_NO_PERMISSION_CHECKS=1 kwin_wayland --virtual --width 1280 --height 1100 --scale 2 \
    --no-lockscreen --no-global-shortcuts --socket wayland-1 >"$out/kwin.log" 2>&1 &
  export WAYLAND_DISPLAY=wayland-1 QT_QPA_PLATFORM=wayland
fi
for _ in $(seq 60); do
  [ -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ] && break
  sleep 1
done
export XDG_SESSION_TYPE=wayland
# The services the bus starts from now on, such as the portals' backends, get the display.
dbus-update-activation-environment WAYLAND_DISPLAY XDG_SESSION_TYPE \
  ${QT_QPA_PLATFORM:+QT_QPA_PLATFORM} ${LIBGL_ALWAYS_SOFTWARE:+LIBGL_ALWAYS_SOFTWARE}
log "the desktop is up, runtime folder: $(ls "$XDG_RUNTIME_DIR" | tr '\n' ' ')"
sleep 3
python3 -I "$here/desktop_test.py" "$desktop" "$scheme" "$out"
