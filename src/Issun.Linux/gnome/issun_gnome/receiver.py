"""Issun's receiver, src/Issun.Receiver, which the window starts and talks to over the
receiver's standard input and output, one JSON object a line (ReceiverLoop.cs), as the
Mac app's Receiver.swift does. The receiver ends when its input closes, so it never
outlives the window.

In the Flatpak, the receiver runs in a sandbox of its own, which flatpak-spawn starts.
Flatpak shows a sandbox only the files that were there when it started, so while
Discord or tailscaled isn't found, the receiver looks from a new sandbox every 15 s,
and exits with code 75 when a new one finds more (FlatpakSandbox.Unix.cs). Then the
window starts it again at once. When it stops for any other reason, the window starts
it again, waiting longer each time, as the Mac app does.

The receiver writes Issun's log, and it's the file's only writer. The window's own
lines go to it through the receiver's log command, and to standard error too.
"""

import json
import os
import signal
import sys
import time

from gi.repository import Gio, GLib

from . import text

RESTART_FOR_SANDBOX = 75
ALREADY_RUNNING = 3
DELAYS = [1, 2, 5, 10, 30]
PENDING_LIMIT = 500
STOP_TIMEOUT = 5


def in_flatpak():
    return os.path.exists("/.flatpak-info")


def command(arguments):
    """How to start the receiver. ISSUN_RECEIVER names another program for tests. In
    the Flatpak, the receiver starts in a new sandbox, which stops when this window's
    connection to the session bus ends. ISSUN_HOME, which tests set, goes with it,
    because a new sandbox doesn't get this one's environment."""
    if os.environ.get("ISSUN_RECEIVER"):
        return [os.environ["ISSUN_RECEIVER"], *arguments]
    if in_flatpak():
        spawn = ["flatpak-spawn", "--watch-bus"]
        if os.environ.get("ISSUN_HOME"):
            spawn.append(f"--env=ISSUN_HOME={os.environ['ISSUN_HOME']}")
        return spawn + ["/app/bin/issun-receiver", *arguments]
    return ["issun-receiver", *arguments]


class Receiver:
    def __init__(self, arguments):
        self.arguments = arguments
        self.hello = None
        self.settings = None
        self.snapshot = None
        # Why the receiver isn't running when it should be, as a text.Problem.
        self.problem = None
        # What's wrong, from each snapshot (text.problems).
        self.reported = {"discord": None, "receiver": None, "tailscale": None}
        self.running = False
        self._listeners = []
        self._process = None
        self._input = None
        self._started_at = 0.0
        self._restarts = 0
        self._stopping = False
        self._next_id = 1
        self._waiting = {}
        self._pending = []

    def listen(self, callback):
        """callback(kind) runs on the main thread after each hello, settings or
        snapshot, and when the receiver starts or stops."""
        self._listeners.append(callback)

    def _changed(self, kind):
        for callback in list(self._listeners):
            callback(kind)

    @property
    def problems(self):
        """What's wrong now. While the receiver isn't running, the window's own
        reason takes the receiver's place, because a receiver that stopped sends no
        snapshot to say why."""
        shown = dict(self.reported)
        if self.problem:
            shown["receiver"] = self.problem
        return shown

    def start(self):
        if self._process or self._stopping:
            return
        argv = command(self.arguments)
        try:
            process = Gio.Subprocess.new(argv, Gio.SubprocessFlags.STDIN_PIPE | Gio.SubprocessFlags.STDOUT_PIPE)
        except GLib.Error as error:
            self.problem = text.Problem("Issun’s receiver couldn’t start",
                                        f"Issun’s receiver couldn’t start. {error.message}")
            self.log(f"[ui] couldn't start the receiver with {' '.join(argv)}: {error.message}")
            self._changed("state")
            self._restart_later()
            return
        self._process = process
        self._input = process.get_stdin_pipe()
        self._started_at = time.monotonic()
        self.running = True
        self.problem = None
        # The lines from before the receiver ran go first, so the log keeps their order.
        pending, self._pending = self._pending, []
        for line in pending:
            self._send({"op": "log", "line": line})
        self.log(f"[ui] started the receiver, process {process.get_identifier()}, with {' '.join(argv)}")
        self._read(Gio.DataInputStream.new(process.get_stdout_pipe()))
        process.wait_async(None, self._ended, process)
        self._changed("state")

    def stop(self, done):
        """Asks the receiver to stop, waits for it five seconds at most, then sends it
        SIGTERM, which it logs (Program.cs), and calls done once it has ended."""
        self._stopping = True
        process = self._process
        if process is None:
            done()
            return
        self.log("[ui] quitting, so the receiver is stopping")
        self._send({"op": "quit"})
        try:
            self._input.close(None)
        except GLib.Error:
            pass
        deadline = time.monotonic() + STOP_TIMEOUT
        signaled = False

        def check():
            nonlocal signaled
            if self._process is None:
                done()
                return False
            if not signaled and time.monotonic() >= deadline:
                print("[ui] the receiver didn't stop within five seconds, so it got SIGTERM", file=sys.stderr, flush=True)
                process.send_signal(signal.SIGTERM)
                signaled = True
            elif signaled and time.monotonic() >= deadline + STOP_TIMEOUT:
                print("[ui] the receiver outlived SIGTERM by five seconds, so it was ended", file=sys.stderr, flush=True)
                process.force_exit()
                done()
                return False
            return True

        GLib.timeout_add(100, check)

    def log(self, line):
        """A line for Issun's log, such as "[ui] menu: About Issun"."""
        print(line, file=sys.stderr, flush=True)
        if self._input is None or not self._send({"op": "log", "line": line}):
            # A receiver that won't start would otherwise collect lines without end.
            if len(self._pending) < PENDING_LIMIT:
                self._pending.append(line)

    def request(self, op, fields=None, callback=None):
        """Sends a command, and calls callback(reply) with the receiver's reply. A
        receiver that stops first answers for it with a failure."""
        callback = callback or (lambda reply: None)

        def fail(error):
            GLib.idle_add(lambda: callback({"ok": False, "error": error}) and False)

        if self._input is None:
            fail("Issun’s receiver isn’t running.")
            return
        request_id = self._next_id
        self._next_id += 1
        self._waiting[request_id] = callback
        if not self._send(dict(fields or {}, op=op, id=request_id)):
            self._waiting.pop(request_id, None)
            fail("Issun couldn’t reach its receiver.")

    def _send(self, message):
        if self._input is None:
            return False
        try:
            self._input.write_all((json.dumps(message, ensure_ascii=False) + "\n").encode(), None)
            return True
        except GLib.Error as error:
            print(f"[ui] couldn't write to the receiver: {error.message}", file=sys.stderr, flush=True)
            return False

    def _read(self, stream):
        def got_line(source, result):
            try:
                line, _ = source.read_line_finish_utf8(result)
            except GLib.Error as error:
                self.log(f"[ui] couldn't read from the receiver: {error.message}")
                return
            if line is None:
                return
            self._handle(line)
            source.read_line_async(GLib.PRIORITY_DEFAULT, None, got_line)

        stream.read_line_async(GLib.PRIORITY_DEFAULT, None, got_line)

    def _handle(self, line):
        try:
            event = json.loads(line)
        except ValueError:
            # Never the line itself, which may hold the key.
            self.log("[ui] couldn't read a line from the receiver")
            return
        kind = event.get("event")
        if kind == "hello":
            self.hello = event
            self.log(f"[ui] the receiver is {event.get('version')} ({event.get('commit')})")
        elif kind == "settings":
            self.settings = event
        elif kind == "snapshot":
            self.snapshot = event
            self._update_problems(event)
        elif kind == "reply":
            callback = self._waiting.pop(event.get("id"), None)
            if callback:
                callback(event)
            return
        elif kind == "alreadyRunning":
            self.log("[ui] another receiver is running for this user")
            return
        else:
            return
        self._changed(kind)

    def _update_problems(self, snapshot):
        """Works out what's wrong now, and logs each problem as it appears, changes
        and goes."""
        settings_file = (self.hello or {}).get("settingsFile")
        now = text.problems(snapshot, self.reported, settings_file)
        for name, label in (("discord", "Discord"), ("receiver", "receiver"), ("tailscale", "Tailscale")):
            before, after = self.reported[name], now[name]
            if (before and before.text) != (after and after.text):
                self.log(f"[ui] {label} problem: {after.text}" if after else f"[ui] {label} problem gone")
        self.reported = now

    def _ended(self, process, result, _data):
        try:
            process.wait_finish(result)
        except GLib.Error:
            pass
        if process is not self._process:
            return
        self._process = None
        self._input = None
        self.running = False
        waiting, self._waiting = self._waiting, {}
        for callback in waiting.values():
            callback({"ok": False, "error": "Issun’s receiver stopped."})
        if process.get_if_exited():
            status = process.get_exit_status()
            self.log(f"[ui] the receiver ended with status {status}")
        else:
            status = None
            self.log(f"[ui] the receiver was ended by signal {process.get_term_sig()}")
        if self._stopping:
            return
        ran = time.monotonic() - self._started_at
        if status == ALREADY_RUNNING:
            self.problem = text.Problem("Another copy of Issun is running",
                                        "Another copy of Issun is already running on this computer.", "none")
            self._changed("state")
            return
        if status == RESTART_FOR_SANDBOX and ran > 10:
            # Not a failure: a new sandbox can connect to Discord or tailscaled, and
            # this one can't. One that does this again within 10 s waits as a failure does.
            self.log("[ui] the receiver stopped for a new sandbox, so it's starting again now")
            self._restarts = 0
            GLib.idle_add(lambda: self.start() and False)
            return
        self.problem = text.Problem("Issun’s receiver stopped, starting it again",
                                    "Issun’s receiver stopped, so Issun is starting it again.", "none")
        # One that ran for a minute has its next restart come quickly again.
        if ran > 60:
            self._restarts = 0
        self._changed("state")
        self._restart_later()

    def _restart_later(self):
        seconds = DELAYS[min(self._restarts, len(DELAYS) - 1)]
        self._restarts += 1
        self.log(f"[ui] starting the receiver again in {seconds} s")
        GLib.timeout_add_seconds(seconds, lambda: self.start() and False)
