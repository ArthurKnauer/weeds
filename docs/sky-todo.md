# Sky to do

Sky, sun, clouds and time of day, kept apart from the grass list
(`docs/todo.md`). Background, models, projects and papers:
`docs/sky-research.md`. Finished items move to `docs/done.md` under
"Sky". Sky changes cost frame time too: follow the perf rule in
`CLAUDE.md`, and extend the bench to toggle each new sky feature.

Roughly in order; each step is usable on its own.

## 1. One atmosphere drives everything

- [ ] **Read the reference code first**: voithos'
  godot-precomputed-atmosphere (Godot 4.4, compute LUTs, compositor aerial
  perspective) and Hillaire's `UnrealEngineSkyAtmosphere`. Note what maps
  onto our compute setup (`GrassGpuField.cs`, `HzbEffect.cs`) and where
  the LUTs would live (global shader textures, like the canopy data).
- [ ] **Atmosphere model on the CPU, tested.** A C# `Atmosphere` (Rayleigh,
  Mie, ozone, planet radius; Earth defaults) with the transmittance along a
  ray by numerical integration. Unit tests: the sun's colour at 60°, 10°,
  2° and 0° elevation against values from Bruneton's or Hillaire's
  reference (or the Prague model via the `colour` library), and its
  monotonic reddening. This gives the sun colour and energy without a
  GPU readback.
- [ ] **Sun colour and energy from the atmosphere**, not the preset.
  `SceneSettings.ApplySun` takes them from the transmittance; the presets
  keep only what is not physics (haze amount, an artistic tint). Check:
  noon, golden hour and sunset screenshots; golden hour should land near
  today's look (`docs/visual/`), or the difference gets explained.
- [ ] **Hillaire LUTs on the GPU**: transmittance and multiple scattering
  (when the atmosphere changes), sky view (per frame), as compute passes.
  Parity test: the transmittance LUT against the C# model.
- [ ] **Sky shader reads the sky-view LUT** instead of the gradient. The
  sun disk gets the true 0.27° radius (a slider; keep ours as an option),
  limb darkening, and the transmittance colour. Bench, screenshots.
- [ ] **The grass's sky light follows**: `sky_common.gdshaderinc`'s
  `sky_gradient` (used by the fuzz) reads the same LUT, so grass and sky
  still match from one source. Or fit the three gradient colours from the
  LUT each frame on the CPU, which keeps the grass shaders as they are:
  try that first and compare.
- [ ] **Fog and haze from the atmosphere**: `fog_light_color` from the LUT's
  horizon in-scattering toward the sun, density from the Mie amount. Later
  replace Godot's fog with Hillaire's aerial perspective volume (a 32³
  froxel texture sampled in the terrain, grass and flower shaders, or a
  compositor effect as voithos does): then far hills turn blue at noon and
  orange toward the sunset.
- [ ] **Exposure over the day**: a curve of exposure over sun elevation
  (deterministic for bench and screenshots), so noon isn't blown out and
  twilight isn't black. Compare with Godot's auto exposure.

## 2. Time of day

- [ ] **Time runs**: `SunHours` advances with a day-length setting
  (minutes per day, 0 = stopped, the default so screenshots stay fixed),
  in F7 and on the command line. Stopped by T with everything else
  (`GameTime`).
- [ ] **Sky cubemap cost while the sun moves**: measure `Sky.process_mode`
  (automatic / incremental / real-time) and `radiance_size` with a moving
  sun; the ambient and reflections must follow without a hitch.
- [ ] **Twilight and night lighting of the meadow**: after sunset the sky
  is the only light; check the grass's translucency, sheen and glints
  degrade sensibly (they assume a sun). Belt of Venus and the Earth's
  shadow should come from the LUT; check.
- [ ] **Shadows at low sun**: long shadows near sunrise and sunset stretch
  the shadow map; check the canopy shadow and blade shadows, fade them as
  the sun sets.
- [ ] **Night sky** (later): stars (a catalogue texture, rotating with
  latitude and time), the moon with its phase and as a second light,
  the Purkinje blue shift (Jensen 2001).

## 3. Clouds

- [ ] **Cloud shadows on the meadow.** A scrolling 2D coverage texture
  (matching the cloud layer's noise and drift), projected along the sun
  onto the ground, multiplied into the sun term of the terrain, grass and
  flower shaders as a global. Godot has no directional light cookie; we
  don't need one. Probably the biggest visual win for the cost. Bench.
- [ ] **Photo clouds lit by the atmosphere**: `photo_lit_tint`, ambient
  and haze from the sun transmittance and the sky-view LUT instead of
  fixed colours, so they turn pink at sunset and grey after it.
- [ ] **Volumetric clouds: evaluate before building.** Vendored and wired
  as `--clouds=volumetric` (F7 → Sky → Clouds), 2026-10-20
  (`docs/volumetric-clouds.md`, `docs/done.md` → "Sky"): 2.49 ms over a clear sky with the
  plugin's defaults (photo clouds: 0.18 ms), untuned. Its settings are in
  F7 → Sky (shape, sizes, light, cost, drift, its own haze). Next: a
  fair-weather look, then the cost at quarter resolution and fewer steps. Bench
  SunshineClouds2 (compositor, compute ray-march, MIT) on the RX 6800 next
  to the grass budget, with screenshots against the photo clouds. If the
  cost is acceptable, decide between adopting it and our own Schneider
  2015 style ray-march (weather map, Perlin-Worley noise, Beer + powder,
  two-lobe phase, multiple-scattering octaves, quarter resolution with
  reprojection). Its weather map would then be the cloud-shadow map too.
  Connecting it to the atmosphere: `docs/sky-research.md` → "Atmosphere and
  clouds: how independent?" (feed its ambient, switch off its ground haze,
  drive `origin_offset`).
- [ ] **Photo cards far, volumetric near.** Volumetric clouds overhead and
  to the middle distance, the photo cards' far bands beyond; match colour,
  haze and coverage at the hand-over. Options for photo fidelity with
  dynamic clouds: `docs/sky-research.md` → "Photo fidelity with procedural
  clouds".
- [ ] **Relightable baked cloud cards (6-way lighting)**, if photo-quality
  cards should follow the sun: path-trace simulated clouds offline from six
  light directions. First card baked from the Cumulonimbus_Field_1
  VDBs; pipeline, pitfalls and next steps in `docs/six-way-cloud-cards.md`.
  In the game since 2026-10-21 as the relit tower (F7 → Sky → Relit tower,
  `--tower-bearing=`; 0.04 ms). Next: judge its look against the photo
  cards, then more cards (a texture array) and sharper bakes. Sharper:
  procedural cauliflower detail on the coarse VDB (alligator-noise
  displacement on a 20 m grid), the game's tower since 2026-10-21; tools,
  findings and next steps in `docs/cloud-detail.md`.
- [ ] **Look test: diffusion img2img on volumetric screenshots** (offline,
  Python, e.g. SD-Turbo) before any engine work on an asynchronous
  generated sky.
- [ ] **Cloud phase function**: if we march clouds or fog ourselves, use
  Jendersie & d'Eon 2023 (HG + Draine) instead of plain HG.

## Not doing (for now)

- Moving to a Godot fork with a built-in atmosphere (XoDot): reference
  only.
- The Prague sky model in real time: 100 MB+ data; use it only as a
  ground truth for tests.
- Physical light units: every light and emission would need retuning;
  relative units plus an exposure curve give the same look.
