#!/usr/bin/env python3
"""Grows one recursive cumulus and stores it as a 3D signed distance field (step 2.2 of docs/clouds-realism-todo.md).

A few large plumes stand on a flat base. Each later generation grows on the surface the earlier ones left: a child's place is a
point on its parent, its size a fraction of the parent's, its direction the parent's outward normal turned a little upwards.
Children of the same parent also share the parent's vigour (how far they swell). They are joined by a union that blends only over a
small part of the child's own size, so the creases between them stay.

    python3 tools/build_cumulus.py --out <scratch>/cumulus.sdf          # 4 m voxels
    python3 tools/build_cumulus.py --voxel 2.5 --out <scratch>/cumulus.sdf

The file: the HEADER struct, then one byte per voxel, x fastest, then y (up), then z. Byte 0 is BAND metres inside the cloud, 255 is
BAND metres outside. scripts/CloudPrototype.cs reads it; tools/render_cumulus.py draws it without the game.
"""
import argparse
import ctypes
import hashlib
import os
import struct
import subprocess
import tempfile
import time
from pathlib import Path

import numpy as np

SEED = 1
EXTENT = (2784.0, 1968.0, 2304.0)  # metres: x, y (up), z
BASE = 60.0             # height of the flat base in the volume
MARGIN = 220.0          # metres kept free between a tower's heads and the sides of the volume, for what grows on them
BAND = 24.0             # metres; the distance is stored up to here on either side
FAR = 1000.0            # metres; the distance where no plume is near
MAGIC = b"CUM1"
HEADER = struct.Struct("<4s3i2f")  # magic, nx, ny, nz, voxel, band

# Generation 0: towers, each a leaning stack of heads. (x, z from the middle, top above the base, radius at the foot)
# They stand apart, so gaps stay between them above the low ones around.
TOWERS = (
    (60, -20, 1640, 330), (-430, 60, 1240, 240), (500, 40, 1040, 230), (-800, -60, 700, 190), (850, 60, 620, 180),
    (150, 420, 860, 210), (-250, -430, 760, 200), (330, -450, 560, 180), (-420, 500, 480, 170), (520, 480, 420, 150),
    (-980, 120, 380, 140), (60, 740, 420, 150), (60, -740, 380, 140),
)
TOWER_NARROWS = 0.58            # a tower's thinnest head, over its foot
TOWER_SHIFT, TOWER_HEIGHTS = 45.0, (0.9, 1.1)  # how the seed varies them: metres sideways, factor on the top
TURRETS = 5                     # small side stacks that lean out of the highest towers
TURRET_RADIUS = (0.36, 0.52)    # of the tower's foot
LINKS, LINK_RADIUS = 2, 0.95    # low heads that join each tower to its nearest neighbours into one base; radius over the smaller foot
# Later generations: child radius as a fraction of the parent's (min, max); spacing between siblings in units of their mean
# radius; share of the places that stays bare; how far a head stands out of its parent in units of its radius; how open the place
# has to be (free distance in front over the distance looked at: 1 on a bulge, 0 in a narrow crease).
GENERATIONS = (
    dict(size=(0.38, 0.78), spacing=1.25, bare=0.08, swell=1.40, open=0.50),
    dict(size=(0.22, 0.62), spacing=1.10, bare=0.10, swell=0.95, open=0.60),
    dict(size=(0.20, 0.58), spacing=0.98, bare=0.05, swell=0.66, open=0.60),
    dict(size=(0.22, 0.60), spacing=0.92, bare=0.04, swell=0.52, open=0.55),
)
FINENESS = (0.65, 1.20)  # each plume's own factor on its children's sizes: some heads are finely curled, some coarse
MIN_RADIUS_VOXELS = 1.7  # smaller plumes can't be told from the grid
BLEND = (0.08, 0.34)     # the union's blend, in units of the child's radius: from head to head creases are sharp or shallow
FLATTEN = (0.66, 0.98)   # a head's height along its axis, over its width
STRETCH = (0.95, 1.40)   # its length sideways, over its width
WARP = ((700, 26), (260, 10), (110, 4.5), (48, 2.2))  # turbulence: wavelength and shift, metres
WARP_CELL = 10.0           # metres; the grid the turbulence is stored on
LUMPS = 0.15             # how far a single head departs from an ellipsoid
# Detail: 1 where the cloud is crisp and finely curled, 0 where it is smooth and soft. It varies in large patches, and is higher at the
# tops of the towers and on the outer sides than low down and in the middle.
PATCH = 620.0            # metres; wavelength of the patches
DETAIL = dict(middle=0.52, patches=0.38, top=0.85, outside=0.30)
DETAIL_NEEDED = (0.0, 0.10, 0.36, 0.48)  # by generation, from the first: where less, none grow. So groups end together.
SOFT_BLUR = 13.0         # metres; how far the surface is smoothed where the detail is 0
CRISP_BLUR = 0.10        # share of that smoothing where it is 1
CREASE_FILL = 0.70       # the same in creases: takes the sharpest line out of them and leaves the heads crisp
SOFT_EDGE = 0.36         # there the stored distance is this much smaller, so the density rises over a longer way
BASE_RAGGED = ((500, 14), (170, 11), (70, 10))  # the base's unevenness: wavelength and height, metres
BASE_RISE = (170.0, 40.0)  # metres; so far from its rim the base starts to rise, and by how much
WISPS = 9                # loose shreds near the sides
SCUDS = 9                # and at the rim of the base
WISP_SIZE = (70, 170)    # metres; half their length
WISP_EDGE = 0.085        # as SOFT_EDGE: thin, without a surface


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


class Plumes:
    """All plumes grown so far: centre, radius, axis, vigour, generation and parent (-1: none)."""

    def __init__(self):
        self.centre, self.radius, self.axis, self.vigour, self.generation, self.parent = [], [], [], [], [], []

    def add(self, centre, radius, axis, vigour, generation, parent):
        for store, value in zip((self.centre, self.radius, self.axis, self.vigour, self.generation, self.parent),
                                (centre, radius, axis, vigour, generation, parent)):
            store.append(value)
        return len(self.radius) - 1


def smooth_noise(shape, voxel, wavelength, rng):
    """Smooth noise of about unit size with this wavelength, over the volume (random values on a coarse grid, cubic between)."""
    cell = wavelength / 2
    grid = rng.normal(size=[int(n * voxel / cell) + 5 for n in shape]).astype(np.float32)
    for axis, n in enumerate(shape):
        t = (np.arange(n) + 0.5) * voxel / cell
        i = t.astype(int)
        f = (t - i).astype(np.float32).reshape([-1 if a == axis else 1 for a in range(3)])
        # B-spline weights: smooth and without overshoot.
        weights = ((1 - f)**3 / 6, (3 * f**3 - 6 * f**2 + 4) / 6, (-3 * f**3 + 3 * f**2 + 3 * f + 1) / 6, f**3 / 6)
        grid = sum(np.take(grid, i + k, axis) * w for k, w in enumerate(weights))
    return grid * 2.3


HEAD = np.dtype([("centre", "f4", 3), ("radius", "f4"), ("axis", "f4", 3), ("flat", "f4"), ("side", "f4", 3), ("stretch", "f4"),
                 ("wave", "f4", (3, 4)), ("blend", "f4"), ("lumps", "f4"), ("index", "i4"), ("lo", "i4", 3), ("hi", "i4", 3)])


def kernel():
    """tools/cumulus_kernel.c, compiled into the temporary folder when it changed."""
    source = Path(__file__).with_name("cumulus_kernel.c")
    name = f"cumulus_kernel_{hashlib.sha256(source.read_bytes()).hexdigest()[:16]}.so"
    folder = Path(tempfile.gettempdir()) / f"cumulus-{os.getuid()}"
    folder.mkdir(mode=0o700, exist_ok=True)
    if folder.stat().st_uid != os.getuid():
        raise PermissionError(f"{folder} belongs to someone else")
    if not (folder / name).exists():
        partial = folder / f"{name}.{os.getpid()}"
        subprocess.run(["cc", "-O3", "-march=native", "-ffast-math", "-fno-finite-math-only", "-fopenmp", "-shared", "-fPIC",
                        str(source), "-o", str(partial), "-lm"], check=True)
        partial.replace(folder / name)
    library = ctypes.CDLL(str(folder / name))
    library.surface.restype = ctypes.c_long
    return library


def pointer(array):
    return array.ctypes.data_as(ctypes.c_void_p)


def ints(*values):
    return (ctypes.c_int * len(values))(*values)


class Field:
    """The distance volume, indexed [z, y, x], and which plume owns each voxel. Heads are ellipsoids in a space bent by smooth
    turbulence (WARP), so in the cloud none is a ball."""

    def __init__(self, voxel, rng, extent=EXTENT):
        self.voxel = voxel
        self.shape = tuple(int(np.ceil(extent[a] / voxel / 8)) * 8 for a in (2, 1, 0))
        self.distance = np.full(self.shape, FAR, np.float32)
        self.owner = np.full(self.shape, -1, np.int32)
        shape = [int(n * voxel / WARP_CELL) + 1 for n in self.shape]
        self.warp = np.stack([sum(smooth_noise(shape, WARP_CELL, wavelength, rng) * amplitude for wavelength, amplitude in WARP)
                              for _ in range(3)]).astype(np.float32)
        self.warp_size = ints(*shape[::-1])
        self.detail = np.ones(shape, np.float32)
        self.size = ints(*self.shape[::-1])
        self.kernel = kernel()

    def join(self, heads, rng):
        """Joins heads (index, centre in bent space, radius, axis) to the cloud, in this order."""
        records = np.zeros(len(heads), HEAD)
        bend = sum(a for _, a in WARP) * 2
        for record, (index, centre, radius, axis) in zip(records, heads):
            stretch = rng.uniform(*STRETCH)
            reach = radius * (1 + 2 * LUMPS) * max(stretch, 1) + 1.6 * max(BAND, radius) + bend
            record["centre"], record["radius"], record["axis"], record["index"] = centre, radius, axis, index
            record["flat"], record["stretch"], record["lumps"] = rng.uniform(*FLATTEN), stretch, LUMPS
            record["side"] = unit(np.cross(axis, rng.normal(size=3)))
            record["blend"] = max(rng.uniform(*BLEND) * radius, 0.4 * self.voxel)
            for wave, frequency in zip(record["wave"], (1.7, 2.6, 3.7)):  # over the head's own directions, so they scale with it
                wave[:3], wave[3] = unit(rng.normal(size=3)) * frequency, rng.uniform(0, 6.28)
            record["lo"] = np.clip((centre - reach) / self.voxel, 0, self.shape[::-1])
            record["hi"] = np.clip((centre + reach) / self.voxel + 2, 0, self.shape[::-1])
        self.kernel.join(pointer(self.distance), pointer(self.owner), self.size, ctypes.c_float(self.voxel), ctypes.c_float(BAND),
                         pointer(records), len(records), pointer(self.warp), self.warp_size, ctypes.c_float(WARP_CELL))

    def at(self, point):
        """The distance at the voxels these points lie in."""
        i, j, k = np.clip((point / self.voxel).astype(int), 0, np.array(self.shape[::-1]) - 1).T
        return self.distance[k, j, i]

    def bent(self, point):
        """Where these points lie in the bent space the heads are placed in."""
        point = np.ascontiguousarray(point, np.float32)
        shift = np.empty_like(point)
        self.kernel.warp_points(pointer(self.warp), self.warp_size, ctypes.c_float(WARP_CELL), pointer(point), ctypes.c_long(len(point)), pointer(shift))
        return (point + shift).astype(np.float64)

    def plan_detail(self, rng):
        """Sets the detail from the towers as they stand: call it before anything grows on them."""
        nz, ny, nx = self.detail.shape
        step = np.arange(nx * ny * nz, dtype=np.int64)
        where = np.stack([step % nx, step // nx % ny, step // (nx * ny)], 1) + 0.5
        inside = (self.at(where * WARP_CELL) < 0).reshape(nz, ny, nx)
        height = (np.arange(ny) + 0.5) * WARP_CELL - BASE
        top = np.where(inside, height[None, :, None], 0).max(axis=1)
        for _ in range(12):  # carries each tower's height out over the place its plumes will take
            top = np.maximum(top, (np.roll(top, 1, 0) + np.roll(top, -1, 0) + np.roll(top, 1, 1) + np.roll(top, -1, 1)) / 4)
        z, x = np.nonzero(top > 200)
        out = np.hypot((np.arange(nx) - x.mean()) / (2 * x.std()), (np.arange(nz)[:, None] - z.mean()) / (2 * z.std()))
        level = np.clip(height[None, :, None] / np.maximum(top, 300)[:, None, :], 0, 1.1)
        value = DETAIL["middle"] + DETAIL["patches"] * smooth_noise((nz, ny, nx), WARP_CELL, PATCH, rng) \
            + DETAIL["top"] * (level - 0.6) + DETAIL["outside"] * (np.clip(out, 0, 1.2) - 0.6)[:, None, :]
        value = np.clip(value, 0, 1) * np.clip(height / 240, 0, 1)[None, :, None]
        self.detail = (value * value * (3 - 2 * value)).astype(np.float32)

    def detail_at(self, point):
        i, j, k = np.clip((point / WARP_CELL).astype(int), 0, np.array(self.detail.shape[::-1]) - 1).T
        return self.detail[k, j, i]

    def flatten_base(self, rng):
        """Cuts the cloud at its base: flat, a little ragged, rising towards the rim."""
        shape = (self.shape[0], 1, self.shape[2])
        waves = sum(smooth_noise(shape, self.voxel, wavelength, rng)[:, 0] * height for wavelength, height in BASE_RAGGED)
        low = int((BASE + 150) / self.voxel)
        under = (self.distance[:, :low] < 0).any(axis=1).astype(np.float32)
        reach, rise = BASE_RISE
        n = int(reach / self.voxel)
        for axis in (0, 1):  # how full the surroundings are: 1 well inside, a half at the rim
            for _ in range(2):
                c = np.cumsum(np.pad(under, [(n // 2 + 1, n // 2) if a == axis else (0, 0) for a in (0, 1)]), axis=axis)
                m = 2 * (n // 2) + 1
                under = (np.take(c, range(m, c.shape[axis]), axis) - np.take(c, range(c.shape[axis] - m), axis)) / m
        rim = np.clip(2 - 2 * under, 0, 1.5)
        waves = waves * (1 + rim) + rise * rim**2
        y = (np.arange(self.shape[1], dtype=np.float32) + 0.5) * self.voxel
        floor = (BASE + waves)[:, None, :] - y[None, :, None]
        np.maximum(self.distance, floor.astype(np.float32), out=self.distance)

    def soften(self):
        """Smooths the surface and widens the density's edge where the detail is low."""
        self.kernel.soften(pointer(self.distance), self.size, ctypes.c_float(self.voxel), ctypes.c_float(3 * BAND), ctypes.c_float(SOFT_BLUR),
                           ctypes.c_float(CRISP_BLUR), ctypes.c_float(CREASE_FILL),
                           ctypes.c_float(SOFT_EDGE), pointer(self.detail), self.warp_size, ctypes.c_float(WARP_CELL))

    def add_wisp(self, centre, size, rng):
        """A loose shred: a flat, tattered patch of thin cloud."""
        reach = size * np.array([1.5, 1.0, 1.5])
        lo = np.clip((centre - reach) / self.voxel, 0, self.shape[::-1]).astype(int)
        hi = np.clip((centre + reach) / self.voxel, 0, self.shape[::-1]).astype(int)
        if (centre - reach).min() < 0 or (centre + reach > np.array(self.shape[::-1]) * self.voxel).any():
            return  # it would be cut off at the side of the volume
        x, y, z = ((np.arange(l, h) + 0.5) * self.voxel - c for l, h, c in zip(lo, hi, centre))
        z, y, x = np.meshgrid(z, y, x, indexing="ij")
        turn, tilt = rng.uniform(0, 6.28), rng.uniform(-0.6, 0.6)
        along, across = x * np.cos(turn) + z * np.sin(turn), z * np.cos(turn) - x * np.sin(turn)
        along, y = along * np.cos(tilt) + y * np.sin(tilt), y * np.cos(tilt) - along * np.sin(tilt)
        rough = sum(smooth_noise(x.shape, self.voxel, size * w, rng) * a for w, a in ((0.9, 0.36), (0.42, 0.30), (0.2, 0.20)))
        away = np.sqrt(along**2 + (across / 0.5)**2 + (y / 0.32)**2) / size
        shred = (away**2 - 0.4 + rough) * size * 0.4 * WISP_EDGE
        part = self.distance[tuple(slice(l, h) for l, h in zip(lo[::-1], hi[::-1]))]
        np.minimum(part, shred.astype(np.float32), out=part)

    def surface(self):
        """Points on the surface: positions, outward normals and owners."""
        room = self.distance.size // 8
        points, normals, owners = np.empty((room, 3), np.float32), np.empty((room, 3), np.float32), np.empty(room, np.int32)
        count = self.kernel.surface(pointer(self.distance), pointer(self.owner), self.size, ctypes.c_float(self.voxel), ctypes.c_long(room),
                                    pointer(points), pointer(normals), pointer(owners))
        assert count >= 0, "more surface than expected"
        return points[:count].astype(np.float64), normals[:count].astype(np.float64), owners[:count]


def space_out(points, radii, factor):
    """Which of these points to take, in their order, so that all keep factor times their mean radius apart."""
    points, radii = np.ascontiguousarray(points, np.float32), np.ascontiguousarray(radii, np.float32)
    taken = np.zeros(len(points), np.uint8)
    kernel().space_out(pointer(points), pointer(radii), ctypes.c_long(len(points)), ctypes.c_float(factor),
                       ctypes.c_float(max(radii.max(initial=1.0) * factor, 1.0)), pointer(taken))
    return taken.astype(bool)


def stack(plumes, heads, position, lean, radius, top, least, rng):
    """One head on the other, from here along the lean until the top (a height in the volume), narrowing to the least radius."""
    top = min(top, EXTENT[1] - MARGIN)
    while True:
        position[1] = min(position[1], top - radius * 0.8)
        for a in (0, 2):
            position[a] = np.clip(position[a], radius + MARGIN, EXTENT[a] - radius - MARGIN)
        axis = unit(np.array([lean[0], 1.0, lean[1]]) + rng.normal(size=3) * 0.15)
        i = plumes.add(position.copy(), radius, axis, rng.uniform(0.75, 1.15), 0, -1)
        heads.append((i, position.copy(), radius, axis))
        if position[1] >= top - radius * 0.8 - 1:
            break
        position += np.array([lean[0], 1.0, lean[1]]) * radius * rng.uniform(0.6, 0.95)
        position[[0, 2]] += rng.normal(size=2) * radius * 0.28
        radius = max(radius * rng.uniform(0.74, 1.02), least)


def grow_towers(field, plumes, rng):
    heads, towers = [], []
    for x, z, top, foot in TOWERS:
        shift = np.clip(rng.normal(size=2), -1.5, 1.5) * TOWER_SHIFT
        position = np.array([EXTENT[0] / 2 + x + shift[0], BASE + foot * 0.35, EXTENT[2] / 2 + z + shift[1]], float)
        first = len(heads)
        top *= rng.uniform(*TOWER_HEIGHTS)
        stack(plumes, heads, position, rng.normal(size=2) * 0.16, foot, BASE + top, TOWER_NARROWS * foot, rng)
        towers.append((top, foot, heads[first:]))
    towers.sort(key=lambda tower: -tower[0])
    for t in range(TURRETS):
        top, foot, own = towers[t % 4]
        _, root, radius, _ = own[int(len(own) * rng.uniform(0.25, 0.6))]
        turn = rng.uniform(0, 6.28)
        lean = np.array([np.cos(turn), np.sin(turn)]) * rng.uniform(0.6, 1.1)
        size = foot * rng.uniform(*TURRET_RADIUS)
        start = root + np.array([np.cos(turn), 0, np.sin(turn)]) * radius * 0.8
        stack(plumes, heads, start, lean, size, min(start[1] + size * rng.uniform(2.2, 3.6), BASE + 0.78 * top), 0.6 * size, rng)
    feet = [(own[0][1], foot) for _, foot, own in towers]
    for a, (place, foot) in enumerate(feet):
        nearest = sorted((np.linalg.norm(place - other), b) for b, (other, _) in enumerate(feet) if b != a)
        for _, b in nearest[:LINKS]:
            other, width = feet[b]
            radius = LINK_RADIUS * min(foot, width) * rng.uniform(0.85, 1.15)
            middle = place + (other - place) * rng.uniform(0.4, 0.6)
            middle[1] = BASE + 0.25 * radius
            i = plumes.add(middle, radius, np.array([0.0, 1.0, 0.0]), rng.uniform(0.75, 1.15), 0, -1)
            heads.append((i, middle, radius, np.array([0.0, 1.0, 0.0])))
    field.join(heads, rng)


def grow_children(field, plumes, generation, rng):
    """One generation: plumes on the outer sides of the cloud as it is, each sized after the plume it sits on."""
    how = GENERATIONS[generation - 1]
    point, normal, owner = field.surface()
    radii, vigours, generations = (np.array(v) for v in (plumes.radius, plumes.vigour, plumes.generation))
    height = point[:, 1] - BASE
    # Mostly upwards and outwards: few on undersides, none on the base.
    chance = np.clip(1.0 + 0.9 * normal[:, 1], 0.12, 1.0) * np.clip((height - 20.0) / 120.0, 0.0, 1.0)
    detail = field.detail_at(point)
    keep = (owner >= 0) & (rng.random(len(owner)) < chance) & (detail + rng.normal(size=len(owner)) * 0.05 > DETAIL_NEEDED[generation - 1])
    point, normal, owner = point[keep], normal[keep], owner[keep]
    parent_radius = radii[owner]
    # Sizes lean to the small end, the large ones get their place first.
    lo, hi = how["size"]
    fineness = rng.uniform(*FINENESS, len(radii))[owner]
    radius = parent_radius * fineness * (lo + (hi - lo) * rng.random(len(owner))**1.6)
    minimum = MIN_RADIUS_VOXELS * field.voxel
    room = np.minimum(point, np.array(EXTENT) - point)
    room[:, 1] = EXTENT[1] - point[:, 1]
    keep = (radius >= minimum) & (room.min(axis=1) > 2.2 * radius)  # none that would reach the side of the volume
    point, normal, owner, radius = point[keep], normal[keep], owner[keep], radius[keep]
    # Creases stay: nothing grows where the cloud itself is close in front.
    reach = np.minimum(1.2 * radius, FAR / 4)
    free = field.at(point + normal * reach[:, None]) / reach
    keep = rng.random(len(owner)) < np.clip((free - how["open"]) / 0.2, 0, 1)
    point, normal, owner, radius = point[keep], normal[keep], owner[keep], radius[keep]
    # No more candidates than can matter.
    few = rng.random(len(owner)) < np.minimum(1.0, 25 * field.voxel**2 / radius**2)
    point, normal, owner, radius = point[few], normal[few], owner[few], radius[few]
    order = np.argsort(-radius * rng.uniform(0.6, 1.0, len(radius)))
    accepted = order[space_out(point[order], radius[order], how["spacing"])]
    heads = []
    bent, detail = field.bent(point), field.detail_at(point)
    for c in accepted:
        if rng.random() < how["bare"]:
            continue
        r, o = radius[c], owner[c]
        axis = unit(normal[c] + np.array([0, 0.35, 0]) + rng.normal(size=3) * 0.2)
        vigour = np.clip(vigours[o] * rng.uniform(0.7, 1.3), 0.45, 1.3)
        centre = bent[c] + axis * r * (how["swell"] * vigour * rng.uniform(0.7, 1.3) * (0.6 + 0.4 * detail[c]) - 1.0)
        i = plumes.add(centre, r, axis, vigour, generation, int(o))
        heads.append((i, centre, r, axis))
    field.join(heads, rng)


def add_wisps(field, rng):
    """A few shreds just off the sides, some of them touching."""
    point, normal, _ = field.surface()
    height = point[:, 1] - BASE
    away = point[:, [0, 2]] - point[:, [0, 2]].mean(axis=0)
    out = (away * normal[:, [0, 2]]).sum(axis=1) / np.linalg.norm(away, axis=1).max()  # large on what sticks out sideways
    side = np.flatnonzero((np.abs(normal[:, 1]) < 0.4) & (height > 200) & (height < 1100) & (out > 0.35))
    rim = np.flatnonzero((np.abs(normal[:, 1]) < 0.7) & (height < 150) & (out > 0.2))
    for c in np.concatenate([rng.choice(side, WISPS), rng.choice(rim, SCUDS)]):
        size = rng.uniform(*WISP_SIZE)
        field.add_wisp(point[c] + normal[c] * size * rng.uniform(0.0, 1.1), size, rng)


def build(voxel, seed=SEED, generations=len(GENERATIONS), log=print):
    start = time.time()
    rng = np.random.default_rng(seed)
    field, plumes = Field(voxel, rng), Plumes()
    grow_towers(field, plumes, rng)
    field.plan_detail(rng)
    log(f"generation 0: {len(plumes.radius)} plumes, field {field.shape[::-1]}")
    for g in range(1, generations + 1):
        grow_children(field, plumes, g, rng)
        r = np.array(plumes.radius)[np.array(plumes.generation) == g]
        if len(r):
            log(f"generation {g}: {len(r)} plumes, radius {np.percentile(r, 10):.0f} to {np.percentile(r, 90):.0f} m, {time.time() - start:.0f} s")
    field.flatten_base(rng)
    field.soften()
    add_wisps(field, rng)
    d = field.distance
    if min(d[0].min(), d[-1].min(), d[:, -1].min(), d[:, :, 0].min(), d[:, :, -1].min()) <= 0:
        log("WARNING: the cloud reaches the side of its volume and is cut off there: move or shrink TOWERS")
    return field, plumes


def encode(distance):
    return np.clip(np.round((distance / BAND * 0.5 + 0.5) * 255), 0, 255).astype(np.uint8)


def decode(data):
    return (data.astype(np.float32) / 255 * 2 - 1) * BAND


def save(path, field):
    nz, ny, nx = field.shape
    with open(path, "wb") as f:
        f.write(HEADER.pack(MAGIC, nx, ny, nz, field.voxel, BAND))
        for part in field.distance:
            f.write(encode(part).tobytes())


def load(path):
    """The bytes [z, y, x] and the voxel size."""
    with open(path, "rb") as f:
        magic, nx, ny, nz, voxel, band = HEADER.unpack(f.read(HEADER.size))
        assert magic == MAGIC and band == BAND, "not a volume of this version"
        return np.frombuffer(f.read(), np.uint8).reshape(nz, ny, nx), voxel


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", required=True)
    parser.add_argument("--voxel", type=float, default=4.0, help="metres")
    parser.add_argument("--seed", type=int, default=SEED)
    parser.add_argument("--generations", type=int, default=len(GENERATIONS), help="after the towers")
    args = parser.parse_args()
    field, _ = build(args.voxel, args.seed, args.generations)
    save(args.out, field)
    print(f"{args.out}: {field.distance.size / 2**20:.0f} MB")
