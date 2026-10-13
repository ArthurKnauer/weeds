#!/usr/bin/env python3
"""Paints the wildflower strips shown on the flower star cards (a second
GrassField in main.tscn using shaders/grass_cards.gdshader).

Each strip is a small group of meadow flowers seen from the side, rooted on
the strip's bottom edge: oxeye daisies, buttercups, cornflowers and a poppy.
They are drawn as vector shapes at 4x resolution and downsampled, so edges
stay antialiased, then packed like the grass strips (colour bled under
transparency, so mipmaps do not darken the edges).

Output (committed):
    assets/flower_cards/flower_strips.png   RGBA atlas
    assets/flower_cards/flower_strips.json  per-strip UV rect and aspect,
                                            read by GrassCardMesh.cs

Usage (needs numpy, opencv-python, pillow):
    python3 tools/build_flower_cards.py [--preview preview.png]
"""
import argparse
import json
import math
import random
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

import build_grass_cards as bgc

ROOT = Path(__file__).resolve().parent.parent

STRIP_HEIGHT = 512        # px; the card's full height
STRIP_ASPECT = 0.55       # width / height
SUPERSAMPLE = 4
SEED = 20261013

# sRGB colours (the texture is imported as source_color).
STEM = (62, 98, 34)
STEM_DARK = (38, 64, 22)
LEAF = (58, 96, 30)
DAISY_PETAL = (232, 230, 216)
DAISY_PETAL_BACK = (196, 194, 180)
DAISY_DISC = (232, 176, 32)
DAISY_DISC_DARK = (184, 124, 18)
BUTTERCUP = (240, 196, 24)
BUTTERCUP_INNER = (250, 222, 80)
BUTTERCUP_DARK = (196, 146, 12)
CORNFLOWER = (70, 104, 214)
CORNFLOWER_DARK = (44, 66, 160)
INVOLUCRE = (74, 100, 52)
POPPY = (214, 40, 26)
POPPY_DARK = (150, 22, 16)
POPPY_CENTRE = (36, 30, 34)

# Flowers per strip: (kind, x as a fraction of the width, head height as a
# fraction of the strip height). Every star card shows all strips, one per
# quad, so each strip holds only a few flowers.
STRIPS = [
    [("daisy", 0.30, 0.86), ("daisy", 0.66, 0.70), ("buttercup", 0.50, 0.94)],
    [("buttercup", 0.28, 0.80), ("cornflower", 0.62, 0.92), ("daisy", 0.80, 0.62)],
    [("poppy", 0.44, 0.88), ("daisy", 0.74, 0.78), ("cornflower", 0.22, 0.66)],
]


def bezier(p0, p1, p2, steps=24):
    """Points along a quadratic Bezier curve."""
    t = np.linspace(0.0, 1.0, steps)[:, None]
    return (1 - t) ** 2 * np.array(p0) + 2 * (1 - t) * t * np.array(p1) + t ** 2 * np.array(p2)


def ribbon(draw, points, w0, w1, colour0, colour1):
    """A tapering strip along `points`, w0 wide at the start and w1 at the end,
    shaded from colour0 to colour1 segment by segment."""
    n = len(points)
    for i in range(n - 1):
        a, b = points[i], points[i + 1]
        d = b - a
        normal = np.array([-d[1], d[0]]) / (np.hypot(*d) + 1e-9)
        t0, t1 = i / (n - 1), (i + 1) / (n - 1)
        wa = (w0 + (w1 - w0) * t0) * 0.5
        wb = (w0 + (w1 - w0) * t1) * 0.5
        colour = tuple(int(c0 + (c1 - c0) * t0) for c0, c1 in zip(colour0, colour1))
        quad = [tuple(a + normal * wa), tuple(b + normal * wb), tuple(b - normal * wb), tuple(a - normal * wa)]
        draw.polygon(quad, fill=colour + (255,))


def leaf(draw, base, angle, length, width, colour):
    """A lance-shaped leaf from `base` towards `angle` (radians, 0 = up), curving down."""
    direction = np.array([math.sin(angle), -math.cos(angle)])
    side = np.array([-direction[1], direction[0]])
    pts_left, pts_right = [], []
    for i in range(13):
        t = i / 12
        droop = np.array([0.0, 1.0]) * length * 0.35 * t * t
        centre = np.array(base) + direction * length * t + droop
        half = width * 0.5 * math.sin(math.pi * min(t * 1.15, 1.0)) * (1 - t * 0.3)
        pts_left.append(tuple(centre + side * half))
        pts_right.append(tuple(centre - side * half))
    draw.polygon(pts_left + pts_right[::-1], fill=colour + (255,))


def stem(draw, root, head, width, rng):
    """Curved stem from root to head; returns its points."""
    mid = ((root[0] + head[0]) * 0.5 + rng.uniform(-0.08, 0.08) * (root[1] - head[1]), (root[1] + head[1]) * 0.5)
    points = bezier(root, mid, head)
    ribbon(draw, points, width, width * 0.55, STEM_DARK, STEM)
    return points


def ellipse_points(centre, rx, ry, start, end, steps=24):
    angles = np.linspace(start, end, steps)
    return [(centre[0] + rx * math.cos(a), centre[1] + ry * math.sin(a)) for a in angles]


def daisy(draw, centre, radius, tilt, rng):
    """Oxeye daisy head: a ring of white ray petals around a yellow disc, seen
    from slightly above (the ring is squashed vertically by `tilt`)."""
    count = rng.randint(17, 22)
    offset = rng.uniform(0, math.tau)
    petals = []
    for i in range(count):
        a = offset + i * math.tau / count + rng.uniform(-0.08, 0.08)
        length = radius * rng.uniform(0.85, 1.05)
        petals.append((math.sin(a), a, length))
    # Back petals first (sin < 0 is the far side), then the disc, then the front.
    for front in (False, True):
        for depth, a, length in sorted(petals):
            if (depth >= 0) != front:
                continue
            d = np.array([math.cos(a), math.sin(a) * tilt])
            side = np.array([-d[1], d[0]]) / (np.hypot(*d) + 1e-9)
            base = np.array(centre) + d * radius * 0.18
            tip = np.array(centre) + d * length
            w = radius * 0.17
            shape = [tuple(base + side * w * 0.4), tuple(base + d * length * 0.4 + side * w),
                     tuple(tip + side * w * 0.45), tuple(tip - side * w * 0.45),
                     tuple(base + d * length * 0.4 - side * w), tuple(base - side * w * 0.4)]
            colour = DAISY_PETAL if front else DAISY_PETAL_BACK
            draw.polygon(shape, fill=colour + (255,))
        if not front:
            r = radius * 0.3
            draw.ellipse([centre[0] - r, centre[1] - r * tilt - r * 0.25, centre[0] + r, centre[1] + r * tilt + r * 0.1],
                         fill=DAISY_DISC_DARK + (255,))
            draw.ellipse([centre[0] - r * 0.92, centre[1] - r * tilt - r * 0.3, centre[0] + r * 0.92, centre[1] + r * tilt * 0.6 - r * 0.15],
                         fill=DAISY_DISC + (255,))


def buttercup(draw, centre, radius, rng):
    """Buttercup: a glossy yellow cup of five petals, open towards the sky."""
    cx, cy = centre
    # Cup body: lower half of an ellipse, then the rim seen from slightly above.
    body = ellipse_points((cx, cy), radius, radius * 0.95, 0.0, math.pi)
    draw.polygon([(cx - radius, cy)] + body + [(cx + radius, cy)], fill=BUTTERCUP + (255,))
    draw.ellipse([cx - radius, cy - radius * 0.32, cx + radius, cy + radius * 0.32], fill=BUTTERCUP_INNER + (255,))
    draw.ellipse([cx - radius * 0.35, cy - radius * 0.14, cx + radius * 0.35, cy + radius * 0.12], fill=BUTTERCUP_DARK + (255,))
    # Petal seams on the outside of the cup.
    for k in (-0.5, 0.0, 0.5):
        x = cx + k * radius
        draw.line([(x, cy + radius * 0.2), (cx + k * radius * 0.6, cy + radius * 0.9)], fill=BUTTERCUP_DARK + (255,), width=max(1, int(radius * 0.08)))


def cornflower(draw, centre, radius, rng):
    """Cornflower: a fan of ragged blue florets above a scaly green involucre."""
    cx, cy = centre
    florets = rng.randint(8, 11)
    for i in range(florets):
        a = -math.pi + (i + 0.5) * math.pi / florets + rng.uniform(-0.1, 0.1)  # upper half
        d = np.array([math.cos(a), math.sin(a)])
        side = np.array([-d[1], d[0]])
        base = np.array([cx, cy]) + d * radius * 0.2
        tip = np.array([cx, cy]) + d * radius * rng.uniform(0.85, 1.1)
        w = radius * 0.28
        colour = CORNFLOWER if i % 3 else CORNFLOWER_DARK
        draw.polygon([tuple(base - side * w * 0.3), tuple(tip - side * w), tuple(tip - side * w * 0.2 - d * w * 0.4),
                      tuple(tip + side * w * 0.2), tuple(tip + side * w), tuple(base + side * w * 0.3)], fill=colour + (255,))
    draw.ellipse([cx - radius * 0.38, cy - radius * 0.1, cx + radius * 0.38, cy + radius * 0.75], fill=INVOLUCRE + (255,))


def petal(draw, centre, angle, length, width, colour):
    """A rounded petal from `centre` towards `angle` (radians, 0 = right, y down)."""
    d = np.array([math.cos(angle), math.sin(angle)])
    side = np.array([-d[1], d[0]])
    points = []
    for i in range(17):
        t = i / 16 * math.pi
        # Narrow at the base, broad and round at the tip.
        along = (1 - math.cos(t)) * 0.5
        half = width * 0.5 * math.sin(t) * (0.45 + 0.55 * along)
        points.append(tuple(np.array(centre) + d * length * along + side * half))
    for i in range(16, -1, -1):
        t = i / 16 * math.pi
        along = (1 - math.cos(t)) * 0.5
        half = width * 0.5 * math.sin(t) * (0.45 + 0.55 * along)
        points.append(tuple(np.array(centre) + d * length * along - side * half))
    draw.polygon(points, fill=colour + (255,))


def poppy(draw, centre, radius, rng):
    """Corn poppy: an open bowl of four scarlet petals around a dark seed head."""
    cx, cy = centre
    up = -math.pi / 2
    petal(draw, (cx, cy), up, radius * 1.05, radius * 1.5, POPPY_DARK)            # back
    for k in (-1, 1):                                                              # sides, spreading out
        petal(draw, (cx, cy), up + k * rng.uniform(0.95, 1.15), radius, radius * 1.25, POPPY)
    r = radius * 0.28
    draw.ellipse([cx - r, cy - r * 1.1, cx + r, cy + r * 0.2], fill=POPPY_CENTRE + (255,))
    draw.ellipse([cx - r * 0.55, cy - r * 1.35, cx + r * 0.55, cy - r * 0.8], fill=(70, 74, 48, 255))   # stigma disc
    front = ellipse_points((cx, cy + radius * 0.05), radius * 0.78, radius * 0.6, 0.0, math.pi)       # front, lower
    draw.polygon([(cx - radius * 0.78, cy)] + front + [(cx + radius * 0.78, cy)], fill=POPPY + (255,))
    draw.line([(cx, cy + radius * 0.1), (cx, cy + radius * 0.6)], fill=POPPY_DARK + (255,), width=max(1, int(radius * 0.06)))


def render_strip(flowers, rng):
    """One strip as float RGBA in [0, 1] with straight (unpremultiplied) alpha."""
    s = SUPERSAMPLE
    h = STRIP_HEIGHT * s
    w = int(round(STRIP_HEIGHT * STRIP_ASPECT)) * s
    image = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    pad = bgc.PAD * s
    usable_w = w - 2 * pad
    ground = h - pad // 2  # roots touch the bottom edge (the card's root line)

    # Leaves at the base first, so stems and heads overlap them.
    for kind, fx, _ in flowers:
        x = pad + fx * usable_w
        for _ in range(rng.randint(2, 3)):
            angle = rng.uniform(0.5, 1.1) * rng.choice((-1, 1))
            leaf(draw, (x + rng.uniform(-6, 6) * s, ground - rng.uniform(0, 30) * s), angle,
                 rng.uniform(60, 110) * s, rng.uniform(9, 14) * s, LEAF)

    for kind, fx, fy in flowers:
        root = (pad + fx * usable_w, ground)
        lean = rng.uniform(-0.06, 0.06) * usable_w
        head_y = h - fy * (h - pad)
        if kind == "daisy":
            radius = rng.uniform(19, 23) * s
            head = (min(max(root[0] + lean, pad + radius), w - pad - radius), head_y + radius * 0.3)
            stem(draw, root, head, 4.0 * s, rng)
            daisy(draw, head, radius, rng.uniform(0.35, 0.55), rng)
        elif kind == "buttercup":
            radius = rng.uniform(10, 12) * s
            head = (min(max(root[0] + lean, pad + radius * 3), w - pad - radius * 3), head_y + radius)
            points = stem(draw, root, head, 3.5 * s, rng)
            # A side branch with a second flower or a bud.
            fork = points[len(points) // 2]
            side = rng.choice((-1, 1))
            branch = (fork[0] + side * rng.uniform(28, 40) * s, fork[1] - rng.uniform(40, 70) * s)
            ribbon(draw, bezier(fork, (fork[0] + side * 8 * s, branch[1] + 30 * s), branch), 2.6 * s, 2.0 * s, STEM, STEM)
            buttercup(draw, branch, radius * 0.85, rng)
            buttercup(draw, head, radius, rng)
        elif kind == "cornflower":
            radius = rng.uniform(13, 16) * s
            head = (min(max(root[0] + lean, pad + radius), w - pad - radius), head_y + radius * 0.6)
            stem(draw, root, head, 3.0 * s, rng)
            cornflower(draw, head, radius, rng)
        elif kind == "poppy":
            radius = rng.uniform(23, 27) * s
            head = (min(max(root[0] + lean, pad + radius * 1.2), w - pad - radius * 1.2), head_y + radius)
            stem(draw, root, head, 3.5 * s, rng)
            poppy(draw, head, radius, rng)
        else:
            raise ValueError(f"unknown flower kind {kind!r}")

    # Downsample with premultiplied alpha, so transparent black does not darken edges.
    small = image.convert("RGBa").resize((w // s, h // s), Image.LANCZOS).convert("RGBA")
    return np.asarray(small, dtype=np.float32) / 255.0


def build(seed=SEED):
    rng = random.Random(seed)
    strips = [bgc.bleed_colors(render_strip(flowers, rng)) for flowers in STRIPS]
    return bgc.pack(strips)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", type=Path, default=ROOT / "assets" / "flower_cards")
    parser.add_argument("--preview", type=Path, help="also save the atlas over a grass-green background")
    args = parser.parse_args()

    atlas, meta = build()
    args.out.mkdir(parents=True, exist_ok=True)
    pixels = np.round(atlas * 255).astype(np.uint8)
    Image.fromarray(pixels).save(args.out / "flower_strips.png")
    (args.out / "flower_strips.json").write_text(json.dumps({"strips": meta}, indent=1))
    print(f"{len(meta)} strips -> {args.out / 'flower_strips.png'} ({atlas.shape[1]}x{atlas.shape[0]})")

    if args.preview:
        background = Image.new("RGBA", (atlas.shape[1], atlas.shape[0]), (70, 110, 40, 255))
        background.alpha_composite(Image.fromarray(pixels))
        background.convert("RGB").save(args.preview)


if __name__ == "__main__":
    main()
