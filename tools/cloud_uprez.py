"""Up-rez a coarse VDB cloud: the detail of tools/cloud_detail.py on a fine 3D grid, written as a VDB.

    python3 tools/cloud_uprez.py --vdb <coarse.vdb> --box x0,y0,z0,x1,y1,z1 --out <fine.vdb> \\
        [--voxel 20] [detail options, as tools/cloud_slice.py]

The output grid covers the box only, in the same VDB space (metres, Y up), so
tools/bake_cloud_cards.py bakes it with the same `--box`. Its density is the
displaced cloud (0..1) times the source density, at least `--fill`: the
source's thin outer layers would otherwise make the new puffs nearly
transparent. Slabs along x run in parallel processes.
"""

import argparse
import os
import sys
import time
import multiprocessing

import numpy as np
import openvdb

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cloud_detail  # noqa: E402

_src = None
_args = None


def parse_args():
    p = argparse.ArgumentParser()
    cloud_detail.add_args(p)
    p.add_argument("--out", required=True, help=".vdb")
    p.add_argument("--voxel", type=float, default=20, help="output voxel size (m)")
    p.add_argument("--fill", type=float, default=0.3, help="least density inside the displaced cloud")
    p.add_argument("--jobs", type=int, default=max(1, os.cpu_count() // 4),
                   help="worker processes (a quarter of the cores: the desktop stays usable)")
    return p.parse_args()


def _slab(xs):
    """Density on the grid's x slab `xs` (world x of the voxel centres)."""
    box, v = _src.box, _args.voxel
    ys = np.arange(box[1], box[4], v) + 0.5 * v
    zs = np.arange(box[2], box[5], v) + 0.5 * v
    gx, gy, gz = np.meshgrid(xs, ys, zs, indexing="ij")
    pts = np.stack([gx, gy, gz], -1).reshape(-1, 3)
    shape, evaluated = _src.cloud(_args, pts)
    density = shape * np.maximum(_src.density_at(pts), _args.fill)
    return density.reshape(gx.shape).astype(np.float32), np.array(evaluated + [0] * (_args.octaves - len(evaluated)))


def main():
    global _src, _args
    _args = a = parse_args()
    t0 = time.perf_counter()
    _src = cloud_detail.Source.read(a)
    box, v = _src.box, a.voxel
    xs = np.arange(box[0], box[3], v) + 0.5 * v
    slabs = np.array_split(xs, max(1, len(xs) // 4))
    with multiprocessing.get_context("fork").Pool(a.jobs) as pool:  # forked: the workers share _src
        parts = pool.map(_slab, slabs)
    dense = np.concatenate([d for d, _ in parts], 0)
    evaluated = sum(e for _, e in parts) / dense.size
    t1 = time.perf_counter()

    grid = openvdb.FloatGrid()
    grid.name = "density"
    grid.gridClass = openvdb.GridClass.FOG_VOLUME
    grid.copyFromArray(dense, ijk=(0, 0, 0), tolerance=1e-4)
    # Voxel (0, 0, 0)'s centre sits half a voxel inside the box's corner.
    m = [[v, 0, 0, 0], [0, v, 0, 0], [0, 0, v, 0],
         [box[0] + 0.5 * v, box[1] + 0.5 * v, box[2] + 0.5 * v, 1]]
    grid.transform = openvdb.createLinearTransform(m)
    grid.saveFloatAsHalf = True
    openvdb.write(a.out, grids=[grid])
    print(f"{dense.shape[0]}x{dense.shape[1]}x{dense.shape[2]} voxels at {v:g} m, "
          f"{grid.activeVoxelCount() / dense.size:.0%} active; octaves evaluated at "
          f"{', '.join(f'{e:.0%}' for e in evaluated)} of the voxels; detail {t1 - t0:.0f} s, "
          f"total {time.perf_counter() - t0:.0f} s -> {a.out}")


if __name__ == "__main__":
    main()
