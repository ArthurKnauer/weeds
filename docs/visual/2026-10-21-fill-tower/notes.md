# F instead of S2: the tower without the skin

S2's dense skin makes the front-lit limb a crisp dark line, an outline
wherever one tower stands in front of another
(`../2026-10-21-dark-cloud-edges`). Variant F of `docs/cloud-detail.md`
("Edge density": E with `--fill 1.0`, a 50 m mean free path throughout, no
skin) was dropped for blackening its shadow side, in previews without sky.
Tried again in the game, where the skylight lights the shadow side.

## What changed

- Up-rez `f165_cloud7_F/F.vdb` (19 s, 8 jobs), Cycles bake 5 min (512 px,
  64 samples, 7 lights with sky, 8 threads, `nice 19`).
- `f165_cloud7_FEback`: F's maps and alpha, E's back map under F's alpha
  (as `f165_cloud7_S2Eback`; E's alpha lies inside F's everywhere).
- Packed into `assets/clouds/cloud7` (the game's tower); S2Eback stays as
  `assets/clouds/cloud7S2`. Same scale (0.4899, E's back map), size and
  format: screenshots only, no bench.

## The bakes

Radiance per unit alpha in the front-lit map:

| bake | just inside the silhouette | body | edge ramp |
|---|---|---|---|
| S2 | 0.067 | 0.156 | 2.0 px |
| F | 0.058 | 0.141 | 2.8 px |
| E | 0.052 | 0.113 | 5.0 px |

F's limb is about as dark as S2's, but without the skin's step.

## In the game

`before` = S2 (`cloud7S2`, the `after` of the mip fix), `after` = F. Sky band
(rows 0–560) in linear luminance; dark-line pixels: > 12 % darker than
their 15 px median.

| view | dark-line px S2 → F | mean S2 → F | darkest 10 % S2 → F |
|---|---|---|---|
| 110 (front) | 1.87 → 1.03 % | 0.432 → 0.418 | 0.272 → 0.269 |
| 200 (side) | 1.68 → 0.84 % | 0.288 → 0.291 | 0.149 → 0.149 |
| 290 (back) | 1.55 → 0.80 % | 0.248 → 0.250 | 0.137 → 0.136 |
| default | 4.72 → 4.31 % | 0.288 → 0.290 | 0.144 → 0.145 |

(The default view's count is mostly the grass horizon and the photo-card
edges, not the towers.)

- **Outline**: about half of the dark lines are gone; what is left is soft
  and blue-grey (`overlap-crops-S2-F.jpg`, front and side light at 2×).
- **Shadow side**: as bright as S2's: the skylight carries it.
- **Lobes**: a little softer, fewer crisp creases (`towers-110-S2-F.jpg`).
- **Back light**: the silver lining is E's in both; F's body a shade
  lighter (`towers-290-S2-F.jpg`).

After the switch, the default view matches the F run pixel for pixel, and
`--tower-card=res://assets/clouds/cloud7S2.json` matches the S2 run.
