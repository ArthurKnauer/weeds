#!/usr/bin/env python3
"""Turns a photographed plant texture set (Textures.com "Weeds" style: one
image per map, several plants side by side, standing on their roots) into
the strip atlas used by shaders/grass_cards.gdshader for the flower cards.

Each plant is found as a run of columns with visible alpha, cropped tightly
(its stem bottom becomes the strip's root line), and the strips are stacked
into one atlas (tools/card_atlas.py). All maps share that layout; colour
under transparent pixels is bled from the nearest visible pixels so mipmaps
do not darken or tint the edges.

Output (committed):
    <out>/<name>_strips.png    RGBA: albedo (sRGB) + alpha
    <out>/<name>_normal.png    RGB normal map of the card (x right, y up)
    <out>/<name>_material.png  RGBA: translucency (sRGB) + roughness
    <out>/<name>_strips.json   per-strip UV rect and aspect (GrassCardMesh.cs)

Usage (needs numpy, opencv-python, pillow):
    python3 tools/build_plant_cards.py ~/Documents/assets/Tansy --name tansy
"""
import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image

import card_atlas as bgc

ROOT = Path(__file__).resolve().parent.parent
MAPS = ("albedo", "alpha", "normal", "roughness", "translucency")
MIN_GAP = 4      # empty columns that separate two plants
MIN_WIDTH = 3    # narrower runs are specks, not plants


def plant_windows(alpha):
    """(y0, y1, x0, x1) search windows, one per plant: runs of columns with
    visible alpha, separated by at least MIN_GAP empty columns."""
    used = (alpha > bgc.ALPHA_FLOOR).any(axis=0)
    runs, start, gap = [], None, 0
    for x, on in enumerate(list(used) + [False] * MIN_GAP):
        if on:
            if start is None:
                start = x
            gap = 0
        elif start is not None:
            gap += 1
            if gap >= MIN_GAP:
                end = x - gap + 1
                if end - start >= MIN_WIDTH:
                    runs.append((start, end))
                start, gap = None, 0
    h = alpha.shape[0]
    return [(0, h, max(x0 - 1, 0), min(x1 + 1, alpha.shape[1])) for x0, x1 in runs]


def load_maps(folder):
    """Reads the maps of a texture set as float arrays in [0, 1]."""
    maps = {}
    for name in MAPS:
        path = next(Path(folder).glob(f"*_{name}.*"))
        image = Image.open(path)
        array = np.asarray(image.convert("L" if name in ("alpha", "roughness") else "RGB"), dtype=np.float32) / 255.0
        maps[name] = array
    return maps


def build(maps):
    """Returns ({output: float RGBA atlas}, strip metadata)."""
    alpha = maps["alpha"]
    windows = plant_windows(alpha)
    layers = {
        "strips": np.dstack([maps["albedo"], alpha]),
        "normal": np.dstack([maps["normal"], alpha]),
        "material": np.dstack([maps["translucency"], alpha]),
        "roughness": np.dstack([np.repeat(maps["roughness"][..., None], 3, axis=-1), alpha]),
    }
    crops = {key: [] for key in layers}
    for window in windows:
        y0, y1, x0, x1 = bgc.content_box(alpha, window)
        for key, layer in layers.items():
            crops[key].append(bgc.bleed_colors(layer[y0:y1, x0:x1]))

    atlases, meta = {}, None
    for key, strips in crops.items():
        atlases[key], meta = bgc.pack(strips)
    material = atlases["material"].copy()
    material[..., 3] = atlases["roughness"][..., 0]
    return {
        "strips": atlases["strips"],
        "normal": atlases["normal"][..., :3],
        "material": material,
    }, meta


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("folder", type=Path, help="texture set folder (*_albedo, *_alpha, *_normal, ...)")
    parser.add_argument("--name", default="tansy")
    parser.add_argument("--out", type=Path, help="default: assets/<name>_cards")
    args = parser.parse_args()
    out = args.out or ROOT / "assets" / f"{args.name}_cards"

    atlases, meta = build(load_maps(args.folder))
    out.mkdir(parents=True, exist_ok=True)
    for key, atlas in atlases.items():
        Image.fromarray(np.round(np.clip(atlas, 0.0, 1.0) * 255).astype(np.uint8)).save(out / f"{args.name}_{key}.png")
    (out / f"{args.name}_strips.json").write_text(json.dumps({"strips": meta}, indent=1))
    shape = atlases["strips"].shape
    print(f"{len(meta)} plants -> {out}/{args.name}_*.png ({shape[1]}x{shape[0]})")


if __name__ == "__main__":
    main()
