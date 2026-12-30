"""Setup, on the first run and from Set Up Again…, as a dialog over the window, as
Warp's welcome is (design library, linux/gnome-circle-first-run/): a page for each
step Windows' setup has, Tailscale, connecting the relay and starting at login, with
a pill-shaped button at the foot of each. The page titles and descriptions are the
owner's words from Windows' setup, in GNOME's capitals, with "computer" for "PC".
"""

from gi.repository import Adw, Gtk

from . import text
from .window import SourceRows

DOWNLOAD = "https://tailscale.com/download/linux"


def boxed_list(rows):
    listing = Gtk.ListBox(selection_mode=Gtk.SelectionMode.NONE)
    listing.add_css_class("boxed-list")
    for row in rows:
        listing.append(row)
    return listing


class Setup(Adw.Dialog):
    __gtype_name__ = "IssunSetup"

    def __init__(self, window):
        super().__init__(title="Set Up Issun", content_width=460, content_height=680)
        self.window = window
        self.app = window.app
        self.receiver = window.receiver
        log = self.receiver.log

        self.toasts = Adw.ToastOverlay()
        self.navigation = Adw.NavigationView()
        self.toasts.set_child(self.navigation)
        self.set_child(self.toasts)

        # 1. Tailscale.
        self.tailscale = Adw.ActionRow(title="Tailscale", use_markup=False, subtitle_lines=0,
                                       subtitle_selectable=True)
        self.tailscale.add_css_class("property")
        self.checking = Adw.Spinner(visible=False)
        self.tailscale.add_suffix(self.checking)
        self.download = Adw.ButtonRow(title="_Download Tailscale", use_underline=True, end_icon_name="adw-external-link-symbolic")
        self.download.connect("activated", self._download)
        self.funnel = Adw.ButtonRow(title="_Turn On Funnel", use_underline=True)
        self.funnel.connect("activated", self._turn_on_funnel)
        check = Adw.ButtonRow(title="_Check Again", use_underline=True)
        check.connect("activated", self._check)
        self.pages = [self._page(
            "tailscale",
            "Make This Computer Reachable With a Tailscale Funnel",
            "This step will give your computer a persistent address to connect to. Without one, you’ll be stuck "
            "with a rotating IP address. Tailscale is a free service.",
            boxed_list([self.tailscale, self.download, self.funnel, check]),
            "_Next")]

        # 2. The relay.
        self.source = SourceRows(self.receiver, self.toast)
        self.pages.append(self._page(
            "relay",
            "Connect Your Relay",
            "Complete these fields in the service that you’re connecting to Issun.",
            boxed_list(self.source.rows),
            "_Next"))

        # 3. Starting at login.
        self.login = Adw.SwitchRow(title="Start at _Login", use_underline=True)
        self.pages.append(self._page(
            "login",
            "Start at Login",
            "Issun keeps showing what’s playing on Discord while its window is closed. To quit it, use "
            "Background Apps in the system menu.",
            boxed_list([self.login]),
            "_Finish"))

        self.navigation.add(self.pages[0])
        self.navigation.connect("pushed", lambda nav: log(f"[setup] page: {nav.get_visible_page().get_tag()}"))
        self.navigation.connect("popped", lambda nav, page: log(f"[setup] back from {page.get_tag()}"))
        self.connect("closed", lambda *_: log(f"[setup] closed on the {self.navigation.get_visible_page().get_tag()} page"))
        self.receiver.listen(self._changed)
        self._changed("state")

    def open(self, page, start_at_login):
        """Shows the dialog on page, 0 to 2, with the last page's switch as start_at_login
        says: on in the setup that opens by itself, and as the person left it in one they
        open."""
        self.login.set_active(start_at_login)
        self.navigation.replace(self.pages[: page + 1])
        self.receiver.log(f"[setup] opened on the {self.pages[page].get_tag()} page, "
                          f"with Start at Login {'on' if start_at_login else 'off'}")
        self.present(self.window)

    def toast(self, title):
        self.toasts.add_toast(Adw.Toast.new(title))

    def _page(self, tag, title, description, content, button_label):
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=24,
                      margin_top=12, margin_bottom=24, margin_start=12, margin_end=12)
        heading = Gtk.Label(label=title, wrap=True, justify=Gtk.Justification.CENTER)
        heading.add_css_class("title-2")
        box.append(heading)
        about = Gtk.Label(label=description, wrap=True, justify=Gtk.Justification.CENTER)
        box.append(about)
        box.append(content)
        clamp = Adw.Clamp(child=box, maximum_size=400)
        scrolled = Gtk.ScrolledWindow(child=clamp, hscrollbar_policy=Gtk.PolicyType.NEVER, vexpand=True)

        button = Gtk.Button(label=button_label, use_underline=True, halign=Gtk.Align.CENTER)
        button.add_css_class("pill")
        button.add_css_class("suggested-action")
        button.connect("clicked", lambda *_: self._next(tag))
        foot = Gtk.Box(halign=Gtk.Align.CENTER, margin_top=12, margin_bottom=24)
        foot.append(button)

        header = Adw.HeaderBar(show_title=False)
        toolbar = Adw.ToolbarView(content=scrolled)
        toolbar.add_top_bar(header)
        toolbar.add_bottom_bar(foot)
        return Adw.NavigationPage(title=title, tag=tag, child=toolbar)

    def _next(self, tag):
        index = [page.get_tag() for page in self.pages].index(tag)
        if index + 1 < len(self.pages):
            self.receiver.log(f"[setup] Next, on the {tag} page")
            self.navigation.push(self.pages[index + 1])
            return
        wanted = self.login.get_active()
        self.receiver.log(f"[setup] Finish, with Start at Login {'on' if wanted else 'off'}")
        if wanted != self.app.prefs["startAtLogin"]:
            self.app.set_start_at_login(wanted)
        self.close()

    def _changed(self, kind):
        if kind in ("snapshot", "settings", "state"):
            self.source.update()
        if kind not in ("snapshot", "state"):
            return
        snapshot = self.receiver.snapshot or {}
        tailscale = snapshot.get("tailscale")
        port = (snapshot.get("server") or {}).get("port")
        self.tailscale.set_subtitle(text.tailscale_sentence(tailscale, port))
        self.download.set_visible(bool(tailscale) and not tailscale.get("installed"))
        self.funnel.set_visible(text.offer_funnel(tailscale))

    def _download(self, _row):
        self.receiver.log(f"[setup] Download Tailscale: {DOWNLOAD}")
        Gtk.UriLauncher.new(DOWNLOAD).launch(self.window, None, None)

    def _check(self, _row):
        self.receiver.log("[setup] Check Again")
        self.checking.set_visible(True)

        def answered(reply):
            self.checking.set_visible(False)
            if not reply.get("ok"):
                self.receiver.log(f"[setup] couldn't check Tailscale: {reply.get('error')}")
                self.toast("Couldn’t check Tailscale")

        self.receiver.request("refreshTailscale", None, answered)

    def _turn_on_funnel(self, _row):
        """Turns Funnel on, and says how it went: a toast when it worked, and a dialog
        with what Tailscale said when it didn't."""
        self.receiver.log("[setup] Turn On Funnel")
        self.funnel.set_sensitive(False)

        def answered(reply):
            self.funnel.set_sensitive(True)
            said = (reply.get("output") or reply.get("error") or "").strip()
            self.receiver.log(f"[setup] Turn On Funnel answered {'ok' if reply.get('ok') else 'not ok'}: {said or 'nothing'}")
            if reply.get("ok"):
                self.toast("Funnel is on")
            else:
                self.window.show_details("funnel", text.Problem("Couldn’t turn on Funnel", said or "Tailscale didn’t say why"))

        self.receiver.request("enableFunnel", None, answered)
