# Six-way tower: skylight from the six maps

## What changed

The relit tower's skylight (`shaders/sky.gdshader`, `six_way_sky` in
`shaders/six_way.gdshaderinc`, mirrored by `SixWayCard.Sky`) treats the sky
as six lights, one per baked lightmap: the sky colour (horizon/zenith mix, as
before) lights the top map, the ground (`six_way_ground` 0.2 × the sky) the
bottom map, their mean the four side maps, each × 2π/3 (a sixth of the
sphere; a Cycles sky-only render fits 2.03, see `docs/six-way-cloud-cards.md`
→ "Sky ambient"). Before: a flat sky colour × 0.8 × alpha. The flat term
stays as an option (F7 → Sky → Relit tower → "skylight from the six maps"
off), recalibrated to the Cycles fit (0.58); "skylight" is now a multiplier,
1 = as the Cycles reference.

## Bench

RX 6800 (RADV), default spawn, `--bench=5`, `--fixed-fps 60 --disable-vsync`,
two runs each.

| | frame without grass ms | grass ms | frame with grass ms |
|---|---|---|---|
| before | 1.692 / 1.743 | 0.592 / 0.549 | 2.284 / 2.292 |
| after | 1.752 / 1.700 | 0.549 / 0.580 | 2.300 / 2.280 |

Noise this session: up to 0.05 ms between runs of the same build (more than
the usual 0.01). The change adds a few multiply-adds per tower pixel on
texels the shader already reads: no cost measurable within the noise.
Grass budget (0.70 ms) OK; no shader errors.

## Image

Pixels differing by more than 3 levels of 255 lie on the tower only
(`default`: 14 986 px, `tower-200`: 13 831 px); elsewhere up to 3 levels,
because the sky's radiance map holds the tower and lights the meadow.

`tower-front-side-back.jpg` (crops of `tower-{110,200,290}-{before,after}.png`,
`--tower-bearing=B --yaw=-B --pitch=8`): front-lit (110°), side-lit (200°),
back-lit (290°). Before, the shaded parts are a flat glow; after, the tower
has form: a darker, bluer base and shaded side, a brighter top, and in back
light a shaded core inside the bright rim. Still the original 160 m bake
(soft); the up-rezzed tower is not in the game yet.
