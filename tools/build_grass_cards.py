#!/usr/bin/env python3
"""Extracts grass strips from a sprite sheet into the atlas used by
shaders/grass_cards.gdshader (the alpha-card side of the blades-vs-cards
comparison).

The two long strips at the top right of grasses.png are cropped tightly,
the colour under transparent pixels is replaced by the nearest visible
colour (the sheet has white there, which would bleed into blade edges once
mipmaps average it in), and the strips are stacked into one atlas.

Output (committed):
    assets/grass_cards/grass_strips.png   RGBA atlas
    assets/grass_cards/grass_strips.json  per-strip UV rect and aspect,
                                          read by GrassCardMesh.cs

Usage (needs numpy, opencv-python, pillow):
    python3 tools/build_grass_cards.py [grasses.png]
"""
import argparse
import json
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent

# Search windows (y0, y1, x0, x1) in grasses.png. Each contains one strip; the
# left edges stay clear of the single tuft at the top left (which ends at x ~242).
STRIPS = [
    (30, 205, 300, 1024),
    (210, 385, 300, 1024),
]
ALPHA_FLOOR = 0.02  # alpha below this counts as empty when cropping
BLEED_ALPHA = 0.5   # pixels below this get their colour from visible neighbours
PAD = 4             # transparent border per strip so filtering never bleeds across


def content_box(alpha, window, pad=PAD):
    """Tight box (y0, y1, x0, x1) of visible pixels inside `window`, plus `pad`."""
    wy0, wy1, wx0, wx1 = window
    ys, xs = np.nonzero(alpha[wy0:wy1, wx0:wx1] > ALPHA_FLOOR)
    h, w = alpha.shape
    return (max(wy0 + ys.min() - pad, 0), min(wy0 + ys.max() + 1 + pad, h),
            max(wx0 + xs.min() - pad, 0), min(wx0 + xs.max() + 1 + pad, w))


def bleed_colors(rgba):
    """Replaces the colour of (nearly) transparent pixels with an average of the
    nearest visible ones, growing outward at doubling radii (push-pull style).
    Visible pixels and the alpha channel are left untouched."""
    out = rgba.copy()
    weight = (rgba[..., 3] >= BLEED_ALPHA).astype(np.float32)
    if weight.sum() == 0:
        return out
    colour = rgba[..., :3] * weight[..., None]
    filled = weight > 0
    radius = 1
    while not filled.all():
        k = 2 * radius + 1
        num = cv2.blur(colour, (k, k), borderType=cv2.BORDER_REFLECT)
        den = cv2.blur(weight, (k, k), borderType=cv2.BORDER_REFLECT)
        new = (den > 1e-6) & ~filled
        out[new, :3] = num[new] / den[new, None]
        filled |= new
        radius *= 2
    return out


def pack(strips):
    """Stacks strips vertically (left aligned). Returns (atlas, metadata) where
    each rect is x0, y0, x1, y1 in atlas UV; the rect's bottom is the root line."""
    width = max(s.shape[1] for s in strips)
    height = sum(s.shape[0] for s in strips)
    atlas = np.zeros((height, width, 4), np.float32)
    meta, y = [], 0
    for s in strips:
        h, w = s.shape[:2]
        atlas[y:y + h, :w] = s
        meta.append({"rect": [0.0, y / height, w / width, (y + h) / height], "aspect": w / h})
        y += h
    # Colour under the unused area must not bleed into strip edges either.
    return bleed_colors(atlas), meta


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("sheet", type=Path, nargs="?", default=ROOT / "grasses.png")
    parser.add_argument("--out", type=Path, default=ROOT / "assets" / "grass_cards")
    args = parser.parse_args()

    sheet = np.asarray(Image.open(args.sheet).convert("RGBA"), dtype=np.float32) / 255.0
    strips = []
    for window in STRIPS:
        y0, y1, x0, x1 = content_box(sheet[..., 3], window)
        strips.append(bleed_colors(sheet[y0:y1, x0:x1]))
        print(f"  strip {len(strips)}: {x1 - x0}x{y1 - y0} px from x {x0}..{x1}, y {y0}..{y1}")

    atlas, meta = pack(strips)
    args.out.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.round(atlas * 255).astype(np.uint8)).save(args.out / "grass_strips.png")
    (args.out / "grass_strips.json").write_text(json.dumps({"strips": meta}, indent=1))
    print(f"{len(strips)} strips -> {args.out / 'grass_strips.png'} ({atlas.shape[1]}x{atlas.shape[0]})")


if __name__ == "__main__":
    main()
