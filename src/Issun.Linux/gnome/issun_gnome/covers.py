"""Cover art for the Now Playing card, fetched off the main thread and kept, as
Windows' CoverLoader.cs does. The address is the one Discord was given: Apple's, from
the catalog lookup, or Issun's own <endpoint base>/art/<hash>.jpg for a cover the
source uploaded. The window reads Issun's own from 127.0.0.1, because the public
address goes out through Tailscale Funnel and back, and fails whenever Funnel is down
(CoverUrl.cs). A cover that fails is logged and left for a minute, and then asked for
again if it's still the song's.
"""

import threading
import urllib.request

from gi.repository import Gdk, GLib

LIMIT = 5 * 1024 * 1024
RETRY_AFTER = 60_000  # in milliseconds, as GLib counts
TIMEOUT = 10


def for_window(url, endpoint_url, port):
    """The address the window fetches a cover from."""
    if not url or not endpoint_url or not port:
        return url
    base = endpoint_url[: -len("/now-playing")] if endpoint_url.endswith("/now-playing") else endpoint_url
    prefix = base.rstrip("/") + "/art/"
    if not url.lower().startswith(prefix.lower()):
        return url
    return f"http://127.0.0.1:{port}/art/{url[len(prefix):]}"


class Covers:
    def __init__(self, log):
        self._log = log
        self._textures = {}
        self._failed = set()
        self._loading = set()
        self._wanted = None

    @property
    def loading(self):
        """Whether a cover is being fetched, which --screenshot waits for."""
        return bool(self._loading)

    def get(self, url, done):
        """Calls done(texture) on the main thread, with None when there's no cover. When a
        cover that failed is asked for again, done gets the second answer too."""
        self._wanted = url
        if not url:
            done(None)
            return
        if url in self._textures:
            done(self._textures[url])
            return
        if url in self._failed:
            done(None)
            return
        if url in self._loading:
            return
        self._loading.add(url)

        def fetch():
            try:
                with urllib.request.urlopen(url, timeout=TIMEOUT) as response:
                    data = response.read(LIMIT + 1)
                if len(data) > LIMIT:
                    raise ValueError(f"the cover is larger than {LIMIT // (1024 * 1024)} MB")
                GLib.idle_add(finished, data, None)
            except Exception as error:  # noqa: BLE001, every failure is logged the same way
                GLib.idle_add(finished, None, error)

        def finished(data, error):
            self._loading.discard(url)
            texture = None
            if data is not None:
                try:
                    texture = Gdk.Texture.new_from_bytes(GLib.Bytes.new(data))
                except GLib.Error as decode_error:
                    error = decode_error.message
            if texture is None:
                self._failed.add(url)
                GLib.timeout_add(RETRY_AFTER, again)
                where = url.split("?")[0]
                self._log(f"[ui] couldn't load the cover from {where}: {error}")
            else:
                self._textures = {url: texture}
                self._log(f"[ui] loaded the cover, {texture.get_width()} by {texture.get_height()} px")
            done(texture)
            return False

        def again():
            self._failed.discard(url)
            if url == self._wanted:
                self.get(url, done)
            return False

        threading.Thread(target=fetch, daemon=True).start()
