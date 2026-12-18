#!/bin/bash
# Runs inside a D-Bus session as the lab user: lab/kde-session.sh light|dark OUT LAB.
# It starts KWin without a display, opens KDE's own screens for a service that runs
# in the background, and records each window with its accessibility tree.
set -uo pipefail
scheme=$1
out=$2
lab=$3
mkdir -p "$out"

log() { echo "$(date -u +%H:%M:%S.%3N) $*" | tee -a "$out/events.txt"; }
atspi() { python3 -I "$lab/atspi.py" "$@" 2>>"$out/atspi-errors.txt"; }

shot_window() {
  spectacle --background --nonotify --activewindow --output "$out/$1.png" >>"$out/spectacle.log" 2>&1
  log "window picture $1, exit code $?"
}
shot_screen() {
  spectacle --background --nonotify --fullscreen --output "$out/$1.png" >>"$out/spectacle.log" 2>&1
  log "screen picture $1, exit code $?"
}

app_pid=""
open_app() {
  local name=$1
  shift
  "$@" >"$out/app-$name.log" 2>&1 &
  app_pid=$!
  log "opened $name: $* (pid $app_pid)"
}
close_app() {
  if [ -n "$app_pid" ]; then
    kill "$app_pid" 2>/dev/null
    wait "$app_pid" 2>/dev/null
    log "closed pid $app_pid"
    app_pid=""
  fi
  sleep 1
}

# Records the active window and the app's tree. APP is the app's name on the AT-SPI bus.
capture() {
  local name=$1 app=$2
  sleep 3
  shot_window "$name"
  shot_screen "$name-screen"
  log "tree $name: $(atspi dump "$app" "$out/$name-tree")"
}

press() {
  local app=$1 name=$2 result
  if result=$(atspi do "$app" "$name"); then
    log "pressed $name: $result"
  else
    log "could not press $name"
  fi
}

export XDG_CURRENT_DESKTOP=KDE KDE_FULL_SESSION=true KDE_SESSION_VERSION=6 XDG_SESSION_TYPE=wayland
export QT_QPA_PLATFORMTHEME=kde QT_LINUX_ACCESSIBILITY_ALWAYS_ON=1
# Without a terminal, Qt sends its messages to the journal, which the container doesn't have.
export QT_FORCE_STDERR_LOGGING=1

if [ "$scheme" = dark ]; then
  look=org.kde.breezedark.desktop colors=BreezeDark
else
  look=org.kde.breeze.desktop colors=BreezeLight
fi
# These only write KDE's settings files, so they need no display, and KWin and the apps
# start with the theme already set.
QT_QPA_PLATFORM=offscreen lookandfeeltool --apply "$look" >>"$out/theme.log" 2>&1
log "look and feel $look, exit code $?"
QT_QPA_PLATFORM=offscreen plasma-apply-colorscheme "$colors" >>"$out/theme.log" 2>&1
log "color scheme $colors, exit code $?"
log "kdeglobals: ColorScheme=$(kreadconfig6 --group General --key ColorScheme) font=$(kreadconfig6 --group General --key font) icons=$(kreadconfig6 --group Icons --key Theme)"

# The runner has no GPU. KWin renders with Mesa's software device through /dev/udmabuf, and
# the apps draw with Mesa's software renderer into shared memory.
export LIBGL_ALWAYS_SOFTWARE=1
kwin_wayland --version >>"$out/events.txt" 2>&1
KWIN_SCREENSHOT_NO_PERMISSION_CHECKS=1 kwin_wayland --virtual --width 1280 --height 800 \
  --no-lockscreen --no-global-shortcuts --socket wayland-1 >"$out/kwin.log" 2>&1 &
kwin_pid=$!
for _ in $(seq 60); do
  [ -S "$XDG_RUNTIME_DIR/wayland-1" ] && break
  sleep 1
done
sleep 2
if kill -0 "$kwin_pid" 2>/dev/null; then kwin_state=running; else kwin_state=exited; fi
log "kwin pid $kwin_pid $kwin_state, runtime folder: $(ls "$XDG_RUNTIME_DIR" | tr '\n' ' ')"
export WAYLAND_DISPLAY=wayland-1 QT_QPA_PLATFORM=wayland
sleep 3
kcmshell6 --list >"$out/kcms.txt" 2>&1
shot_screen kde-empty

# System Settings, Remote Desktop: KDE's page for a service that others connect to.
open_app settings systemsettings kcm_krdpserver
log "wait: $(atspi wait 'systemsettings|system settings' 40)"
atspi apps >"$out/apps-settings.txt"
capture kde-settings-remote-desktop 'systemsettings|system settings'
close_app

# The same page on its own, in the smaller window KDE gives a single settings page.
open_app kcm kcmshell6 kcm_krdpserver
log "wait: $(atspi wait 'kcmshell|remote desktop' 40)"
atspi apps >"$out/apps-kcmshell.txt"
capture kde-kcmshell-remote-desktop 'kcmshell|remote desktop'
close_app

# System Settings, Autostart, where KDE lists what starts at login.
open_app settings systemsettings kcm_autostart
log "wait: $(atspi wait 'systemsettings|system settings' 40)"
capture kde-settings-autostart 'systemsettings|system settings'
close_app

# KDE Connect's window, the front of a service that runs in the background.
open_app kdeconnect kdeconnect-app
log "wait: $(atspi wait 'kdeconnect|kde connect' 40)"
atspi apps >"$out/apps-kdeconnect.txt"
capture kde-connect 'kdeconnect|kde connect'
close_app

# Kasts, a Kirigami app whose settings make its tray icon a choice.
open_app kasts kasts
log "wait: $(atspi wait 'kasts' 40)"
capture kde-kasts 'kasts'
press 'kasts' 'Settings'
capture kde-kasts-settings 'kasts'
close_app

# Kirigami's gallery, for the controls Issun would use. Its command's name isn't the package's.
gallery=$(pacman -Qlq kirigami-gallery | grep -m1 '^/usr/bin/.')
log "kirigami-gallery's command: $gallery"
open_app gallery "$gallery"
log "wait: $(atspi wait 'gallery|kirigami' 40)"
atspi apps >"$out/apps-gallery.txt"
capture kde-kirigami-gallery 'gallery|kirigami'
for page in 'Form Layout' 'Inline Messages' 'Cards'; do
  press 'gallery|kirigami' "$page"
  capture "kde-kirigami-gallery-$(echo "$page" | tr '[:upper:] ' '[:lower:]-')" 'gallery|kirigami'
done
close_app

kill "$kwin_pid" 2>/dev/null
wait "$kwin_pid" 2>/dev/null
log "session done"
