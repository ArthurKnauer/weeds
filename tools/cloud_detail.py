"""Cloud detail: displace a coarse VDB cloud's surface with alligator noise.

Shared by tools/cloud_slice.py (a quick 2D look) and tools/cloud_uprez.py
(the 3D grid for the bake), so both show the same cloud.

The detail is a displacement of the surface (pyroclastic, as in Cumulo): the
distance to the source's surface plus the noise height, minus the noise's mean
so the cloud keeps its size. The same as Nubis's value erosion of a distance
profile, but in metres. Surfaces facing down get `--down-relief` of it
(cumulus billows upwards and sideways, its underside is smoother), and inward
displacement is scaled by `--inward` (< 1 keeps thin necks from being cut).

The density (`density`) is the source's, at least `--fill`, under a dense
`--skin` that fades into the cloud over `--skin-depth`: real cumulus edges
have mean free paths of 10-30 m, the fill alone (0.3 × 0.02/m) ~170 m. The
skin sharpens the rims and darkens the creases; the interior keeps the fill.
Outside the surface a thin `--fringe` fades out over `--fringe-width`: in back
light the silver lining is where a sight line crosses about one mean free
path, so the skin alone makes it under a pixel wide at card distance.

`Source.cloud` evaluates the octaves coarse to fine and drops each point as
soon as the octaves left can no longer move the surface across it: only a
band around the surface, narrower with each octave, gets the fine octaves.
The result is the same as evaluating all octaves everywhere (`Source.detail`).
"""

import numpy as np
import openvdb
from scipy import ndimage

from cloud_noise import alligator_fbm, alligator_octave, octave_weights


def add_args(p):
    """The detail's parameters, on an argparse parser."""
    p.add_argument("--vdb", required=True)
    p.add_argument("--box", required=True, help="x0,y0,z0,x1,y1,z1 in VDB space (m)")
    p.add_argument("--surface", type=float, default=0.05, help="density at the cloud surface")
    p.add_argument("--smooth", type=float, default=160, help="blur of the distance field against voxel steps (m)")
    p.add_argument("--relief", type=float, default=600, help="displacement range of the noise (m)")
    p.add_argument("--edge", type=float, default=40, help="softness of the displaced surface (m)")
    p.add_argument("--cell", type=float, default=400, help="largest puff size (m)")
    p.add_argument("--octaves", type=int, default=3)
    p.add_argument("--gain", type=float, default=0.5)
    p.add_argument("--roundness", type=float, default=0.5, help="exponent per octave: < 1 rounds the puffs")
    p.add_argument("--warp", type=float, default=0.6, help="domain warp (cells): bends straight creases")
    p.add_argument("--down-relief", type=float, default=0.3, help="relief fraction on surfaces facing down")
    p.add_argument("--inward", type=float, default=1.0,
                   help="scale of the inward displacement: < 1 keeps thin necks from being cut")
    p.add_argument("--seed", type=int, default=0)
    p.add_argument("--fill", type=float, default=0.3, help="least density inside the displaced cloud")
    p.add_argument("--skin", type=float, default=0.0,
                   help="density just under the displaced surface (0: none, only the fill)")
    p.add_argument("--skin-depth", type=float, default=50,
                   help="the skin's density falls by 1/e every this many metres into the cloud")
    p.add_argument("--fringe", type=float, default=0.0,
                   help="density just outside the displaced surface (0: none), for a wider back-lit rim")
    p.add_argument("--fringe-width", type=float, default=150,
                   help="the fringe fades linearly to nothing this many metres outside the surface")


def shape(a, depth):
    """The displaced cloud (0..1) from the depth under its surface (m): a ramp `--edge` wide."""
    return np.clip(depth / a.edge + 0.5, 0, 1)


def fringe_reach(a):
    """Height (m) above the displaced surface beyond which the cloud is empty."""
    return max(0.5 * a.edge, a.fringe_width if a.fringe > 0 else 0.0)


def skin_reach(a):
    """Depth (m) below which the skin no longer adds anything: the depths that matter end there."""
    reach = 0.5 * a.edge
    if a.skin > a.fill:
        reach += a.skin_depth * np.log(a.skin / a.fill)
    return reach


def density(a, depth, source):
    """Grid density from the depth under the displaced surface (m) and the source density.

    The source's, at least the fill, under a skin that is full through the
    edge ramp and fades by 1/e every `--skin-depth` metres below it; outside,
    at least the fringe, fading from the surface to nothing `--fringe-width` out.
    """
    skin = a.skin * np.exp(-np.maximum(depth - 0.5 * a.edge, 0) / a.skin_depth)
    body = shape(a, depth) * np.maximum(np.maximum(source, a.fill), skin)
    if a.fringe <= 0:
        return body
    return np.maximum(body, a.fringe * np.clip(1 + depth / a.fringe_width, 0, 1))


def parse_box(text):
    return [float(v) for v in text.split(",")]


def read_box(path, box):
    """The density in the box (a little padded), plus the world position of its first voxel and the voxel size."""
    grid = openvdb.read(path, "density")
    xf = grid.transform
    voxel = xf.voxelSize()[0]
    lo = [i - 2 for i in xf.worldToIndexCellCentered(tuple(box[:3]))]
    hi = [i + 2 for i in xf.worldToIndexCellCentered(tuple(box[3:]))]
    arr = np.zeros([h - l + 1 for l, h in zip(lo, hi)], np.float32)
    grid.copyToArray(arr, ijk=tuple(lo))
    return arr, np.array(xf.indexToWorld(tuple(lo))), voxel


def signed_distance(density, surface, voxel, smooth, upsample=2):
    """Distance into the cloud (m, negative outside) from the `surface` iso-level, on a finer grid.

    Blurred by `smooth` (m): the source's voxels otherwise show as staircases.
    """
    fine = ndimage.zoom(density, upsample, order=3)
    inside = fine > surface
    step = voxel / upsample
    sd = ndimage.distance_transform_edt(inside) - ndimage.distance_transform_edt(~inside)
    return ndimage.gaussian_filter(sd * step, smooth / step), step


class Source:
    """The coarse cloud in the box and the fields derived from it."""

    def __init__(self, a, density, origin, voxel):
        """`density` from `read_box`: its first voxel at world position `origin`, `voxel` metres apart."""
        self.box = parse_box(a.box)
        self.density, self.origin, self.voxel = density, np.asarray(origin, float), voxel
        self.sd, self.step = signed_distance(self.density, a.surface, self.voxel, a.smooth)
        grads = np.gradient(self.sd)
        self.grad_y = -grads[1]  # up-component of the outward normal, unnormalised
        self.grad_len = np.sqrt(sum(g * g for g in grads))
        self.noise_mean = noise_mean(a, self.box)

    @classmethod
    def read(cls, a):
        """The source in `a.box` of `a.vdb`."""
        return cls(a, *read_box(a.vdb, parse_box(a.box)))

    def sample(self, field, spacing, pts):
        idx = (pts - self.origin) / spacing
        return ndimage.map_coordinates(field, idx.reshape(-1, 3).T, order=1).reshape(pts.shape[:-1])

    def density_at(self, pts):
        return self.sample(self.density, self.voxel, pts)

    def _relief(self, a, pts):
        """Displacement range (m) at `pts`: less on surfaces facing down."""
        up = self.sample(self.grad_y, self.step, pts) / np.maximum(self.sample(self.grad_len, self.step, pts), 1e-6)
        facing = np.clip(up * 0.5 + 0.5, 0, 1)
        facing = facing * facing * (3 - 2 * facing)
        return a.relief * (a.down_relief + (1 - a.down_relief) * facing)

    def _depth(self, a, dist, relief, noise):
        """Depth under the displaced surface (m) for a noise value, clipped to the range that matters
        for `shape` and `density`; increasing in the noise."""
        shift = relief * (noise - self.noise_mean)
        displaced = dist + np.where(shift < 0, a.inward * shift, shift)
        return np.clip(displaced, -fringe_reach(a), skin_reach(a))

    def detail(self, a, pts):
        """Distance to the source surface (m), noise, and the depth under the displaced surface (m) at
        `pts` (..., 3); `shape` and `density` turn the depth into the cloud.

        Evaluates every octave everywhere: for slices and as the reference of `cloud`.
        """
        dist = self.sample(self.sd, self.step, pts)
        noise = alligator_fbm(pts, a.cell, a.octaves, a.gain, roundness=a.roundness, warp_amount=a.warp, seed=a.seed)
        return dist, noise, self._depth(a, dist, self._relief(a, pts), noise)

    def cloud(self, a, pts):
        """The depth under the displaced surface at `pts` (n, 3), as `detail`, but only where the octaves
        still matter.

        Also returns the number of points each octave was evaluated at.

        The noise after octave k lies between the sum so far and that plus the
        weights of the octaves left (each octave is in [0, 1)); the cloud
        increases with the noise, so if both bounds give the same (clipped)
        depth, the point is done.
        """
        dist = self.sample(self.sd, self.step, pts)
        weights = octave_weights(a.octaves, a.gain)
        left = np.concatenate([np.cumsum(weights[::-1])[::-1][1:], [0.0]])  # weight still to come after each octave
        out = np.empty(len(pts), np.float32)
        evaluated = []
        idx = np.arange(len(pts))
        relief = self._relief(a, pts)
        noise = np.zeros(len(pts), np.float32)
        lo = self._depth(a, dist, relief, noise)
        hi = self._depth(a, dist, relief, noise + 1.0)
        for i, w in enumerate(weights):
            done = lo == hi
            out[idx[done]] = lo[done]
            keep = ~done
            idx, dist, relief, noise, lo = idx[keep], dist[keep], relief[keep], noise[keep], lo[keep]
            if not len(idx):
                break
            evaluated.append(len(idx))
            noise += w * alligator_octave(pts[idx], i, a.cell, roundness=a.roundness, warp_amount=a.warp, seed=a.seed)
            lo = self._depth(a, dist, relief, noise)
            hi = self._depth(a, dist, relief, noise + left[i]) if left[i] > 0 else lo
        out[idx] = lo
        return out, evaluated

def noise_mean(a, box, n=20000):
    """The noise's mean over fixed random points in the box: the same for a slice and the whole grid."""
    rng = np.random.default_rng(1)
    lo, hi = np.array(box[:3]), np.array(box[3:])
    pts = lo + rng.random((n, 3)) * (hi - lo)
    return float(alligator_fbm(pts, a.cell, a.octaves, a.gain, roundness=a.roundness, warp_amount=a.warp,
                               seed=a.seed).mean())
