"""Bake tileable alligator noise into a 3D texture for the volumetric clouds.

The same noise as the offline up-rez (`cloud_noise.alligator`), wrapped so it
tiles, written as a PNG of slices for Godot's 3D texture importer (one slice
per depth layer, `--grid` slices across, the rest down). Each channel holds an
independent seed: the shader takes octave i from channel i % 4, sampled at
2^i times the base frequency, so the octaves don't line up.

    python3 tools/cloud_alligator_texture.py --out assets/clouds/alligator_noise.png
"""

import argparse

import numpy as np
from PIL import Image

from cloud_noise import alligator


def bake(size, cells, seed=0):
    """(size, size, size, 4) uint8 noise, z-major; `cells` alligator cells per tile edge."""
    c = (np.arange(size, dtype=np.float32) + 0.5) * (cells / size)
    z, y, x = np.meshgrid(c, c, c, indexing="ij")
    p = np.stack([x, y, z], -1)
    out = np.empty((size, size, size, 4), np.uint8)
    for ch in range(4):
        n = alligator(p, seed + ch, period=cells)
        out[..., ch] = np.clip(np.round(n * 255.0), 0, 255).astype(np.uint8)
    return out


def atlas(vol, grid):
    """Slices side by side, `grid` across, for the importer's slices/horizontal and /vertical."""
    size = vol.shape[0]
    rows = -(-size // grid)
    img = np.zeros((rows * size, grid * size, 4), np.uint8)
    for k in range(size):
        r, col = divmod(k, grid)
        img[r * size:(r + 1) * size, col * size:(col + 1) * size] = vol[k]
    return img, rows


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--out", required=True)
    p.add_argument("--size", type=int, default=128, help="texels per tile edge")
    p.add_argument("--cells", type=int, default=8, help="alligator cells per tile edge")
    p.add_argument("--grid", type=int, default=16, help="slices per atlas row")
    p.add_argument("--seed", type=int, default=0)
    a = p.parse_args()
    img, rows = atlas(bake(a.size, a.cells, a.seed), a.grid)
    Image.fromarray(img, "RGBA").save(a.out)
    print(f"{a.out}: {a.size}^3, {a.cells} cells per tile; import as 3D texture with "
          f"slices/horizontal={a.grid} slices/vertical={rows}")


if __name__ == "__main__":
    main()
