"""The window's side of the receiver (receiver.py), against fake_receiver.py, which
binds nothing and reaches nothing. It needs PyGObject, so CI runs it in the Flatpak."""

import itertools
import os
import sys
import time
import types
import unittest
from unittest import mock

import gi

gi.require_version("GLib", "2.0")
from gi.repository import GLib  # noqa: E402

from issun_gnome import receiver as receiver_module  # noqa: E402

FAKE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "fake_receiver.py")


def fake(mode):
    return lambda arguments: [sys.executable, "-I", FAKE, mode]


class Receiving(unittest.TestCase):
    def start(self, mode):
        patcher = mock.patch.object(receiver_module, "command", fake(mode))
        patcher.start()
        self.addCleanup(patcher.stop)
        receiver = receiver_module.Receiver([])
        self.kinds = []
        receiver.listen(self.kinds.append)
        receiver.start()
        self.addCleanup(self.stop, receiver)
        return receiver

    def wait(self, what, test, seconds=10):
        """Runs GLib's main loop until test() is true."""
        context = GLib.MainContext.default()
        tick = GLib.timeout_add(20, lambda: True)
        deadline = time.perf_counter() + seconds
        try:
            while not test():
                if time.perf_counter() > deadline:
                    self.fail(f"waited {seconds} s for {what}")
                context.iteration(True)
        finally:
            GLib.source_remove(tick)

    def stop(self, receiver):
        stopped = []
        receiver.stop(lambda: stopped.append(True))
        self.wait("the receiver to stop", lambda: stopped, seconds=15)

    def test_events_problems_and_replies(self):
        receiver = self.start("normal")
        self.wait("a snapshot", lambda: receiver.snapshot is not None)
        self.assertEqual(receiver.hello["version"], "2026.12.22-dev")
        self.assertEqual(self.kinds[:4], ["state", "hello", "settings", "snapshot"])
        self.assertEqual(receiver.problems["discord"].summary, "Discord isn’t running")
        self.assertIsNone(receiver.problems["receiver"])

        replies = []
        receiver.request("newKey", None, replies.append)
        receiver.request("uptimeSummary", None, replies.append)
        receiver.request("enableFunnel", None, replies.append)
        self.wait("three replies", lambda: len(replies) == 3)
        self.assertTrue(replies[0]["ok"])
        self.assertEqual(receiver.settings["key"], "nmlkjihgfedcba9876543210-yek-tset")
        self.assertEqual(replies[1]["text"], "no check-ins")
        self.assertFalse(replies[2]["ok"])
        self.assertEqual(replies[2]["output"], "Tailscale isn’t signed in.")

    def test_a_request_with_no_receiver_fails(self):
        receiver = receiver_module.Receiver([])
        replies = []
        receiver.request("newKey", None, replies.append)
        self.wait("the failure", lambda: replies)
        self.assertEqual(replies[0], {"ok": False, "error": "Issun’s receiver isn’t running."})

    def test_lines_wait_for_the_receiver(self):
        receiver = receiver_module.Receiver([])
        receiver.log("[ui] a line before the receiver ran")
        self.assertEqual(receiver._pending, ["[ui] a line before the receiver ran"])

    def test_another_copy_is_running(self):
        receiver = self.start("already")
        self.wait("the receiver to end", lambda: receiver.problem is not None)
        self.assertEqual(receiver.problem.summary, "Another copy of Issun is running")
        self.assertEqual(receiver.problem.action, "none")
        self.assertEqual(receiver._restarts, 0)

    def test_a_receiver_that_stops_is_started_again(self):
        receiver = self.start("crash")
        self.wait("the receiver to end", lambda: receiver.problem is not None)
        self.assertEqual(receiver.problem.summary, "Issun’s receiver stopped, starting it again")
        self.assertEqual(receiver._restarts, 1)
        hellos = self.kinds.count("hello")
        self.wait("the second start", lambda: self.kinds.count("hello") > hellos, seconds=5)

    def test_a_new_sandbox_starts_at_once(self):
        # Each reading of the clock is 20 s after the last, so the receiver ran long
        # enough for exit 75 to mean a new sandbox, not a failure.
        clock = itertools.count(0, 20)
        patcher = mock.patch.object(receiver_module, "time", types.SimpleNamespace(monotonic=lambda: next(clock)))
        patcher.start()
        self.addCleanup(patcher.stop)
        script = "import sys; print('{\"event\": \"hello\", \"version\": \"x\", \"commit\": \"x\"}', flush=True); sys.exit(75)"
        with mock.patch.object(receiver_module, "command", lambda arguments: [sys.executable, "-I", "-c", script]):
            receiver = receiver_module.Receiver([])
            starts = []
            receiver.listen(lambda kind: starts.append(kind) if kind == "hello" else None)
            receiver.start()
            self.wait("a start in a new sandbox", lambda: len(starts) >= 2)
            self.assertIsNone(receiver.problem)
            self.assertEqual(receiver._restarts, 0)
            receiver._stopping = True

    def test_a_receiver_that_wont_stop_gets_sigterm(self):
        receiver = self.start("linger")
        self.wait("a snapshot", lambda: receiver.snapshot is not None)
        with mock.patch.object(receiver_module, "STOP_TIMEOUT", 1):
            started = time.perf_counter()
            self.stop(receiver)
        self.assertLess(time.perf_counter() - started, 5)
        self.assertFalse(receiver.running)


if __name__ == "__main__":
    unittest.main()
