#!/usr/bin/env python3
"""Draws a volume of tools/build_cumulus.py without the game, to judge its shape: sun, shadow, sky by openness, no cloud light.

    python3 tools/render_cumulus.py cumulus.sdf out.png --yaw 0 --pitch 8
"""
import argparse
import ctypes

import numpy as np
from PIL import Image

import build_cumulus as cumulus


def render(data, voxel, yaw, pitch, width, height, sun, fov, distance, aim):
    """Linear rgb and, as alpha, whether the pixel shows cloud."""
    size = np.array(data.shape[::-1]) * voxel
    target = np.array([size[0] / 2, aim, size[2] / 2])
    a, b = np.radians(yaw), np.radians(pitch)
    forward = np.array([-np.sin(a) * np.cos(b), np.sin(b), -np.cos(a) * np.cos(b)])  # yaw as in the game
    right = np.array([np.cos(a), 0, -np.sin(a)])
    up = np.cross(right, forward)
    eye = target - forward * distance
    s = np.tan(np.radians(fov / 2))
    sa, se = np.radians(sun[0]), np.radians(sun[1])
    ahead = np.array([-np.sin(a), 0, -np.cos(a)])
    to_sun = (ahead * np.cos(sa) + right * np.sin(sa)) * np.cos(se) + np.array([0, np.sin(se), 0])
    # How open to the sky a place is: how full its wider surroundings are, at two sizes.
    step = max(int(round(16 / voxel)), 1)
    coarse = (data[::step, ::step, ::step] < 128).astype(np.float32)

    def blur(volume, n):
        for axis in range(3):
            c = np.cumsum(np.pad(volume, [(n + 1, n) if x == axis else (0, 0) for x in range(3)], mode="edge"), axis=axis)
            top = np.take(c, range(2 * n + 1, c.shape[axis]), axis)
            volume = (top - np.take(c, range(0, c.shape[axis] - 2 * n - 1), axis)) / (2 * n + 1)
        return volume
    fulls = [blur(coarse, 2), blur(coarse, 7)]

    openness = np.ascontiguousarray(sum(np.clip(1.25 - full, 0.1, 1) for full in fulls) / 2, np.float32)
    image = np.empty((height, width, 4), np.float32)
    vectors = [cumulus.pointer(np.ascontiguousarray(v, np.float32)) for v in (eye, forward, right * s, up * s, to_sun)]
    reach = np.linalg.norm(size)
    number = ctypes.c_float
    cumulus.kernel().draw(cumulus.pointer(data), cumulus.ints(*data.shape[::-1]), number(voxel), number(cumulus.BAND), *vectors, width, height,
                          number(max(distance - 0.6 * reach, 0)), number(distance + 0.6 * reach),
                          cumulus.pointer(openness), cumulus.ints(*openness.shape[::-1]), number(voxel * step), cumulus.pointer(image))
    return image


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("volume")
    parser.add_argument("out")
    parser.add_argument("--yaw", type=float, default=0)
    parser.add_argument("--pitch", type=float, default=10)
    parser.add_argument("--size", default="960x720")
    parser.add_argument("--sun", default="-130,45", help="degrees to the right of the view direction, elevation")
    parser.add_argument("--fov", type=float, default=32)
    parser.add_argument("--distance", type=float, default=3600)
    parser.add_argument("--aim", type=float, default=850, help="height looked at, metres in the volume")
    args = parser.parse_args()
    data, voxel = cumulus.load(args.volume)
    width, height = map(int, args.size.split("x"))
    image = render(data, voxel, args.yaw, args.pitch, width, height, [float(v) for v in args.sun.split(",")], args.fov, args.distance, args.aim)
    Image.fromarray((np.clip(image[..., :3], 0, 1) ** (1 / 2.2) * 255).astype(np.uint8)).save(args.out)
