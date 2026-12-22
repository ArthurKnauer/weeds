"""Tests for build_milky_way. Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import numpy as np

import build_milky_way as mw


class MilkyWayTool(unittest.TestCase):
    def test_star_discs_are_cut_at_their_place_across_the_seam(self):
        # Right ascension 180 is the map's left and right edge.
        keep = mw.outside_stars([(180.0, 0.0, 5.0), (90.0, 60.0, 5.0)], 1440, 720)
        ra, dec = mw.grid(1440, 720)
        rows, cols = np.where(~keep)
        d = mw.equatorial(ra[cols], dec[rows])
        nearest = np.maximum(d @ mw.equatorial(180.0, 0.0), d @ mw.equatorial(90.0, 60.0))
        self.assertGreater(len(rows), 4)
        self.assertTrue((nearest > np.cos(np.radians(0.3))).all())
        self.assertFalse(keep[360, 0] and keep[359, 0])
        self.assertFalse(keep[360, -1] and keep[359, -1])

    def test_blur_keeps_a_flat_sky_and_fills_holes(self):
        weight = np.ones((90, 180))
        weight[40:43, 60:63] = 0
        a = np.where(weight > 0, 7.0, 0.0)
        np.testing.assert_allclose(mw.blur(a, weight, 4.0), 7.0, rtol=1e-6)

    def test_encoding_keeps_brightness_over_the_floor(self):
        s10 = np.array([mw.FLOOR_S10, 100.0, 1000.0])
        back = (mw.encode(s10) / 255.0) ** 2 * mw.PEAK_S10 + mw.FLOOR_S10
        np.testing.assert_allclose(back, s10, rtol=0.02)

    def test_curve_rises(self):
        self.assertTrue((np.diff(mw.curve(np.geomspace(30, 10000, 200))) > 0).all())


if __name__ == "__main__":
    unittest.main()
