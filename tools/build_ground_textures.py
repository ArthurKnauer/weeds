#!/usr/bin/env python3
"""Bakes the tiling textures of the meadow ground.

meadow_noise.png (256 x 256, RGBA, linear data)
    Four independent smooth Gaussian noise fields, one per channel: hue,
    saturation, lightness (the meadow colour variation, sampled at four
    octaves of 0.1, 1, 10 and 100 m per texel) and grass height. Each texel
    holds N(0, 1) encoded as 0.5 + n / GAUSSIAN_RANGE; the fields are lightly
    smoothed so a feature is about one texel and bilinear filtering does not
    dip in variance between texels.

ground_detail.png (1024 x 1024 over DETAIL_TILE_M metres, RGBA, linear data)
    The ground seen between the grass up close, as masks the terrain shader
    colours with the meadow palette (so it takes the meadow's hue):
        R  brightness (mean 0.5; the shader doubles it)
        G  thatch cover: dead blades lying on the ground
        B  moss priority, uniform in [0, 1]: moss covers where B > threshold,
           so the threshold sets the covered fraction
        A  height (normalised), for blending two samples by height

ground_detail_normal.png (RGB, linear data)
    Normal map of that height: x along image columns (+u), y along image
    rows (+v), z up, encoded 0.5 + 0.5 n.

Every texture tiles seamlessly. Output is committed; rerun after changes:

    python3 tools/build_ground_textures.py [--preview preview.png]
    python3 -m unittest discover tools

Needs numpy and pillow.
"""
import argparse
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "assets" / "ground"

NOISE_SIZE = 256
NOISE_SIGMA = 0.6          # texels: Gaussian smoothing of the white noise
NOISE_SEED = 20261013
GAUSSIAN_RANGE = 8.0       # encoded span in standard deviations (+-4)

DETAIL_SIZE = 1024
DETAIL_TILE_M = 2.0        # metres covered by one tile (shared with terrain.gdshader)
DETAIL_SEED = 20261014
STRAND_COUNT = 6000
NORMAL_MAX_SLOPE = 2.5     # caps the tilt of the normal map (steep strand edges)


# --- Noise fields -------------------------------------------------------------

def _frequencies(size):
    f = np.fft.fftfreq(size)
    return f[None, :], f[:, None]


def _normalise(field):
    return (field - field.mean()) / field.std()


def gaussian_field(size, sigma, rng):
    """Tiling Gaussian noise with unit variance: white noise blurred by a
    Gaussian of sigma texels (in the frequency domain, so it wraps)."""
    white = rng.standard_normal((size, size))
    fx, fy = _frequencies(size)
    kernel = np.exp(-2.0 * np.pi ** 2 * sigma ** 2 * (fx ** 2 + fy ** 2))
    return _normalise(np.fft.ifft2(np.fft.fft2(white) * kernel).real)


def fractal_field(size, beta, min_wavelength, max_wavelength, rng):
    """Tiling noise with a 1 / f^beta amplitude spectrum between two
    wavelengths (texels), unit variance."""
    white = rng.standard_normal((size, size))
    fx, fy = _frequencies(size)
    f = np.sqrt(fx ** 2 + fy ** 2)
    band = (f >= 1.0 / max_wavelength) & (f <= 1.0 / min_wavelength)
    amplitude = np.where(band, np.power(np.maximum(f, 1e-9), -beta), 0.0)
    return _normalise(np.fft.ifft2(np.fft.fft2(white) * amplitude).real)


def blur(field, sigma):
    fx, fy = _frequencies(field.shape[0])
    kernel = np.exp(-2.0 * np.pi ** 2 * sigma ** 2 * (fx ** 2 + fy ** 2))
    return np.fft.ifft2(np.fft.fft2(field) * kernel).real


def to_uniform(field):
    """Rank transform to [0, 1]: a threshold t then covers a fraction 1 - t."""
    ranks = np.empty(field.size)
    ranks[np.argsort(field, axis=None)] = np.arange(field.size)
    return (ranks / (field.size - 1)).reshape(field.shape)


def encode_gaussian(values):
    v = np.asarray(values) / GAUSSIAN_RANGE + 0.5
    return np.clip(np.round(v * 255.0), 0, 255).astype(np.uint8)


def decode_gaussian(encoded):
    """Mirrors meadow_gaussian() in shaders/meadow.gdshaderinc."""
    return (np.asarray(encoded, dtype=np.float64) / 255.0 - 0.5) * GAUSSIAN_RANGE


def build_meadow_noise(seed=NOISE_SEED):
    rng = np.random.default_rng(seed)
    channels = [gaussian_field(NOISE_SIZE, NOISE_SIGMA, rng) for _ in range(4)]
    return np.stack([encode_gaussian(c) for c in channels], axis=-1)


# --- Ground detail ------------------------------------------------------------

def empty_layers(size):
    return {
        "brightness": np.full((size, size), 0.5),
        "thatch": np.zeros((size, size)),
        "height": np.zeros((size, size)),  # mm
    }


def _bezier(points, steps):
    p0, p1, p2 = (np.asarray(p, dtype=np.float64) for p in points)
    t = np.linspace(0.0, 1.0, steps + 1)[:, None]
    return (1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t ** 2 * p2


def draw_strand(layers, points, width, brightness, thickness, steps=8):
    """Paints one dead blade lying on the ground: a quadratic Bezier through
    three (x, y) pixel points, width pixels wide and tapered at both ends,
    with a rounded cross-section thickness mm high. Wraps around the tile."""
    size = layers["thatch"].shape[0]
    line = _bezier(points, steps)
    half = width * 0.5
    x0, y0 = np.floor(line.min(axis=0) - half - 1).astype(int)
    x1, y1 = np.ceil(line.max(axis=0) + half + 1).astype(int)
    xs = np.arange(x0, x1 + 1, dtype=np.float64)
    ys = np.arange(y0, y1 + 1, dtype=np.float64)
    px, py = np.meshgrid(xs, ys)

    # Distance to the polyline and the position along it (0 .. 1).
    best = np.full(px.shape, np.inf)
    along = np.zeros(px.shape)
    for k in range(steps):
        a, b = line[k], line[k + 1]
        ab = b - a
        s = np.clip(((px - a[0]) * ab[0] + (py - a[1]) * ab[1]) / max(ab @ ab, 1e-9), 0.0, 1.0)
        d = np.hypot(px - (a[0] + s * ab[0]), py - (a[1] + s * ab[1]))
        closer = d < best
        best = np.where(closer, d, best)
        along = np.where(closer, (k + s) / steps, along)

    local_half = half * (1.0 - (2.0 * along - 1.0) ** 4)
    alpha = np.clip(local_half - best + 0.5, 0.0, 1.0)
    profile = np.clip(1.0 - (best / np.maximum(local_half, 1e-3)) ** 2, 0.0, 1.0) * thickness

    rows = np.mod(np.arange(y0, y1 + 1), size)[:, None]
    cols = np.mod(np.arange(x0, x1 + 1), size)[None, :]
    covered = alpha > 0.0
    if not covered.any():
        return
    under = layers["height"][rows, cols]
    base = under[covered].mean()
    layers["height"][rows, cols] = np.where(covered, np.maximum(under, base + profile), under)
    thatch = layers["thatch"][rows, cols]
    layers["thatch"][rows, cols] = alpha + thatch * (1.0 - alpha)
    shade = brightness * (0.85 + 0.15 * np.cos(along * 9.0 + brightness * 20.0))
    current = layers["brightness"][rows, cols]
    layers["brightness"][rows, cols] = current + (shade - current) * alpha


def scatter_strands(layers, rng, count=STRAND_COUNT):
    size = layers["thatch"].shape[0]
    texel_mm = DETAIL_TILE_M * 1000.0 / size
    for _ in range(count):
        start = rng.uniform(0.0, size, 2)
        angle = rng.uniform(0.0, np.pi)
        length = rng.lognormal(np.log(90.0), 0.45) / texel_mm   # mm -> texels
        direction = np.array([np.cos(angle), np.sin(angle)])
        normal = np.array([-direction[1], direction[0]])
        bend = rng.normal(0.0, 0.12) * length
        mid = start + direction * length * 0.5 + normal * bend
        end = start + direction * length
        width = rng.uniform(2.5, 6.0) / texel_mm
        draw_strand(layers, [start, mid, end], width, rng.uniform(0.45, 0.85), rng.uniform(0.5, 1.2))


def normal_map(height_mm, texel_mm):
    dhdu = (np.roll(height_mm, -1, axis=1) - np.roll(height_mm, 1, axis=1)) / (2.0 * texel_mm)
    dhdv = (np.roll(height_mm, -1, axis=0) - np.roll(height_mm, 1, axis=0)) / (2.0 * texel_mm)
    slope = np.hypot(dhdu, dhdv)
    scale = np.minimum(1.0, NORMAL_MAX_SLOPE / np.maximum(slope, 1e-9))
    n = np.stack([-dhdu * scale, -dhdv * scale, np.ones_like(dhdu)], axis=-1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True)


def build_ground_detail(seed=DETAIL_SEED):
    """Returns (detail RGBA uint8, normal RGB uint8)."""
    rng = np.random.default_rng(seed)
    size = DETAIL_SIZE
    texel_mm = DETAIL_TILE_M * 1000.0 / size
    layers = empty_layers(size)

    # Soil: crumbly brightness, clods and a gentle undulation.
    grain = fractal_field(size, 0.6, 2.0, 120.0, rng)
    clods = gaussian_field(size, 4.0, rng)
    layers["brightness"] = 0.45 + 0.07 * grain + 0.05 * clods
    layers["height"] = 1.2 * fractal_field(size, 1.2, 4.0, 400.0, rng) + 0.9 * np.maximum(clods, 0.0)

    # Moss: cushions where the priority is high, about 15-40 cm across.
    moss = to_uniform(gaussian_field(size, 60.0, rng) + 0.35 * gaussian_field(size, 6.0, rng))
    cushion = np.clip((moss - 0.45) / 0.3, 0.0, 1.0)
    layers["height"] += cushion * (1.5 + 0.6 * gaussian_field(size, 1.5, rng))
    layers["brightness"] += cushion * 0.06 * gaussian_field(size, 1.2, rng)

    scatter_strands(layers, rng)

    height = blur(layers["height"], 0.7)
    brightness = np.clip(layers["brightness"] * (0.5 / layers["brightness"].mean()), 0.0, 1.0)
    span = height.max() - height.min()
    detail = np.stack([
        brightness,
        layers["thatch"],
        moss,
        (height - height.min()) / span,
    ], axis=-1)
    normal = normal_map(height, texel_mm)
    to_bytes = lambda a: np.clip(np.round(a * 255.0), 0, 255).astype(np.uint8)
    return to_bytes(detail), to_bytes(normal * 0.5 + 0.5)


# --- Preview --------------------------------------------------------------------

def preview(detail, normal, noise):
    """Approximate look of the ground (soil, moss and thatch in fixed colours,
    lit from the upper left) beside the noise channels."""
    d = detail / 255.0
    n = normal / 255.0 * 2.0 - 1.0
    soil = np.array([0.075, 0.055, 0.035])
    moss = np.array([0.06, 0.13, 0.03])
    straw = np.array([0.34, 0.27, 0.13])
    moss_cover = np.clip((d[..., 2] - 0.55) / 0.1 + 0.5, 0.0, 1.0)[..., None]
    col = soil + (moss - soil) * moss_cover
    col = col + (straw - col) * d[..., 1:2]
    col = col * d[..., 0:1] * 2.0
    light = np.array([-0.5, -0.5, 0.7])
    light /= np.linalg.norm(light)
    lit = col * (0.35 + 0.9 * np.clip(n @ light, 0.0, 1.0))[..., None]
    srgb = np.clip(lit, 0.0, 1.0) ** (1.0 / 2.2)
    ground = (srgb * 255.0).astype(np.uint8)
    tiles = [np.repeat(np.repeat(noise[..., c], 2, 0), 2, 1) for c in range(4)]
    strip = np.concatenate([np.concatenate(tiles[:2], 1), np.concatenate(tiles[2:], 1)], 0)
    strip = np.repeat(strip[..., None], 3, axis=-1)
    return np.concatenate([ground, strip], axis=1)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--preview", type=Path, help="also write a preview image")
    args = parser.parse_args()

    OUT.mkdir(parents=True, exist_ok=True)
    noise = build_meadow_noise()
    Image.fromarray(noise, "RGBA").save(OUT / "meadow_noise.png")
    detail, normal = build_ground_detail()
    Image.fromarray(detail, "RGBA").save(OUT / "ground_detail.png")
    Image.fromarray(normal, "RGB").save(OUT / "ground_detail_normal.png")
    print(f"wrote {OUT.relative_to(ROOT)}/meadow_noise.png, ground_detail.png, ground_detail_normal.png")
    if args.preview:
        Image.fromarray(preview(detail, normal, noise), "RGB").save(args.preview)
        print(f"wrote {args.preview}")


if __name__ == "__main__":
    main()
