# Clouds3: moving vs. morphing over time

Research note (2026-12-22, no runs, read from code). Question: do the clouds move
*and* change shape with the wind?

## Answer

*(As of 2026-12-22. Since then the clouds evolve, and since 2026-12-23 drift at 15 m/s with a morphing speed of its own:
`docs/visual/2026-12-23-cloud-motion/`.)*

- **Moving: yes.** The whole field drifts along our wind at `DriftSpeed` = 8 m/s.
- **Morphing: only at the small scale.** The big shapes (coverage map and base
  noise) translate rigidly, locked together. Only the detail noise (1.8 km tile)
  slides through them and rises, so the edges and bumps churn slowly. Clouds never
  form or dissipate as wholes. Curl distortion is off.

## What we do now

| layer | noise scale (tile) | wind speed setting | resulting speed at our settings |
|---|---|---|---|
| coverage | 68 130 m (`CloudLayer.gd:47`) | 1000 (ours, `VolumetricClouds3.cs:67`; addon default 2000, `CloudLayer.gd:69`) | 8 m/s along wind |
| base shape | 16 592 m (`:45`) | 1000 (`VolumetricClouds3.cs:68`, `CloudLayer.gd:70`) | 8 m/s along wind |
| detail | 1 807 m (`:54`) | 250 (addon default, `CloudLayer.gd:71`, not overridden) | 2 m/s along wind **+ 2 m/s upward** |
| curl | 6 712 m (`:63`) | 500 (`CloudLayer.gd:72`) | 4 m/s, but `curl_strength` = 0 (`CloudLayer.gd:65`), so **off** |

- The offsets advance in `SunshineClouds3Driver.gd:317-329`. Each one is `wind_dir ×
  delta × wind_scale × cloud_scale × layer_speed`. Detail also gets an upward term
  of `|detail_wind_speed|` (line 327).
- `VolumetricClouds3.UpdateWind` (`VolumetricClouds3.cs:304-313`) solves for
  `wind_scale` so that the base moves at `DriftSpeed` (8 m/s, line 84). The others
  then move at their ratio to `base_wind_speed`.
- Our 1000 for coverage was chosen on purpose. The addon's 2x made the clouds
  "boil" (comment at `VolumetricClouds3.cs:65`). With coverage and base at the same
  speed, the big field is a rigid stamp moving across the sky.
- The detail noise is sampled at `Raymarch.glsl:210`, after the base, and changes
  the surface before the density cut. It drifts 6 m/s slower than the shapes and
  rises 2 m/s, so a cloud's bumps change over a few minutes.
- The curl loop is at `Raymarch.glsl:187-192`. It would push the sample point
  around, mostly in xz, limited to the bottom 7 % of the cloud by `curl_curve`. With
  strength 0 it does nothing.
- There is no time axis in any noise, and the coverage never grows or decays.

## References

### SunshineClouds3 (vendored)
It uses the differential scroll speeds above and nothing else: 2000/1000/250/500,
so coverage moves 2x the base, detail 0.25x the base and rises. The addon's own
"morphing" comes from the coverage and base sliding past each other at different
speeds. We turned that off because it looked like boiling.

### Tailfin (`src/atmosphere/clouds/cloud-motion.ts`, read in a depth-1 clone)
- Each frame `setCloudMotion` integrates a fixed simulation clock (`cloudTime += dt`,
  `atmosphere-system.ts:338-339`) into two uniforms:
  - `uCloudFlow` (shape time = t/4): a **slow sinusoidal shear** along the wind
    (`sin(0.024·t/4)·(9+2.5·deck)`) plus a vertical **lift** with two
    incommensurate sines (0.033, 0.047). Lift is stronger for convective (storm)
    weather and weaker for overcast.
  - `uCloudEddy` (erosion time = t/6): the detail scroll along the wind (different
    factors for x and z, 0.127 and 0.068), a rise term, and a slowly breathing
    erosion amount in `.w`.
- `cloudDisplacement` displaces the *sample position* by a **height-dependent
  analytic field**:
  - shear ∝ h² (the tops lean downwind more than the bases);
  - a vertical lift ∝ 4h(1-h), modulated by large `sin/cos(dot(p, k))` cells with
    wavelengths of about 5-9 km (`ROLL`, `CELL`);
  - a tilt/roll term.
  
  This is a cheap stand-in for curl advection: the clouds lean, swell and sink in
  big cells, with no extra texture fetch.
- The displacement is linear in `flow`, so last frame's map reprojects by the
  difference (temporal reuse stays valid). The comment's design rule: "keep internal
  erosion slower than the bulk deformation so a drifting wisp retains its
  silhouette".
- Not verified: whether Tailfin also scrolls the coverage relative to the base. Only
  `cloud-motion.ts` was read in detail.

### Other real-time references (from memory, not verified in code)
- **Horizon Zero Dawn / Nubis (Schneider, SIGGRAPH 2015/2017):**
  - The weather map scrolls with the wind.
  - The base and detail noises are offset with height ("tops blown downwind").
  - The detail scrolls faster than the base, and curl noise distorts the detail at
    the edges.
  - Morphing comes from the differential speeds plus the weather map changing over
    time (blended between authored maps).
- **Nubis³ (Guerrilla, SIGGRAPH 2022/2023, Forbidden West):**
  - Cloudscapes are voxel/SDF volumes authored per cloud type.
  - Evolution comes from animated (flow-mapped) detail noise and by
    blending/advecting the authored density volumes.
  - Too heavy and too content-driven for us.
- **Frostbite (Hillaire 2016):**
  - The weather texture scrolls with the wind.
  - There is a time-varying coverage term, and the noises scroll at different
    speeds.
- **Common cheap tricks:**
  - Use (a) 4D noise as a 3D texture with time folded into the w/z axis.
  - Or (b) crossfade two copies of the same noise at offsets `t` and `t+T/2`,
    weighted by a triangle wave (flow-map style). This gives a "breathing" field
    without visible scrolling. It costs two fetches.
  - Or (c) evolve the coverage: sample the coverage map twice at different speeds
    or directions and multiply or min them. Shapes then appear where both overlap
    and fade where they part, so whole clouds form and dissipate on a time scale
    of tile / Δspeed.

## Options (ranked by look benefit per cost)

Costs are *est.*, not measured. The clouds' march is the full-res, interlace 8
setup. One extra 2D fetch per sample is tiny; one extra 3D fetch per step is the
measurable kind.

| # | option | look benefit | GPU cost *est.* | effort |
|---|---|---|---|---|
| 1 | **Coverage evolution**: a second coverage sample at a different speed/direction (e.g. 0.6x speed, rotated 30-40°), combined by `min`/product and remapped. Whole clouds form and dissipate over about 10-30 min. | high: the missing scale | ~0.0x ms (one 2D fetch, cached per column) | small: a raymarch patch + 2 CloudLayer fields |
| 2 | **Tailfin-style analytic displacement**: shear ∝ h² downwind, slow lift cells, applied to `p` before the base fetch | medium-high: lean, swell, sink; no extra texture | ~0.02-0.05 ms *est.* (a few ALU per step) | small-medium; check the shadow map and the temporal reprojection |
| 3 | Turn **curl** on (`curl_strength` ~200-500 m, curve wider than the bottom 7 %) | medium: twisting edges/bases | 1 extra 3D fetch per step and iteration: ~0.1-0.3 ms *est.* | trivial (settings), needs tuning |
| 4 | Detail **crossfade** of two offsets (time-breathing detail, no visible slide) | low-medium: the detail already churns | +1 3D fetch per step at the detail level: ~0.1-0.3 ms *est.* | small |
| 5 | Restore a coverage/base speed difference (e.g. 1200 vs 1000) | medium, but it was rejected as boiling | 0 | trivial |
| 6 | 4D/time-axis noise texture | medium | memory + fetch | large (regenerate the noise) |
| 7 | Nubis³-style authored volumes | high | high | very large; out of scope |

## Recommendation

1. **Option 1 (coverage evolution) first.** It is the cheapest way to get clouds
   that form and dissipate, which is the one scale that is missing now. Keep the
   base locked to the first coverage sample so the silhouettes don't boil. Only
   the coverage gate changes, slowly.
2. **Then option 2** (h² shear plus lift cells), ported from `cloud-motion.ts`.
   Respect Tailfin's rule: bulk deformation is faster than the erosion.
3. Leave curl and the detail crossfade for later. Each costs a 3D fetch per step
   and adds little over the existing detail churn.

**Checks:**
- Write a time-lapse with `--write-movie` at accelerated wind (e.g. `DriftSpeed`
  ×20, or a time-scale flag), with the camera fixed and looking up and to the side,
  about 60 s of output. Watch for clouds appearing and fading, not only sliding.
- Cheaper check: screenshots N s apart (e.g. 0 / 300 / 600 s of simulated drift).
  Shift frame B back by drift × Δt (the rigid translation). Today the realigned
  frames match except for the fine detail. After the change the residual should
  show whole clouds born or lost.
- Bench it as a performance change (`--bench-steps` with a clouds toggle) and diff
  a still frame. At t = 0 the image may legitimately change, because of the second
  coverage factor.
