#!/usr/bin/env python3
"""Builds the photo-cloud sprite array used by shaders/sky.gdshader.

The source pack (Resource Boy cloud textures) stores each cloud as pure
white RGB with all information in alpha: the photo's luminance was keyed
into transparency. That fuses two things the sky needs separately, so each
sprite is split into
    R = opacity   how much of the sky behind the cloud is hidden
    G = coverage  the original alpha, i.e. opacity * brightness
The shader recovers brightness as G / R after filtering. Both channels are
linear in the cloud's contribution, so mipmapping them is correct and no
edge dilation is needed.

Output (committed; the raw pack is not):
    assets/clouds/clouds.png   GRID_COLS x rows grid of LAYER_W x LAYER_H
                               slices, imported as a Texture2DArray
    assets/clouds/clouds.json  per-layer metadata read by CloudField.cs

Usage (needs numpy, opencv-python, pillow):
    python3 tools/build_clouds.py "/path/to/Resource Boy - Cloud Textures"
    python3 tools/build_clouds.py PACK --preview preview.jpg
"""
import argparse
import json
import math
import re
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

LAYER_W, LAYER_H = 1024, 512
PAD = 8  # transparent border so mip filtering never bleeds across the slice edge
GRID_COLS = 8

# Sprite kinds, each with its own opacity recovery:
#   gain        how strongly low alpha in the cloud body counts as shadow
#   depth_frac  distance from the edge (fraction of sprite size) at which a
#               pixel counts as fully "inside" the body
KINDS = {
    "horizon": {"gain": 3.0, "depth_frac": 0.02},  # side views with flat bases
    "puff": {"gain": 3.0, "depth_frac": 0.025},    # seen from below, placed higher
    "wisp": {"gain": 1.4, "depth_frac": 0.05},     # thin fragments, stay translucent
}

# Curated from the 100-sprite pack: (file number, kind).
CATALOG = [(i, "horizon") for i in (3, 8, 12, 13, 16, 28, 29, 30, 32, 44, 50,
                                     57, 60, 67, 68, 73, 75, 79, 84, 88, 89)]
CATALOG += [(i, "puff") for i in (11, 15, 26, 40, 55, 56, 58)]
CATALOG += [(i, "wisp") for i in (5, 37, 41, 61, 62, 63, 66, 70, 71, 74, 100)]

ALPHA_FLOOR = 0.02  # alpha below this is treated as empty sky when cropping


def grid_rows(n):
    return math.ceil(n / GRID_COLS)


def split_alpha(alpha, kind):
    """Returns (opacity, coverage) for a luminance-keyed alpha matte.

    Thin edges keep their alpha as opacity (bright, translucent). Deeper
    inside the cloud body, low alpha is reinterpreted as shadow on an
    opaque cloud, so opacity is boosted while coverage stays the alpha.
    """
    params = KINDS[kind]
    a = alpha.astype(np.float32)
    inside = (a > 0.08).astype(np.uint8)
    depth = cv2.distanceTransform(inside, cv2.DIST_L2, 5)
    reach = max(params["depth_frac"] * max(a.shape), 1.0)
    interior = np.clip(depth / reach, 0.0, 1.0)
    interior = interior * interior * (3.0 - 2.0 * interior)
    boosted = np.clip(a * params["gain"], 0.0, 1.0)
    opacity = a + (boosted - a) * interior
    if kind == "wisp":
        opacity = np.minimum(opacity, 0.9)
    return np.maximum(opacity, a), a


def content_box(alpha, margin=0.04):
    """Bounding box (y0, y1, x0, x1) of visible cloud plus a margin."""
    ys, xs = np.nonzero(alpha > ALPHA_FLOOR)
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    m = int(math.ceil(margin * max(y1 - y0, x1 - x0)))
    h, w = alpha.shape
    return max(y0 - m, 0), min(y1 + m, h), max(x0 - m, 0), min(x1 + m, w)


def fit_rect(w, h, layer_w, layer_h):
    """Largest aspect-preserving rect inside the padded layer, centred
    horizontally and resting on the bottom so bases share a reference."""
    scale = min((layer_w - 2 * PAD) / w, (layer_h - 2 * PAD) / h)
    nw, nh = max(int(round(w * scale)), 1), max(int(round(h * scale)), 1)
    x0 = (layer_w - nw) // 2
    y1 = layer_h - PAD
    return x0, y1 - nh, x0 + nw, y1


def base_line(opacity, mass=0.97):
    """Fraction of the sprite height where the cloud body ends: the row above
    which `mass` of the opacity lies. Faint fringes below do not count."""
    rows = opacity.sum(axis=1)
    cumulative = np.cumsum(rows) / max(rows.sum(), 1e-6)
    row = int(np.searchsorted(cumulative, mass))
    return (row + 1) / opacity.shape[0]


def load_alpha(path):
    image = np.asarray(Image.open(path).convert("RGBA"), dtype=np.float32) / 255.0
    rgb, alpha = image[..., :3], image[..., 3]
    visible = alpha > ALPHA_FLOOR
    if visible.any() and rgb[visible].min() < 0.98:
        # Coloured sprites would need their luminance folded into coverage.
        raise ValueError(f"{path.name}: expected white RGB with luminance in alpha")
    return alpha


def build_layer(alpha, kind):
    """Crops, scales and splits one sprite. Returns (layer, metadata)."""
    y0, y1, x0, x1 = content_box(alpha)
    crop = alpha[y0:y1, x0:x1]
    rx0, ry0, rx1, ry1 = fit_rect(crop.shape[1], crop.shape[0], LAYER_W, LAYER_H)
    small = cv2.resize(crop, (rx1 - rx0, ry1 - ry0), interpolation=cv2.INTER_AREA)
    opacity, coverage = split_alpha(np.clip(small, 0.0, 1.0), kind)

    layer = np.zeros((LAYER_H, LAYER_W, 3), np.float32)
    layer[ry0:ry1, rx0:rx1, 0] = opacity
    layer[ry0:ry1, rx0:rx1, 1] = coverage
    meta = {
        "kind": kind,
        "rect": [rx0 / LAYER_W, ry0 / LAYER_H, rx1 / LAYER_W, ry1 / LAYER_H],
        "base_v": (ry0 + base_line(opacity) * (ry1 - ry0)) / LAYER_H,
        "aspect": (rx1 - rx0) / (ry1 - ry0),
    }
    return layer, meta


def write_import_settings(png_path, cols, rows):
    """Makes Godot import the grid as a Texture2DArray. Existing settings
    (uid, tweaks made in the editor) are kept; only the slice grid is synced."""
    path = png_path.with_suffix(".png.import")
    if path.exists():
        text = path.read_text()
        text = re.sub(r"slices/horizontal=\d+", f"slices/horizontal={cols}", text)
        text = re.sub(r"slices/vertical=\d+", f"slices/vertical={rows}", text)
    else:
        text = (
            "[remap]\n\n"
            'importer="2d_array_texture"\n'
            'type="CompressedTexture2DArray"\n\n'
            "[params]\n\n"
            "compress/mode=2\n"           # VRAM compressed
            "compress/channel_pack=1\n"   # optimized: lets the RG data use BC5
            "mipmaps/generate=true\n"
            "mipmaps/limit=-1\n"
            f"slices/horizontal={cols}\n"
            f"slices/vertical={rows}\n"
        )
    path.write_text(text)


def preview(layers, metas, out_path):
    """Contact sheet: each sprite re-lit over a golden-hour gradient."""
    tiles = []
    for layer, meta in zip(layers, metas):
        op, cov = layer[..., 0:1], layer[..., 1:2]
        t = np.linspace(0, 1, LAYER_H)[:, None, None]
        sky = np.array([0.22, 0.35, 0.62]) * (1 - t) + np.array([0.95, 0.68, 0.45]) * t
        shade = cov / np.maximum(op, 1e-4)
        lit, shadow = np.array([1.15, 0.85, 0.6]), np.array([0.36, 0.33, 0.42])
        tile = sky * (1 - op) + op * (shadow + (lit - shadow) * shade)
        y = int(meta["base_v"] * LAYER_H)
        tile[max(y - 1, 0):y + 1] = [1, 0, 0]  # detected base line
        tiles.append(cv2.resize(np.clip(tile, 0, 1), (LAYER_W // 4, LAYER_H // 4)))
    while len(tiles) % GRID_COLS:
        tiles.append(np.zeros_like(tiles[0]))
    rows = [np.concatenate(tiles[i:i + GRID_COLS], 1) for i in range(0, len(tiles), GRID_COLS)]
    Image.fromarray((np.concatenate(rows, 0) * 255).astype(np.uint8)).save(out_path, quality=85)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("pack", type=Path, help="folder with the pack's NN.png files")
    parser.add_argument("--out", type=Path, default=Path(__file__).resolve().parent.parent / "assets" / "clouds")
    parser.add_argument("--preview", type=Path, help="also write a re-lit contact sheet")
    args = parser.parse_args()

    layers, metas = [], []
    for number, kind in CATALOG:
        layer, meta = build_layer(load_alpha(args.pack / f"{number:02d}.png"), kind)
        meta["source"] = number
        layers.append(layer)
        metas.append(meta)
        print(f"  {number:3d}  {kind:8s} aspect {meta['aspect']:.2f}  base {meta['base_v']:.3f}")

    rows = grid_rows(len(layers))
    grid = np.zeros((rows * LAYER_H, GRID_COLS * LAYER_W, 3), np.uint8)
    for i, layer in enumerate(layers):
        r, c = divmod(i, GRID_COLS)
        grid[r * LAYER_H:(r + 1) * LAYER_H, c * LAYER_W:(c + 1) * LAYER_W] = np.round(layer * 255)

    args.out.mkdir(parents=True, exist_ok=True)
    png_path = args.out / "clouds.png"
    write_import_settings(png_path, GRID_COLS, rows)  # before the PNG, so Godot never imports it as a 2D texture
    Image.fromarray(grid).save(png_path, optimize=True)
    (args.out / "clouds.json").write_text(json.dumps(
        {"layer_size": [LAYER_W, LAYER_H], "layers": metas}, indent=1))
    if args.preview:
        preview(layers, metas, args.preview)
    print(f"{len(layers)} layers -> {png_path} ({GRID_COLS}x{rows} grid)")


if __name__ == "__main__":
    main()
