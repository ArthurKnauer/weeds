"""Look at baked cloud card lights: .npy renders from tools/bake_cloud_cards.py as a labelled PNG.

    python3 tools/cloud_card_png.py --out look.png A=<dir>/front.npy B=<other>/front.npy ...

Each render goes over a blue sky, side by side, labelled; scaled so a white
Lambertian surface under the same sun would be white (Cycles renders it at
1/pi). Labels need ImageMagick (`magick`).
"""

import argparse
import os
import subprocess
import sys
import tempfile

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cloud_slice import write_png  # noqa: E402

SKY = np.array([0.18, 0.33, 0.65])  # linear


def to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, 12.92 * c, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def composite(path):
    img = np.load(path)
    rgb, alpha = img[..., :3] * np.pi, img[..., 3:4]  # premultiplied radiance
    return to_srgb(rgb + SKY * (1 - alpha))  # the bake already put row 0 at the top


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--out", required=True)
    p.add_argument("renders", nargs="+", help="LABEL=path.npy")
    a = p.parse_args()
    with tempfile.TemporaryDirectory() as tmp:
        tiles = []
        for i, spec in enumerate(a.renders):
            label, path = spec.split("=", 1)
            tile = os.path.join(tmp, f"{i}.png")
            write_png(tile, composite(path))
            subprocess.run(["magick", tile, "-fill", "white", "-pointsize", "36", "-gravity", "northwest",
                            "-annotate", "+10+6", label, tile], check=True)
            tiles.append(tile)
        subprocess.run(["magick", *tiles, "-background", "white", "-splice", "4x0", "+append", "-chop", "4x0",
                        a.out], check=True)


if __name__ == "__main__":
    main()
