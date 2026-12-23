"""The GNOME window's words (text.py), with Python alone."""

import json
import unittest
from datetime import datetime

from issun_gnome import text

NOT_RUNNING = "Discord isn’t running. Open the Discord desktop app and Issun will connect by itself."


def snapshot(**fields):
    base = {
        "track": None,
        "artworkUrl": None,
        "lastCheckinAt": 0,
        "phoneSilent": False,
        "discord": {"state": "connected", "detail": None},
        "server": {"listening": True, "port": 48000, "error": None, "portUnavailable": False},
        "tailscale": None,
        "endpointUrl": None,
    }
    base.update(fields)
    return base


def tailscale(**fields):
    base = {"installed": True, "running": True, "dnsName": "mypc.example-tailnet.ts.net",
            "funnelOn": True, "funnelTargetsPort": True, "detail": None}
    base.update(fields)
    return base


class Summaries(unittest.TestCase):
    def test_first_sentence_without_its_period(self):
        self.assertEqual(text.summarize(NOT_RUNNING, "fallback"), "Discord isn’t running")

    def test_cut_at_a_colon(self):
        self.assertEqual(text.summarize("Discord refused the connection: no", "fallback"), "Discord refused the connection")

    def test_too_long_takes_the_fallback(self):
        self.assertEqual(text.summarize("x" * (text.SUMMARY_LIMIT + 1), "fallback"), "fallback")


class Discord(unittest.TestCase):
    def test_connected_has_no_problem(self):
        self.assertIsNone(text.discord_problem({"state": "connected"}, None))

    def test_a_detail_becomes_a_banner_with_details(self):
        problem = text.discord_problem({"state": "disconnected", "detail": NOT_RUNNING}, None)
        self.assertEqual(problem.summary, "Discord isn’t running")
        self.assertEqual(problem.text, NOT_RUNNING)
        self.assertEqual(problem.action, "details")

    def test_a_detail_with_nothing_more_has_no_button(self):
        problem = text.discord_problem({"state": "disconnected", "detail": "Lost the connection to Discord."}, None)
        self.assertEqual(problem.action, "none")

    def test_connecting_keeps_the_problem_on_show(self):
        showing = text.Problem("Discord isn’t running", NOT_RUNNING)
        self.assertIs(text.discord_problem({"state": "connecting"}, showing), showing)


class Receiver(unittest.TestCase):
    def test_listening_has_no_problem(self):
        self.assertIsNone(text.receiver_problem({"listening": True}, "/s.json"))

    def test_a_taken_port_says_how_to_change_it(self):
        server = {"listening": False, "port": 48000, "error": "Another program is using port 48000.", "portUnavailable": True}
        problem = text.receiver_problem(server, "/home/me/.var/app/io.github.kaydenpmd.Issun/config/issun/settings.json")
        self.assertEqual(problem.summary, "Another program is using port 48000")
        self.assertIn("change “port” in /home/me/", problem.text)
        self.assertEqual(problem.action, "details")


class Tailscale(unittest.TestCase):
    def test_funnel_on_issun_has_no_problem(self):
        self.assertIsNone(text.tailscale_problem(tailscale(), 48000))

    def test_before_the_first_answer_there_is_none(self):
        self.assertIsNone(text.tailscale_problem(None, 48000))

    def test_funnel_off_offers_to_turn_it_on(self):
        problem = text.tailscale_problem(tailscale(funnelOn=False, funnelTargetsPort=False), 48000)
        self.assertEqual(problem.summary, "Funnel is off")
        self.assertEqual(problem.action, "funnel")

    def test_a_detail_goes_in_the_dialog_first(self):
        detail = "Funnel sends only /x to Issun. Turning Funnel on from Issun fixes that."
        problem = text.tailscale_problem(tailscale(funnelTargetsPort=False, detail=detail), 48000)
        self.assertEqual(problem.summary, "Funnel isn’t set up for Issun")
        self.assertEqual(problem.text, detail)
        self.assertEqual(problem.action, "details")

    def test_no_tailscale_is_not_offered_funnel(self):
        problem = text.tailscale_problem(tailscale(installed=False, running=False, funnelOn=False), 48000)
        self.assertEqual(problem.summary, "Issun can’t find Tailscale")
        self.assertFalse(text.offer_funnel(tailscale(installed=False, running=False, funnelOn=False)))

    def test_a_temporary_funnel(self):
        problem = text.tailscale_problem(tailscale(detail="Funnel reaches Issun, but it was started in a terminal without --bg."), 48000)
        self.assertEqual(problem.summary, "Funnel is temporary")

    def test_every_summary_fits_a_banner(self):
        off = {"funnelOn": False, "funnelTargetsPort": False}
        for state in (tailscale(installed=False, running=False, **off), tailscale(running=False, **off),
                      tailscale(**off), tailscale(funnelTargetsPort=False), tailscale(detail="More.")):
            problem = text.tailscale_problem(state, 48000)
            self.assertLessEqual(len(problem.summary), text.SUMMARY_LIMIT)
            self.assertFalse(problem.summary.endswith("."))


class StatusLine(unittest.TestCase):
    def test_what_is_playing(self):
        line = text.status_line(snapshot(track={"title": "Don't Chart", "artist": "Cardi B"}))
        self.assertEqual(line, "Don't Chart · Cardi B")

    def test_before_the_receiver_answers(self):
        self.assertEqual(text.status_line(None), "Starting")

    def test_the_receivers_own_problem_comes_first(self):
        self.assertEqual(text.status_line(None, "Issun’s receiver stopped"), "Issun’s receiver stopped")

    def test_order(self):
        self.assertEqual(text.status_line(snapshot(server={"listening": False, "port": 48000})), "Not listening on port 48000")
        self.assertEqual(text.status_line(snapshot()), "Waiting for the first push")
        self.assertEqual(text.status_line(snapshot(lastCheckinAt=5, discord={"state": "disconnected"})), "Discord isn’t connected")
        self.assertEqual(text.status_line(snapshot(lastCheckinAt=5)), "Not playing")

    def test_a_quiet_source(self):
        quiet = snapshot(lastCheckinAt=datetime(2026, 12, 23, 10, 45).timestamp(), phoneSilent=True)
        later = datetime(2026, 12, 23, 21, 14)
        self.assertEqual(text.status_line(quiet, twelve_hour=True, now=later), "Source quiet since 10:45 AM")
        self.assertEqual(text.status_line(quiet, twelve_hour=False, now=later), "Source quiet since 10:45")
        self.assertEqual(text.status_line(quiet, twelve_hour=True, now=datetime(2026, 12, 24, 9, 0)),
                         "Source quiet since December 23, 10:45 AM")

    def test_clock(self):
        self.assertEqual(text.clock(datetime(2026, 12, 23, 0, 5), True), "12:05 AM")
        self.assertEqual(text.clock(datetime(2026, 12, 23, 12, 0), True), "12:00 PM")
        self.assertEqual(text.clock(datetime(2026, 12, 23, 21, 14), True), "9:14 PM")
        self.assertEqual(text.clock(datetime(2026, 12, 23, 9, 5), False), "09:05")

    def test_fewer_than_96_characters(self):
        line = text.status_line(snapshot(track={"title": "t" * 80, "artist": "a" * 80}))
        self.assertLess(len(line), 96)
        self.assertTrue(line.endswith("…"))


class Addresses(unittest.TestCase):
    def test_https_is_assumed(self):
        self.assertEqual(text.address("mypc.example-tailnet.ts.net"), "https://mypc.example-tailnet.ts.net")

    def test_a_pasted_endpoint_loses_its_path(self):
        self.assertEqual(text.address(" https://mypc.example-tailnet.ts.net/now-playing/ "), "https://mypc.example-tailnet.ts.net")

    def test_blank_is_none_at_all(self):
        self.assertEqual(text.address("  "), "")

    def test_what_cant_be_an_address(self):
        for typed in ("http://mypc.example-tailnet.ts.net", "localhost", "https://a.b/x?y=1", "a b.c"):
            self.assertIsNone(text.address(typed), typed)

    def test_the_codes_endpoint(self):
        own = "https://mypc.example-tailnet.ts.net/now-playing"
        self.assertEqual(text.code_endpoint("https://relay.example.com", own), "https://relay.example.com/now-playing")
        self.assertIsNone(text.code_endpoint("", own))
        self.assertEqual(text.code_endpoint(None, own), own)


class Payload(unittest.TestCase):
    def test_plain_json_with_the_endpoint_first(self):
        payload = text.payload("https://mypc.example-tailnet.ts.net/now-playing", "abc")
        self.assertEqual(payload, '{"endpoint":"https://mypc.example-tailnet.ts.net/now-playing","key":"abc"}')
        self.assertEqual(json.loads(payload)["key"], "abc")

    def test_no_endpoint_leaves_the_sources_own(self):
        self.assertEqual(text.payload(None, "abc"), '{"key":"abc"}')


class Problems(unittest.TestCase):
    def test_all_three(self):
        found = text.problems(snapshot(tailscale=tailscale(funnelOn=False, funnelTargetsPort=False)), {}, "/s.json")
        self.assertIsNone(found["discord"])
        self.assertIsNone(found["receiver"])
        self.assertEqual(found["tailscale"].summary, "Funnel is off")


if __name__ == "__main__":
    unittest.main()
