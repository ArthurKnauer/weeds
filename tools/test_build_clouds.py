"""Tests for build_clouds. Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import numpy as np

import build_clouds as bc


def blob(h=200, w=400, interior=0.4):
    """Synthetic cumulus: an opaque ellipse whose shaded core has low alpha,
    like the luminance-keyed pack sprites."""
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    r = np.hypot((x - w / 2) / (w * 0.35), (y - h / 2) / (h * 0.35))
    a = np.clip((1.0 - r) * 8.0, 0.0, 1.0)  # soft edge, solid inside
    core = r < 0.5
    a[core] = interior  # shadowed interior, keyed out to low alpha
    return a


class SplitTests(unittest.TestCase):
    def test_coverage_channel_is_original_alpha(self):
        a = blob()
        opacity, coverage = bc.split_alpha(a, "puff")
        np.testing.assert_allclose(coverage, a, atol=1e-6)

    def test_opacity_never_below_alpha(self):
        a = blob()
        for kind in bc.KINDS:
            opacity, coverage = bc.split_alpha(a, kind)
            self.assertTrue(np.all(opacity >= coverage - 1e-6), kind)
            self.assertTrue(np.all(opacity <= 1.0), kind)

    def test_shadowed_interior_becomes_opaque(self):
        a = blob(interior=0.35)
        opacity, _ = bc.split_alpha(a, "horizon")
        h, w = a.shape
        self.assertGreater(opacity[h // 2, w // 2], 0.95)

    def test_no_halo_where_alpha_is_zero(self):
        a = blob()
        opacity, _ = bc.split_alpha(a, "horizon")
        self.assertEqual(float(opacity[a == 0].max()), 0.0)

    def test_wisps_stay_translucent(self):
        a = np.full((64, 64), 0.3, np.float32)
        opacity, _ = bc.split_alpha(a, "wisp")
        self.assertLess(float(opacity.max()), 0.6)


class LayoutTests(unittest.TestCase):
    def test_fit_preserves_aspect_and_stays_in_layer(self):
        for w, h in [(4000, 1000), (1000, 1000), (3000, 2000)]:
            rect = bc.fit_rect(w, h, bc.LAYER_W, bc.LAYER_H)
            x0, y0, x1, y1 = rect
            self.assertTrue(0 <= x0 < x1 <= bc.LAYER_W and 0 <= y0 < y1 <= bc.LAYER_H)
            self.assertAlmostEqual((x1 - x0) / (y1 - y0), w / h, delta=0.02 * w / h)

    def test_fit_sits_on_layer_bottom(self):
        _, _, _, y1 = bc.fit_rect(1000, 1000, bc.LAYER_W, bc.LAYER_H)
        self.assertEqual(y1, bc.LAYER_H - bc.PAD)

    def test_base_line_ignores_thin_trailing_wisps(self):
        op = np.zeros((100, 50), np.float32)
        op[10:70] = 1.0   # body
        op[70:100] = 0.01  # faint fringe hanging below
        self.assertAlmostEqual(bc.base_line(op), 70 / 100, delta=0.03)

    def test_crop_keeps_content_with_margin(self):
        a = np.zeros((100, 200), np.float32)
        a[40:60, 50:150] = 1.0
        y0, y1, x0, x1 = bc.content_box(a, margin=0.1)
        self.assertTrue(y0 < 40 and y1 > 60 and x0 < 50 and x1 > 150)
        self.assertTrue(y0 >= 0 and x0 >= 0 and y1 <= 100 and x1 <= 200)


class CatalogTests(unittest.TestCase):
    def test_ids_unique_and_kinds_known(self):
        ids = [i for i, _ in bc.CATALOG]
        self.assertEqual(len(ids), len(set(ids)))
        self.assertTrue(all(k in bc.KINDS for _, k in bc.CATALOG))

    def test_grid_holds_every_layer(self):
        self.assertGreaterEqual(bc.GRID_COLS * bc.grid_rows(len(bc.CATALOG)), len(bc.CATALOG))


if __name__ == "__main__":
    unittest.main()
