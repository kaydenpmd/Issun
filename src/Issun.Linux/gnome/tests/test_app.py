"""The window's options (app.py). A picture must never start the real receiver, which
would bind the port, open Discord's socket and write settings (StartupOptions.cs)."""

import unittest

from issun_gnome import app


class Options(unittest.TestCase):
    def test_a_picture_is_always_of_the_demo(self):
        options = app.parse(["--screenshot", "issun.png", "--theme", "dark"])
        self.assertTrue(options.demo)
        self.assertEqual(app.receiver_arguments(options), ["--demo"])

    def test_the_demos_state_goes_to_the_receiver(self):
        options = app.parse(["--demo", "--demo-phase", "3", "--demo-tailscale", "2"])
        self.assertEqual(app.receiver_arguments(options), ["--demo", "--demo-phase", "3", "--demo-tailscale", "2"])

    def test_a_real_run_has_no_demo(self):
        for arguments in ([], ["--background"], ["--theme", "light"]):
            self.assertEqual(app.receiver_arguments(app.parse(arguments)), [], arguments)

    def test_unknown_options_are_refused(self):
        with self.assertRaises(SystemExit):
            app.parse(["--screen", "x.png"])


if __name__ == "__main__":
    unittest.main()
