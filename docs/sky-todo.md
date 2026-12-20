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

- [ ] **SunshineClouds3 only: remove the other cloud types, clean up the F7
  panel.** Decided 2026-12-20. Inventory: `docs/clouds-removal-inventory.md`
  (~31 MB of assets/addons go). Each step is one commit.
  1. **New baseline first.** Benches, screenshots and tests run photo clouds
     without player settings (`Clouds._mode`, 13cc035). Make SC3 the mode
     for every run; take the bench (with/without grass, `--bench-quick`
     twice) and the default screenshot as the new baseline in
     `docs/perf/<date>-clouds3-baseline/`; set `GrassBench.GrassBudgetMs`
     to ~10 % above (grass cost may move with SC3's GPU share). Check:
     build, unit tests, bench output for shader errors.
  2. **SC3 panel scheme** (before removing anything, so settings can be
     compared at once): `VolumetricClouds3.Get`/`Default`, a "clouds3:"
     scheme in `GameTuningPanel.cs`, rows in `main_tuning.json`:
     quality (`interlace`, `raymarch_resolution`, `cloud_step_size`,
     `max_steps`, `detail_fade_start`/`_end`, `step_footprints`,
     `light.shadow_samples`), look (`cloud_scattering_orders`,
     `backlit_glow`, `ambient_occlusion`, `meadow.sky_ambient`,
     `meadow.sun_color`, `meadow.ambient_scale`), wind
     (`meadow.drift_speed`, coverage wind), frame reuse (`sturdy_history`,
     `max_interlaced_weight`, `history_cut_distance`/`_angle`), layer
     (coverage, density, scale, heights). Mark rows that need the effect
     rebuilt (resolution/interlace buffers?) and rebuild on change. Test:
     rows name real addon properties, defaults match. Check: build, unit
     tests, smoke `tuning`.
  3. **Remove SunshineClouds2**: `addons/SunshineClouds2/`, its code in
     `Clouds.cs`, the "volumetric:" scheme and 51 rows, its 2 tests,
     `project.godot` entry if any. Check: build, unit tests, smoke
     `tuning`; screenshot identical to step 1.
  4. **Remove photo clouds and towers**: `CloudField`, `CloudLayout`,
     `CardShadow`, `TowerField`, `SixWayCard`, `six_way.gdshaderinc`, the
     sky shader's card/tower code, `assets/clouds/`, cloud tools, their
     tests and parity shaders, `main.tscn` node `Clouds/Photo`, PerfPanel
     features (add an SC3 one), cloud shading views, `--tower-*` flags.
     Check: build, unit tests, smoke `shading`, `lighting`; bench
     (shader errors) + screenshot: sky pixel-identical to step 1 unless
     the sky shader's leftovers changed it (explain).
  5. **Simplify `Clouds.cs`**: drop `CloudMode` (or keep SC3/none), saved
     player value migration, `--clouds=` values; menu option if any.
     Check: build, smoke `menu`, `lighting`.
  6. **Panel clean-up**: remove remaining rows for removed systems; check
     "global:" rows still bind. Check: smoke `tuning`.
  7. **Docs**: CLAUDE.md lines on cloud modes, `volumetric-clouds.md`
     trimmed to SC3, VENDOR notes, this file's photo/SC2 items to
     "Not doing", removed docs per the user's answer.
  **Answers (user, 2026-12-21):** no "none" mode for the player (step 5
  drops `CloudMode`); delete the photo / six-way / SC2 docs
  (`cloud-detail.md`, `six-way-cloud-cards.md`, `hybrid-cloud-lighting.md`,
  the SC2 part of `volumetric-clouds.md`); delete
  `tools/cloud_volumetric_compare.sh`; the grass bench runs with the
  clouds **off** (steadier grass numbers). So step 1 becomes: bench,
  screenshot and test runs keep a bench-only "clouds off" switch (not a
  player mode; also the clear-sky reference for measuring the clouds'
  cost, today's `--clouds=none`), screenshots and the normal game use SC3.
  Cloud preset still open: `docs/perf/2026-12-20-clouds3-more-detail/`
  (1 old default … 5 max); the user picks once the F7 rows exist.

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
  **2026-12-19:** SunshineClouds3 (the same author's rewrite, Godot 4.8)
  vendored and wired as `--clouds=volumetric3`; looks more cloud-like than
  our SunshineClouds2 setup but costs 4.25 ms at its defaults (SunshineClouds2
  1.94 ms, photo 0.22 ms), and the far clouds at the horizon flicker in
  motion. Numbers, settings and findings: `docs/volumetric-clouds.md` →
  "SunshineClouds3". Chosen as the base to improve with Tailfin's ideas
  (next item) instead of porting Tailfin whole.
- [ ] **SunshineClouds3: improvements from Tailfin.** Tailfin
  (https://github.com/felixpy/tailfin, MIT, three.js WebGPU, read on
  2026-12-19) has the best real-time cloud lighting we found; its cloud code
  is in `src/atmosphere/clouds/` (TSL shader code in TypeScript, well
  commented). Port its ideas, not its code, into our copy of SunshineClouds3
  (`addons/SunshineClouds3/`, vendored unchanged at `6d2d09a`). Mark each
  patch in the code ("Meadow patch", as in SunshineClouds2) and list it in
  its `VENDOR.md` → "Our changes".
  Setup: Godot 4.8 at
  `~/projects/Godot_v4.8/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64`.
  Our wiring and defaults are in `scripts/VolumetricClouds3.cs`
  (`OurDefaults`: its atmosphere and skybox off, screen-space shadows);
  `--volumetric3=key=value,…` sets any setting for a run. Measure each step
  as a performance change (`CLAUDE.md`): `--bench=5 --bench-quick
  --clouds=volumetric3`, frame without grass against `--clouds=none`
  (baseline 2026-12-19: 5.34 vs 1.09 ms), two runs before and after, and
  before/after screenshots with `--clouds=volumetric3`. Bench and
  screenshots are still frames: flicker and smearing need the user to look
  in motion (give them the launch command, without `--background`). A
  Godot editor open while the addon's files change drops its GDScript
  classes from the class cache on the next C# build ("Could not find type
  CloudLayer"): ask the user to restart it. Steps, each usable on its own:
  1. **Less detail with distance** (the horizon flicker). `sample_density`
     in `Compute/SunshineClouds3Raymarch.glsl` reads every noise at mip 0
     at any distance, and inside a cloud the march steps
     `cloud_step_size` (10 m) at any distance, so far clouds alias and far
     rays run out of `max_steps` at varying points. Tailfin
     (`cloud-scattering.ts`, `moisture()` and its `lod` argument) fades out
     the fine octaves and widens the edge smoothstep as the distance grows;
     its march (`cloud-raymarch-shader.ts`) grows the step in empty air
     and re-marches only the stretch where a coarse step crossed a
     boundary. Do the same with the pixel's footprint at the sample
     (distance × angle per pixel): fade the detail noise (and the curl
     warp) out, let the in-cloud step grow with distance. Should also save
     time. Check: the user sees no flicker at the horizon.
     *Done 2026-12-20; the user checked the horizon in motion: looks okay*
     (`docs/perf/2026-12-20-clouds3-distance-lod/notes.md`, "Distance LOD"
     in `VENDOR.md`). Footprint = distance × the angle of a raymarch
     texel. Detail and curl fade from 1 to 8 footprints per detail texel
     (`detail_fade_start` / `_end`), both steps grow to 1 footprint
     (`step_footprints`). Cloud frame 5.345 → 3.432 ms (cost over a clear
     sky 4.26 → 2.34 ms; detail fade alone −0.17 ms, the steps the rest);
     the grass 0.485 → 0.508 ms, within budget. The images barely differ:
     a slightly softer far deck, nothing near the camera. Measured from
     frame sequences (`--write-movie`, still camera), the per-frame noise
     of the far clouds doesn't drop: it comes from the sampling (jitter,
     a random pixel per 2×2 block) over the base noise, whose 130 m texels
     are ~3 per footprint at the horizon, not from the detail. Tailfin's
     wider edge (the cut averaged over the footprint) cut that noise by
     9–26 % but filled the gaps between far clouds (opaque haze at 0.32/m
     over a grazing path), so it was dropped. If flicker shows up again:
     average opacity rather than density at the horizon, or steadier
     sampling there (step 5).
  2. **Ambient from our sky.** Without its atmosphere SunshineClouds3's sky
     light is a fixed fraction of the sun's irradiance
     (`Compute/SunshineClouds3Resolve.glsl`, `sky_light`), so the clouds
     stay grey-neutral under a warm evening sky. First, without a shader
     change: set `ambient_color`, `ground_color` and `ambient_energy` each
     frame from the sky preset's colours in `VolumetricClouds3.Update`.
     Then as Tailfin does (`cloud-scattering.ts`, `cloudRadiance`): sky
     colour from cloud base to top by height, times the sample's sky
     visibility, plus ground bounce.
     *Done 2026-12-20, C# only* (`docs/perf/2026-12-20-clouds3-sky-ambient/notes.md`;
     `scripts/CloudSkyLight.cs`, `VolumetricClouds3.UpdateSkyLight`). Its
     sky light was a fixed grey at any time of day, and its sunlight white
     (our sun's colour never reached it; its solar spectrum made it bluish).
     Now each frame: ambient = our sky gradient's cosine-weighted mean over
     the upper hemisphere (+ sun glow), in scene units (4.8× its old value at
     golden hour), ground bounce = meadow albedo × (sun + sky), sunlight =
     our sun's colour, white balanced; and `ambient_occlusion` 0.75 so a
     quarter of the sky light reaches past the cloud above. The ambient alone
     hardly shows (bases see no sky through the cloud above), the sun colour
     alone turns the clouds sepia; together with the 0.25 floor: cream-gold
     sunlit faces, lavender-blue bases at evening, light blue-grey bases at
     noon. Cost unchanged (cloud frame 3.425 vs 3.423 ms). The shader part
     (height colour, base → top, plus a visibility floor, as Tailfin) was
     measured and dropped: the height colour is subtle (bases +12 levels with
     the floor, invisible without) and costs 0.036 ms (its accumulator in the
     march); the floor is free but upstream's `ambient_occlusion` gives
     nearly the same image. The patch is kept in that folder. Open: the far
     deck goes quite saturated blue at evening (`meadow.ambient_scale`), base
     contrast is lower than before (taste; the user to judge).
  3. **Multiple scattering.** SunshineClouds3 adds one empirical term
     (`ms_volume` × `secondary_phase` in the raymarch's light loop).
     Tailfin's `cloudPhase` and `cloudRadiance` use three orders: a
     three-lobe single-scattering phase (g 0.83 clamped, 0.44, −0.33), a
     broader second order (g 0.3), an isotropic third, each with a softer
     extinction (`exp(-1.32 τ)` direct, `exp(-0.34 τ)` scattered).
     FableFlight (https://github.com/FableFlightTeam/FableFlight, MIT,
     `src/shaders/clouds.wgsl`, `cloud_glow`) adds a glow term so backlit
     thick cloud doesn't go grey. The aim is the photo cards' warm backlit
     rims; compare against them in screenshots.
     **Done (2026-12-20, Meadow patch "scattering orders",
     `docs/perf/2026-12-20-clouds3-multiple-scattering/`):** Tailfin's
     phases for the orders (three-lobe single, broad second, isotropic
     third) and FableFlight's glow (`backlit_glow` 0.15), +0.066 ms. Its
     extinctions (`exp(-1.32 τ)`, `exp(-0.34 τ)`) were tried and dropped: on
     our optical depth they turned thick cloud dark blue-grey; upstream's
     stay. Clouds around a low sun now glow warm with brighter rims, as the
     photo cards; bodies away from the sun are a little darker than before
     (noon undersides too). Open: that darkening (the user to judge), glow
     strength (1 blows out the evening view; 0.15 is taste).
  4. **A lighting cache instead of the sun march per sample**
     (`light_transmittance`; 4 samples by default, 2 saved ~1 ms). Tailfin
     (`cloud-volume.ts`, `cloud-window.ts`) keeps the density and the
     sun's transmittance in 3D grids that move with the camera without
     shifting their contents (near 256×256×56 at 160 m, far 208×208×32 at
     1.2 km; the sun path 18 steps, each 26 % longer), recomputed only
     when the weather or the sun changes and only for strips that scroll
     in; each view sample adds one short sun sample (52 m) for the fine
     detail. Tailfin relights the whole grid on any sun change; ours moves
     with the time of day, so relight a slice per frame and blend. Gives
     long shadows between towers and the cloud-shadow map (item above)
     almost for free. The largest step; plan it first.
     **Outcome (2026-12-20, piece 0 measured, not built):** design in
     `docs/clouds3-lighting-cache.md`. After steps 1–3 the sun march costs
     far less than the design assumed: frame without grass at
     `shadow_samples` 4 / 2 / 1 / 0 = 3.509 / 3.160 / 2.989 / 2.774 ms
     (two runs each, noise ≤ 0.002; clear sky 1.096). The whole march is
     0.735 ms, the fine first sample the cache keeps 0.215, so the cache
     can save at most 0.52 ms minus its fetches and update (est. 0.1–0.25):
     about 0.3–0.4 ms, the threshold set before building, and no more than
     `shadow_samples=2` gives for free (0.35 ms, coarser march). Stopped
     before code. The cache's value is now the look (long sun path, long
     shadows between towers) and the cloud-shadow map, not the speed.
  5. **Sturdier frame reuse**, only if the cheap interlaced settings are
     wanted again (`interlace=8,raymarch_resolution=4` flickers at the
     horizon in motion). Tailfin's `cloud-resolve-shader.ts`: a bicubic
     resolve that keeps its negative lobes (wisps stay sharp), the four
     central history texels must agree on visibility, reprojection at the
     opacity-weighted cloud depth, history dropped on camera cuts.
     *Done 2026-12-20, the user to check in motion*
     (`docs/perf/2026-12-20-clouds3-frame-reuse/notes.md`, "Sturdy history"
     and "Interlace weight" in `VENDOR.md`). Catmull-Rom history read where
     the four central texels agree, else dropped; camera cuts (50 m / 30° in
     a frame) drop it; opacity-weighted reprojection was upstream's already.
     The cheap setting's flicker was not the history filter but the trace
     weight: interlaced, a fresh texel went in at `current_frame_weight` ×
     8 = 0.8 and popped; `max_interlaced_weight` 0.2 caps it (the default
     is unchanged). Measured on a turning camera (`--turn=20`, 60 frames,
     each frame against the previous one warped by the known turn): horizon
     noise cheap 0.579 → 0.408, default 0.407 → 0.413; sharpness in motion
     +2 % (default), +5 % (cheap, against the cap alone). Cost: default
     3.314 → 3.344 ms, cheap 2.500 → 2.513 (0.83 ms below the default, but
     visibly softer). Still images unchanged (≤ 310 px differ).
     *Outcome 2026-12-20*: the user approved the cheap setting as our default
     (`OurDefaults`, `docs/perf/2026-12-20-clouds3-cheap-default/notes.md`), then rejected it
     as too soft: the default is back to 2 / 2, and more-detail presets are compared in
     `docs/perf/2026-12-20-clouds3-more-detail/notes.md`. Still frames
     soften slightly at cloud edges and the horizon (RMSE 1.1-1.6 %). Cloud frame 3.344 →
     2.516 ms (−0.83; two runs, 0.001 apart; clear sky 1.097). Old default:
     `--volumetric3=interlace=2,raymarch_resolution=2`.
  **Fixed overhead** (not from Tailfin; profiled 2026-12-20 with RGP,
  `docs/perf/2026-12-20-clouds3-fixed-overhead/notes.md`): 0.93 ms with no
  cloud layer and no shadows (2.017 vs 1.090 ms), half of it the MSAA
  handling (0.48 ms with MSAA off). Per pass (capture, ms): the resolve
  0.60 (full res; its MSAA version has 256 VGPRs, 2 waves per SIMD, and
  no early-out), raymarch interlace pass 2 0.21 (reprojection, a chain of
  dependent fetches), the MSAA composite 0.11 (two per-sample full-screen
  draws), the transparent pass after it +0.12. Fixes, by saving: the
  resolve's far-surface branch into its own pass (~0.2–0.3 ms), MSAA
  depth read once with a constant sample count (~0.1–0.15), composite
  only where needed with `gl_SampleMask` (~0.05–0.1), raymarch pass 2
  folded into the resolve (≤ 0.2), all passes skipped with no layer.
  Outcome (2026-12-20, `docs/perf/2026-12-20-clouds3-fixed-overhead-fixes/`):
  the far-surface pass and the skip when idle kept, the image identical.
  Default 3.510 → 3.311 ms (−0.20), no layer 2.026 → 1.099 (fixed overhead
  0.93 → 0). MSAA depth read once and the composite (discard, per-pixel
  draws) measured no saving and were dropped; `gl_SampleMask` fails Godot's
  pipeline check. Raymarch pass 2 into the resolve not tried.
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
