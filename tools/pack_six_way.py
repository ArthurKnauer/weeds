"""Pack six-way cloud renders (tools/bake_cloud_cards.py) into two card textures.

    python3 tools/pack_six_way.py <bake dir> <out prefix>

Writes <prefix>_pos.png, <prefix>_neg.png and <prefix>.json. Layout (the
Unity VFX Graph six-way convention, card space: x right, y up, z towards the
viewer, so "back" is -z):

    pos: R = right (+x), G = top (+y),    B = back (-z),  A = alpha
    neg: R = left (-x),  G = bottom (-y), B = front (+z), A = alpha

Each lightmap channel is the cloud's premultiplied radiance with the sun
shining from that side, per unit sun irradiance, divided by the JSON's
`scale` and stored sRGB-encoded (sample it with `source_color`). Alpha is
1 - transmittance, linear. A shader blends the six by the sun direction in
card space, multiplies by `scale` and the sun colour, and composites
premultiplied: colour + background * (1 - alpha). The game reads this layout
in shaders/six_way.gdshaderinc (mirrored and checked against the JSON's
"positive" / "negative" lists by scripts/SixWayCard.cs): change all three
together.
"""

import json
import os
import sys

import numpy as np

POSITIVE = ("right", "top", "back")
NEGATIVE = ("left", "bottom", "front")
LIGHTS = POSITIVE + NEGATIVE


def linear_to_srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, 12.92 * x, 1.055 * np.power(x, 1 / 2.4) - 0.055)


def srgb_to_linear(x):
    return np.where(x <= 0.04045, x / 12.92, np.power((x + 0.055) / 1.055, 2.4))


def encode_srgb(x):
    return np.round(linear_to_srgb(x) * 255).astype(np.uint8)


def decode(tex, scale):
    """The lightmaps of a packed texture as linear radiance (for tests and previews)."""
    return srgb_to_linear(tex[..., :3] / 255.0) * scale


def pack(renders):
    """renders: light name -> (H, W, 4) float premultiplied RGBA. Returns (pos, neg, meta)."""
    grey = {n: renders[n][..., :3].mean(axis=-1) for n in LIGHTS}
    # Alpha does not depend on the light; average away the per-render noise.
    alpha = np.mean([renders[n][..., 3] for n in LIGHTS], axis=0)
    scale = float(max(g.max() for g in grey.values()))
    if scale <= 0:
        raise ValueError("all renders are black")
    textures = []
    for names in (POSITIVE, NEGATIVE):
        tex = np.empty(alpha.shape + (4,), np.uint8)
        for channel, name in enumerate(names):
            tex[..., channel] = encode_srgb(grey[name] / scale)
        tex[..., 3] = np.round(np.clip(alpha, 0, 1) * 255).astype(np.uint8)
        textures.append(tex)
    meta = {"scale": scale, "positive": list(POSITIVE), "negative": list(NEGATIVE),
            "size_px": [int(alpha.shape[1]), int(alpha.shape[0])]}
    return textures[0], textures[1], meta


def read_bake_info(bake_dir):
    info = {}
    path = os.path.join(bake_dir, "bake.txt")
    if os.path.exists(path):
        for line in open(path):
            key, _, value = line.strip().partition(" ")
            info[key] = value
    return info


def main(bake_dir, prefix):
    from PIL import Image

    renders = {n: np.load(os.path.join(bake_dir, n + ".npy")) for n in LIGHTS}
    pos, neg, meta = pack(renders)
    info = read_bake_info(bake_dir)
    if "extent_m" in info:
        meta["extent_m"] = [float(v) for v in info["extent_m"].split()]
    meta["bake"] = info
    os.makedirs(os.path.dirname(os.path.abspath(prefix)), exist_ok=True)
    Image.fromarray(pos, "RGBA").save(prefix + "_pos.png")
    Image.fromarray(neg, "RGBA").save(prefix + "_neg.png")
    with open(prefix + ".json", "w") as f:
        json.dump(meta, f, indent=2)
    print(f"packed {prefix}: scale {meta['scale']:.4f}, {meta['size_px'][0]}x{meta['size_px'][1]} px")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
