"""The window's own settings file (prefs.py), in a folder of the test's own."""

import json
import os
import tempfile
import unittest
from unittest import mock

from issun_gnome import prefs


class Settings(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        patcher = mock.patch.dict(os.environ, {"ISSUN_HOME": self.folder.name})
        patcher.start()
        self.addCleanup(patcher.stop)
        self.addCleanup(self.folder.cleanup)
        self.lines = []

    def test_no_file_gives_the_defaults(self):
        self.assertEqual(prefs.load(self.lines.append), prefs.DEFAULTS)
        self.assertEqual(self.lines, [])

    def test_what_is_saved_is_loaded(self):
        values = dict(prefs.DEFAULTS, startAtLogin=True)
        self.assertTrue(prefs.save(values, self.lines.append))
        self.assertEqual(prefs.load(self.lines.append)["startAtLogin"], True)
        self.assertIn("saved the window's settings", self.lines[0])
        self.assertFalse(os.path.exists(str(prefs.path()) + ".tmp"))

    def test_a_broken_file_is_logged_and_left(self):
        os.makedirs(prefs.folder(), exist_ok=True)
        prefs.path().write_text("{", encoding="utf-8")
        self.assertEqual(prefs.load(self.lines.append), prefs.DEFAULTS)
        self.assertIn("couldn't read", self.lines[0])

    def test_only_known_settings_of_the_right_kind(self):
        os.makedirs(prefs.folder(), exist_ok=True)
        prefs.path().write_text(json.dumps({"startAtLogin": "yes", "trayIcon": True, "other": 1}), encoding="utf-8")
        self.assertEqual(prefs.load(self.lines.append), {"startAtLogin": False, "trayIcon": True, "sourcesExpanded": None})


if __name__ == "__main__":
    unittest.main()
