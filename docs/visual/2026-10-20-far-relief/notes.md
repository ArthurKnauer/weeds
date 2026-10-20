# Far ground: canopy relief

## What changed

Past the blades the ground was a smooth carpet: smooth normal, colour from
two low-frequency noises, no shadow. `terrain.gdshader` now gives the far
ground (by `far`, the soil → canopy blend) a relief height field:

- the tall and short patches the blades grow by (`height_noise_size`,
  `height_spread`, `blade_height`, as `grass_height_noise`), plus
- clumps of deep grass (`far_clump_size` 0.5 m per noise texel,
  `far_clump_depth` 0.25 m standard deviation).

It drives three things:

- **dark hollows** (`far_cavity` 0.3): the far colour × 1 + 0.15 × the
  relief in standard deviations; centred on 0, so the mean colour stays.
- **normal** (`far_relief_normal` 1): the relief's slope from differences
  over a texel or a pixel, whichever is larger.
- **sun shadow** (`far_relief_shadow` 0.7, `far_shadow_reach` 1.5 m): a
  patch that rises above the sun ray 1.5 m toward the sun shades the spot
  (sun light only, in `light()`); low sun, more shadow.

All samples are mipmapped, so relief smaller than a pixel averages out
instead of shimmering. The relief reads `meadow_noise` through its own
anisotropic sampler (`far_relief_noise`, set by `Terrain.cs`): the
isotropic mip blurred it sideways into horizontal streaks at grazing
angles. The shadow tap uses the isotropic one: anisotropic shadow taps cost
0.10 ms on the hill, two isotropic taps 0.07, one 0.011.
Rows in F7 → Ground → "Far: canopy relief".

## Bench

RX 6800 (RADV), `--fixed-fps 60 --disable-vsync`, GPU medians.

Hill spot (`--pos=96.5,87.9 --yaw=74 --pitch=0`, far slopes fill the
view), `--bench=5 --bench-quick`:

| | frame with grass | frame without grass |
|---|---|---|
| before (3 runs) | 2.171–2.174 | 1.567–1.568 |
| after (2 runs, final) | 2.193 / 2.195 | 1.598 / 1.599 |
| cost | +0.021 | +0.031 |

Default spawn, `--bench=5`:

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before (4 runs) | 2.058, 2.100, 2.096, 2.099 | 1.408, 1.453, 1.451, 1.454 | 0.645–0.650 |
| after (2 runs) | 2.111 / 2.111 | 1.493 / 1.498 | 0.613 / 0.618 |
| cost | +0.013 | +0.04 | (−0.03) |

The first before run is an outlier (frame 0.04 ms below the other three).
The grass cost drops because the ground it hides got dearer: the frame
with grass is what counts. Budget OK.

## Image

`hill-before.png` / `hill-after.png`: 11.1 % of pixels differ, RMSE 0.0079,
all on the far ground; the far band's mean luminance 58.6 → 58.3.
`default-before.png` / `default-after.png`: 3.7 % differ, RMSE 0.0036.
Crops: `hill-crop-before.jpg` / `hill-crop-after.jpg`. Darker clumps
and hollows on the far slopes where they were smooth. Not judged in motion.
