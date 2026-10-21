"""Pack six-way cloud renders (tools/bake_cloud_cards.py) into two card textures.

    python3 tools/pack_six_way.py <bake dir> <out prefix>

Writes <prefix>_pos.dds, <prefix>_neg.dds and <prefix>.json. Layout (the
Unity VFX Graph six-way convention, card space: x right, y up, z towards the
viewer, so "back" is -z):

    pos: R = right (+x), G = top (+y),    B = back (-z),  A = alpha
    neg: R = left (-x),  G = bottom (-y), B = front (+z), A = sky

Each lightmap channel is the cloud's premultiplied radiance with the sun
shining from that side, per unit sun irradiance, divided by the JSON's
`scale` and stored sRGB-encoded (sample it with `source_color`). Alpha is
1 - transmittance, linear. Sky is the sky-only render (the bake's `sky`
light: radiance 1 above the horizon, `sky_down` below), premultiplied, per
unit sky radiance, divided by the JSON's `sky_scale`, linear: the card's
skylight, which six lights from the axes cannot stand for (their grazing
light outlines every lobe; docs/six-way-cloud-cards.md, "Dark edges"). The
DDS files carry their own mipmaps, averaged in linear light: Godot's
importer averages a PNG's sRGB bytes, which leaves the premultiplied colour
too dark for its alpha at the edges (up to 45 % at mip 2). A shader blends
the six by the sun direction in card space, multiplies by `scale` and the
sun colour, adds the sky map times the sky's radiance, and composites
premultiplied: colour + background * (1 - alpha). The game reads this layout
in shaders/six_way.gdshaderinc (mirrored and checked against the JSON's
"positive" / "negative" lists by scripts/SixWayCard.cs): change all three
together.
"""

import json
import os
import struct
import sys

import numpy as np

POSITIVE = ("right", "top", "back")
NEGATIVE = ("left", "bottom", "front")
LIGHTS = POSITIVE + NEGATIVE
SKY = "sky"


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
    """renders: light name (LIGHTS and SKY) -> (H, W, 4) float premultiplied RGBA.
    Returns (pos, neg, meta)."""
    grey = {n: renders[n][..., :3].mean(axis=-1) for n in LIGHTS}
    # Alpha does not depend on the light; average away the per-render noise.
    alpha = np.mean([renders[n][..., 3] for n in LIGHTS], axis=0)
    scale = float(max(g.max() for g in grey.values()))
    if scale <= 0:
        raise ValueError("all renders are black")
    sky = renders[SKY][..., :3].mean(axis=-1)
    sky_scale = float(sky.max())
    if sky_scale <= 0:
        raise ValueError("the sky render is black")
    textures = []
    for names, fourth in ((POSITIVE, alpha), (NEGATIVE, sky / sky_scale)):
        tex = np.empty(alpha.shape + (4,), np.uint8)
        for channel, name in enumerate(names):
            tex[..., channel] = encode_srgb(grey[name] / scale)
        tex[..., 3] = np.round(np.clip(fourth, 0, 1) * 255).astype(np.uint8)
        textures.append(tex)
    meta = {"scale": scale, "positive": list(POSITIVE), "negative": list(NEGATIVE), "sky_scale": sky_scale,
            "size_px": [int(alpha.shape[1]), int(alpha.shape[0])]}
    return textures[0], textures[1], meta


def mip_chain(tex):
    """tex: (H, W, 4) uint8, sRGB premultiplied colour, linear alpha. Returns the
    levels down to 1x1 (each half the size, rounded down, like Godot's), every
    level a box average of the one above in linear light, so colour and alpha
    stay in step."""
    from PIL import Image

    level = tex.astype(np.float32) / 255.0
    level[..., :3] = srgb_to_linear(level[..., :3])
    levels = [tex]
    h, w = tex.shape[:2]
    while w > 1 or h > 1:
        w, h = max(1, w // 2), max(1, h // 2)
        level = np.stack([np.asarray(Image.fromarray(level[..., c]).resize((w, h), Image.BOX))
                          for c in range(4)], axis=-1)
        out = np.empty(level.shape, np.uint8)
        out[..., :3] = encode_srgb(level[..., :3])
        out[..., 3] = np.round(np.clip(level[..., 3], 0, 1) * 255).astype(np.uint8)
        levels.append(out)
    return levels


DXGI_FORMAT_R8G8B8A8_UNORM_SRGB = 29


def write_dds(path, levels):
    """An uncompressed RGBA8 sRGB DDS (DX10 header) with the given mip levels;
    Godot loads it as an ImageTexture and keeps the levels."""
    h, w = levels[0].shape[:2]
    flags = 0x1 | 0x2 | 0x4 | 0x8 | 0x1000 | 0x20000  # caps, height, width, pitch, pixel format, mip count
    header = struct.pack("<4s7I44x", b"DDS ", 124, flags, h, w, w * 4, 0, len(levels))
    pixel_format = struct.pack("<2I4s5I", 32, 0x4, b"DX10", 0, 0, 0, 0, 0)  # fourCC
    caps = struct.pack("<4I4x", 0x1000 | 0x400000 | 0x8, 0, 0, 0)  # texture, mipmap, complex
    dx10 = struct.pack("<5I", DXGI_FORMAT_R8G8B8A8_UNORM_SRGB, 3, 0, 1, 0)  # 2D, one layer
    with open(path, "wb") as f:
        f.write(header + pixel_format + caps + dx10)
        for level in levels:
            f.write(np.ascontiguousarray(level, np.uint8).tobytes())


def read_dds(path):
    """The mip levels of a DDS written by write_dds (for tests and previews)."""
    data = open(path, "rb").read()
    h, w, _, _, count = struct.unpack_from("<5I", data, 12)
    if data[84:88] != b"DX10" or struct.unpack_from("<I", data, 128)[0] != DXGI_FORMAT_R8G8B8A8_UNORM_SRGB:
        raise ValueError(f"{path}: not an RGBA8 sRGB DDS")
    levels, offset = [], 148
    for _ in range(count):
        n = h * w * 4
        levels.append(np.frombuffer(data, np.uint8, n, offset).reshape(h, w, 4))
        offset += n
        w, h = max(1, w // 2), max(1, h // 2)
    return levels


def read_bake_info(bake_dir):
    info = {}
    path = os.path.join(bake_dir, "bake.txt")
    if os.path.exists(path):
        for line in open(path):
            key, _, value = line.strip().partition(" ")
            info[key] = value
    return info


def main(bake_dir, prefix):
    renders = {n: np.load(os.path.join(bake_dir, n + ".npy")) for n in LIGHTS + (SKY,)}
    pos, neg, meta = pack(renders)
    info = read_bake_info(bake_dir)
    if "extent_m" in info:
        meta["extent_m"] = [float(v) for v in info["extent_m"].split()]
    meta["bake"] = info
    os.makedirs(os.path.dirname(os.path.abspath(prefix)), exist_ok=True)
    write_dds(prefix + "_pos.dds", mip_chain(pos))
    write_dds(prefix + "_neg.dds", mip_chain(neg))
    with open(prefix + ".json", "w") as f:
        json.dump(meta, f, indent=2)
    print(f"packed {prefix}: scale {meta['scale']:.4f}, {meta['size_px'][0]}x{meta['size_px'][1]} px")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
