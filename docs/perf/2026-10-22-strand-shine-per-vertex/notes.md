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

Not measured: the user benches it on another machine (the M5's bench
drifts too much for this). Suggested, per `CLAUDE.md`:
`--bench-steps=unshaded,transmission` (with and without the grass, the
unshaded blades and the transmission), before and after, twice each. The
grass total is what should drop. The `anisotropy` step no longer isolates
the per-pixel GGX: its define now only turns the per-vertex lobe isotropic.
After a drop, lower `GrassBench.GrassBudgetMs` for that GPU.

Tests: shader-only change, no parity test covers these functions; unit
and smoke tests not run.
