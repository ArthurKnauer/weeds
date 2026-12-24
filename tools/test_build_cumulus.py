"""Tests for build_cumulus. Run from the project root:

    python3 -m unittest discover tools
"""
import tempfile
import unittest
from pathlib import Path
from unittest import mock

import numpy as np

import build_cumulus as bc

VOXEL = 12.0  # coarse: seconds instead of a minute, fewer generations fit


class Cumulus(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.messages = []
        cls.field, cls.plumes = bc.build(VOXEL, log=cls.messages.append)
        cls.radius, cls.generation, cls.parent = (np.array(v) for v in (cls.plumes.radius, cls.plumes.generation, cls.plumes.parent))

    def test_children_belong_to_an_earlier_smaller_step(self):
        for child in np.flatnonzero(self.generation > 0):
            parent = self.parent[child]
            self.assertLess(self.generation[parent], self.generation[child])
            lo, hi = bc.GENERATIONS[self.generation[child] - 1]["size"]
            ratio = self.radius[child] / self.radius[parent]
            self.assertGreaterEqual(ratio, lo * bc.FINENESS[0] * 0.999)
            self.assertLessEqual(ratio, hi * bc.FINENESS[1] * 1.001)

    def test_children_grow_on_their_parent(self):
        for child in np.flatnonzero(self.generation == 1):
            parent = self.parent[child]
            apart = np.linalg.norm(self.plumes.centre[child] - self.plumes.centre[parent])
            self.assertLess(apart, (self.radius[parent] * (1 + 2 * bc.LUMPS) * bc.STRETCH[1] + self.radius[child]) * 1.2)

    def test_same_seed_same_cloud(self):
        again, _ = bc.build(VOXEL, log=lambda _: None)
        self.assertTrue(np.array_equal(again.distance, self.field.distance))
        other, _ = bc.build(VOXEL, seed=bc.SEED + 1, generations=0, log=lambda _: None)
        self.assertFalse(np.array_equal(other.distance, self.field.distance))

    def test_flat_base_and_nothing_cut_off(self):
        inside = np.flatnonzero((self.field.distance < 0).any(axis=(0, 2)))
        self.assertAlmostEqual(inside[0] * VOXEL, bc.BASE, delta=60)
        self.assertFalse([m for m in self.messages if "WARNING" in m])

    def test_union_keeps_the_crease(self):
        """Two equal heads side by side: whole where they are, still a notch between them above."""
        rng = np.random.default_rng(1)
        field = bc.Field(4.0, rng, extent=(400.0, 200.0, 200.0))
        field.warp[:] = 0
        up = np.array([0.0, 1.0, 0.0])
        with mock.patch.multiple(bc, LUMPS=0.0, STRETCH=(1.0, 1.0), FLATTEN=(1.0, 1.0)):
            field.join([(0, np.array([140.0, 100.0, 100.0]), 60.0, up), (1, np.array([260.0, 100.0, 100.0]), 60.0, up)], rng)
        top = [np.max(np.flatnonzero(field.distance[25, :, int(x / 4)] < 0)) * 4 for x in (140, 200, 260)]
        self.assertGreater(min(top[0], top[2]), top[1] + 12)

    def softened(self, detail):
        """Two heads with a sharp crease between them, softened at this detail."""
        field = bc.Field(4.0, np.random.default_rng(1), extent=(400.0, 200.0, 200.0))
        z, y, x = np.meshgrid(*((np.arange(n) + 0.5) * 4 for n in field.shape), indexing="ij")
        field.distance = np.minimum(*(np.sqrt((x - c)**2 + (y - 100)**2 + (z - 100)**2) - 60 for c in (150, 250))).astype(np.float32)
        sharp = field.distance.copy()
        field.detail[:] = detail
        field.soften()
        return sharp, field.distance

    def test_soft_where_the_detail_is_low(self):
        crisp, soft = self.softened(1.0), self.softened(0.0)
        deep, side, crease = (25, 25, 37), (25, 25, 26), (25, 35, 50)
        self.assertLess(abs(crisp[1][side] - crisp[0][side]), 0.5)  # a crisp head stays where it is
        self.assertLess(soft[1][deep] / soft[0][deep], 0.5)         # the soft one's density rises over a longer way
        self.assertGreater(crisp[0][crease], 0)
        self.assertLess(crisp[1][crease], crisp[0][crease] - 1)      # creases fill in both

    def test_detail_is_highest_at_the_tops(self):
        detail = self.field.detail
        self.assertTrue(0 <= detail.min() and detail.max() <= 1)
        shape = tuple(int(n * VOXEL / bc.WARP_CELL) for n in self.field.shape)
        index = np.stack(np.meshgrid(*map(np.arange, shape), indexing="ij"), -1).reshape(-1, 3)
        point = (index[:, ::-1] + 0.5) * bc.WARP_CELL
        inside, height = self.field.at(point) < 0, point[:, 1] - bc.BASE
        value = self.field.detail_at(point)
        self.assertGreater(value[inside & (height > 1100)].mean(), value[inside & (height < 300)].mean() + 0.3)

    def test_no_seed_reaches_the_side(self):
        for seed in range(1, 7):
            messages = []
            bc.build(16.0, seed=seed, generations=2, log=messages.append)
            self.assertFalse([m for m in messages if "WARNING" in m], f"seed {seed}")

    def test_wisp_is_thin_and_never_cut_off(self):
        field = bc.Field(4.0, np.random.default_rng(1), extent=(400.0, 400.0, 400.0))
        field.add_wisp(np.array([60.0, 200, 200]), 100.0, np.random.default_rng(1))
        self.assertEqual(field.distance.min(), bc.FAR)
        field.add_wisp(np.array([200.0, 200, 200]), 100.0, np.random.default_rng(1))
        self.assertLess(field.distance.min(), 0)
        self.assertGreater(field.distance.min(), -8)  # never as dense as the cloud

    def test_spacing(self):
        points = np.array([[10, 10, 10], [14, 10, 10], [40, 10, 10]], float)
        self.assertEqual(bc.space_out(points, np.array([10.0, 10, 10]), 1.0).tolist(), [True, False, True])

    def test_file_round_trip(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "c.sdf"
            bc.save(path, self.field)
            data, voxel = bc.load(path)
        self.assertEqual((voxel, data.shape), (VOXEL, self.field.shape))
        near = np.abs(self.field.distance) < bc.BAND
        self.assertLess(np.abs(bc.decode(data)[near] - self.field.distance[near]).max(), 0.1)


class AgreesWithTheGame(unittest.TestCase):
    def test_band_and_base(self):
        root = Path(__file__).parent.parent
        shader = (root / "addons/SunshineClouds3/Compute/SunshineClouds3Raymarch.glsl").read_text()
        self.assertIn(f"#define PROTOTYPE_BAND {bc.BAND:.1f}", shader)
        self.assertIn(f"#define PROTOTYPE_BASE {bc.BASE:.1f}", shader)
        self.assertIn(f"Band = {bc.BAND:.0f}f;", (root / "scripts/CloudPrototype.cs").read_text())


if __name__ == "__main__":
    unittest.main()
