"""Tests for build_ground_textures. Run from the project root:

    python3 -m unittest discover tools
"""
import unittest

import numpy as np

import build_ground_textures as bgt


def seam_ratio(channel, axis):
    """Mean step across the wrap-around edge relative to the mean step between
    interior neighbours along the same axis: about 1 for a seamless tile."""
    c = channel.astype(np.float64)
    interior = np.abs(np.diff(c, axis=axis)).mean()
    first = np.take(c, 0, axis=axis)
    last = np.take(c, -1, axis=axis)
    return np.abs(first - last).mean() / interior


class GaussianFieldTests(unittest.TestCase):
    def test_unit_normal_distribution(self):
        field = bgt.gaussian_field(256, 0.6, np.random.default_rng(1))
        self.assertAlmostEqual(field.mean(), 0.0, delta=0.05)
        self.assertAlmostEqual(field.std(), 1.0, delta=0.02)
        kurtosis = (field ** 4).mean() / field.var() ** 2
        self.assertAlmostEqual(kurtosis, 3.0, delta=0.25)

    def test_tiles_seamlessly(self):
        field = bgt.gaussian_field(256, 0.6, np.random.default_rng(2))
        for axis in (0, 1):
            self.assertAlmostEqual(seam_ratio(field, axis), 1.0, delta=0.15)

    def test_smoothing_correlates_neighbours(self):
        # A texel is a feature of about one texel, not pure white noise, so
        # bilinear filtering has no grid-shaped dips in variance.
        field = bgt.gaussian_field(256, 0.6, np.random.default_rng(3))
        r = np.corrcoef(field.ravel(), np.roll(field, 1, axis=1).ravel())[0, 1]
        self.assertGreater(r, 0.4)
        far = np.corrcoef(field.ravel(), np.roll(field, 6, axis=1).ravel())[0, 1]
        self.assertLess(abs(far), 0.05)

    def test_encoding_round_trips(self):
        values = np.linspace(-3.9, 3.9, 101)
        decoded = bgt.decode_gaussian(bgt.encode_gaussian(values))
        np.testing.assert_allclose(decoded, values, atol=bgt.GAUSSIAN_RANGE / 255.0)


class MeadowNoiseTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.texture = bgt.build_meadow_noise()

    def test_four_independent_unit_gaussian_channels(self):
        self.assertEqual(self.texture.shape, (bgt.NOISE_SIZE, bgt.NOISE_SIZE, 4))
        self.assertEqual(self.texture.dtype, np.uint8)
        channels = [bgt.decode_gaussian(self.texture[..., i]) for i in range(4)]
        for c in channels:
            self.assertAlmostEqual(c.mean(), 0.0, delta=0.06)
            self.assertAlmostEqual(c.std(), 1.0, delta=0.05)
        r = np.corrcoef([c.ravel() for c in channels])
        self.assertLess(np.abs(r - np.eye(4)).max(), 0.05)

    def test_rarely_clipped(self):
        self.assertLess(((self.texture == 0) | (self.texture == 255)).mean(), 0.001)

    def test_deterministic(self):
        np.testing.assert_array_equal(bgt.build_meadow_noise(), self.texture)


class GroundDetailTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.detail, cls.normal = bgt.build_ground_detail()

    def test_shapes(self):
        size = bgt.DETAIL_SIZE
        self.assertEqual(self.detail.shape, (size, size, 4))
        self.assertEqual(self.normal.shape, (size, size, 3))
        self.assertEqual(self.detail.dtype, np.uint8)
        self.assertEqual(self.normal.dtype, np.uint8)

    def test_tiles_seamlessly(self):
        for c in range(4):
            for axis in (0, 1):
                self.assertLess(seam_ratio(self.detail[..., c], axis), 1.5, f"channel {c}, axis {axis}")
        for c in range(3):
            for axis in (0, 1):
                self.assertLess(seam_ratio(self.normal[..., c], axis), 1.5, f"normal {c}, axis {axis}")

    def test_brightness_averages_to_one_half(self):
        # The shader doubles R, so the ground keeps the palette's brightness on average.
        brightness = self.detail[..., 0] / 255.0
        self.assertAlmostEqual(brightness.mean(), 0.5, delta=0.03)
        self.assertGreater(brightness.std(), 0.08)

    def test_thatch_covers_part_of_the_ground(self):
        cover = (self.detail[..., 1] > 127).mean()
        self.assertGreater(cover, 0.3)
        self.assertLess(cover, 0.75)

    def test_moss_priority_spans_the_range(self):
        moss = self.detail[..., 2] / 255.0
        self.assertLess(np.percentile(moss, 5), 0.25)
        self.assertGreater(np.percentile(moss, 95), 0.75)

    def test_normals_are_unit_and_face_up(self):
        n = self.normal / 255.0 * 2.0 - 1.0
        length = np.linalg.norm(n, axis=-1)
        np.testing.assert_allclose(length, 1.0, atol=0.02)
        self.assertGreater(n[..., 2].min(), 0.2)

    def test_normals_lean_away_from_rising_height(self):
        # Normal map convention (shared with terrain.gdshader): x along image
        # columns (+u), y along image rows (+v), z up; n ~ (-dh/du, -dh/dv, k).
        h = self.detail[..., 3].astype(np.float64)
        n = self.normal / 255.0 * 2.0 - 1.0
        dhdu = np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)
        dhdv = np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)
        self.assertLess(np.corrcoef(dhdu.ravel(), n[..., 0].ravel())[0, 1], -0.7)
        self.assertLess(np.corrcoef(dhdv.ravel(), n[..., 1].ravel())[0, 1], -0.7)

    def test_deterministic(self):
        detail, normal = bgt.build_ground_detail()
        np.testing.assert_array_equal(detail, self.detail)
        np.testing.assert_array_equal(normal, self.normal)


class StrandTests(unittest.TestCase):
    def test_strand_wraps_across_the_edge(self):
        size = 64
        layers = bgt.empty_layers(size)
        # Starts near the right edge and runs off it: must reappear on the left.
        bgt.draw_strand(layers, [(60.0, 32.0), (66.0, 32.0), (72.0, 32.0)], 2.0, 0.6, 1.0)
        cover = layers["thatch"]
        self.assertGreater(cover[32, 61], 0.9)
        self.assertGreater(cover[32, 5], 0.9)
        self.assertLess(cover[32, 30], 0.01)
        self.assertLess(cover[20, 61], 0.01)


if __name__ == "__main__":
    unittest.main()
