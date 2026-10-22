# E3: the sun's strand shine and forward scatter per vertex

Experiment E3 of `docs/grass-shading-cost.md`.

## Change

Under 4x MSAA the blade lighting runs about 3x per grass pixel
(`docs/perf/2026-10-22-shading-redundancy`), and E2 showed that the
anisotropy's cost is the GGX in `light()` itself, not the data around it
(`docs/perf/2026-10-22-anisotropy-from-normal`). E3 moves the parts of the
sun's lighting that are smooth over a blade into `vertex()`, where the cost
follows the vertices (up to 33 per near blade), not the samples:

- **Strand shine.** `canopy_light`'s specular is split out as
  `canopy_specular_terms` (cndotl × D × G, and that times Schlick's
  (1 − l·h)⁵) and `canopy_specular` (adds the f0, which stays per pixel: it
  carries the sky visibility, the distance fade and the near-fade dither).
  The blades work the terms out per vertex for `sun_direction`, with the
  same normal as `fragment()` (rounded, facing the eye, blended with the
  field normal), roughness and anisotropy.
- **Forward scatter.** `canopy_forward_scatter` (its `pow`) per vertex.
  `grass_transmission` takes the factor as a parameter; the plant normal's
  Lambert and the shadow stay per pixel.
- Both ride in one `vec4` with the canopy depth (`v_depth_sun`: depth,
  two shine terms, scatter), which was a lone `float`: no new varying slot.
- `GRASS_LIGHT_SUN` uses them for directional lights (all of them shine
  from `sun_direction`: the canopy sun is the sun's child). Other lights,
  and the flower cards (`GRASS_LIGHT`), stay per pixel. The terrain and the
  fade ball call `canopy_light` as before.
- Not in the shadow pass, nor under `BENCH_UNSHADED`. `BENCH_NO_ANISOTROPY`
  makes the per-vertex shine isotropic.

Per pixel stay the diffuse, the rim, the fuzz, the glints, the shadow and
the canopy's dimming of the sun.

The face is chosen per vertex as `FRONT_FACING` does per pixel: whether
the drawn blade (its turned width axis) faces the eye.

### Black specks, fixed

A first version left ~200–370 pixels black in the views facing the sun
(spawn, lowsun), along the shine streaks. Under MSAA a thin blade's edge
pixels read the varyings at the pixel centre, outside the triangle. Where
the shine peaks at one vertex, that extrapolates far below 0, and the
light sums to below black. `GRASS_LIGHT_SUN` clamps both terms at 0 (and
the scatter); no black pixels are left.

## Image

`<view>-before.png` (E2, commit 542184f) / `<view>-after.png` (1600x900,
local only), diffed per pixel (max channel difference). Views as in E2:
`spawn`; `sunbehind` (`--yaw=180 --pitch=-8`); `lowsun`
(`--sun=19.6,6,52 --pitch=-12`). Spawn repeats pixel for pixel after.

| view | differing pixels | max | mean | brighter / darker | over 32/255 |
|---|---|---|---|---|---|
| spawn | 210 588 (14.6 %) | 213 | 0.61 | 187 368 / 23 220 | 4 016 |
| sunbehind | 90 406 (6.3 %) | 92 | 0.13 | 76 963 / 13 443 | 413 |
| lowsun | 232 556 (16.2 %) | 230 | 0.93 | 209 929 / 22 627 | 8 365 |

- Sun behind: nearly unchanged (the shine faces away).
- Facing the sun: the shine along the blades is a little broader and
  brighter. Linear interpolation of a peaked lobe between vertices
  overestimates it (and the pixels at the edges extrapolate). Mostly 1–4/255.
- Near the sun (`lowsun-crop-*.jpg`, 400x250 at 700,280; diff amplified
  8x): the per-pixel shine showed as dotted white specks along the blade
  edges (the lobe caught at single samples). Per vertex they join into
  continuous streaks. That is closer to the intended shine along the whole
  tip, and less aliased, but it is a visible change. The bloom around the
  brightest patch grows with it (the yellow blob in the diff).
- Elsewhere at 1:1 the views look the same.

## Bench

RX 6800 (RADV), default spawn, 4x MSAA (the project's), 1600x900
window. `--bench=5 --bench-steps=unshaded,anisotropy,transmission`, the
bench code of E3 (`HEAD`) every time, with the four grass shaders swapped
in from each commit: **base** (before E2, 16bf9ac), **E2** (542184f) and
**E3** (f8bc691). Three rounds, alternated base, E2, E3. No shader
errors; every run exited 0 (within budget).

| run | with grass | without grass | grass | frame with unshaded blades | frame without anisotropy | frame without transmission |
|---|---|---|---|---|---|---|
| base 1 | 1.903 | 1.364 | 0.539 | 1.477 | 1.828 | 1.890 |
| base 2 | 1.906 | 1.363 | 0.543 | 1.479 | 1.829 | 1.898 |
| base 3 | 1.904 | 1.364 | 0.540 | 1.478 | 1.828 | 1.895 |
| E2 1 | 1.889 | 1.363 | 0.526 | 1.477 | 1.827 | 1.874 |
| E2 2 | 1.887 | 1.363 | 0.524 | 1.479 | 1.828 | 1.875 |
| E2 3 | 1.890 | 1.363 | 0.527 | 1.482 | 1.833 | 1.880 |
| E3 1 | 1.860 | 1.364 | 0.496 | 1.476 | 1.856 | 1.850 |
| E3 2 | 1.863 | 1.364 | 0.499 | 1.478 | 1.864 | 1.853 |
| E3 3 | 1.866 | 1.368 | 0.498 | 1.479 | 1.862 | 1.852 |
| **mean base** | 1.904 | 1.364 | **0.541** | 1.478 | 1.828 | 1.894 |
| **mean E2** | 1.889 | 1.363 | **0.526** | 1.479 | 1.829 | 1.876 |
| **mean E3** | 1.863 | 1.365 | **0.498** | 1.478 | 1.861 | 1.852 |

Noise: ±0.003 ms between rounds; start and end of each run within
0.007 ms (no drift, unlike the M5). Grass compute 0.084 ms in every run.

- **Grass: 0.541 → 0.526 (E2, −0.015 ms, −3 %) → 0.498 ms (E3,
  −0.028 ms, −5 %)**; together −0.043 ms, −8 %. Both well above the noise.
- The frame with unshaded blades doesn't move (1.478): the gains are in
  the lighting. (`BENCH_UNSHADED` skips E3's per-vertex terms too, so this
  step doesn't show their vertex cost; the total includes it.)
- E3's frame without anisotropy (1.861) is now about equal to the full
  frame (1.863): the per-vertex lobe costs the same isotropic or not. The
  per-pixel GGX's ~0.06–0.08 ms is what E3 removed.
- The transmission's own cost stays ~0.01 ms; its frame drops with the
  rest.

`GrassBench.GrassBudgetMs` for the RX 6800: 0.61 → 0.55 ms (~10 % above
0.498).

Screenshots not retaken on the RX 6800: the image diffs above (M5) cover
the look, and the bench only adds the numbers.

Tests: shader-only change, no parity test covers these functions; unit
and smoke tests not run.
