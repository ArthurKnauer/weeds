# SunshineClouds3 (vendored)

- Source: https://github.com/Bonkahe/SunshineClouds3, folder
  `addons/SunshineClouds3/`
- Commit: `6d2d09a` (2026-11-13), plugin version 0.3 (early development:
  the upstream repository has this one commit)
- License: MIT, © 2025 David House (`LICENSE.txt`, copied from the root of
  the source repository)
- Left out: the upstream demo scenes and project files outside the addon
  folder

The commit that added this folder holds the upstream files unchanged, plus
this file and `LICENSE.txt`; every change of ours is a later commit. Our
changes against upstream:

    git log --oneline -- addons/SunshineClouds3

How the project uses it: `docs/volumetric-clouds.md`.

To update: diff the new upstream version against `6d2d09a`, copy it over in
one "update vendor" commit, then re-apply our changes and update the commit
above.

## Our changes

Each is marked "Meadow patch" in the code.

- **Distance LOD** (2026-12-20, `docs/perf/2026-12-20-clouds3-distance-lod/`).
  The view raymarch measures its footprint at each sample: the width a
  raymarch texel covers there. Detail noise and curl fade out with it
  (`detail_fade_start` / `detail_fade_end`, in footprints per detail-noise
  texel, default 1 / 8), and the cloud and coarse steps grow to
  `step_footprints` footprints (default 1; 0 = upstream's steps). The
  multiple-scattering shape is clamped at `cloud_step_size`, as in the
  skybox. Files: `Compute/SunshineClouds3Raymarch.glsl` (`sample_footprint`,
  `detail_lod_fade()`, `sample_layer_density()`, the raymarch's main),
  `Compute/SunshineClouds3Common.glslinc` (`params.lod` at 192, formerly
  `reserved_192`), `SunshineClouds3.gd` (the three settings under Quality,
  encoded at 192–200). The cloud frame went from 5.34 to 3.43 ms.
- **Scattering orders** (2026-12-20,
  `docs/perf/2026-12-20-clouds3-multiple-scattering/`). The directional
  lights' term in the view raymarch and the skybox march goes through
  `sun_scattering()`: upstream's (`upstream_ms()`) blended by
  `cloud_scattering_orders` towards Tailfin's three orders' phases
  (`scattering_phases()`, per light per ray), plus FableFlight's
  `cloud_glow` × `backlit_glow`. Files: `Compute/SunshineClouds3Raymarch.glsl`,
  `Compute/SunshineClouds3Common.glslinc` (`cloud_scattering_orders` at 300 and
  `backlit_glow` at 312, formerly `reserved_300` / `reserved_312`),
  `SunshineClouds3.gd` (the two settings under the phase settings, encoded at
  300 / 312). 0 / 0 = upstream exactly. +0.066 ms.
- **Resolve far pass** (2026-12-20,
  `docs/perf/2026-12-20-clouds3-fixed-overhead-fixes/`). With 3D MSAA the
  resolve runs twice: the main dispatch does the near surface for every
  pixel (and writes the identity, a = 1 / b = 0, without computing it where
  there is no cloud, no shadow and no atmosphere); a second dispatch
  (specialization constant `FAR_PASS`) reconstructs the far surface of
  silhouette pixels only, leaving groups without one before their tile
  load. The main shader no longer carries the far branch's registers.
  Files: `Compute/SunshineClouds3Resolve.glsl` (`FAR_PASS`, `main`;
  `msaa_near_image` now readable), `SunshineClouds3.gd` (`_pipeline()`
  takes a third constant, `resolve_pipelines` 16, the second dispatch).
  Image identical. −0.20 ms at any cloud cover.
- **Skip when idle** (2026-12-20, same notes). No layer, no cloud shadows,
  no atmosphere and no reflections: `_render_callback` returns before any
  pass and drops the viewport's state (history). File: `SunshineClouds3.gd`.
  The 0.93 ms of a clear sky go to ~0.
- **Sturdy history** (2026-12-20, `docs/perf/2026-12-20-clouds3-frame-reuse/`),
  after Tailfin's `cloud-resolve-shader.ts`. The resolve reads the history
  with a 5-tap Catmull-Rom filter (`sample_history_sturdy()`, negative lobes
  kept, so wisps don't blur away under repeated reprojection) and only
  where the four central history texels all pass `same_cloud_own()`;
  otherwise the history is dropped for that candidate. Specialization
  constant `STURDY_HISTORY` (`sturdy_history`, on). A camera cut
  (`history_cut_distance` 50 m, `history_cut_angle` 30° in one frame) clears
  `prev_view_projections` (`ViewportState.prev_camera`). Meadow patch (origin shift): `add_origin_shift()` (called by `scripts/VolumetricClouds3.cs` on `WorldOrigin.Shifted`) moves the history into the new scene coordinates first, so a floating-origin shift is no cut and reprojects correctly. Files:
  `Compute/SunshineClouds3Resolve.glsl`, `SunshineClouds3.gd` (settings under
  Accumulation, `_pipeline()` takes a fourth constant, `resolve_pipelines` 32).
  Off = upstream. +0.03 ms. Reprojection at the opacity-weighted cloud
  distance is upstream's already.
- **Origin shift** (2026-12-23, `docs/visual/2026-12-23-origin-shift-clouds/`).
  A floating-origin shift is no wind: `noise_wind_delta()` (new, static) adds
  the shift back to the base noise's step, which the driver's `origin_offset`
  moves too; `prev_view_projections` already carry it. Counted twice, the
  history was read a whole shift away and the clouds tore for over 20 frames.
  `add_origin_shift()` keeps the shift for it (`unapplied_noise_shift`) and
  moves the published shadow map's light space along
  (`meadow_shadow_world_to_light`), as the scene draws with the last map once
  more before the new one. The map's keys stay (`docs/visual/2026-12-23-small-faults/`):
  `carried_light_space()` (new, static) gives the next key the light space of the last,
  moved along (`shadow_world_to_light`), and with a moving sun holds it under the camera;
  the Shadow buffer's matrices are written again at the shift.
  File: `SunshineClouds3.gd`. No cost.
- **Time freeze** (2026-12-22, `docs/perf/2026-12-22-time-freeze-fix/`; 2026-12-23,
  `docs/visual/2026-12-23-moon-age/`). With time stopped and nothing changed
  the resolve holds the history (negative frame weight). A change of the
  lights (`lights_version`), params or layers first blends for
  `FROZEN_SETTLE_FRAMES`. The host calls `reset_history()` when the light
  jumps. Files: `SunshineClouds3.gd`, `Compute/SunshineClouds3Resolve.glsl`.
- **Interlace weight** (same notes). `max_interlaced_weight` (0.2) caps
  `current_frame_weight × interlace`, the weight of a freshly traced texel,
  by encoding `min(current_frame_weight, max_interlaced_weight / interlace)`
  at 260 when interlaced. File: `SunshineClouds3.gd`. The default (Half,
  0.1 × 2) is unchanged; 1 = upstream.
- **Release** (2026-12-20). `release()` frees the effect's GPU resources at
  once (runs its PREDELETE cleanup, then clears `rd`). `scripts/VolumetricClouds3.cs`
  calls it when the driver leaves the tree, after taking the effect off the
  compositor: after origin shifts something kept the effect alive past the
  RenderingDevice, which leaked its pipelines, shaders and buffers at exit and
  ran the cleanup against a dead device. File: `SunshineClouds3.gd`.
- **Fast day** (2026-12-23, `docs/visual/2026-12-23-time-and-sunset-controls/`).
  `meadow_least_weight` (0 = upstream): a floor for the new frame's weight in the history, set by the host
  while a day of under a minute runs. File: `SunshineClouds3.gd`. No cost.
- **Meadow shadows** (2026-12-21, `docs/perf/2026-12-21-cloud-shadows-meadow/`).
  `get_meadow_shadow()` (main thread) returns the shadow map as a
  `Texture2DRD`, its world-to-light transform, extent and whether it holds
  shadows, for the host's own lighting (`scripts/CloudShadows.cs`). The
  render thread records them where it updates the Shadow buffer
  (`meadow_shadow_*`, under `meadow_shadow_mutex`); `release()` empties the
  wrapper first; for an origin shift see "Origin shift".
  File: `SunshineClouds3.gd`. No cost.
- **Haze** (2026-12-21, rewritten 2026-12-23, `docs/visual/2026-12-23-haze-check/`). The resolve's
  `composite()` hazes the cloud light at the opacity-weighted cloud distance with `host_haze()`
  (`Compute/SunshineClouds3HostHaze.glslinc`), which calls the host's `aerial_lookup()`; the resolve
  includes `sky_haze`, `atmosphere_maths` and `aerial_lookup` from `res://shaders/` (plain GLSL) before it.
  Bindings 38-41. `SunshineClouds3Common.glslinc`: Params `aerial_sun` (512), `aerial_moon` (528),
  `aerial_view_proj` (640), `aerial_params` (704), `aerial_extinction` (720), 544-607 free.
  `SunshineClouds3.gd`: `PARAMS_BYTES` 512 -> 736 (with the light grid's), `meadow_aerial_textures` (4 RD
  RIDs) and `meadow_aerial` (32 floats), set by the host, any missing = off with one-texel stand-ins bound;
  `SET_INPUT_COUNT` + 4.
- **Adaptive step** (2026-12-21, `docs/perf/2026-12-21-clouds3-adaptive-step/`),
  after Tailfin's `cloud-raymarch-shader.ts:346,354-366`. In cloud the view
  step grows with the opacity in front of it, `1 + min(7, 8 * opacity)`
  times (at most 8x), and a view ray stops at 98 % opacity (was 99.5 %).
  Constants `ADAPTIVE_STEP_OPACITY`, `ADAPTIVE_STEP_MAX`, `OPAQUE_EXIT` in
  `Compute/SunshineClouds3Raymarch.glsl`. Saves ~0.65 ms of the default
  clouds; the image moves by under 1 % in a few px.
- **Light grid** (`light_cache`, off by default): the first directional
  light's sun march past its first step can come from a 256×256×64 R16F
  world-aligned grid of optical depth (RG16F since the bounced light), 82 km wide around the camera
  (`LIGHT_CACHE_SPAN`). Its sun path is longer the lower the sun
  (`light_grid_path()`: `light_march_distance` under a high sun, up to
  `light_cache_distance` 16 km, `light_cache_steps` 16 growing by
  `light_cache_growth` 1.26, after Tailfin's 21 km path), so low-sun shadows
  reach from cloud to cloud. The grid is baked by compute (the `light_cache`
  shader version, its push constants) into a second texture over
  `light_cache_update_interval` (16) frames, then swapped in
  (`_plan_light_cache()`); a sun jump, a teleport or a history reset rebakes
  it at once (`light_grid_stale()`). An origin shift moves it along
  (`_shift_light_cache()`). The view blends into the march over the outer
  7.5 % (`LIGHT_CACHE_FADE`). The view's code sits behind the define
  `LIGHT_GRID`, in raymarch versions of its own (`raymarch_light_grid`,
  `raymarch_msaa_light_grid`), compiled with the bake the first time the grid
  is on (`_ensure_light_cache_shaders()`); off, the plain versions' SPIR-V is
  byte for byte the march without the patch and no grid texture exists. Also:
  Params `light_cache_origin`, `light_cache_span` (608-639), raymarch binding
  36, bake image binding 37, `SET_INPUT_COUNT` + 1. Measured in
  docs/perf/2026-12-21-clouds3-light-grid/ (2 km prototype) and
  docs/perf/2026-12-22-clouds3-long-sun-path/.
- **Bounced light** (2026-12-23, `docs/perf/2026-12-23-cloud-bounced-light/`; `bounced_light`, 0 = off by default),
  our own code after an idea of Tailfin's and Cloud Lab's: sunlight that lit parts of the clouds scatter onto shaded ones
  near them. `Compute/SunshineClouds3BouncedLight.glsl` gathers it from the light grid into a 128x128x32 R16F grid over
  the same box, at `bounced_light_near` and `bounced_light_far` metres; the view reads it once per pixel at the cloud's mean
  distance (raymarch versions `..._bounced`, define `BOUNCED_LIGHT`, binding 43). The light grid is baked for it alone
  along `light_march_distance`, whatever `light_cache` says, and is RG16F now: g = the extinction. The grids move by whole
  voxels of the coarser one. Param `bounced_light` (592), `SET_INPUT_COUNT` + 2, `_light_grid_version()`. Off, nothing is
  baked and the plain raymarch runs. Not with the heightmap, not in the panorama.
- **Curvature** (2026-12-21, `docs/perf/2026-12-21-clouds3-curvature/`),
  Tailfin's paraboloid (`cloud-raymarch-shader.ts:58`): export `curvature`
  (Params `planet.w = -1`), heights `y + d²/(2 planet_radius)` from the
  camera with flat noise. `curved_planet()`, `planet_lowest_along()` and the
  curved branches of `planet_height()`, `planet_up()`, `height_crossings()`
  in `Compute/SunshineClouds3Common.glslinc`; `clip_to_layer()` and the
  shadow march's floor fallback in `Compute/SunshineClouds3Raymarch.glsl`;
  the light grid's floor in `_light_cache_heights()`.

- **History reset** (2026-12-22, `docs/visual/2026-12-22-cloud-controls/`). `reset_history()` (main
  thread; called by `scripts/VolumetricClouds3.cs` when the cloud seed changes) makes every viewport
  clear `prev_view_projections` and render its meadow shadow map anew (`shadow_keys_ready = 0`) on its
  next render, so a jump of the noise offsets doesn't reproject the old clouds. File: `SunshineClouds3.gd`
  (`ViewportState.history_reset`).
- **Evolution** (2026-12-22, `docs/perf/2026-12-22-clouds3-evolution/`, research in
  `docs/clouds3-evolution.md`). Clouds form, fade and deform, not only drift. (1) A second read of the
  coverage noise, in a frame rotated 37° with a 0.83× tile, drifting at `evolution_wind_speed` (600) and
  `evolution_angle` (40°) off the wind, adds `evolution_strength` × its deviation to the first's,
  normalised by 1/sqrt(1 + s²) around the noise's mean (0.477), so the mean and spread of the coverage
  (and what `cloud_coverage` means) stay the same; the base noise stays locked to the first read.
  (2) Tailfin's analytic flow (`cloud-motion.ts`): the sample point moves by a downwind shear ∝ h²
  (`evolution_shear` m at the ceiling) and a lift ∝ 4h(1-h) in ~6.5 km sin·cos cells riding with the base
  noise (`evolution_lift` m), no texture read; their amounts breathe on a clock of metres drifted. All
  0 = upstream (the defaults here; ours are set by `scripts/VolumetricClouds3.cs`). The driver's wind
  step is factored into `_move_layers()`, and `advance(seconds, aligned)` jumps the cloud time (the game's
  `--cloud-time`). Files: `Compute/SunshineClouds3Raymarch.glsl` (`sample_layer_density()`,
  `EVOLUTION_*`, `COVERAGE_MEAN`), `Compute/SunshineClouds3Common.glslinc` (`CloudLayer` 112 → 144
  bytes: `evolution_coverage`, `evolution_flow`), `Resources/CloudLayer.gd` (Evolution group),
  `SunshineClouds3Driver.gd`, `SunshineClouds3.gd` (`LAYER_BYTES`, the encoding). +0.11 ms.
- **Morphing speed** (2026-12-23, `docs/visual/2026-12-23-cloud-motion/`). `evolution_speed` and `detail_evolution_speed` on the
  driver (world units/s; -1 = both follow the wind, as before): how fast the flow's clock and the second coverage read, and the
  detail noise, move against the base noise, whatever the wind that carries all of them. File: `SunshineClouds3Driver.gd`
  (`_move_layers()`). No GPU cost.
- **Exposure** (2026-12-23, `docs/visual/2026-12-22-exposure-controls/`). `meadow_exposure` (set by
  `scripts/VolumetricClouds3.cs`, 1 = upstream) multiplies the clouds' light and their haze in the resolve's
  `composite()`: Godot has put the camera attributes' exposure multiplier into the image behind them, but not into
  what a compositor effect writes. In Params `aerial_extinction.w` (732), so no new bytes. Files:
  `Compute/SunshineClouds3HostHaze.glslinc`, `Compute/SunshineClouds3Common.glslinc`, `SunshineClouds3.gd`. No cost.
- **Low-sun tint** (2026-12-23, `docs/visual/2026-12-23-cloud-low-sun-tint/`). The first directional light's
  colour per view sample from the host's transmittance LUT at the sample's height and place on the curved ground
  (`low_sun_radiance()`, calling the host's `shaders/cloud_light.gdshaderinc`), blended with the light's one colour by
  the strength. `SunshineClouds3.gd`: `meadow_low_sun` (8 floats: the clouds' own direction, light above the air, strength,
  whether the scene's light is another body) and `meadow_transmittance`, set by `scripts/VolumetricClouds3.cs`; empty =
  off = upstream. The clouds may so be lit by the sun after the ground's light went to the moon; the shadow map keeps the
  scene's light. Params `low_sun` (544), raymarch binding 42, `SET_INPUT_COUNT` + 1. The skybox pass is without it.
  Files: `Compute/SunshineClouds3Raymarch.glsl`, `Compute/SunshineClouds3Common.glslinc`, `SunshineClouds3.gd`. +0.03 ms.
- **Droplet phase** (2026-12-23, `docs/visual/2026-12-23-cloud-phase/`). With `meadow_droplet` set (Params `droplet`,
  560; zero, the default = off) the direct lights' single scattering is Jendersie and d'Eon's 2023 fit
  (`cloud_droplet_phase()` in the host's `shaders/cloud_light.gdshaderinc`) instead of the three lobes and upstream's
  primary lobe, and the backlit glow loses its silver lobe (`scattering_phases()`, `direct_phase()`). Files:
  `Compute/SunshineClouds3Raymarch.glsl`, `Compute/SunshineClouds3Common.glslinc`, `SunshineClouds3.gd`. No cost.
- **Undulating base** (2026-12-23, `docs/visual/2026-12-23-cloud-shapes/`). `base_undulation` (m, on the layer; 0 = off =
  upstream) lifts the clouds' bases by up to that much in the evolution's lift cells (~6.5 km) plus a 4.3 km wave they bend, fading out to the ceiling.
  Only up, so all that clips to `cloud_floor` holds. The ambient's ground light starts at the lifted base
  (`layer_base()`). The cells now ride in `shape_offset`, the base noise's offset without its wrap to the tile: they are no
  fraction of the tile, so at a wrap (every 43 min at 8 m/s) the lift would jump. Files: `Compute/SunshineClouds3Raymarch.glsl`
  (`sample_layer_density()`, `cloud_ambient()`), `Compute/SunshineClouds3Common.glslinc` (`CloudLayer` 144 -> 160 bytes:
  `shape`), `Resources/CloudLayer.gd` (Shapes group), `SunshineClouds3Driver.gd`, `SunshineClouds3.gd` (`LAYER_BYTES`).
  Off +0.02 ms, 400 m +0.06 ms.
- **No repeat** (2026-12-23, same notes). `repeat_break` (0..1, on the layer; 0 = off = upstream) reads the base noise through
  a tilted matrix (`tilted_noise_rows()`, `REPEAT_BREAK_TILT`), bends both coverage reads by up to 5 km on slow waves and adds
  `REPEAT_BREAK_BIAS` to the noise so the same share of sky stays covered. Files: `Compute/SunshineClouds3Raymarch.glsl`
  (`sample_layer_density()`), `Compute/SunshineClouds3Common.glslinc` (`CloudLayer` 160 -> 208 bytes: `noise_bias`, `shape.w`,
  `noise_rows`), `Resources/CloudLayer.gd`, `SunshineClouds3.gd`. The specialization constant `SHAPES_U` (id 2) leaves unused
  shapes out of the view raymarch's pipelines (`shapes_used`, `SHAPES_VERSIONS`); all other passes compile them in and go by
  the layers' values. On +0.18 ms.
- **Octave warp** (2026-12-23, same notes). `octave_warp` (0..2, on the layer; 0 = off = upstream): the base noise warps the
  detail read and the detail warps a third octave 3x finer (`warped_detail()`), at the detail's own spread; the third octave for
  the view's samples only and faded with the footprint. Files: `Compute/SunshineClouds3Raymarch.glsl`,
  `Compute/SunshineClouds3Common.glslinc` (`CloudLayer.octave_warp`, was `pad2`), `Resources/CloudLayer.gd`,
  `SunshineClouds3.gd`. Bit 1 of `SHAPES_U`. +0.05 ms.
- **Clusters** (2026-12-23, `docs/visual/2026-12-23-cloud-clusters/`). `cluster_strength` (0..3, on the layer; 0 = off =
  upstream): two more reads of the coverage noise on tiles 2.1 and 4.3 times as large (`CLUSTER_TILES`), turned, riding in
  `shape_offset`, normalised so the coverage keeps its mean and spread. Files: `Compute/SunshineClouds3Raymarch.glsl`
  (`sample_layer_density()`), `Compute/SunshineClouds3Common.glslinc` (`CloudLayer` 208 -> 224 bytes: `clusters`),
  `Resources/CloudLayer.gd`, `SunshineClouds3.gd`. Bit 2 of `SHAPES_U`. +0.15 ms, none when off.
- **Glow through clouds** (2026-12-23, `docs/visual/2026-12-23-glow-through-clouds/`). The backlit glow is the host's
  `cloud_backlit_glow()` (`shaders/cloud_light.gdshaderinc`): its peak toward the light goes in thick cloud, which showed the sun
  and moon as a round spot. File: `Compute/SunshineClouds3Raymarch.glsl` (`sun_scattering()`, `GLOW_WEIGHT`). No cost.
- **Disks through clouds** (2026-12-23, `docs/visual/2026-12-23-disks-through-clouds/`). The sky behind a cloud shows by less than its
  transmittance where that is low: the sun's and moon's disks (`meadow_disks`, their radii as drawn, Params `disks`, 576) fade out between 60 and
  8 % of the light coming through, the stars below 8 % (`cloud_sky_visibility()` in the host's `shaders/cloud_light.gdshaderinc`). Zero = off
  = upstream. Files: `Compute/SunshineClouds3Resolve.glsl` (`composite()`), `Compute/SunshineClouds3Common.glslinc`, `SunshineClouds3.gd`. No cost.
- **Prototype cloud** (2026-12-24, `docs/visual/2026-12-24-recursive-cumulus/`). `set_prototype(texture, voxel)`: one cloud read from a volume of
  signed distances in place of the noise, a look test behind the host's `--cloud-prototype`. Only the `_prototype` shader versions
  (`PROTOTYPE`, `sample_prototype()`) carry it; unset, the plain versions load as before. Files: `Compute/SunshineClouds3Raymarch.glsl`,
  `SunshineClouds3.gd`.
