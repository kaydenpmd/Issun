"""The QR code's modules (qr.py), from libqrencode, which the Flatpak's runtime has."""

import unittest

from issun_gnome import qr

PAYLOAD = '{"endpoint":"https://mypc.example-tailnet.ts.net/now-playing","key":"0123456789abcdefghijklmnopqrstuv"}'


class Modules(unittest.TestCase):
    def setUp(self):
        self.rows = qr.modules(PAYLOAD)

    def test_square_with_the_quiet_zone(self):
        size = len(self.rows)
        self.assertTrue(all(len(row) == size for row in self.rows))
        # Versions grow by 4 modules from 21, and the quiet zone adds 4 on each side.
        self.assertEqual((size - 2 * qr.QUIET_ZONE - 21) % 4, 0)
        self.assertFalse(any(self.rows[0]))
        self.assertFalse(any(row[0] for row in self.rows))

    def test_the_finder_pattern(self):
        q = qr.QUIET_ZONE
        self.assertTrue(all(self.rows[q][q:q + 7]))
        self.assertTrue(all(self.rows[q + 6][q:q + 7]))
        self.assertFalse(any(self.rows[q + 1][q + 1:q + 6]))
        self.assertTrue(all(self.rows[q + 2][q + 2:q + 5]))


class Runs(unittest.TestCase):
    def test_each_run_of_dark_modules(self):
        rows = [[False, True, True, False, True], [False] * 5, [True] * 5]
        self.assertEqual(qr.runs(rows), [(0, 1, 2), (0, 4, 1), (2, 0, 5)])

    def test_the_runs_cover_every_dark_module(self):
        rows = qr.modules(PAYLOAD)
        drawn = {(y, x + i) for y, x, length in qr.runs(rows) for i in range(length)}
        dark = {(y, x) for y, row in enumerate(rows) for x, module in enumerate(row) if module}
        self.assertEqual(drawn, dark)


if __name__ == "__main__":
    unittest.main()
