"""Quick look at cloud detail noise: one vertical slice through a VDB cloud.

    python3 tools/cloud_slice.py --vdb <file.vdb> --box x0,y0,z0,x1,y1,z1 --out slice.png

Takes well under a second, against minutes for a 3D up-rez plus a Cycles bake.
The slice is the plane z = box centre (VDB space, metres, Y up), i.e. the
card's plane in tools/bake_cloud_cards.py: x right, y up. Writes four panels
side by side: source density, smoothed distance to its surface, noise, and the
displaced cloud with the source surface in red. Cyan marks pieces floating
free of the largest piece within a thin 3D slab around the slice (`--slab`):
a piece that only looks detached in the slice, but touches the cloud just in
front or behind, stays white. The detail itself: tools/cloud_detail.py.
"""

import argparse
import os
import struct
import sys
import time
import zlib

import numpy as np
from scipy import ndimage

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cloud_detail  # noqa: E402


def parse_args():
    p = argparse.ArgumentParser()
    cloud_detail.add_args(p)
    p.add_argument("--out", required=True, help=".png")
    p.add_argument("--z", type=float, help="slice plane (m), default: box centre")
    p.add_argument("--pixel", type=float, default=20, help="slice resolution (m)")
    p.add_argument("--slab", type=float, default=0,
                   help="half thickness (m) of the 3D slab used to find floating pieces (cyan); 0: the slice only")
    return p.parse_args()


def write_png(path, img):
    """8-bit RGB PNG; `img` (h, w, 3) in [0, 1], row 0 at the top."""
    data = (np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8)
    h, w = data.shape[:2]
    raw = b"".join(b"\0" + data[r].tobytes() for r in range(h))

    def chunk(tag, body):
        return struct.pack(">I", len(body)) + tag + body + struct.pack(">I", zlib.crc32(tag + body))

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def main():
    a = parse_args()
    t0 = time.perf_counter()
    src = cloud_detail.Source.read(a)
    box = src.box
    t1 = time.perf_counter()

    z = a.z if a.z is not None else 0.5 * (box[2] + box[5])
    xs = np.arange(box[0], box[3], a.pixel) + 0.5 * a.pixel
    ys = np.arange(box[4], box[1], -a.pixel) - 0.5 * a.pixel  # row 0 at the top
    k = int(round(a.slab / a.pixel))
    zs = z + np.arange(-k, k + 1) * a.pixel  # a slab around the slice, to tell floating pieces
    gz, gy, gx = np.meshgrid(zs, ys, xs, indexing="ij")
    pts = np.stack([gx, gy, gz], -1)
    density = src.density_at(pts[k])
    t2 = time.perf_counter()
    dist, noise, depth = src.detail(a, pts)
    result = cloud_detail.shape(a, depth)
    t3 = time.perf_counter()
    # Pieces not connected to the largest one within the slab.
    labels, count = ndimage.label(result > 0.5)
    floating = np.zeros(result.shape, bool)
    if count > 1:
        sizes = ndimage.sum_labels(np.ones_like(result), labels, range(1, count + 1))
        floating = (labels > 0) & (labels != 1 + int(np.argmax(sizes)))
    t4 = time.perf_counter()

    def grey(img):
        return np.repeat(img[..., None], 3, -1)

    outline = grey(result[k])
    outline[floating[k]] *= np.array([0.2, 0.75, 1.0])  # cyan: floating free of the main cloud
    on = np.abs(dist[k]) < a.pixel
    outline[on] = outline[on] * 0.67 + np.array([1, 0.15, 0.1]) * 0.33  # see-through: the edge stays visible
    sep = np.ones((len(ys), 4, 3))
    panels = [grey(np.clip(density / (4 * a.surface), 0, 1)), sep, grey(np.clip(dist[k] / 600 + 0.5, 0, 1)),
              sep, grey(noise[k]), sep, outline]
    write_png(a.out, np.concatenate(panels, 1))
    print(f"{len(xs)}x{len(ys)}x{len(zs)} px at {a.pixel:g} m; read+distance {t1 - t0:.2f} s, "
          f"sampling {t2 - t1:.2f} s, detail {t3 - t2:.2f} s, islands {t4 - t3:.2f} s, "
          f"total {time.perf_counter() - t0:.2f} s; {count - 1 if count else 0} floating pieces in the slab -> {a.out}")

if __name__ == "__main__":
    main()
