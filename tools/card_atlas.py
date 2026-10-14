"""Shared helpers for building card strip atlases (tools/build_plant_cards.py):
tight cropping, colour bleeding under transparency and stacking strips into
an atlas whose metadata GrassCardMesh.cs reads.

Needs numpy and opencv-python.
"""
import cv2
import numpy as np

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
