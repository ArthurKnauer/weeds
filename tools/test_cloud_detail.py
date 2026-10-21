"""Tests for cloud_noise and cloud_detail. Run from the project root:

    python3 -m unittest discover tools
"""
import argparse
import unittest

import numpy as np

import cloud_detail
import cloud_noise


def args(**overrides):
    p = argparse.ArgumentParser()
    cloud_detail.add_args(p)
    a = p.parse_args(["--vdb", "unused", "--box", "-2000,-2000,-2000,2000,2000,2000"])
    for k, v in overrides.items():
        setattr(a, k, v)
    return a


def ball_source(a, radius=1200.0, voxel=100.0):
    """A soft ball of density 1 at the origin, on a coarse grid covering the box."""
    n = 41
    origin = np.full(3, -0.5 * (n - 1) * voxel)
    c = origin[0] + np.arange(n) * voxel
    x, y, z = np.meshgrid(c, c, c, indexing="ij")
    r = np.sqrt(x * x + y * y + z * z)
    density = np.clip((radius - r) / 300.0 + 0.5, 0, 1).astype(np.float32)
    return cloud_detail.Source(a, density, origin, voxel)


class NoiseTests(unittest.TestCase):
    def test_alligator_range(self):
        p = np.random.default_rng(0).random((20000, 3)) * 50
        n = cloud_noise.alligator(p)
        self.assertGreaterEqual(n.min(), 0.0)
        self.assertLess(n.max(), 1.0)
        self.assertGreater(n.max(), 0.5)  # the puffs reach well up

    def test_fbm_is_the_weighted_octaves(self):
        p = np.random.default_rng(1).random((500, 3)) * 3000
        fbm = cloud_noise.alligator_fbm(p, 800, octaves=4, gain=0.6, roundness=0.5, warp_amount=0.3, seed=2)
        weights = cloud_noise.octave_weights(4, 0.6)
        self.assertAlmostEqual(weights.sum(), 1.0)
        total = sum(w * cloud_noise.alligator_octave(p, i, 800, roundness=0.5, warp_amount=0.3, seed=2)
                    for i, w in enumerate(weights))
        np.testing.assert_allclose(fbm, total, atol=1e-6)


class CullingTests(unittest.TestCase):
    """`Source.cloud` skips points whose result the octaves left cannot change: same result as `detail`."""

    def check(self, **overrides):
        a = args(cell=1000, octaves=4, relief=600, gain=0.55, **overrides)
        src = ball_source(a)
        pts = (np.random.default_rng(3).random((40000, 3)) - 0.5) * 3800
        _, _, full = src.detail(a, pts)
        culled, evaluated = src.cloud(a, pts)
        np.testing.assert_allclose(culled, full, atol=1e-6)  # float32 against float64 rounding
        return full, evaluated

    def test_same_as_all_octaves_everywhere(self):
        full, evaluated = self.check()
        self.assertTrue(0 < full.mean() < 1)  # the surface crosses the sample
        self.assertLess(evaluated[0], 40000)  # far inside and outside skipped
        self.assertTrue(all(b <= a for a, b in zip(evaluated, evaluated[1:])))  # the band narrows

    def test_points_all_settled_early(self):
        # Far outside and deep inside: no octave changes anything, the loop ends early.
        a = args(cell=1000, octaves=4, relief=600, gain=0.55)
        src = ball_source(a)
        pts = np.array([[1900.0, 1900.0, 1900.0], [0.0, 0.0, 0.0]])
        culled, evaluated = src.cloud(a, pts)
        np.testing.assert_array_equal(culled, [0.0, 1.0])
        self.assertEqual(evaluated, [])

    def test_same_with_inward_scale_and_down_relief(self):
        self.check(inward=0.5, down_relief=0.3, warp=0.3)


if __name__ == "__main__":
    unittest.main()
