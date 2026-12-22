# Why the world-space sun shafts don't show: debug views and diagnosis (sky-todo 1b item 8)

## The debug views

Overlays drawn by a full-screen quad (`scripts/ShaftDebug.cs`, `shaders/debug/shaft_debug.gdshader`),
in the shading-view cycle (P / Shift+P, Ctrl+P back to the scene) after the material views, or from the
command line `-- --debug-view=<key>` (same as `--shading-view=`). Hidden, the quad draws nothing. While
shown, the camera's exposure is 1 and the tonemap linear, so a screenshot's sRGB value decodes to the
shader's number.

| key | shows |
|---|---|
| `shaft-slice` | vertical section from the camera toward the sun's azimuth, x 0–30 km, height 0–5 km. Grey: the direct sun the aerial pass gets at each point (its exact lookup, white lit, 0.15 = fully shadowed at strength 0.85). Above the clouds' floor (red line, 2 km; the pass counts it lit) blue = the map's opacity there. Yellow: the sun ray from the camera. Grid 1 km up, 5 km out. |
| `shaft-froxel` | in froxel slice N (`--shaft-slice=N`, PageUp/PageDown in the view, default 8 = 2.3 km): the share of the in-scatter the shadows took out, loss / (in-scatter + loss), × gain (4). Magenta off the froxels. |
| `shaft-ray` | per pixel: the share of the view ray (to the scene, the clouds' floor or 32 km) in cloud shadow, 256 steps with the aerial pass's lookup, × (1 − sun) so 0.85 = all shadowed. Ground truth for what a per-pixel march (option 3) would see, unweighted. |
| `shaft-sky` | the light the sky subtracts (`sky.gdshader`) over the sky view's colour there, × gain (10: white = 10 %); ground dark blue. |
| `shaft-map` | the shadow map top-down, 80 × 45 km around the camera (red dot), white lit; yellow toward the sun's azimuth. |

`--shaft-gain=G` overrides the gain. `--shadow-test=stripes|hole|full` swaps the clouds' shadow map for a
test pattern in the aerial pass (block `shadow.z`, a uniform branch) and in the overlays (the meadow keeps
the real map): stripes 1 km wide every 2 km across the sun rays; hole: all shadowed but a 1 km-radius
column meeting the ground 4 km toward the sun; full: all shadowed (the hole's reference).

## Stage by stage (all 1600x900, `--clouds=on --sun-shafts=off`)

1. **Map lookup in the air (geometry): correct.** `stripes-slice.jpg`: the test stripes come out as
   slanted slabs exactly parallel to the sun ray; `hole-slice.jpg`: one lit column rising toward the sun
   from 4 km out. The map is orthographic along the sun (`Basis.looking_at(-sun)`), so a point in the air
   finds the column it belongs to; the cut at the floor (2 km) and the tile (±40 km) behave. Rows:
   |x| = |y| = 1.25e-5 m⁻¹ (extent 80 km, 512 px: 156 m texels), camera at uv 0.5.
2. **Froxel march: carries the structure.** `stripes-froxel.jpg` shows the bands, blocky at the 96 × 54
   columns (17 px) but there; `hole-ray.jpg` / `hole-hazy-sky.jpg` show the lit column around the sun.
3. **Froxel → sky lookup and magnitude: fine.** Sky loss over the sky view (`shaft-sky`, gain 1), top 250
   rows: noon-cloudy clear p5/p50/p95 = 8 / 19 / 38 % (max 45 %), hazy 12 / 28 / 47 % (max 52 %). The hole
   in hazy golden air: 11 % loss in the column vs 26 % around it. Not a small effect.
4. **End to end: visible.** The hole vs full shadow in the final image (hazy golden,
   `hole-vs-full-hazy-scene-diff.jpg`): up to 74/255 brighter, a wide glow around the sun on the sky and
   the clouds (the clouds' own froxel aerial perspective has the shadows too). A 1 km column 4 km away is
   28° wide, hence a glow and not a thin ray.
5. **The source: the shadow map has (almost) no shafts to show at these poses.**
   - eye-golden (`eye-golden-map.jpg`, `eye-golden-slice.jpg`): the sun ~8° high, the slant path through
     the cloud layer is ~7× its thickness, so the map is **93 % opaque over the whole 80 × 45 km** (mean
     transmittance 0.08); its few gaps are thin streaks drawn out along the sun's azimuth, and the
     30 km toward the sun is fully shadowed. `shaft-ray`: for 95 % of the pixels ≥ 93 % of the view ray is
     in full shadow (p5 / p50 = 0.79 / 0.847 of 0.85), adjacent pixels 20 px apart differ by 0.004. The
     camera stands in uniform shade: nothing to make bands from. The bright breaks seen in the sky toward
     the sun are farther than the froxels reach (32 km, and the floor at 2 km is reached only at
     elevations above 3.6° within 32 km) and partly beyond the map's ±40 km tile.
   - eye-noon-cloudy (`eye-noon-cloudy-map.jpg`, `-slice`, `-ray`): 42 % lit, but in cloud-sized blobs
     (5–10 km) with soft edges (softness 1 = the map's own gradient); the sun is high (~40°) and behind
     the big cloud, so the view crosses the columns from the side: a broad smooth darkening of the open
     sky (`eye-noon-cloudy-hazy-sky.jpg`), as physics gives for a high sun, no narrow bands.

**Diagnosis:** no stage of the chain loses the structure; the earlier explanation ("lit and shadowed air
average out along the ray") is wrong for these poses. With a test hole the chain shows a strong lit
column end to end. The shafts are missing because the clouds' shadow map has no narrow gaps where the
camera looks: at golden hour the low sun's slant path through the layer leaves the air almost uniformly
shadowed out to the froxels' 32 km, and at noon the gaps are cloud-sized and seen across. No bug, so no
fix; debug views off are pixel for pixel HEAD's (`eye-golden` clear and `eye-noon-cloudy` hazy against
`../2026-12-22-world-shafts/*-after.png`: 0 pixels differ).

## What would give visible shafts

- **Range** for golden hour: crepuscular rays come from gaps tens of km toward the sun. Froxels past
  32 km (or a second, coarse far range), and a shadow map covering that far toward the sun (an extent
  stretched along the sun's azimuth, or a second coarse cascade).
- **Gaps** in the map: the low-sun map is the whole layer's slant optical depth; gaps need a broken
  layer (lower coverage) or a thinner layer. Worth a check against the clouds' own view march: the sky
  shows sunlit cloud edges and breaks that the map, at 156 m texels with the march capped at 8× the
  layer's thickness, may close up (not checked here).
- **Option 3** (per-pixel march, docs/volumetric-sun-shafts.md) would only sharpen what is there (the
  froxel columns are 17 px wide); it needs a reduced-res pass marching each sky/scene pixel through the
  map (here 256 taps; ~32–64 jittered taps with a temporal blend), the same range and map reach as
  above, and it would not help at golden hour without them.

## Bench

`--bench=5 --bench-steps=aerial,apshadow --clouds=on`, RX 6800, two runs (the aerial pass gained a
uniform branch for the test map): grass 0.518 / 0.513 (budget 0.52 OK), aerial perspective 0.136 /
0.125, AP cloud shadows 0.037 / 0.028, aerial compute 0.063 / 0.063 (before, the world-shafts notes:
0.134 / 0.132, 0.031 / 0.032, 0.061). Within the noise. No shader errors.
