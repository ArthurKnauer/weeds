# Relit tower: the up-rezzed bake, skylight 0.5

## What changed

The tower's card `assets/clouds/cloud7` is re-baked from the up-rezzed VDB
(setting E of `docs/cloud-detail.md`: alligator-noise cauliflower on a 20 m
grid; source data and commands in
`~/projects/assets/cloud_cards/f165_cloud7_E/`), replacing the soft bake of
the 160 m VDB. Same size, extent and layout; 64 samples instead of 128.
`CloudField.TowerSkylight` 1 → 0.5: at golden hour the sky's light is about
a third of the sun's, and the full calibrated skylight washed the lobes out.

## Bench

RX 6800 (RADV), default spawn, `--bench=5`, `--fixed-fps 60 --disable-vsync`,
two runs each.

| | frame without grass ms | grass ms | frame with grass ms |
|---|---|---|---|
| before | 1.747 / 1.749 | 0.561 / 0.560 | 2.308 / 2.309 |
| after | 1.748 / 1.743 | 0.558 / 0.545 | 2.306 / 2.288 |

Noise: up to 0.02 ms. Same shader and texture sizes: no cost change, as
expected. Grass budget (0.70 ms) OK; no shader errors.

## Image

Pixels differing by more than 3 levels of 255: `default` 37 001,
`tower-110` 12 568, `tower-200` 18 621 (the tower, and up to 3 levels
elsewhere through the sky's radiance map), `tower-290` 343 534: there the
tower stands beside the sun, and its new outline changes the sun shafts
across the sky and the grass (mean 2 levels on the grass, max 81 in the
rays).

`tower-front-side-back.jpg` (crops of `tower-{110,200,290}-{before,after}.png`,
`--tower-bearing=B --yaw=-B --pitch=8`): the soft column becomes a lobed
cumulus tower; side light shades its lobes, back light gives a lobed rim
around a shaded core.
