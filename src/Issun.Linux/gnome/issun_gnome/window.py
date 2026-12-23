"""The GNOME window, built as GNOME Settings' Remote Desktop page is (design library,
linux/gnome-settings-remote-desktop/): a header bar with the main menu, a banner for
each thing that's wrong while it's wrong, and groups of rows, with a toast after each
copy. Diagnostics is a page of its own, opened from a row.

Words follow the interface-text rulebook's GNOME section: header capitalization for
titles, buttons and switches, sentence capitalization for subtitles and explanations,
no period on a lone sentence, curly apostrophes. Issun names Discord, never the app
that sends it songs.
"""

from gi.repository import Adw, Gdk, Gio, GLib, Gtk

from . import covers, text
from .widgets import Cover, QrCode, text_label

ACTION_LABELS = {"funnel": "Turn On Funnel", "details": "Show Details"}


def copy_button(on_click):
    button = Gtk.Button(icon_name="edit-copy-symbolic", tooltip_text="Copy", valign=Gtk.Align.CENTER)
    button.add_css_class("flat")
    button.update_property([Gtk.AccessibleProperty.LABEL], ["Copy"])
    button.connect("clicked", lambda *_: on_click())
    return button


def text_row(label):
    """A row that holds a block of text, for the diagnostics."""
    row = Adw.PreferencesRow(activatable=False, focusable=False)
    label.set_margin_top(12)
    label.set_margin_bottom(12)
    label.set_margin_start(12)
    label.set_margin_end(12)
    row.set_child(label)
    return row


class SourceRows:
    """The rows that connect a relay: status, QR code, endpoint, key, a new key and the
    port. The window and the setup dialog each have their own, built the same way, as
    Windows' setup and main window share one control, which the owner asked for on
    Nov 12, 2026."""

    def __init__(self, receiver, toast):
        self.receiver = receiver
        self.log = receiver.log
        self.toast = toast
        self._updating = False
        self._edited = False
        self.rows = []

        self.status = Adw.ActionRow(title="Status", use_markup=False)
        self.status.add_css_class("property")
        self.spinner = Adw.Spinner()
        self.status.add_suffix(self.spinner)
        self.rows.append(self.status)

        self.code_row = Adw.ExpanderRow(title="QR Code")
        self.code = QrCode()
        holder = Adw.PreferencesRow(activatable=False, focusable=False)
        box = Gtk.Box(halign=Gtk.Align.CENTER, margin_top=12, margin_bottom=12)
        box.append(self.code)
        holder.set_child(box)
        self.code_row.add_row(holder)
        self.code_row.connect("notify::expanded",
                              lambda row, _: self.log(f"[ui] QR code {'shown' if row.get_expanded() else 'hidden'}"))
        self.rows.append(self.code_row)

        self.endpoint = Adw.EntryRow(title="_Endpoint", use_underline=True)
        self.endpoint_copy = copy_button(self._copy_endpoint)
        self.endpoint.add_suffix(self.endpoint_copy)
        self.endpoint.connect("changed", self._endpoint_changed)
        self.rows.append(self.endpoint)

        self.key = Adw.PasswordEntryRow(title="_Key", use_underline=True, editable=False)
        self.key.add_suffix(copy_button(self._copy_key))
        self.rows.append(self.key)

        new_key = Adw.ButtonRow(title="_New Key", use_underline=True)
        new_key.connect("activated", self._new_key)
        self.rows.append(new_key)

        self.port = Adw.ActionRow(title="Port", use_markup=False, subtitle_selectable=True)
        self.port.add_css_class("property")
        self.rows.append(self.port)

    def add_to(self, group):
        for row in self.rows:
            group.add(row)

    def own_endpoint(self):
        return (self.receiver.snapshot or {}).get("endpointUrl")

    def code_endpoint(self):
        return text.code_endpoint(text.address(self.endpoint.get_text()), self.own_endpoint())

    def update(self):
        snapshot = self.receiver.snapshot
        settings = self.receiver.settings or {}
        self._updating = True
        connected = text.source_connected(snapshot)
        self.status.set_subtitle("Connected" if connected else "Waiting…")
        self.spinner.set_visible(not connected)
        own = self.own_endpoint() or ""
        if not self._edited and self.endpoint.get_text() != own:
            self.endpoint.set_text(own)
        key = settings.get("key") or ""
        if self.key.get_text() != key:
            self.key.set_text(key)
        self.port.set_subtitle(str(settings.get("port", "")))
        self._updating = False
        self._update_code()

    def _update_code(self):
        key = (self.receiver.settings or {}).get("key")
        error = self.code.set_text(text.payload(self.code_endpoint(), key) if key else None)
        if error:
            self.log(f"[ui] couldn't make the QR code: {error}")
        self.endpoint_copy.set_sensitive(bool(self.code_endpoint()))

    def _endpoint_changed(self, row):
        if self._updating:
            return
        typed = row.get_text()
        self._edited = typed != (self.own_endpoint() or "")
        valid = text.address(typed) is not None
        if valid:
            row.remove_css_class("error")
        else:
            row.add_css_class("error")
        self._update_code()

    def _copy(self, value, toast):
        Gdk.Display.get_default().get_clipboard().set_content(
            Gdk.ContentProvider.new_for_bytes("text/plain;charset=utf-8", GLib.Bytes.new(value.encode())))
        self.toast(toast)

    def _copy_endpoint(self):
        endpoint = self.code_endpoint()
        if endpoint:
            self.log("[ui] copied the endpoint")
            self._copy(endpoint, "Endpoint copied to clipboard")

    def _copy_key(self):
        key = (self.receiver.settings or {}).get("key")
        if key:
            self.log("[ui] copied the key")
            self._copy(key, "Key copied to clipboard")

    def _new_key(self, _row):
        self.log("[ui] New Key")

        def done(reply):
            if reply.get("ok"):
                self.log("[ui] the receiver made a new key")
            else:
                self.log(f"[ui] couldn't make a new key: {reply.get('error')}")
                self.toast("Couldn’t make a new key")

        self.receiver.request("newKey", None, done)


class Diagnostics:
    """The Diagnostics page: the source's last report, the check-in history and the log."""

    def __init__(self, window):
        self.window = window
        receiver = window.receiver
        self.receiver = receiver

        page = Adw.PreferencesPage()
        report = Adw.PreferencesGroup(title="The Source’s Last Report")
        self.report = text_label("", links=False)
        self.report.add_css_class("monospace")
        report.add(text_row(self.report))
        page.add(report)

        history = Adw.PreferencesGroup(title="Check-In History")
        refresh = Gtk.Button(icon_name="view-refresh-symbolic", tooltip_text="Refresh", valign=Gtk.Align.CENTER)
        refresh.add_css_class("flat")
        refresh.update_property([Gtk.AccessibleProperty.LABEL], ["Refresh"])
        refresh.connect("clicked", lambda *_: self.refresh(asked=True))
        history.set_header_suffix(refresh)
        self.history = text_label("", links=False)
        self.history.add_css_class("monospace")
        history.add(text_row(self.history))
        page.add(history)

        log = Adw.PreferencesGroup(title="Log")
        open_log = Adw.ButtonRow(title="_Open Log", use_underline=True)
        open_log.connect("activated", lambda *_: self._open(folder=False))
        log.add(open_log)
        open_folder = Adw.ButtonRow(title="Open Log _Folder", use_underline=True)
        open_folder.connect("activated", lambda *_: self._open(folder=True))
        log.add(open_folder)
        page.add(log)

        toolbar = Adw.ToolbarView()
        toolbar.add_top_bar(Adw.HeaderBar())
        toolbar.set_content(page)
        self.page = Adw.NavigationPage(title="Diagnostics", tag="diagnostics", child=toolbar)
        self.page.connect("showing", lambda *_: self.refresh(asked=False))
        receiver.listen(lambda kind: self.update() if kind == "snapshot" else None)

    def update(self):
        summary = (self.receiver.snapshot or {}).get("diagSummary") or ""
        self.report.set_text(summary.strip() or "The source hasn’t sent a report yet")

    def refresh(self, asked):
        self.update()
        if asked:
            self.receiver.log("[ui] Refresh, on the check-in history")
        self.history.set_text("Loading…")

        def done(reply):
            if reply.get("ok"):
                self.history.set_text((reply.get("text") or "").strip() or "No check-ins yet")
            else:
                self.receiver.log(f"[ui] couldn't read the check-in history: {reply.get('error')}")
                self.history.set_text(f"Issun couldn’t read the history. {reply.get('error') or ''}".strip())

        self.receiver.request("uptimeSummary", None, done)

    def _open(self, folder):
        path = (self.receiver.hello or {}).get("logFile")
        if not path:
            self.window.toast("The log isn’t ready yet")
            return
        self.receiver.log(f"[ui] {'Open Log Folder' if folder else 'Open Log'}: {path}")
        launcher = Gtk.FileLauncher.new(Gio.File.new_for_path(path))

        def opened(source, result):
            try:
                (source.open_containing_folder_finish if folder else source.launch_finish)(result)
            except GLib.Error as error:
                self.receiver.log(f"[ui] couldn't open {path}: {error.message}")
                self.window.toast("Couldn’t open the log")

        if folder:
            launcher.open_containing_folder(self.window, None, opened)
        else:
            launcher.launch(self.window, None, opened)


class Window(Adw.ApplicationWindow):
    __gtype_name__ = "IssunWindow"

    def __init__(self, app, receiver):
        super().__init__(application=app, title="Issun", default_width=600, default_height=820, hide_on_close=True)
        self.app = app
        self.receiver = receiver
        self.covers = covers.Covers(receiver.log)
        self._shown_url = None
        self._updating = False

        self.toasts = Adw.ToastOverlay()
        self.navigation = Adw.NavigationView()
        self.toasts.set_child(self.navigation)
        self.set_content(self.toasts)

        self.source = SourceRows(receiver, self.toast)
        self.navigation.add(self._main_page())
        self.diagnostics = Diagnostics(self)
        self.navigation.connect("pushed", lambda nav: receiver.log(f"[ui] page: {nav.get_visible_page().get_title()}"))
        self.navigation.connect("popped", lambda nav, page: receiver.log(f"[ui] back from {page.get_title()}"))
        receiver.listen(self._changed)
        self._changed("state")

    def toast(self, title):
        self.toasts.add_toast(Adw.Toast.new(title))

    def _main_page(self):
        menu = Gio.Menu()
        first = Gio.Menu()
        first.append("_Set Up Again…", "app.setup")
        menu.append_section(None, first)
        # GNOME's standard items go in the last group (GNOME HIG, Menus).
        last = Gio.Menu()
        last.append("_Keyboard Shortcuts", "app.shortcuts")
        last.append("_About Issun", "app.about")
        menu.append_section(None, last)
        menu_button = Gtk.MenuButton(icon_name="open-menu-symbolic", menu_model=menu, primary=True,
                                     tooltip_text="Main Menu")
        menu_button.update_property([Gtk.AccessibleProperty.LABEL], ["Main Menu"])
        header = Adw.HeaderBar()
        header.pack_end(menu_button)

        toolbar = Adw.ToolbarView()
        toolbar.add_top_bar(header)
        self.banners = {}
        for name in ("receiver", "discord", "tailscale"):
            banner = Adw.Banner(use_markup=False)
            banner.connect("button-clicked", self._banner_clicked, name)
            toolbar.add_top_bar(banner)
            self.banners[name] = banner

        page = Adw.PreferencesPage()

        playing = Adw.PreferencesGroup(title="Now Playing")
        self.cover = Cover()
        self.cover.update_property([Gtk.AccessibleProperty.LABEL], ["Cover"])
        self.track = Adw.ActionRow(title="Not Playing", use_markup=False, title_lines=1, subtitle_lines=1)
        self.track.add_prefix(self.cover)
        playing.add(self.track)
        page.add(playing)

        source = Adw.PreferencesGroup(title="Connect Your Relay")
        self.source.add_to(source)
        page.add(source)

        settings = Adw.PreferencesGroup()
        self.login = Adw.SwitchRow(title="Start at _Login", use_underline=True,
                                   active=self.app.prefs["startAtLogin"])
        self.login.connect("notify::active", self._login_changed)
        settings.add(self.login)
        self.public = Adw.SwitchRow(
            title="_Public Now Playing", use_underline=True,
            subtitle="Lets a web page read what you’re playing from this computer’s address without the key")
        self.public.connect("notify::active", self._public_changed)
        settings.add(self.public)
        # Windows' second line, which shows all the time and is marked as a warning while
        # the switch is on. Files marks a warning under a row as a caption in the warning
        # color, below the rows of the same group (Nautilus 46ddf26's compress dialog).
        self.public_note = Gtk.Label(label="Anyone who has the address can then see what you’re listening to",
                                     xalign=0, wrap=True, margin_top=6, css_classes=["caption", "dimmed"])
        settings.add(self.public_note)
        page.add(settings)

        more = Adw.PreferencesGroup()
        diagnostics = Adw.ActionRow(title="_Diagnostics", use_underline=True, activatable=True)
        diagnostics.add_suffix(Gtk.Image(icon_name="go-next-symbolic"))
        diagnostics.connect("activated", lambda *_: self.navigation.push(self.diagnostics.page))
        more.add(diagnostics)
        page.add(more)

        toolbar.set_content(page)
        return Adw.NavigationPage(title="Issun", tag="main", child=toolbar)

    def _changed(self, kind):
        snapshot = self.receiver.snapshot
        if kind in ("snapshot", "settings", "state"):
            self.source.update()
        if kind == "settings":
            self._updating = True
            self.public.set_active(bool((self.receiver.settings or {}).get("publicRead")))
            self._updating = False
        if kind in ("snapshot", "state"):
            self._show_track(snapshot)
            self._show_problems()

    def _show_track(self, snapshot):
        track = (snapshot or {}).get("track")
        if track:
            self.track.set_title(track.get("title") or "")
            self.track.set_subtitle(track.get("artist") or "")
            port = (snapshot.get("server") or {}).get("port")
            url = covers.for_window(snapshot.get("artworkUrl"), snapshot.get("endpointUrl"), port)
        else:
            self.track.set_title("Not Playing")
            self.track.set_subtitle("")
            url = None
        if url == self._shown_url:
            return
        self._shown_url = url
        self.cover.set_texture(None)
        self.covers.get(url, lambda texture: self.cover.set_texture(texture) if url == self._shown_url else None)

    def _show_problems(self):
        problems = self.receiver.problems
        for name, banner in self.banners.items():
            problem = problems.get(name)
            if problem is None:
                banner.set_revealed(False)
                continue
            banner.set_title(problem.summary)
            banner.set_button_label(ACTION_LABELS.get(problem.action))
            banner.set_button_style(Adw.BannerButtonStyle.SUGGESTED if problem.action == "funnel"
                                    else Adw.BannerButtonStyle.DEFAULT)
            banner.set_revealed(True)

    def _banner_clicked(self, _banner, name):
        problem = self.receiver.problems.get(name)
        if problem is None:
            return
        self.receiver.log(f"[ui] {ACTION_LABELS.get(problem.action)}, on the {name} banner")
        if problem.action == "funnel":
            self.turn_on_funnel()
        else:
            self.show_details(name, problem)

    def show_details(self, name, problem):
        dialog = Adw.AlertDialog(heading=problem.summary)
        dialog.set_extra_child(text_label(problem.text))
        dialog.add_response("close", "_Close")
        tailscale = (self.receiver.snapshot or {}).get("tailscale")
        if name == "tailscale":
            dialog.add_response("check", "_Check Again")
            if text.offer_funnel(tailscale):
                dialog.add_response("funnel", "_Turn On Funnel")
                dialog.set_response_appearance("funnel", Adw.ResponseAppearance.SUGGESTED)
        dialog.set_close_response("close")

        def answered(_dialog, response):
            self.receiver.log(f"[ui] details for the {name} problem: {response}")
            if response == "check":
                self.check_tailscale()
            elif response == "funnel":
                self.turn_on_funnel()

        dialog.connect("response", answered)
        dialog.present(self)

    def check_tailscale(self, done=None):
        def answered(reply):
            if not reply.get("ok"):
                self.receiver.log(f"[ui] couldn't check Tailscale: {reply.get('error')}")
                self.toast("Couldn’t check Tailscale")
            if done:
                done(reply)

        self.receiver.request("refreshTailscale", None, answered)

    def turn_on_funnel(self, done=None):
        """Turns Funnel on, and says how it went: a toast when it worked, and a dialog
        with what Tailscale said when it didn't."""
        for banner in self.banners.values():
            banner.set_sensitive(False)

        def answered(reply):
            for banner in self.banners.values():
                banner.set_sensitive(True)
            said = (reply.get("output") or reply.get("error") or "").strip()
            self.receiver.log(f"[ui] Turn On Funnel answered {'ok' if reply.get('ok') else 'not ok'}: {said or 'nothing'}")
            if reply.get("ok"):
                self.toast("Funnel is on")
            else:
                dialog = Adw.AlertDialog(heading="Couldn’t turn on Funnel")
                dialog.set_extra_child(text_label(said or "Tailscale didn’t say why"))
                dialog.add_response("close", "_Close")
                dialog.present(self)
            if done:
                done(reply)

        self.receiver.request("enableFunnel", None, answered)

    def show_start_at_login(self, on):
        """Shows what the portal allowed, without asking it again."""
        self._updating = True
        self.login.set_active(on)
        self._updating = False

    def _login_changed(self, row, _param):
        if self._updating:
            return
        self.app.set_start_at_login(row.get_active())

    def _public_changed(self, row, _param):
        wanted = row.get_active()
        self.public_note.set_css_classes(["caption", "warning" if wanted else "dimmed"])
        if self._updating:
            return
        self.receiver.log(f"[ui] settings: Public Now Playing {'on' if wanted else 'off'}")

        def done(reply):
            if not reply.get("ok"):
                self.receiver.log(f"[ui] couldn't change Public Now Playing: {reply.get('error')}")
                self._updating = True
                row.set_active(not wanted)
                self._updating = False
                self.toast("Couldn’t change Public Now Playing")

        self.receiver.request("settings", {"publicRead": wanted}, done)
