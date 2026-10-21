# Volumetric clouds (SunshineClouds2): integration and findings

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
- **Headless editor runs re-save open scripts.** They rewrite the scripts
  open in the editor's layout (here `GrassField.cs`, `SunGlobals.cs`) with
  tab indentation. Whitespace only: check `git diff -w` and don't commit
  them.
- **Script defaults.** `Script.GetPropertyDefaultValue` gives a GDScript's
  default values without an instance, which is how `Clouds` gets the
  addon's defaults; it works only in editor builds, so an exported game
  falls back to reading a live instance.

## Next

From `docs/sky-todo.md`:

1. A fair-weather look in F7 (coverage ~0.5–0.6, density, base height,
   ambient), then make it the default.
2. The cost at quarter resolution and fewer steps.
3. Its ambient fed from the sky colours each frame.
4. Then decide: volumetric near and photo cards far, volumetric only, or
   photo only; and whether to change the addon (our copy) for the haze at
   the clouds' distance, a cloud-shadow map, or speed.
5. **Cauliflower detail** (started 2026-10-21): the offline alligator
   displacement in the shader, off by default (F7 → Sky). Lobed silhouettes
   work with a gradient-based distance of the coarse shape; the shading of
   the lobes, the far clouds' aliasing and stray puffs in clear sky are
   open (`docs/visual/2026-10-21-alligator-volumetric/notes.md`).
