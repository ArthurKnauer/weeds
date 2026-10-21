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
    def test_alligator_tiles_with_period(self):
        # The game's 3D texture wraps: the noise must repeat every `period` cells on each axis.
        p = np.random.default_rng(1).random((5000, 3)) * 8
        a = cloud_noise.alligator(p, seed=3, period=8)
        for axis in range(3):
            q = p.copy()
            q[:, axis] += 8
            np.testing.assert_allclose(cloud_noise.alligator(q, seed=3, period=8), a, atol=1e-5)  # float32 rounding of p + period
        q = p - 16
        np.testing.assert_allclose(cloud_noise.alligator(q, seed=3, period=8), a, atol=1e-5)  # float32 rounding of p + period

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
        _, _, depth = src.detail(a, pts)
        full = cloud_detail.density(a, depth, src.density_at(pts))
        culled_depth, evaluated = src.cloud(a, pts)
        culled = cloud_detail.density(a, culled_depth, src.density_at(pts))
        np.testing.assert_allclose(culled, full, atol=1e-5)  # float32 against float64 rounding
        return cloud_detail.shape(a, depth), evaluated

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
        np.testing.assert_array_equal(cloud_detail.shape(a, culled), [0.0, 1.0])
        self.assertEqual(evaluated, [])

    def test_same_with_inward_scale_and_down_relief(self):
        self.check(inward=0.5, down_relief=0.3, warp=0.3)

    def test_same_with_a_skin(self):
        # The skin reaches deeper than the edge: the culling must keep those points longer.
        _, evaluated = self.check(skin=3.0, skin_depth=80.0)
        _, plain = self.check()
        self.assertGreater(evaluated[-1], plain[-1])

    def test_same_with_a_fringe(self):
        # The fringe reaches further out than the edge: those points must be kept longer too.
        _, evaluated = self.check(skin=3.0, skin_depth=80.0, fringe=0.2, fringe_width=150.0)
        _, plain = self.check(skin=3.0, skin_depth=80.0)
        self.assertGreater(evaluated[-1], plain[-1])


class SkinTests(unittest.TestCase):
    """The density profile: a thin fringe outside the displaced surface, a dense skin under it, the
    interior left at the fill."""

    def test_profile(self):
        a = args(fill=0.3, skin=2.0, skin_depth=50.0, edge=40.0)
        depth = np.array([-100.0, 0.0, 20.0, 50.0 + 20.0, 400.0])
        d = cloud_detail.density(a, depth, np.full(5, 0.1))
        self.assertEqual(d[0], 0.0)  # outside
        self.assertAlmostEqual(d[1], 0.5 * 2.0, places=5)  # on the surface: half the edge ramp
        self.assertAlmostEqual(d[2], 2.0, places=5)  # through the edge: the full skin
        self.assertAlmostEqual(d[3], 2.0 / np.e, places=5)  # one skin depth further: 1/e
        self.assertAlmostEqual(d[4], 0.3, places=5)  # the interior: the fill
        self.assertAlmostEqual(cloud_detail.density(a, np.array([400.0]), np.array([0.9]))[0], 0.9, places=5)

    def test_fringe(self):
        a = args(fill=0.3, skin=4.0, skin_depth=50.0, edge=40.0, fringe=0.2, fringe_width=100.0)
        depth = np.array([-150.0, -100.0, -50.0, -20.0, 0.0, 20.0, 400.0])
        d = cloud_detail.density(a, depth, np.full(7, 0.1))
        self.assertEqual(d[0], 0.0)  # beyond the fringe
        self.assertAlmostEqual(d[1], 0.0, places=5)  # the fringe's outer end
        self.assertAlmostEqual(d[2], 0.1, places=5)  # halfway out: half the fringe
        self.assertAlmostEqual(d[3], 0.2 * 0.8, places=5)  # the edge ramp starts at 0: the fringe
        self.assertAlmostEqual(d[4], 0.5 * 4.0, places=5)  # the surface: as without a fringe
        self.assertAlmostEqual(d[5], 4.0, places=5)
        self.assertAlmostEqual(d[6], 0.3, places=5)  # the interior is untouched

    def test_no_skin_is_the_old_density(self):
        a = args(fill=0.3, skin=0.0, edge=40.0)
        depth = np.linspace(-50, 500, 50)
        src = np.linspace(0, 1, 50)
        np.testing.assert_allclose(cloud_detail.density(a, depth, src),
                                   cloud_detail.shape(a, depth) * np.maximum(src, 0.3), atol=1e-6)


if __name__ == "__main__":
    unittest.main()
