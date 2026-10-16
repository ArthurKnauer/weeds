#!/usr/bin/env python3
"""Bakes the blade sway motion texture (docs/wind-research.md, G2 and R2).

blade_sway.exr (256 x 256, R and G half floats, tiles seamlessly)
    Two independent motion fields, each N(0, 1): R along the wind, G across
    it. A blade samples the texture along its own line,
    start + (1, drift) x time x f / RESONANCE_CYCLES
    (shaders/grass_common.gdshaderinc, grass_sway), and sees a 1D signal
    with the spectrum below: the small-scale turbulence the wind field
    leaves out, filtered by a damped oscillator (the blade) resonating at
    f Hz. It lags, overshoots and rings like a spring, with no state and one
    texture fetch per blade (after Habel 2009).

    Sampling a 2D field along a line gives the 2D spectrum *projected* onto
    the line. Habel's isotropic field projects the whole resonance ring and
    leaves a floor of slow drift at about a third of the peak. Here the
    spectrum runs along x only (the wanted 1D spectrum) and is narrow across
    (Gaussian, ROW_BANDWIDTH cycles per tile), so lines nearly along x see it
    unchanged. Rows stay alike over about SIZE / (2 pi ROW_BANDWIDTH) texels:
    the drift (DRIFT_MIN..DRIFT_MAX rows per column) carries a blade into
    unrelated rows on each pass, so its motion does not loop.

Output is committed; rerun after changes:

    python3 tools/build_sway_texture.py [--preview preview.png]
    python3 -m unittest discover tools

Needs numpy and OpenEXR (pip install OpenEXR); pillow for --preview.
"""
import argparse
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "assets" / "wind" / "blade_sway.exr"

SIZE = 256
SEED = 20261016
# Resonance in cycles per tile along x (period 16 texels). Mirrored by
# SWAY_RESONANCE_CYCLES in shaders/grass_common.gdshaderinc (a test checks).
RESONANCE_CYCLES = 16.0
# A blade's path rises this many rows per column (random sign and amount per
# blade). Mirrored by SWAY_DRIFT_MIN and SWAY_DRIFT_MAX (a test checks).
# drift x ROW_BANDWIDTH blurs the spectrum by a few per cent of the
# resonance, well inside its width.
DRIFT_MIN, DRIFT_MAX = 0.1, 0.2
# Spread of the spectrum across x (Gaussian sigma, cycles per tile).
ROW_BANDWIDTH = 3.0
# Damping ratio of a blade: the canopy simulation's default (CanopySim.cs),
# from single wheat shoots (0.08) plus leaves and neighbours.
DAMPING = 0.15
# Below this fraction of the resonance the wind field's gusts already move
# the plants; the turbulence driving the sway is high-passed here.
HIGH_PASS = 0.5
# The spectrum fades out between these fractions of the resonance, so the
# shortest period (4 texels at 4 x 16 cycles) stays smooth under bilinear
# filtering.
TAPER_START, TAPER_END = 3.0, 4.0


def line_spectrum(x, damping=DAMPING):
    """Wanted power of a blade's sway at frequency x (fraction of its
    resonance): high-passed turbulence with a Kolmogorov f^-5/3 tail, times
    the damped oscillator's squared response, faded out before TAPER_END."""
    x = np.abs(np.asarray(x, dtype=np.float64))
    turbulence = x * x / (x * x + HIGH_PASS ** 2) * (1.0 + x * x) ** (-5.0 / 6.0)
    response = 1.0 / ((1.0 - x * x) ** 2 + (2.0 * damping * x) ** 2)
    s = np.clip((x - TAPER_START) / (TAPER_END - TAPER_START), 0.0, 1.0)
    taper = np.cos(s * np.pi / 2.0) ** 2
    return turbulence * response * taper


def build(size=SIZE, seed=SEED, resonance=RESONANCE_CYCLES, damping=DAMPING):
    """Returns (along, across): two independent tiling N(0, 1) fields.
    They are the real and imaginary parts of one inverse FFT of complex
    white noise shaped by the spectrum (symmetric, so the parts are
    independent fields with the same statistics)."""
    rng = np.random.default_rng(seed)
    f = np.fft.fftfreq(size) * size  # cycles per tile
    power = line_spectrum(f[None, :] / resonance, damping) * np.exp(-0.5 * (f[:, None] / ROW_BANDWIDTH) ** 2)
    noise = rng.standard_normal((size, size)) + 1j * rng.standard_normal((size, size))
    field = np.fft.ifft2(noise * np.sqrt(power))
    channels = []
    for c in (field.real, field.imag):
        c = c - c.mean()
        channels.append((c / c.std()).astype(np.float32))
    return channels[0], channels[1]


def sample_lines(field, starts, directions, speed, times):
    """Bilinear, wrapping samples of field along lines start + direction x
    speed x t (uv in tiles), as the shader's texture fetch does; texel
    centres sit at (i + 0.5) / size. Returns (lines, times)."""
    size = field.shape[0]
    uv = starts[:, None, :] + directions[:, None, :] * (speed * times)[None, :, None]
    p = uv * size - 0.5
    i = np.floor(p).astype(np.int64)
    w = p - i
    x0, y0 = i[..., 0] % size, i[..., 1] % size
    x1, y1 = (x0 + 1) % size, (y0 + 1) % size
    wx, wy = w[..., 0], w[..., 1]
    top = field[y0, x0] * (1 - wx) + field[y0, x1] * wx
    bottom = field[y1, x0] * (1 - wx) + field[y1, x1] * wx
    return top * (1 - wy) + bottom * wy


def write_exr(path, along, across):
    import OpenEXR
    path.parent.mkdir(parents=True, exist_ok=True)
    header = {"compression": OpenEXR.ZIP_COMPRESSION, "type": OpenEXR.scanlineimage}
    channels = {"R": along.astype(np.float16), "G": across.astype(np.float16)}
    with OpenEXR.File(header, channels) as f:
        f.write(str(path))


def read_exr(path):
    import OpenEXR
    with OpenEXR.File(str(path)) as f:
        ch = f.channels()
        return ch["R"].pixels.astype(np.float32), ch["G"].pixels.astype(np.float32)


def preview(along, across, out_path):
    """Both channels side by side, +-3 sigma mapped to black..white."""
    from PIL import Image
    img = np.concatenate([along, across], axis=1)
    img = np.clip(0.5 + img / 6.0, 0.0, 1.0)
    Image.fromarray((img * 255).astype(np.uint8)).save(out_path)


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--preview", type=Path, help="also save a greyscale preview PNG")
    args = parser.parse_args()
    along, across = build()
    write_exr(OUT, along, across)
    print(f"wrote {OUT.relative_to(ROOT)}")
    if args.preview:
        preview(along, across, args.preview)
        print(f"wrote {args.preview}")


if __name__ == "__main__":
    main()
