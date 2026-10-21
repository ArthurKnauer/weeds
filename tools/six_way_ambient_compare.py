"""Sky ambient for six-way cards: a Cycles sky-only reference (bake light `sky`) against the game's flat
term and a six-map ambient. Usage: python3 tools/six_way_ambient_compare.py <bake dir with all 7 .npy> <out.png>"""
import subprocess
import sys
import tempfile
import numpy as np
sys.path.insert(0, __import__("os").path.dirname(__import__("os").path.abspath(__file__)))
from cloud_card_png import to_srgb, SKY
from cloud_slice import write_png

d, out = sys.argv[1], sys.argv[2]
up, down = 1.0, 0.2  # the reference sky's radiance above / below the horizon
m = {n: np.load(f"{d}/{n}.npy") for n in ("right", "left", "top", "bottom", "front", "back", "sky")}
alpha = m["front"][..., 3]
ref = m["sky"][..., 0]
flat = alpha * up
side = 0.5 * (up + down)
six = (m["top"][..., 0] * up + m["bottom"][..., 0] * down
       + side * sum(m[n][..., 0] for n in ("right", "left", "front", "back")))
inside = alpha > 0.5

def fit(x):  # best scale against the reference, and the relative RMS error left
    k = (x[inside] * ref[inside]).sum() / (x[inside] ** 2).sum()
    err = np.sqrt(((k * x - ref)[inside] ** 2).mean()) / ref[inside].mean()
    return k, err

kf, ef = fit(flat); ks, es = fit(six)
print(f"flat ambient: best scale {kf:.3f} (game: 0.8), rms error {ef:.0%}")
print(f"six-map ambient: best scale {ks:.3f} (pi = {np.pi:.3f}, 2pi/3 = {2*np.pi/3:.3f}), rms error {es:.0%}")

def show(rad, label):  # radiance over the blue sky, as cloud_card_png
    rgb = rad[..., None] * np.ones(3) + SKY * (1 - alpha[..., None])
    return to_srgb(rgb), label

sun = m["back"][..., 0] * np.pi  # sun from behind, irradiance pi: a white surface would be 1
amb = 0.2  # sky light against the sun: horizontal sky irradiance 20 % of the sun's
tiles = [show(ref, "sky only: Cycles"), show(kf * flat, "sky only: flat (game)"),
         show(ks * six, "sky only: six-map"),
         show(sun, "back sun only"), show(sun + amb * ref, "back sun + Cycles sky"),
         show(sun + amb * kf * flat, "back sun + flat sky"), show(sun + amb * ks * six, "back sun + six-map sky")]
tmp = tempfile.mkdtemp()
paths = []
for i, (img, label) in enumerate(tiles):
    p = f"{tmp}/{i}.png"; write_png(p, img)
    subprocess.run(["magick", p, "-fill", "white", "-pointsize", "26", "-gravity", "northwest",
                    "-annotate", "+8+6", label, p], check=True)
    paths.append(p)
blank = f"{tmp}/blank.png"
subprocess.run(["magick", paths[0], "-fill", "white", "-colorize", "100", blank], check=True)
rows = [paths[:3] + [blank], paths[3:]]
for r, row in enumerate(rows):
    subprocess.run(["magick", *row, "-background", "white", "-splice", "4x0", "+append", "-chop", "4x0",
                    f"{tmp}/row{r}.png"], check=True)
subprocess.run(["magick", f"{tmp}/row0.png", f"{tmp}/row1.png", "-background", "white", "-splice", "0x4",
                "-append", "-chop", "0x4", out], check=True)
subprocess.run(["rm", "-rf", tmp], check=True)
