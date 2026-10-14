"""Tests for build_plant_cards. Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import numpy as np

import build_plant_cards as bpc


def synthetic_maps():
    """Three 'plants' (vertical bars of different widths and heights, rooted
    near the bottom) on a 128 x 96 sheet, with distinct map colours."""
    h, w = 128, 96
    alpha = np.zeros((h, w), np.float32)
    for x0, x1, top in ((8, 20, 20), (40, 46, 50), (70, 88, 10)):
        alpha[top:110, x0:x1] = 1.0
    albedo = np.zeros((h, w, 3), np.float32)
    albedo[..., 1] = 0.5
    albedo[alpha == 0] = (0.0, 0.0, 1.0)  # background colour that must not bleed
    normal = np.full((h, w, 3), (0.5, 0.5, 1.0), np.float32)
    translucency = np.full((h, w, 3), (0.6, 0.7, 0.3), np.float32)
    roughness = np.full((h, w), 0.8, np.float32)
    return {"albedo": albedo, "alpha": alpha, "normal": normal, "roughness": roughness, "translucency": translucency}


class PlantCardTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.atlases, cls.meta = bpc.build(synthetic_maps())

    def strips(self, key):
        atlas = self.atlases[key]
        h, w = atlas.shape[:2]
        for m in self.meta:
            x0, y0, x1, y1 = m["rect"]
            yield atlas[int(round(y0 * h)):int(round(y1 * h)), int(round(x0 * w)):int(round(x1 * w))]

    def test_one_strip_per_plant(self):
        self.assertEqual(len(self.meta), 3)
        self.assertEqual(len(bpc.plant_windows(synthetic_maps()["alpha"])), 3)

    def test_plants_keep_their_proportions(self):
        # Bars of 12 x 90, 6 x 60 and 18 x 100 px, plus the crop padding.
        pad = bpc.bgc.PAD
        for m, (w, h) in zip(self.meta, ((12, 90), (6, 60), (18, 100))):
            self.assertAlmostEqual(m["aspect"], (w + 2 * pad) / (h + 2 * pad), places=3)

    def test_roots_on_the_bottom_edge(self):
        for strip in self.strips("strips"):
            self.assertGreater(strip[-bpc.bgc.PAD - 1, :, 3].max(), 0.5)

    def test_maps_share_the_layout(self):
        shapes = {a.shape[:2] for a in self.atlases.values()}
        self.assertEqual(len(shapes), 1)
        self.assertEqual(self.atlases["normal"].shape[2], 3)
        self.assertEqual(self.atlases["material"].shape[2], 4)

    def test_background_colour_does_not_bleed(self):
        # The blue sheet background is replaced by the plant's green.
        self.assertLess(self.atlases["strips"][..., 2].max(), 0.05)

    def test_material_packs_translucency_and_roughness(self):
        material = self.atlases["material"]
        np.testing.assert_allclose(material[..., :3].reshape(-1, 3).mean(axis=0), (0.6, 0.7, 0.3), atol=0.02)
        np.testing.assert_allclose(material[..., 3], 0.8, atol=0.02)


if __name__ == "__main__":
    unittest.main()
