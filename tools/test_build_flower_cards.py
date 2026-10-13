"""Tests for build_flower_cards. Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import numpy as np

import build_flower_cards as bfc


class FlowerAtlasTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.atlas, cls.meta = bfc.build()

    def strips(self):
        h, w = self.atlas.shape[:2]
        for m in self.meta:
            x0, y0, x1, y1 = m["rect"]
            yield self.atlas[int(round(y0 * h)):int(round(y1 * h)), int(round(x0 * w)):int(round(x1 * w))]

    def test_one_strip_per_group_with_the_card_aspect(self):
        self.assertEqual(len(self.meta), len(bfc.STRIPS))
        for m in self.meta:
            self.assertAlmostEqual(m["aspect"], bfc.STRIP_ASPECT, places=2)

    def test_deterministic(self):
        again, _ = bfc.build()
        np.testing.assert_array_equal(again, self.atlas)

    def test_stems_reach_the_root_line(self):
        # Cards are rooted on the strip's bottom edge: stems must touch it.
        for strip in self.strips():
            bottom = strip[-bfc.bgc.PAD:, :, 3]
            self.assertGreater((bottom > 0.5).sum(), 0)

    def test_heads_are_coloured_and_high(self):
        # Petals (not green) sit in the upper part of every strip.
        for strip in self.strips():
            rgb, alpha = strip[..., :3], strip[..., 3]
            not_green = (alpha > 0.5) & (rgb[..., 1] < np.maximum(rgb[..., 0], rgb[..., 2]) + 0.02)
            rows = np.nonzero(not_green.any(axis=1))[0]
            self.assertGreater(len(rows), 0)
            self.assertLess(rows.mean(), strip.shape[0] * 0.6)

    def test_mostly_transparent(self):
        # Sparse flowers: most of each card must be see-through grass.
        for strip in self.strips():
            self.assertLess((strip[..., 3] > 0.5).mean(), 0.25)


if __name__ == "__main__":
    unittest.main()
