#!/usr/bin/env python3
"""Bakes the Milky Way's glow (docs/visual/2026-12-22-milky-way/notes.md).

milky_way.png (1024 x 512, 8 bit grey, plate carree in J2000 equatorial
coordinates: right ascension 0 in the middle, growing to the left, north up)
    The light of the stars the game does not draw one by one, blurred, as
    surface brightness: texel = sqrt(S10 / PEAK_S10), where 1 S10 is one star
    of V 10 per square degree (27.78 mag/arcsec2). FLOOR_S10 is taken off: the
    darkest sky's starlight, which sky.gdshader's NIGHT_GLOW already holds.

Source: NASA SVS "Deep Star Maps 2020" (https://svs.gsfc.nasa.gov/4851), the
4k EXR files in celestial coordinates: hiptyc_2020_4k (stars to V 11.5) and
milkyway_2020_4k (Gaia DR2, the fainter ones).
- hiptyc is photometric (HIPTYC_PER_V0 fits stars of V 4 to 6.5 alike). The
  catalogue's stars (assets/stars/bsc5.txt, drawn as points) are cut out and
  the holes filled from around them, so no star counts twice.
- the Gaia layer is far too bright where stars crowd (V 18 mag/arcsec2 in
  Sagittarius). CURVE maps the sum to measured brightness. It was fitted
  (--fit) to the Pioneer 10/11 photometer's maps of the sky from beyond the
  zodiacal dust, stars brighter than 6.5 left out (Gordon et al. 1998, ApJ
  498, 522). Those maps only gave the curve's three numbers: none of their
  pixels are in the texture (their page reserves all rights).

Output is committed; rerun after changes:

    python3 tools/build_milky_way.py <folder with the two EXR files> [--fit]
    python3 -m unittest discover tools

--fit also wants P_all_1_B.fits and P_all_1_R.fits in the folder and prints
the curve. Needs numpy and ImageMagick (magick, with OpenEXR).
"""
import argparse
import subprocess
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "assets" / "milky_way" / "milky_way.png"
STARS = ROOT / "assets" / "stars" / "bsc5.txt"

SOURCE_W, SOURCE_H = 4096, 2048
W, H = 1024, 512
LUMA = np.array([0.2126, 0.7152, 0.0722])
# The maps' sum of pixel x solid angle (sr) for a star of V 0.
HIPTYC_PER_V0 = 2.45e-4
# ln S10 = c0 + c1 x + c2 x^2, x = ln(the map's S10 / 300); see --fit.
CURVE = (4.8075, 0.7304, -0.0250)
# Mirrored by scripts/MilkyWay.cs and shaders/sky.gdshader (a test checks).
PEAK_S10 = 1200.0
FLOOR_S10 = 35.0
# Blur (sigma, degrees): the Gaia layer keeps its dust lanes, the few bright
# stars left in hiptyc must not show as blobs.
GAIA_BLUR, HIPTYC_BLUR = 0.3, 1.0
FIT_BLUR = 1.2  # about the Pioneer maps' resolution


def equatorial(ra, dec):
    ra, dec = np.broadcast_arrays(np.radians(ra), np.radians(dec))
    return np.stack([np.cos(dec) * np.cos(ra), np.cos(dec) * np.sin(ra), np.sin(dec)], -1)


def grid(w, h):
    """Right ascension of the columns and declination of the rows (degrees)."""
    return (180.0 - (np.arange(w) + 0.5) / w * 360.0) % 360.0, 90.0 - (np.arange(h) + 0.5) / h * 180.0


def outside_stars(stars, w=SOURCE_W, h=SOURCE_H):
    """False within the disc each star (ra, dec, V) covers in the map."""
    ra, dec = grid(w, h)
    keep = np.ones((h, w), bool)
    for star_ra, star_dec, v in stars:
        r = 0.30 if v > 3 else 0.45
        rows = np.where(np.abs(dec - star_dec) < r)[0]
        if abs(star_dec) > 88:
            cols = np.arange(w)
        else:
            x = int((w / 2 - star_ra / 360 * w) % w)
            n = int(r / np.cos(np.radians(star_dec)) * w / 360) + 2
            cols = np.arange(x - n, x + n + 1) % w
        d = equatorial(ra[cols][None, :], dec[rows][:, None]) @ equatorial(star_ra, star_dec)
        keep[np.ix_(rows, cols)] &= d <= np.cos(np.radians(r))
    return keep


def blur(a, weight, sigma):
    """Gaussian on the sphere (sigma in degrees) of a, weighted (0: a hole, filled from around it)."""
    h, w = a.shape
    dec = grid(w, h)[1]
    cos = np.cos(np.radians(dec))[:, None]
    k = np.arange(w // 2 + 1)[None, :]
    along = np.exp(-0.5 * (np.radians(sigma) / np.maximum(cos, 0.005) * k) ** 2)
    across = np.exp(-0.5 * ((dec[:, None] - dec[None, :]) / sigma) ** 2)

    def pass_(x):
        return across @ np.fft.irfft(np.fft.rfft(x, axis=1) * along, w, axis=1)
    return pass_(a * weight * cos) / np.maximum(pass_(weight * cos), 1e-12)


def down(a, w=W, h=H):
    return a.reshape(h, a.shape[0] // h, w, a.shape[1] // w).mean((1, 3))


def to_s10(radiance):
    """The maps' radiance as stars of V 10 per square degree."""
    return radiance / HIPTYC_PER_V0 * np.radians(1.0) ** 2 * 1e4


def curve(s10, c=None):
    c = CURVE if c is None else c
    x = np.log(np.maximum(s10, 1.0) / 300.0)
    return np.exp(c[0] + c[1] * x + c[2] * x * x)


def encode(s10):
    return np.round(255 * np.sqrt(np.clip((s10 - FLOOR_S10) / PEAK_S10, 0, 1))).astype(np.uint8)


def read_exr(path):
    raw = subprocess.run(["magick", str(path), "-define", "quantum:format=floating-point", "-depth", "32",
                          "-endian", "LSB", "rgb:-"], check=True, capture_output=True).stdout
    return np.frombuffer(raw, "<f4").reshape(SOURCE_H, SOURCE_W, 3).astype(float) @ LUMA


def read_stars():
    lines = (l for l in STARS.read_text().splitlines() if l and l[0] != "#")
    return np.array([[float(x) for x in l.split()[:3]] for l in lines])


def pioneer_v(folder, w, h):
    """The Pioneer maps' brightness between blue and red at 550 nm (S10) on the equatorial grid; 0: no data."""
    def fits(name):
        data = (folder / name).read_bytes()
        i = 0
        while data[i:i + 8].strip() != b"END":
            i += 80
        return np.frombuffer(data, ">f4", 1440 * 720, (i // 2880 + 1) * 2880).reshape(720, 1440).astype(float)
    b, r = fits("P_all_1_B.fits"), fits("P_all_1_R.fits")
    # J2000 to galactic (the Hipparcos catalogue's pole and node).
    ra, dec = (np.radians(x) for x in grid(w, h))
    ra, dec = ra[None, :], dec[:, None]
    pole_ra, pole_dec = np.radians(192.85948), np.radians(27.12825)
    lat = np.arcsin(np.sin(dec) * np.sin(pole_dec) + np.cos(dec) * np.cos(pole_dec) * np.cos(ra - pole_ra))
    lon = np.radians(122.93192) - np.arctan2(np.cos(dec) * np.sin(ra - pole_ra),
        np.sin(dec) * np.cos(pole_dec) - np.cos(dec) * np.sin(pole_dec) * np.cos(ra - pole_ra))
    x = np.round((np.degrees(lon) % 360 - 180) / 0.25 + 719).astype(int) % 1440
    y = np.clip(np.round(np.degrees(lat) / 0.25 + 359).astype(int), 0, 719)
    b, r = b[y, x], r[y, x]
    good = (b > 0) & (r > 0)
    share = (644.1 - 550.0) / (644.1 - 437.0)
    return np.where(good, share * b + (1 - share) * r, 0.0), np.where(good, b / np.maximum(r, 1e-9), 0.0)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--fit", action="store_true", help="fit CURVE to the Pioneer maps and compare")
    args = parser.parse_args()
    keep = outside_stars(read_stars())
    kept = down(keep.astype(float))
    hiptyc = to_s10(down(np.where(keep, read_exr(args.folder / "hiptyc_2020_4k.exr"), 0.0)) / np.maximum(kept, 1e-9))
    gaia = to_s10(down(read_exr(args.folder / "milkyway_2020_4k.exr")))
    if args.fit:
        coarse = blur(hiptyc, kept, FIT_BLUR) + blur(gaia, np.ones_like(gaia), FIT_BLUR)
        v, blue_red = pioneer_v(args.folder, W, H)
        area = np.broadcast_to(np.cos(np.radians(grid(W, H)[1]))[:, None], v.shape)
        ok = v > 0
        # Every decade of brightness counts alike, not every square degree (most of the sky is faint).
        bins = np.digitize(np.log(coarse), np.linspace(np.log(60), np.log(6000), 24))
        weight = area / np.maximum(np.bincount(bins[ok], area[ok], 26)[bins], 1e-9) * ok
        c = np.polyfit(np.log(coarse[ok] / 300), np.log(v[ok]), 2, w=np.sqrt(weight[ok]))[::-1]
        print("CURVE = (%.4f, %.4f, %.4f)" % tuple(c))
        ratio = np.log(curve(coarse, c)[ok] / v[ok])
        print(f"scatter about it {np.sqrt(np.average(ratio ** 2, weights=area[ok])):.3f} (ln, by area)")
        bright = ok & (v > 200)
        print(f"blue over red (sun 1), where over 200 S10: {np.median(blue_red[bright]):.3f}")
        for low, high in ((0, 50), (50, 100), (100, 200), (200, 400), (400, 2000)):
            s = ok & (v >= low) & (v < high)
            print(f"  Pioneer {low}-{high} S10: curve / Pioneer {np.median(curve(coarse, c)[s] / v[s]):.2f}")
        print(f"darkest 1 % of the sky: {np.percentile(curve(coarse, c), 1):.0f} S10")
    s10 = curve(blur(hiptyc, kept, HIPTYC_BLUR) + blur(gaia, np.ones_like(gaia), GAIA_BLUR))
    print(f"brightest {s10.max():.0f} S10, clipped {np.mean(s10 - FLOOR_S10 > PEAK_S10):.1e}")
    OUT.parent.mkdir(exist_ok=True)
    subprocess.run(["magick", "-size", f"{W}x{H}", "-depth", "8", "gray:-", "-strip", "-define",
                    "png:compression-level=9", "-define", "png:exclude-chunks=date,time", str(OUT)],
                   input=encode(s10).tobytes(), check=True)
    print(f"{OUT.relative_to(ROOT)}: {OUT.stat().st_size / 1024:.0f} kB")


if __name__ == "__main__":
    main()
