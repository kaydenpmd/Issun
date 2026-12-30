"""A cover that fails (covers.py), against a server of the test's own on a free port. It
needs GTK for the pictures, so CI runs it in the Flatpak."""

import base64
import http.server
import threading
import unittest
from unittest import mock

import gi

gi.require_version("Gdk", "4.0")
from gi.repository import GLib  # noqa: E402

from issun_gnome import covers as covers_module  # noqa: E402

# A PNG of one pixel.
PICTURE = base64.b64decode(
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="
)


class Handler(http.server.BaseHTTPRequestHandler):
    """Gives each request the next of the server's answers."""

    def do_GET(self):
        answer = self.server.answers[self.server.requests]
        self.server.requests += 1
        if answer == "refuses":
            self.send_error(503)
            return
        self.send_response(200)
        self.send_header("Content-Length", str(len(PICTURE)))
        self.end_headers()
        if answer == "works":
            self.wfile.write(PICTURE)
        else:
            self.wfile.write(PICTURE[:20])
            self.server.over.wait()

    def log_message(self, *_arguments):
        pass


class FailedCovers(unittest.TestCase):
    def start(self, *answers):
        self.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.server.answers = answers
        self.server.requests = 0
        self.server.over = threading.Event()
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        for cleanup in (self.server.server_close, self.server.shutdown, self.server.over.set):
            self.addCleanup(cleanup)
        for name, value in (("RETRY_AFTER", 200), ("TIMEOUT", 0.5)):
            patcher = mock.patch.object(covers_module, name, value)
            patcher.start()
            self.addCleanup(patcher.stop)
        self.lines = []
        self.url = f"http://127.0.0.1:{self.server.server_port}/cover.png"
        return covers_module.Covers(self.lines.append)

    def run_loop(self, loop, seconds):
        """Runs GLib's main loop until the test quits it, or for so many seconds."""
        GLib.timeout_add(int(seconds * 1000), loop.quit)
        loop.run()

    def test_a_cover_that_fails_is_asked_for_again(self):
        covers = self.start("refuses", "stops halfway", "works")
        loop = GLib.MainLoop()
        pictures = []

        def done(texture):
            pictures.append(texture)
            if len(pictures) == 3:
                loop.quit()

        covers.get(self.url, done)
        self.run_loop(loop, 10)
        self.assertEqual([picture is not None for picture in pictures], [False, False, True])
        self.assertEqual(self.server.requests, 3)
        self.assertEqual(self.lines, [
            f"[ui] couldn't load the cover from {self.url}: HTTP Error 503: Service Unavailable",
            f"[ui] couldn't load the cover from {self.url}: timed out",
            "[ui] loaded the cover, 1 by 1 px",
        ])

    def test_a_cover_of_an_earlier_song_isnt_asked_for_again(self):
        covers = self.start("refuses", "works")
        covers.get(self.url, lambda _texture: covers.get(None, lambda _none: None))
        self.run_loop(GLib.MainLoop(), 1)
        self.assertEqual(self.server.requests, 1)


if __name__ == "__main__":
    unittest.main()
