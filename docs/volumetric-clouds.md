# Volumetric clouds (SunshineClouds2, SunshineClouds3): integration and findings

State on 2026-10-20. SunshineClouds2 is in the project as a third cloud
mode, next to the photo clouds, to be evaluated. Background and the wider
options: `docs/sky-research.md` ("Atmosphere and clouds: how independent?",
"Photo fidelity with procedural clouds"); open items: `docs/sky-todo.md`.

## What is in place

- **Cloud modes** (`scripts/Clouds.cs`): Photo (default), Volumetric, None.
  F7 → Sky → Clouds, `--clouds=photo|volumetric|none`. The modes not shown
  draw nothing and cost nothing: Photo turns off the sky shader's noise
  layer (`noise_layer`) and cards (`cloud_count` 0); Volumetric disables
  its compositor effect and its driver's processing. The photo clouds are
  `Clouds/Photo` (`CloudField`).
- **The addon, vendored** in `addons/SunshineClouds2/` (MIT): commit
  `0eea721` holds upstream `a73a80b` (2.7) unchanged, `8194a2e` only Godot
  4.7's import defaults. Our one patch, the alligator detail (off by
  default), is listed in its `VENDOR.md`, which also says how to diff and
  update.
- **Wiring, from our side only** (the addon is unchanged): `Clouds` makes
  the driver node and the effect the first time Volumetric is picked.
- **F7 → Sky**: every setting worth tuning, in sections (shape, sizes,
  light, cost, drift, its own haze). `Clouds` keeps the values, so they can
  be tuned and saved before the clouds exist, and applies them on creation.
- **Tests** (`tests/TestRunner.Clouds.cs`): every row names a setting of the
  addon's effect or driver (guards upstream renames), and the defaults come
  from the addon, bar ours.

## Findings

### How the addon fits into Godot and our scene

- **The camera's compositor wins.** The driver adds its effect to the
  WorldEnvironment's compositor. Our camera has its own (HZB occlusion
  culling, sun shafts, motion blur), and Godot uses the camera's instead of
  the environment's, so the clouds never drew. `Clouds` adds the effect to
  the camera's compositor, and sets the driver's `clouds_resource` before
  the driver enters the tree, so the driver doesn't also touch the
  environment.
- **Not in the scene file.** The driver is a `@tool` script: placed in
  `main.tscn`, it would edit the scene's Environment in the editor (add a
  compositor), which an editor save then writes. Making it at run time
  avoids that, and Photo and None never load it.
- **Floating origin.** The addon samples its noise at scene position minus
  its `origin_offset`; setting `origin_offset = −WorldOrigin.Offset` each
  frame keeps the clouds fixed in the world when the origin shifts.
- **Split sun.** Our sun is two lights with one direction
  (`CanopyShadow`); the driver tracks one, so `Clouds` sets its
  `directional_light_power_multiplier` to the whole sun's energy over that
  light's. Tracking both would light the clouds twice as expensively.
- **Pass order.** The effect runs at `PRE_TRANSPARENT`. The grass and
  flower cards draw later, in the alpha pass, so the addon's ground haze
  (`fog_effect_ground`, on by default) would miss them: off by default
  here. Our post effects run at `POST_TRANSPARENT`, after it, so the sun
  shafts see its clouds.
- **Its own atmosphere veils our sky.** Its built-in Rayleigh/Mie haze
  (`atmospheric_density` 0.503) painted a blue-grey layer over the whole
  sky and hid the sun: off by default here, since `sky.gdshader` (later the
  Hillaire atmosphere) is the atmosphere.
- **Lit by the light, not by the sky.** It reads colour × energy from the
  tracked `DirectionalLight3D`, so it follows our sun and presets by
  itself. Its ambient is a fixed colour (`cloud_ambient_color` ×
  `cloud_ambient_tint`), not the sky's: grey-blue shadow sides at golden
  hour. To be fed from the sky (the preset's colours now, the atmosphere
  later).
- **Not in the sky's light.** As a post effect, its clouds are missing from
  the sky radiance cubemap: an overcast doesn't darken the ambient light or
  the reflections. The photo clouds, drawn by the sky shader, are in it.
- **Motion vectors.** The effect asks for them (`needs_motion_vectors`), so
  while it is on Godot renders a velocity buffer for all opaque geometry;
  that is part of its measured cost.
- **No cloud shadows** on the ground; the addon waits for light cookies on
  directional lights, which Godot lacks. Ours would come from our own
  shaders (`docs/sky-todo.md`, "Cloud shadows on the meadow").
- **GPU resources leak at exit.** It frees them on the render thread when
  the effect is deleted, too late at quit: "RID leaked" warnings, harmless.

### Look and cost (untuned)

The plugin's defaults are a heavy overcast (coverage 0.874) that hides the
sun. With our two changes (no own haze, no ground haze) our sky shows
between the clouds. Screenshots: `docs/visual/2026-10-20-cloud-mode`.

Frame time, `--bench=5 --bench-quick --clouds=…`, RX 6800, default view,
GPU median ms, two runs each (noise ≤ 0.002 ms):

| mode | frame | cost over none |
|---|---|---|
| none | 2.111 | |
| photo | 2.295 | 0.18 |
| volumetric (defaults: half resolution, 300 steps) | 4.605 | 2.49 |

2.49 ms is four times the whole grass (0.56 ms). Not yet measured: quarter
resolution, fewer steps, a fair-weather coverage (fewer pixels marched far).

Compared with the photo cards, the volumetric clouds are dynamic (drift,
parallax, lit by the sun's position) but look less real: mostly the light
(multiple scattering, ambient), partly the detail. Part of the gap is the
untuned defaults.

### Tooling

- **Global class cache.** The addon's scripts use `class_name`
  (`SunshineCloudsGD`, `SunshineCloudsDriverGD`, …), registered in
  `.godot/global_script_class_cache.cfg`. `--headless --editor --import
  --quit` exits before registering them; `--headless --editor --quit-after
  200` does. A Godot editor opened before the addon arrived rewrites the
  cache without them on every C# build ("Could not find type
  SunshineCloudsGD"): restart the editor once.
- **Shader changes need a reimport.** The addon loads its `.glsl` as
  imported `RDShaderFile`s (`.godot/imported`). A game run with `--path`
  doesn't reimport, so an edited shader has no effect until
  `--headless --import` (or the editor) reimports it. Editing only a
  `.glslinc` doesn't trigger the reimport of the `.glsl` files that include
  it: touch those too. Check the import log for compile errors.
- **Headless editor runs re-save open scripts.** They rewrite the scripts
  open in the editor's layout (here `GrassField.cs`, `SunGlobals.cs`) with
  tab indentation. Whitespace only: check `git diff -w` and don't commit
  them.
- **Script defaults.** `Script.GetPropertyDefaultValue` gives a GDScript's
  default values without an instance, which is how `Clouds` gets the
  addon's defaults; it works only in editor builds, so an exported game
  falls back to reading a live instance.

## SunshineClouds3 (being evaluated, 2026-12-19)

The same author's rewrite (`addons/SunshineClouds3/`, vendored unchanged at
`6d2d09a`, MIT, early: one upstream commit; needs Godot 4.8). It is a fourth
cloud mode, `--clouds=volumetric3` (`scripts/VolumetricClouds3.cs`), wired
as SunshineClouds2 is: effect in the camera's compositor, the driver made at
run time, floating origin and split sun handed over each frame.
`--volumetric3=key=value,…` sets its settings (`layer.`, `light.`,
`driver.` prefixes; numbers, true / false, #rrggbb). Not in F7 yet.

What it has over SunshineClouds2 (from its code): Beer-Lambert along the
view ray, ambient from sky and ground through the cloud above and below a
sample (Hillaire 2016), interlaced tracing with reprojection that follows
camera and wind, adaptive steps that re-march a coarse hit, cloud shadows,
a coarse cloud pass into the environment sky, no motion vectors needed.
It still marches toward the sun at every sample.

Our defaults (`VolumetricClouds3.OurDefaults`, guarded by a test against
upstream renames): its atmosphere and skybox off (`sky.gdshader` is the
atmosphere), the sun's colour not driven by it (our presets own it),
screen-space shadows (the projector mode needs an engine build with light
projectors), wind on, `ambient_occlusion` 0.75 (see below).

**Light from our sky** (2026-12-20, C#: `VolumetricClouds3.UpdateSkyLight`,
`scripts/CloudSkyLight.cs`; `docs/perf/2026-12-20-clouds3-sky-ambient/`).
Without its atmosphere its sky light is a fixed fraction of its solar
spectrum (a grey of the same brightness day and night), and it lights the
clouds with `light.color` (white) times that bluish spectrum, never our
sun's colour. Each frame we now set:

- `ambient_color` / `ambient_energy`: our sky gradient (the
  `sky_*_linear` globals, night included) averaged over the upper
  hemisphere, cosine-weighted, plus the sun glow; scaled so the resolve adds
  our sky's radiance in scene units for a sample that sees the whole sky.
- `ground_color`: the sky material's `ground_color` as albedo × (sunlight on
  the ground + sky).
- `light.color`: our sun's colour, white balanced against its spectrum.
- `ambient_occlusion` 0.75 (in `OurDefaults`): a quarter of the sky light
  reaches a sample past the cloud above, as light from the side; without it
  the bases see only ground bounce and stay dark brown-grey.

The cloud sample's sky colour by height (Tailfin's base → top) was ported
as a shader patch and dropped: subtle and 0.036 ms. `--volumetric3=`
`meadow.sky_ambient=false`, `meadow.sun_color=false`, `meadow.ambient_scale=<x>`
switch or scale ours; with the first two and `ambient_occlusion=0.99` the
image is the old one exactly. No cost.

Wind: the addon's default (unnormalised direction (1,0,1), wind_scale 1)
moved the base noise at 71 m/s, coverage 141, curl 35, detail 18 (+12.5
rising): far past real cumulus drift (5-15 m/s), and coverage outrunning
the base made the clouds boil. VolumetricClouds3 now aims the driver along
our wind's direction (`wind_direction` global, wandering) at
`meadow.drift_speed` m/s (default 8; measured ~7 m/s while easing in), with
coverage at the base's speed (`layer.coverage_wind_speed=1000`). Negative
drift_speed keeps the addon's own wind; `layer.coverage_wind_speed=2000`
restores its coverage speed. No cost (C# only, no shader change).

Multiple scattering (Meadow patch "scattering orders", Tailfin step 3,
`docs/perf/2026-12-20-clouds3-multiple-scattering/`): two addon settings.
`cloud_scattering_orders` (default 1) blends upstream's sun term towards
Tailfin's orders: the single scattering's phase is Tailfin's three lobes
(g 0.83 clamped, 0.44, −0.33) instead of one HG at `primary_phase_g`, the
multiple scattering's a broad mix of isotropic and g 0.3 instead of
`secondary_phase_g`, plus an isotropic third order towards the tops. The
extinctions stay upstream's: Tailfin's `exp(-1.32 τ)` / `exp(-0.34 τ)` on our
light march's optical depth turned thick cloud dark blue-grey.
`backlit_glow` (default 0.15) adds FableFlight's `cloud_glow` (a g 0.85
glow and a g 0.9 silver lobe, softly attenuated): towards a low sun the
cloud around it glows warm (sun colour) instead of going grey; 1, as in
FableFlight, blows the evening view out. `--volumetric3=cloud_scattering_orders=0,backlit_glow=0`
gives the old image exactly. Cost 0.066 ms. Omni lights keep upstream's term.

Cost, `--bench=5 --bench-quick`, RX 6800, Godot 4.8, default view, frame
without grass, GPU median ms (two runs each, noise ≤ 0.003 ms):

| clouds | frame | over none |
|---|---|---|
| none | 1.092 / 1.091 | |
| photo | 1.310 / 1.310 | 0.22 |
| SunshineClouds2 (ours) | 3.035 / 3.036 | 1.94 |
| SunshineClouds3, its defaults + ours | 5.342 / 5.339 | 4.25 |
| the same with our distance LOD (2026-12-20) | 3.430 / 3.429 | 2.34 |
| the same with the light from our sky (2026-12-20) | 3.425 / 3.427 | 2.34 |
| the same with scattering orders and backlit glow (2026-12-20; this run's none 1.098, before 3.452 / 3.454) | 3.521 / 3.518 | 2.42 |
| the same with the resolve's far pass (2026-12-20; none 1.095, before 3.510 / 3.510) | 3.312 / 3.310 | 2.21 |
| the same with sturdy history (2026-12-20; none 1.097, before 3.311 / 3.317) | 3.348 / 3.339 | 2.25 |
| cheap: `interlace=8,raymarch_resolution=4`, with sturdy history and the interlace weight cap (before 2.500 / 2.501) | 2.510 / 2.516 | 1.42 |
| **our default since 2026-12-20**: the cheap setting (before 3.354 / 3.334, none 1.096; after not yet measured, GPU busy with other programs; expected about 2.51) | | ≈1.42 |

One run per setting, from its defaults (frame without grass):

| change | frame |
|---|---|
| `interlace=4` (a quarter of the pixels traced per frame; default half) | 4.672 |
| `interlace=8` | 4.526 |
| `raymarch_resolution=4` (quarter; default half) | 4.440 |
| `cloud_shadows=false` | 5.280 |
| `light.shadow_samples=2` (default 4) | 4.338 |
| `max_steps=200` (default 600) | 3.860 |
| `coverage=0.45` (default 0.611) | 4.780 |
| `layer.enabled=false` (no clouds at all) | 2.017 |
| the same with `cloud_shadows=false` | 2.016 |
| `interlace=8,raymarch_resolution=4,max_steps=200,light.shadow_samples=2` | **2.693** (1.60 over none) |
| `interlace=4,max_steps=200,light.shadow_samples=2` | 2.860 |

- **About 0.93 ms is fixed**: with no cloud layer and no shadows it still
  costs that much, in its full-resolution passes. Half of SunshineClouds2's
  whole cost before a cloud is marched; the first thing to profile.
  Fixed 2026-12-20 (`docs/perf/2026-12-20-clouds3-fixed-overhead-fixes/`):
  with no layer, no shadows, no atmosphere and no reflections nothing runs
  (1.099 ms, as none); the resolve's far surface in its own pass saves
  0.20 ms at any cover (MSAA only). Both Meadow patches, image identical.
- The march itself scales with steps and sun samples far more than with the
  share of pixels traced.
- The cheap combination looks almost the same in a still frame, but not in
  motion: the far clouds at the horizon flicker like nearest-neighbour
  aliasing (seen by the user in the running game, 2026-12-19); the clouds
  overhead are mostly fine. Not fixed: the evaluation continues with its
  defaults (4.25 ms), where the far clouds still flicker, less.
  Likely cause (from the code, not tested): every noise is sampled at
  mip 0 at any distance (`sample_density`), and inside a cloud the step is
  `cloud_step_size` (10 m) at any distance, so far clouds undersample fine
  noise and far rays run out of `max_steps` at varying points. Tailfin drops
  the fine octaves and softens the edge with distance (`moisture()`'s
  `lod`).
- **Distance LOD** (our patch, 2026-12-20, `VENDOR.md`): detail and curl
  fade out with the pixel's footprint, and the view steps grow to it
  (`detail_fade_start` / `detail_fade_end` / `step_footprints` under
  Quality; `step_footprints=0,detail_fade_end=0` is upstream's march). It
  saves 1.9 ms with the image almost unchanged. The far clouds' per-frame
  noise is not lower, though (measured on frame sequences: it comes from
  the sampling over the base noise, not the detail). Whether the flicker
  in motion is gone is for the user to see
  (`docs/perf/2026-12-20-clouds3-distance-lod/notes.md`).
- **Sturdy frame reuse** (our patches, 2026-12-20, `VENDOR.md`,
  `docs/perf/2026-12-20-clouds3-frame-reuse/notes.md`): after Tailfin's
  resolve, the history is read with a Catmull-Rom filter where its four
  central texels all hold the pixel's surface and dropped where they don't
  (`sturdy_history`, Accumulation), and a camera cut drops it
  (`history_cut_distance` 50 m / `history_cut_angle` 30° in one frame).
  `max_interlaced_weight` (0.2) caps the weight a freshly traced texel gets
  when interlaced: at `interlace=8` it was 0.8 and every trace popped at
  cloud edges in motion. The cap leaves the default (Half) as it was. With
  both, the cheap setting `--volumetric3=interlace=8,raymarch_resolution=4`
  is as stable in a turn as the default (motion-compensated frame noise
  0.408 vs 0.413 at the horizon; it was 0.579) and 0.83 ms cheaper, but
  softer (4× fewer pixels traced). Sturdy history costs 0.03 ms and makes
  the default 2 % sharper in motion; still images are unchanged.
- **Default**: `interlace=2,raymarch_resolution=2` (the addon's). The cheap
  `interlace=8,raymarch_resolution=4` (0.83 ms less) was our default briefly on 2026-12-20 and was
  rejected by the user: too soft (`docs/perf/2026-12-20-clouds3-cheap-default/notes.md`). More-detail
  candidates: `docs/perf/2026-12-20-clouds3-more-detail/notes.md`.

Look, untuned: puffy tops, flat dark bases and a deck towards the horizon,
more cloud-like than our SunshineClouds2 setup; the photo cards still win
on light (warm backlit rims). Our motes draw in front of the clouds, as they
should. With the light from our sky (2026-12-20): cream-gold sunlit faces
and lavender-blue bases at golden hour, light blue-grey bases at noon,
softer contrast than before; the far deck turns quite saturated blue at
evening.

## Next

From `docs/sky-todo.md`:

1. A fair-weather look in F7 (coverage ~0.5–0.6, density, base height,
   ambient), then make it the default.
2. The cost at quarter resolution and fewer steps.
3. ~~Its ambient fed from the sky colours each frame.~~ Done 2026-12-20
   (above, "Light from our sky").
4. Then decide: volumetric near and photo cards far, volumetric only, or
   photo only; and whether to change the addon (our copy) for the haze at
   the clouds' distance, a cloud-shadow map, or speed.
5. **Cauliflower detail** (started 2026-10-21): the offline alligator
   displacement in the shader, off by default (F7 → Sky). Lobed silhouettes
   work with a gradient-based distance of the coarse shape; the shading of
   the lobes, the far clouds' aliasing and stray puffs in clear sky are
   open (`docs/visual/2026-10-21-alligator-volumetric/notes.md`).
