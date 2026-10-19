# Tight culling bounds: the sphere on the root, the blade's own height

## What changed

Pass 1 (`classify()` in `grass_cull.glsl.gdshaderinc`) used to bound every
blade by the tallest plant any blade can grow (2.36 m with the default
material): a sphere at half that height above the root, with a radius of
half the height plus `max_reach`. But `max_reach` contained the full height
again, so the radius was 4.02 m.

The user's fix: centre the sphere on the root and use the blade's height
as its radius. The bend keeps the stem's length (`grass_bent_point`); a
numerical check over bends 0–2 finds no stem point further than 1.0 × the
height from the root. The width adds half of itself sideways. Points stay
above the root, so this is also the smallest sphere around every possible
pose.

Two steps:

- **A:** root-centred, with the tallest plant's height plus half the widest
  width (radius 2.6 m). No extra work.
- **B:** each blade's own height, `grass_blade_reach()` in
  `grass_blade.gdshaderinc`. It shares `grass_grown` / `grass_width` with
  `grass_blade`, so the two can't drift apart. The canopy height noise is
  one texture fetch. The tuft is taken as the tallest, since its Voronoi
  search stays in pass 3. The radius is typically ~1 m.

The radius view (Ctrl+H, `--cull-radii`) draws each blade as a line as tall
as its culling radius.

## Bench (`--bench=5`, RX 6800, default AA, GPU medians, ms)

| run | grass | compute | blades drawn |
|---|---|---|---|
| spawn, before | 0.672 / 0.673 | 0.074 | 144.6 k |
| spawn, A | 0.666 / 0.666 | 0.071 | 135.5 k |
| spawn, B (5 runs) | 0.650 / 0.667 / 0.671 / 0.664 / 0.666, median 0.666 | 0.071 | 126.1 k |

Noise was ~0.005 ms for the before and A runs. During the B runs it was
~±0.01 ms (something else was using the GPU), so B's spawn gain over A is
within the noise. Fewer blades reach pass 3 and the draws, and pass 1's
extra work doesn't show in the compute time. The budget (0.70) stays: 10 %
above 0.666 would be higher.

## With the HZB probe (`--hzb-probe`)

Share of the drawn blades last frame's depth pyramid hides:

| pose | terrain (exact) | HZB before | HZB after B, default rocks | HZB after B, large rocks |
|---|---|---|---|---|
| spawn | 0 % | 0 % | 8.4 % | 19.0 % |
| median | 4.8 % | 0 % | 23.8 % | 36.6 % |
| 75th percentile | 23.2 % | 0 % | 25.0 % | 27.9 % |
| 90th percentile | 32.4 % | 1.9 % | – | 34.6 % |
| crest | 49.9 % | 8.2 % | 48.5 % | 48.7 % |
| next to a large rock | 0 % | 33.7 % (A: 47.5 %) | – | 73.1 % |

With tight tops, grass hides grass, and the crest fringe no longer saves
the blades behind a crest.

Next to the large rock (`--preset=large-rocks --pos=-2.2,-12.2 --yaw=0 --pitch=-13`):

| run | grass | compute | blades drawn |
|---|---|---|---|
| before, HZB culling | 0.541 / 0.539 | 0.063 | 94.9 k |
| A, HZB culling | 0.482 / 0.485 | 0.057 | 70.8 k |
| B, probe off (5 runs) | 0.484 / 0.512 / 0.504 / 0.503 / 0.521, median 0.504 | 0.071 | 125.2 k |
| B, HZB culling | 0.370 / 0.369 | 0.050 | 33.7 k |

At the spawn with B: probe off 0.669 / 0.666, HZB culling 0.787 / 0.783
(10.5 k blades culled).

So with tight bounds, the HZB (overhead 0.14 ms, of which ~0.10 ms is the
MSAA depth resolve) **nets −0.134 ms next to the rock** but **+0.117 ms at
the spawn**.

## Image diff

- Before vs after B, probe off: spawn 0 pixels differ, rock 0 pixels
  differ (`spawn-before.png` / `spawn-after.png`, `rock-before.png` /
  `rock-after.png`). The bound is conservative.
- HZB counting vs culling, after B: spawn AE 0.23, median pose AE 0.16,
  under one pixel's worth. Culling grass behind last frame's grass leaves
  no visible holes with a still camera.
- No shader errors. Unit tests (incl. CPU/GPU parity): 96 passed.
