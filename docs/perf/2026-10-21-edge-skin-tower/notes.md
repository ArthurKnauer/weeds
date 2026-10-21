# Relit tower: E with a dense edge skin (S2)

## What changed

The tower's card `assets/clouds/cloud7` is re-baked from setting E plus the
edge skin `--skin 4 --skin-depth 50` (`docs/cloud-detail.md` → "Edge
density": a 12.5 m mean free path at the rim instead of ~170 m, the interior
unchanged). Source data and commands in
`~/projects/assets/cloud_cards/f165_cloud7_S2/`. Same size, extent, layout
and 64 samples; the card's `scale` 0.490 → 0.522. No code or shader change.

## Bench

RX 6800 (RADV), default spawn, `--bench=5`, `--fixed-fps 60 --disable-vsync`,
two runs each.

| | frame without grass ms | grass ms | frame with grass ms |
|---|---|---|---|
| before | 1.750 / 1.758 | 0.545 / 0.551 | 2.295 / 2.309 |
| after | 1.747 / 1.747 | 0.555 / 0.556 | 2.302 / 2.303 |

Noise: up to 0.014 ms. Same texture sizes and shader: no cost change, as
expected. Grass budget (0.70 ms) OK; no shader errors.

## Image

Pixels with a channel differing by more than 3 levels of 255: `default`
25 853 (max 85), `tower-110` 11 842, `tower-200` 16 366: the tower only;
the frame's lower 45 % differs by at most 1 level (705 pixels at 200°, where
the tower's base reaches below that line). `tower-290` 83 489, 63 241 of
them in the lower frame (mean 1.1, max 93 levels): there the tower stands
beside the sun and its new outline changes the sun shafts across the sky
and the grass, as in the last swap.

`tower-front-side-back.jpg` (crops of `tower-{110,200,290}-{before,after}.png`,
`--tower-bearing=B --yaw=-B --pitch=8`, 2×): front and side light get
crisp lobe outlines and shaded creases instead of soft merged lobes; in back
light the wide bright rim becomes a thin one around a darker, lobed body.
