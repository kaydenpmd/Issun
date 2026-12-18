#!/bin/bash
# Runs inside a D-Bus session as the lab user: lab/gnome-session.sh light|dark OUT LAB.
# It starts GNOME Shell without a display, opens GNOME's own screens for a service
# that runs in the background, and records each window with its accessibility tree.
set -uo pipefail
scheme=$1
out=$2
lab=$3
mkdir -p "$out"

log() { echo "$(date -u +%H:%M:%S.%3N) $*" | tee -a "$out/events.txt"; }
# gdbus reads an argument as a GVariant when it can, so code that reads as one reaches the
# shell changed: '"ready"' arrives as the bare word ready. Code with parentheses can't be read
# as one and arrives as written.
js() {
  gdbus call --session --dest org.gnome.Shell --object-path /org/gnome/Shell \
    --method org.gnome.Shell.Eval "$1" 2>&1
}
atspi() { python3 -I "$lab/atspi.py" "$@" 2>>"$out/atspi-errors.txt"; }

window_info() {
  js '(() => { const w = global.display.focus_window; if (!w) return "no window has focus"; const f = w.get_frame_rect(), b = w.get_buffer_rect(); return JSON.stringify({title: w.get_title(), wmClass: w.get_wm_class(), frame: [f.x, f.y, f.width, f.height], buffer: [b.x, b.y, b.width, b.height]}); })()'
}
shot_window() {
  gdbus call --session --dest org.gnome.Shell.Screenshot --object-path /org/gnome/Shell/Screenshot \
    --method org.gnome.Shell.Screenshot.ScreenshotWindow true false false "$out/$1.png" >>"$out/screenshot.log" 2>&1
  log "window picture $1, exit code $?, focus $(window_info)"
}
shot_screen() {
  gdbus call --session --dest org.gnome.Shell.Screenshot --object-path /org/gnome/Shell/Screenshot \
    --method org.gnome.Shell.Screenshot.Screenshot false false "$out/$1.png" >>"$out/screenshot.log" 2>&1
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

# Hides the overview and Quick Settings, then raises the newest window of the app just opened.
focus_app() {
  log "focus: $(js "(() => { Main.overview.hide(); Main.panel.statusArea.quickSettings.menu.close(); const ws = global.display.list_all_windows().filter(w => w.get_pid() === $app_pid); if (!ws.length) return 'no window for pid $app_pid'; const w = ws[ws.length - 1]; Main.activateWindow(w); return w.get_title() + ', ' + w.get_wm_class(); })()")"
  sleep 1
}

# Gives the focused window a frame of WIDTH by HEIGHT, to show all of a page that scrolls.
resize_focused() {
  log "resized: $(js "(() => { const w = global.display.focus_window; if (!w) return 'no window has focus'; w.move_resize_frame(true, 150, 60, $1, $2); const f = w.get_frame_rect(); return [f.x, f.y, f.width, f.height].join(' '); })()")"
  sleep 1
}

# Records the focused window and the app's tree. APP is the app's name on the AT-SPI bus.
capture() {
  local name=$1 app=$2
  sleep 2
  shot_window "$name"
  shot_screen "$name-screen"
  log "tree $name: $(atspi dump "$app" "$out/$name-tree")"
}

# Clicks the element named NAME through its click action, or with a virtual pointer at
# its center when it has none. GTK 4.24 gives an element's place as the sum of its
# accessible parents' bounds, up to the window, so it starts at the frame's corner, not
# the shadow's (gtk/a11y/gtkatspiutils.c, gtk_at_spi_translate_coordinates_from_accessible).
press() {
  local app=$1 name=$2 result rect
  if result=$(atspi do "$app" "$name"); then
    log "pressed $name: $result"
    return 0
  fi
  if ! rect=$(atspi rect "$app" "$name"); then
    log "found no $name to press"
    return 1
  fi
  read -r x y w h <<<"$rect"
  local cx=$((x + w / 2)) cy=$((y + h / 2))
  js "import('gi://Clutter').then(({default: C}) => { const b = global.display.focus_window.get_frame_rect(); const backend = global.stage.context?.get_backend?.() ?? C.get_default_backend(); globalThis.labPointer ??= backend.get_default_seat().create_virtual_device(C.InputDeviceType.POINTER_DEVICE); const d = globalThis.labPointer; d.notify_absolute_motion(C.CURRENT_TIME, b.x + $cx, b.y + $cy); d.notify_button(C.CURRENT_TIME, C.BUTTON_PRIMARY, C.ButtonState.PRESSED); d.notify_button(C.CURRENT_TIME, C.BUTTON_PRIMARY, C.ButtonState.RELEASED); }); 'sent'" >/dev/null
  log "clicked $name at $cx,$cy in its window, its rect $rect"
}

# The labels inside a shell actor, with each one's font and height.
LABELS='const labels = []; const walk = a => { if (a.clutter_text && typeof a.text === "string" && a.text) labels.push({text: a.text, font: a.get_theme_node().get_font().to_string(), height: a.height}); a.get_children().forEach(walk); };'

if [ "$scheme" = dark ]; then
  gsettings set org.gnome.desktop.interface color-scheme prefer-dark
else
  gsettings set org.gnome.desktop.interface color-scheme default
fi
gsettings set org.gnome.desktop.interface enable-animations false
log "color-scheme $(gsettings get org.gnome.desktop.interface color-scheme)"
log "font-name $(gsettings get org.gnome.desktop.interface font-name)"
log "text-scaling-factor $(gsettings get org.gnome.desktop.interface text-scaling-factor)"
log "clock-format $(gsettings get org.gnome.desktop.interface clock-format)"

# A login keyring, so the Remote Desktop page can load its credentials.
keyring=$(printf '' | gnome-keyring-daemon --unlock --components=secrets 2>>"$out/keyring.log")
log "keyring: $keyring"

# Pika Backup in the shell's Background Apps list, with the status line Pika Backup 0.8.4
# sets while it's idle (pika-backup/src/shell.rs, gettext("Idle")).
pika=$(basename "$(ls /usr/share/applications/*.desktop | grep -i -m1 pika)" .desktop)
python3 -I "$lab/background-monitor.py" "$pika" Idle >"$out/background-monitor.log" 2>&1 &
log "background monitor pid $!, app $pika"

# The monitor is taller than a laptop's, so a settings page fits without scrolling.
gnome-shell --version >>"$out/events.txt" 2>&1
gnome-shell --headless --unsafe-mode --virtual-monitor 1280x1100 >"$out/gnome-shell.log" 2>&1 &
shell_pid=$!
ready=""
for _ in $(seq 120); do
  ready=$(js '(global.display ? "up" : "down")')
  case "$ready" in "(true,"*) break ;; esac
  sleep 1
done
log "shell pid $shell_pid answered: $ready"
export WAYLAND_DISPLAY=wayland-0 XDG_CURRENT_DESKTOP=GNOME XDG_SESSION_TYPE=wayland XDG_SESSION_DESKTOP=gnome
for _ in $(seq 30); do
  [ -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ] && break
  sleep 1
done
log "runtime folder: $(ls "$XDG_RUNTIME_DIR" | tr '\n' ' ')"
sleep 3
log "overview hidden: $(js '(Main.overview.hide(), !Main.overview.visible)')"
log "monitor: $(js '(JSON.stringify(global.display.get_monitor_geometry(0)) + " scale " + global.display.get_monitor_scale(0))')"
shot_screen gnome-shell-empty

# Settings, System, Remote Desktop: GNOME's page for a service that others connect to. It's
# recorded at Settings' own size, then taller to show the whole page, on both of its tabs.
open_app settings gnome-control-center system remote-desktop
log "wait: $(atspi wait 'gnome-control-center|settings' 40)"
focus_app
atspi apps >"$out/apps-settings.txt"
capture gnome-settings-remote-desktop-sharing 'gnome-control-center|settings'
resize_focused 980 880
capture gnome-settings-remote-desktop-sharing-full 'gnome-control-center|settings'
press 'gnome-control-center|settings' 'Remote Login'
capture gnome-settings-remote-login-full 'gnome-control-center|settings'
resize_focused 980 640
capture gnome-settings-remote-login 'gnome-control-center|settings'
close_app

# Settings, System, the list that leads to Remote Desktop.
open_app settings gnome-control-center system
log "wait: $(atspi wait 'gnome-control-center|settings' 40)"
focus_app
capture gnome-settings-system 'gnome-control-center|settings'
close_app

# libadwaita's demo, for the widgets Issun would use.
open_app demo adwaita-1-demo
log "wait: $(atspi wait 'adwaita|demo' 40)"
focus_app
atspi apps >"$out/apps-demo.txt"
capture adwaita-demo-welcome 'adwaita|demo'
for page in Lists Banner Toasts Dialogs; do
  press 'adwaita|demo' "$page"
  capture "adwaita-demo-$(echo "$page" | tr '[:upper:]' '[:lower:]')" 'adwaita|demo'
done
close_app

# Two GNOME Circle apps: Pika Backup runs on a schedule in the background, and Warp
# pairs two devices with a code.
open_app pika pika-backup
log "wait: $(atspi wait 'pika' 40)"
focus_app
capture gnome-circle-pika-backup 'pika'
close_app
open_app warp warp
log "wait: $(atspi wait 'warp' 40)"
focus_app
capture gnome-circle-warp 'warp'
close_app

# A notification banner, sent from Pika Backup's app ID with the words Pika Backup 0.8.4
# shows when it can't quit during a backup (pika-backup/src/app.rs).
js '(Main.overview.hide(), "hidden")' >/dev/null
sleep 1
log "notification: $(gdbus call --session --dest org.freedesktop.Notifications --object-path /org/freedesktop/Notifications --method org.freedesktop.Notifications.Notify 'Pika Backup' 0 '' 'Backup Operation Running' 'Pika Backup cannot be quit during a backup operation' '[]' "{'desktop-entry': <'$pika'>}" 20000 2>&1)"
sleep 2
shot_screen gnome-shell-notification
log "banner: $(js "(() => { const b = Main.messageTray._banner; if (!b) return 'no banner'; $LABELS const [x, y] = b.get_transformed_position(); walk(b); return JSON.stringify({x, y, width: b.width, height: b.height, labels}); })()")"
sleep 1

# The shell's Quick Settings menu, where GNOME lists apps that run without a window,
# then its Background Apps list, with the item's size and its status line's font.
log "quick settings: $(js '(Main.overview.hide(), Main.panel.statusArea.quickSettings.menu.open(), "open")')"
sleep 2
shot_screen gnome-shell-quick-settings
log "background apps: $(js '(() => { const t = Main.panel.statusArea.quickSettings._backgroundApps?.quickSettingsItems?.[0]; if (!t) return "no toggle"; t.menu.open(); return `toggle visible ${t.visible}, title ${t.title}`; })()')"
sleep 2
shot_screen gnome-shell-background-apps
log "background app items: $(js "(() => { const t = Main.panel.statusArea.quickSettings._backgroundApps.quickSettingsItems[0]; return JSON.stringify(t._appsSection._getMenuItems().map(i => { $LABELS const [x, y] = i.get_transformed_position(); walk(i); return {x, y, width: i.width, height: i.height, labels}; })); })()")"
log "background apps menu: $(js "(() => { const m = Main.panel.statusArea.quickSettings._backgroundApps.quickSettingsItems[0].menu; const a = m.box ?? m.actor; $LABELS const [x, y] = a.get_transformed_position(); walk(a); return JSON.stringify({x, y, width: a.width, height: a.height, labels}); })()")"
js '(Main.panel.statusArea.quickSettings.menu.close(), "closed")' >/dev/null

kill "$shell_pid" 2>/dev/null
wait "$shell_pid" 2>/dev/null
log "session done"
