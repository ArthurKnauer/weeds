# Far ground past the far ring (sky-todo 1b item 2)

**Bug:** from height, past the far ring's 2.4 km edge the ground below the horizon was a flat grey
band. The sky shader draws the meadow continued past the ring as a ground plane, and coloured it
with `atmo_ground_radiance`: one colour for the whole plane, from the sky material's
`ground_color` (sRGB 0.32, 0.34, 0.26, a grey olive), with no clouds' shadow. The terrain's far
ground is a far more saturated green (`far_brightness` 1.2, `far_saturation` 1.2 on the
meadow palette), hence the step.

**Fix:** the far terrain's albedo moved into `shaders/far_meadow.gdshaderinc`
(`far_meadow_albedo`), used by both the terrain (unchanged image: eye-height noon is pixel
identical) and the sky's ground plane. The sky evaluates it per pixel at the plane point
(`far_meadow_albedo_filtered`): the world noises fade to their means as a pixel's ground footprint
grows (dryness to its area mean 0.31 × `meadow_dryness`, Monte Carlo over the value noise; clump and
mottle to 0.5; the variation textures' octaves to none). It is lit by the model's sun under the
clouds' shadow (`cloud_sun`) plus the sky (new globals `atmo_ground_sun`, `atmo_ground_sky`,
AtmosphereLuts.cs), behind the aerial perspective as before. The terrain material's
`far_brightness` / `far_saturation` stay the source; Terrain.cs mirrors them to the global
`far_meadow_tone` on a change. The radiance cubemap's ground keeps `atmo_ground_radiance`.

Extending the ring instead was not tried: the plane already matches at no measurable cost.

## Shots

`--fixed-fps 60 -- --windowed --background --clouds=on --height=150` plus

| pose | flags |
|---|---|
| height150-noon | `--sun=13,6,48` |
| height150-golden | `--sun=19,6,48` |
| eye-noon (refactor check) | `--sun=13,6,48`, eye height |

`*-before-vs-after.jpg`: before left, after right.

## Diff

- eye-noon: 0 pixels differ (the terrain refactor is exact).
- height150-noon / golden: the band past the ring changes (mean 16/255, max 60 in rows 430-510 at
  noon); above it the sky differs by at most 1/255 in a few pixels, below it the ring's
  anti-aliased silhouette against the new plane (max 14/255, mean 0.003).
- Noon: the plane now continues the terrain's green with no visible step (sampled across the
  seam: sRGB ~56/65/33 % plane vs ~50/65/32 % terrain); a large cloud shadow darkens its left part.
- Golden (looking toward the low sun behind a cloud bank): the plane is darker than the lit
  terrain in front: the clouds' shadow, with `cloud_sun` forced to 1 it matches the terrain
  (27-29 % vs 31-34 %). The edge follows the hills' silhouette, not the ring's square edge, so it
  reads as the shadow of the cloud bank over the far land.

## Cost (RX 6800, `--bench=5 --bench-quick`, two runs each)

| | before | after |
|---|---|---|
| eye height, with grass | 1.625 / 1.621 | 1.621 / 1.624 |
| eye height, without grass | 1.156 / 1.152 | 1.153 / 1.155 |
| height 150, clouds on, with grass | 3.493 / 3.490 | 3.498 / 3.489 |
| height 150, clouds on, without grass | 3.459 / 3.459 | 3.468 / 3.459 |

Within the noise (~0.005 ms); grass budget 0.52 ms OK.
