"""Cloud detail noise: alligator noise (numpy).

Alligator noise follows the algorithm of SideFX's HDK example
(https://www.sidefx.com/docs/hdk/alligator_2alligator_8_c-example.html; noise
description CC BY-SA 4.0, Side Effects Software Inc.), reimplemented here: one
feature point per unit cell with a random strength, a smoothstep falloff over
one cell, and the result is the strongest contribution minus the second
strongest. The subtraction carves sharp creases between round puffs.

The creases follow the straight edges between cells; a domain warp (smooth
value noise added to the sample position, per octave) bends them, as the
"curly-alligator" noise of Schneider's "Nubis Cubed" (SIGGRAPH 2023) does.
"""

import numpy as np

_OFFSETS = [(i, j, k) for i in (-1, 0, 1) for j in (-1, 0, 1) for k in (-1, 0, 1)]


def _pcg3d(x, y, z):
    """Three uint32 hashes of three uint32 inputs (Jarzynski & Olano's pcg3d)."""
    x = x * np.uint32(1664525) + np.uint32(1013904223)
    y = y * np.uint32(1664525) + np.uint32(1013904223)
    z = z * np.uint32(1664525) + np.uint32(1013904223)
    x += y * z
    y += z * x
    z += x * y
    x ^= x >> np.uint32(16)
    y ^= y >> np.uint32(16)
    z ^= z >> np.uint32(16)
    x += y * z
    y += z * x
    z += x * y
    return x, y, z


def _unit(h):
    return h.astype(np.float32) * np.float32(1.0 / 4294967296.0)


def alligator(p, seed=0, period=None):
    """One octave of alligator noise at points `p` (..., 3), in cell units. Range [0, 1).

    With `period` (cells) the noise repeats every `period` cells on each axis (a tileable texture).
    """
    p = np.asarray(p, np.float32)
    cell = np.floor(p)
    frac = p - cell
    ci = cell.astype(np.int64)
    first = np.zeros(p.shape[:-1], np.float32)
    second = np.zeros(p.shape[:-1], np.float32)
    with np.errstate(over="ignore"):
        for o in _OFFSETS:
            c = [ci[..., a] + o[a] for a in range(3)]
            if period is not None:
                c = [np.mod(v, period) for v in c]
            c = [v.astype(np.uint32) for v in c]
            hx, hy, hz = _pcg3d(c[0], c[1], c[2] + np.uint32(seed * 7919))
            fx, fy, fz = _unit(hx), _unit(hy), _unit(hz)
            value = _unit(_pcg3d(hz, hx, hy)[0])
            d = np.sqrt((o[0] + fx - frac[..., 0]) ** 2 + (o[1] + fy - frac[..., 1]) ** 2
                        + (o[2] + fz - frac[..., 2]) ** 2)
            t = np.clip(1.0 - d, 0.0, 1.0)
            contrib = value * t * t * (3.0 - 2.0 * t)
            # Keep the two largest contributions.
            second = np.maximum(second, np.minimum(first, contrib))
            first = np.maximum(first, contrib)
    return first - second


def value_noise(p, seed=0):
    """Smooth value noise at points `p` (..., 3), in lattice units: quintic blend of hashed corners. Range [-1, 1)."""
    p = np.asarray(p, np.float32)
    cell = np.floor(p)
    f = p - cell
    u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0)
    ci = cell.astype(np.int64)
    out = np.zeros(p.shape[:-1], np.float32)
    with np.errstate(over="ignore"):
        for o in [(i, j, k) for i in (0, 1) for j in (0, 1) for k in (0, 1)]:
            c = [(ci[..., a] + o[a]).astype(np.uint32) for a in range(3)]
            v = _unit(_pcg3d(c[0], c[1], c[2] + np.uint32(seed * 7919 + 104729))[0]) * 2.0 - 1.0
            w = np.ones_like(out)
            for a in range(3):
                w *= u[..., a] if o[a] else 1.0 - u[..., a]
            out += w * v
    return out


def warp(p, amount, seed=0):
    """`p` (..., 3, lattice units) displaced by up to about `amount` along smooth random directions."""
    if amount == 0:
        return p
    q = p * 0.5  # warp features twice the cell size: bends the creases rather than shredding them
    d = np.stack([value_noise(q, seed * 3 + a) for a in range(3)], -1)
    return p + amount * d


def octave_weights(octaves, gain):
    """Each octave's weight in alligator_fbm, summing to 1."""
    w = gain ** np.arange(octaves)
    return w / w.sum()


def alligator_octave(p_m, i, cell_m, lacunarity=2.0, roundness=1.0, warp_amount=0.0, seed=0):
    """Octave `i` of alligator_fbm, unweighted, at points `p_m` (metres). Range [0, 1)."""
    q = warp(np.asarray(p_m, np.float32) / (cell_m / lacunarity ** i), warp_amount, seed + i)
    return alligator(q, seed + i) ** roundness


def alligator_fbm(p_m, cell_m, octaves=3, gain=0.5, lacunarity=2.0, roundness=1.0, warp_amount=0.0, seed=0):
    """Alligator octaves at points `p_m` (metres): the largest cell `cell_m`, normalised to [0, 1).

    Each octave is raised to `roundness`: below 1 flattens the cones into domes.
    `warp_amount` (cells) bends the straight creases.
    """
    total = np.zeros(np.shape(p_m)[:-1], np.float32)
    for i, w in enumerate(octave_weights(octaves, gain)):
        total += w * alligator_octave(p_m, i, cell_m, lacunarity, roundness, warp_amount, seed)
    return total
