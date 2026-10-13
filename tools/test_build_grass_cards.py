"""Tests for build_grass_cards. Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import numpy as np

import build_grass_cards as bgc


class BleedTests(unittest.TestCase):
    def test_visible_pixels_untouched(self):
        rng = np.random.default_rng(1)
        rgba = rng.random((32, 32, 4)).astype(np.float32)
        out = bgc.bleed_colors(rgba)
        visible = rgba[..., 3] >= bgc.BLEED_ALPHA
        np.testing.assert_array_equal(out[visible], rgba[visible])

    def test_transparent_pixels_take_neighbour_colour(self):
        rgba = np.zeros((16, 16, 4), np.float32)
        rgba[..., :3] = 1.0  # garbage white under transparency, as in the source
        rgba[6:10, 6:10] = [0.1, 0.5, 0.05, 1.0]  # green blade
        out = bgc.bleed_colors(rgba)
        np.testing.assert_allclose(out[0, 0, :3], [0.1, 0.5, 0.05], atol=1e-4)
        np.testing.assert_array_equal(out[..., 3], rgba[..., 3])  # alpha unchanged


class CropTests(unittest.TestCase):
    def test_tight_box_with_padding(self):
        alpha = np.zeros((100, 200), np.float32)
        alpha[30:60, 50:150] = 1.0
        alpha[10:20, 0:20] = 1.0  # a neighbouring sprite outside the search window
        y0, y1, x0, x1 = bgc.content_box(alpha, (25, 70, 40, 200), pad=2)
        self.assertEqual((y0, y1, x0, x1), (28, 62, 48, 152))


class AtlasTests(unittest.TestCase):
    def test_rects_cover_strips_and_roots_sit_on_rect_bottom(self):
        strips = [np.ones((10, 40, 4), np.float32), np.ones((8, 30, 4), np.float32)]
        atlas, meta = bgc.pack(strips)
        h, w = atlas.shape[:2]
        for strip, m in zip(strips, meta):
            x0, y0, x1, y1 = m["rect"]
            self.assertAlmostEqual((x1 - x0) * w, strip.shape[1])
            self.assertAlmostEqual((y1 - y0) * h, strip.shape[0])
            self.assertAlmostEqual(m["aspect"], strip.shape[1] / strip.shape[0])
            px = atlas[int(y0 * h):int(y1 * h), int(x0 * w):int(x1 * w)]
            np.testing.assert_array_equal(px, strip)

    def test_source_boxes_do_not_overlap(self):
        boxes = [b for b in bgc.STRIPS]
        for i, a in enumerate(boxes):
            for b in boxes[i + 1:]:
                overlap_y = a[0] < b[1] and b[0] < a[1]
                overlap_x = a[2] < b[3] and b[2] < a[3]
                self.assertFalse(overlap_y and overlap_x)


if __name__ == "__main__":
    unittest.main()
