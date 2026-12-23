# Sky to do

Sky, sun, clouds and time of day, kept apart from the grass list
(`docs/todo.md`). Background, models, projects and papers:
`docs/sky-research.md`. Finished items move to `docs/done.md` under
"Sky". Sky changes cost frame time too: follow the perf rule in
`CLAUDE.md`, and extend the bench to toggle each new sky feature.

Roughly in order; each step is usable on its own.

## 1. One atmosphere drives everything (Hillaire 2020)

Decided 2026-12-21: make the sky physical before more haze or cloud look
work; Hillaire's small per-frame LUTs, not Bruneton (clean at the horizon
from the ground, the air can change every frame, aerial perspective with
cloud shadows built in). Bruneton stays in the addon as a look reference
(`docs/visual/2026-12-21-bruneton-sky/`). Each step: bench as a perf
change, screenshots noon / golden hour / sunset / horizon / `--height=150`
against today's look, unit tests where there is logic.

1. [x] **Read the reference code** *(done: `docs/hillaire-sky-plan.md`)* (research only, no Godot runs):
   voithos' godot-precomputed-atmosphere (Godot 4 compute LUTs, compositor
   aerial perspective) and sebh's UnrealEngineSkyAtmosphere. Write
   `docs/hillaire-sky-plan.md`: the LUTs, their sizes and update rates,
   where each lives in our code (compute like `GrassGpuField.cs` /
   `HzbEffect.cs`, results as global shader textures), units against our
   relative units, and the order of the steps below. Done when: the plan
   names files and passes for every step.
   Lessons from the Bruneton experiment (19003e7): decide the brightness
   units and white balance between the atmosphere and our scene up front;
   check clouds against a low sun (they went dark brown) as soon as the
   clouds take the sky's light (step 6).
2. [x] **`Atmosphere` model in C#, tested.** Rayleigh, Mie, ozone, planet
   radius (one value, shared with the clouds' curvature R); transmittance
   by numerical integration. Unit tests: the sun's colour at 60°, 10°, 2°,
   0° against Bruneton/Hillaire reference values, monotonic reddening.
   Done when: tests pass.
3. [x] **Sun colour and energy from the atmosphere.** `SceneSettings.ApplySun`
   takes them from the transmittance; presets keep only non-physics
   (turbidity/haze amount, humidity, an artistic tint). Done when: golden
   hour lands near today's look or the difference is explained.
4. [x] **Transmittance and multiple-scattering LUTs on the GPU** (rebuilt
   when the air changes). Parity test against the C# model. Done when:
   parity within a stated tolerance, cost measured.
5. [x] **Sky-view LUT per frame; `sky.gdshader` reads it** instead of the
   hand-tuned gradient. Sun disk at the true 0.27° (a slider), limb
   darkening, transmittance colour. Keep the old sky behind a setting for
   comparison until the user signs off.
6. [x] **Everything lit by the sky follows**: the grass's sky light
   (`sky_common.gdshaderinc` / `sky_gradient`; first try fitting the
   gradient colours from the LUT on the CPU), the radiance cubemap /
   ambient, and the clouds' ambient (`CloudSkyLight`) and sun colour. Done
   when: grass, clouds and sky come from one source (test or parity check).
7. [x] **Aerial perspective volume** (32³ froxels over the view, per frame)
   replaces the maths inside `haze_of()` (`shaders/sky_haze.gdshaderinc`):
   per-channel extinction (far hills blue at noon, orange at sunset),
   real height fall-off (air ~8 km, particles ~1.2 km) instead of 60 m,
   valley mist / inversion layer as a preset parameter. All users of
   `haze_of()` (terrain, far ring, grass, flowers, boulders, cloud
   resolve) follow; also the reflection clouds, motes, fade ball. Replaces
   cloud to-dos 3–5. *Done 2026-12-22 (Hillaire mode; docs/visual/2026-12-22-hillaire-aerial):
   the clouds get the analytic fallback, not the froxels; motes, fade ball and reflection clouds
   unchanged; a brightness step stays at the far ring's edge from 150 m.*
8. [x] **Cloud shadows in the aerial perspective** (light shafts): sample
   the cloud-shadow map while building the froxels. Replaces cloud to-do 9. *Done 2026-12-22:
   visible from height, not at eye height.*
9. [x] **Weather parameters**: turbidity, humidity (whiter, denser haze),
   smoke tint as preset and F7 values, changing smoothly at run time. *Done 2026-12-22
   (docs/visual/2026-12-22-hillaire-weather): weathers Clear, Hazy summer, Humid morning, Smoky; the
   mist is part of the look; a change blends over 3 s.*
10. [x] **Exposure over the day**: a deterministic curve over sun
   elevation; compare with Godot's auto exposure. *Done 2026-12-22: `DayExposure`, Hillaire only,
   closing again into the night (the moon is hand-tuned).*

## 1b. After the Hillaire sky (2026-12-22, the user's list, in this order)

1. [x] **Hillaire is the only sky** (done 2026-12-22,
   docs/visual/2026-12-22-old-sky-removed): remove the old hand-tuned sky's code,
   options, settings, flags (`--sky`, F7 entry, `sky_model` branches, old
   preset colour fields, `FallbackSkyFraction`, old haze maths). Images must
   match today's `--sky=hillaire` pixel for pixel (or explain); grass gets
   back the branch overhead (~0.007 ms).
2. [x] **Grey band past the far ring** (done 2026-12-22,
   docs/visual/2026-12-22-far-ground; shared shaders/far_meadow.gdshaderinc) (from height, user screenshot
   2026-12-22): the ground below the horizon beyond 2.4 km is flat grey
   (`atmo_ground_radiance`). Take its colour from the far terrain (or extend
   the ring); no step at the ring's edge.
3. [x] **Screen-space sun shafts: comparison shots** *2026-12-22: the user keeps them (only rays at eye height; 0.1 ms; `docs/visual/2026-12-22-sun-shafts/`).* on/off at eye height
   and from height, golden hour and sunset, for the user's decision.
4. [x] **Physical moon and stars** (done 2026-12-22, docs/visual/2026-12-22-moon-stars:
   Yale BSC5 stars, moon place/phase/light, the moon's own sky view, pre-exposure): moon brightness/colour/phase physically
   scaled against the Hillaire sun; stars from a real catalogue
   distribution (magnitude → brightness, B-V → colour temperature, point
   size not "bold"), extinction and twilight fade through the atmosphere.
   Fix the red-brown moonlit cloud cut-outs.
5. [x] **Hillaire loose ends** (done 2026-12-22, docs/visual/2026-12-22-hillaire-loose-ends): the clouds read the aerial-perspective
   froxels; per-channel extinction on surfaces (FOG is one amount); haze on
   motes, fade ball, reflection clouds. *Done: froxels in the clouds' resolve
   (haze_of() past 32 km), per-channel transmittance (ALBEDO/EMISSION tint,
   SCENE_HAZE_OUTPUT), the fade ball. Motes left (≤ 50 m, invisible); the
   addon's reflection clouds are unused. Moonlit haze stays under "Night sky, rest".*
6. [x] **Main menu cloud controls** below time of day and wind: cloud
   coverage and cloud seed. *Done 2026-12-22: World tab sliders, `--cloud-coverage=`, `--cloud-seed=`, F7 `meadow.seed`; docs/visual/2026-12-22-cloud-controls.*
7. [x] **Clouds evolve with the wind** (not only drift): research what
   SunshineClouds3 and Tailfin do, then build. *Done: second coverage read
   + Tailfin's shear/lift flow, `meadow.evolution` (on), +0.11 ms
   (`docs/perf/2026-12-22-clouds3-evolution/`).*
8. [~] **In-world volumetric sun shafts through the clouds** (crepuscular
   rays: huge lit columns of air under broken cloud). Research first:
   why the aerial-perspective cloud shadows (step 8) are invisible at eye
   height (air too thin? froxel resolution / 32 km range? shadow map
   resolution?), what real conditions make them (aerosol / humidity /
   sun angle), and documented solutions (Hillaire's AP shadows, UE
   volumetric fog + cloud shadow, Nubis, Frostbite, epipolar sampling,
   Tailfin, Godot volumetric fog with a cloud-shadow density/light
   texture). Then a plan with cost *est.*; maybe a weather knob.
   *Research done (`docs/volumetric-sun-shafts.md`); the user: build after
   item 7: options 1+2 (shadowed air on the sky above the horizon, finer
   froxel columns) plus a hazy shaft weather; option 3 (per-pixel march)
   only if still too soft.*
   *Options 1+2 built (2026-12-22, docs/visual/2026-12-22-world-shafts/): the sky above the horizon
   subtracts the clouds' shadowed in-scatter up to their floor, froxels 96 × 54 × 32; +~0.01 ms. Partial:
   physical but a smooth 5–7 % darkening of the sky under a cloud's shadow, no visible bands even in
   `--weather=hazy-summer`. Next: option 3 (per-pixel march), for the user to decide.*
   *Debugged (2026-12-22, docs/visual/2026-12-22-shaft-debug/; views `shaft-slice`, `-froxel`, `-ray`,
   `-sky`, `-map` in the P cycle or `--debug-view=`, test maps `--shadow-test=stripes|hole|full`): the
   chain is correct end to end (a test hole shows a lit column, up to 74/255 in the image). The shafts
   are missing at the source: at golden hour the shadow map is 93 % opaque (the low sun's slant path
   through the layer), the air out to 32 km uniformly shadowed; at noon its gaps are cloud-sized blobs
   seen across. Next, for the user: range (froxels and the map farther toward the sun) and gaps in the
   low-sun map before option 3.*
   *Conditions checked (2026-12-22, docs/visual/2026-12-22-shaft-conditions/): with broken cloud
   (coverage 0.45) and the sun 17–27° high the air does hold radial shafts (`shaft-ray`: 0.4–0.7
   contrast across the sky), but in the final image they come out as a smooth 5–8/255 darkening whose
   variation across columns is under 1/255: invisible, also from 150 m. The low-sun map does not close
   the clouds' gaps (cov 0.4: 72 % lit vs 52 % clear sky at the sun's elevation; hazy default: 3 % vs
   5 %), so no map fix. The limit is the magnitude of the shadowed in-scatter, not range, map or
   resolution: option 3 and range would sharpen and extend a ~1/255 signal. Next, for the user: why the
   loss is so small at these poses (the in-scatter share of the first 32 km vs the sky, the haze's
   scattering) before any more build.*

## 2. Time of day

- [x] **Time runs**: `SunHours` advances with a day-length setting
  (minutes per day, 0 = stopped, the default so screenshots stay fixed),
  in F7 and on the command line. Stopped by T (since 2026-12-23 alone, Shift+T freezes everything)
  (`GameTime`). *Done 2026-12-22 (docs/visual/2026-12-22-time-runs/): `SceneSettings.DayLength`
  via `DayClock`, `--day-length=<min>`, F7 and the World tab; default image pixel-identical;
  pops at the sun/moon light switch not yet checked frame by frame.*
  *2026-12-23 (docs/visual/2026-12-23-time-and-sunset-controls/): up to 24 h on a logarithmic slider; T stops sun, moon and
  stars alone, Shift+T freezes everything.*
- [x] **Sky cubemap cost while the sun moves**: measure `Sky.process_mode`
  (automatic / incremental / real-time) and `radiance_size` with a moving
  sun; the ambient and reflections must follow without a hitch.
  *Done 2026-12-22 (docs/perf/2026-12-22-sky-cubemap-moving-sun/): bench step `sunsweep`; automatic @128
  0.055 ms, no hitch, but it steps every 8 frames in a fast day; days under 10 min switch to realtime @256
  (0.15 ms). Pops at dusk fixed: the grass fuzz's sunset glow and the sun shafts followed the light (sun→moon
  switch), shafts cut hard at 0°. Default image identical.*
- [x] **Twilight and night lighting of the meadow**: after sunset the sky
  is the only light; check the grass's translucency, sheen and glints
  degrade sensibly (they assume a sun). Belt of Venus and the Earth's
  shadow should come from the LUT; check.
  *Checked 2026-12-22 (docs/visual/2026-12-22-twilight-low-sun): every grass term follows the one light
  (sun or moon) at its energy, the switch is smooth, the Belt of Venus and a ~3° Earth's shadow show.
  Open: dusk brightness rises again into nautical twilight (exposure Curve and pre-exposure both
  compensate), gold low moonlight (Purkinje), black ground under a low moon (moonlit sky ambient).*
- [x] **Shadows at low sun**: long shadows near sunrise and sunset stretch
  the shadow map; check the canopy shadow and blade shadows, fade them as
  the sun sets.
  *Checked 2026-12-22: no acne or cut-off at 2.5° sun (stills), canopy shadow depth-based; shadows fade
  with the sun's energy, no pop at the sun→moon switch (docs/visual/2026-12-22-twilight-low-sun).*
- [x] **Night sky**: stars (a catalogue texture, rotating with
  latitude and time), the moon with its phase and as the light (done in 1b item 4).
- [x] **Moonlit haze and sky light**: the moon in the aerial-perspective froxels and the sky light
  read back (clouds' ambient, the grass's sky gradient).
  *Done 2026-12-22 (docs/visual/2026-12-22-night-sky-rest): not a switch but the sum. The froxel march adds
  the moon's single scattering + MS beside the sun's, and the sky-light pass adds the moonlit sky (its
  irradiance and the moon's sky view in the gradient texels), both × a weight (`AtmosphereLuts.MoonLightWeight`:
  0 while the moon's direct light is < 1/1000 of the sun's, 1 from 1/100, i.e. from just before sunset), so the
  day's image is unchanged (a shader variant, `ATMO_MOON`, runs only then) and nothing pops (sweep
  20.0–21.0 h). Cost at night +0.023 ms. The ground under a low moon
  stays dark: Godot's ambient already had the moonlit sky (the cubemap); the darkness is the exposure
  (open: exposure item below).*
- [x] **Purkinje blue shift** (Jensen et al. 2001): per pixel on the HDR image before tonemapping
  (`PurkinjeShift`/`PurkinjeEffect`, `shaders/purkinje.glsl`): rods' share from the absolute luminance
  (photopic above 4 cd/m², scotopic below 0.01), scotopic luminance shown at chromaticity (0.25, 0.25).
  Runs only with the sun below 2° (bench step `purkinje`, 0.034 ms). *Done 2026-12-22; the gold low
  moonlight turns near neutral, moonlit clouds blue-grey.*
  *2026-12-23: strength control "night blue" (F7, `--night-blue=`), and "sunset brightness" (F7, `--sunset-brightness=`) with a
  default 0.7x at the horizon (docs/visual/2026-12-23-time-and-sunset-controls/).*
- [x] **Exposure through dusk and night** *Done 2026-12-22 (docs/visual/2026-12-22-exposure-adaptation): the
  camera's multiplier moves by day, only the pre-exposure below the horizon; the evening darkens steadily to a dim
  moonlit meadow; `--night-brightness=`, F7. Found: Godot 4.8 counts the camera's multiplier twice in the sky's
  ambient, and the clouds and the haze's in-scatter not at all (at sunset the clouds are 3.2x too dark against the
  sky). The clouds and haze fixed 2026-12-23 (docs/visual/2026-12-22-exposure-controls, `--cloud-haze-exposure=`, F7);
  the double ambient fixed 2026-12-23 (docs/visual/2026-12-23-ambient-exposure): the sky shader divides one multiplier out
  of the radiance map, and the pre-exposure opens further from a low sun down, so the meadow stays about as bright and the
  evening and night sky is brighter.*
- [x] **Eye adaptation** *Done 2026-12-22 (same folder): Godot's auto exposure within ±0.6 stops of the day curve
  (`EyeAdaptation`), 0.01 ms; off in benches, screenshots and tests (`--eye-adaptation=on`), Esc menu and F7.
  Limits: its key is set for 1080 lines (Godot's metering skips part of the picture at other sizes).*
- [x] **Milky Way** *Done 2026-12-22 (docs/visual/2026-12-22-milky-way): NASA's Deep Star Maps scaled to the
  Pioneer 10/11 photometry (20.35 mag/arcsec² in Sagittarius), the catalogue's stars cut out, 0 ms by day, ≤ 0.015 ms
  at night. Visible on moonless nights since the dark adaptation (next item).*
- [x] **Moonless nights** *Done 2026-12-23 (docs/visual/2026-12-22-exposure-controls): the pre-exposure opens up to 26x (20x until the ambient fix) as
  the moonlight goes, 0.8 millilux of starlight on the ground; `--dark-adaptation=`, `--starlight=`, F7; a full moon's
  night keeps its exposure. The moon's age: `--moon=` and F7 (Sky, Sun position).*
  *Idea (2026-12-22, not built): when the moon's ground irradiance beats the sun's, dispatch the
  froxel pass with the moon's direction and irradiance (the moon's ParamBlock, as SkyViewMoon) instead
  of the sun's: no extra cost; needs a cross-fade in twilight (a second volume, +0.034 ms) to avoid a pop.*

## 3. Clouds

- [x] **Cloud shadows on the meadow.** Done 2026-12-21: SunshineClouds3's own
  shadow map in the sun term (`docs/volumetric-clouds.md` → "Cloud shadows on
  the meadow"). Was: A scrolling 2D coverage texture
  (matching the cloud layer's noise and drift), projected along the sun
  onto the ground, multiplied into the sun term of the terrain, grass and
  flower shaders as a global. Godot has no directional light cookie; we
  don't need one. Probably the biggest visual win for the cost. Bench.
- [x] **Clouds: check in motion (the user).** *2026-12-21: the user: motion looks ok.* Stills can't show these:
  interlace 8 at full resolution (c9330b4; edges popping or smearing when
  turning? fallback interlace 4, +0.85 ms); the cloud shadows on the meadow
  (79f9be7: match the clouds overhead, drift with them, pop when the map
  re-renders every 12 frames?) and the long evening shadows (fade 10°,
  4dc9dc8). Launch without `--background`, e.g. `--sun=13,6,48` for noon.
- [x] **Earth curvature for the clouds.** Done 2026-12-21: Tailfin's
  paraboloid (layer height = y + d²/2R, R = 6360 km), `meadow.curvature`, on
  by default; far clouds now sink to the horizon (786 m at 100 km).
  +0.02 ms. `docs/volumetric-clouds.md` → "Earth curvature",
  `docs/perf/2026-12-21-clouds3-curvature/notes.md`.
- [x] **Cheaper cloud shadows in the grass.** The shadow-map read moved from
  every pixel to once per blade (at its root, in the flat `v_dither_keep_roll`
  group): clouds-on grass 0.535 -> 0.515 ms, clouds off unchanged (0.49).
  The cards (`grass_cards.gdshader`) still read per pixel.
  `docs/perf/2026-12-21-cloud-shadow-per-blade/notes.md`.
- [x] **Horizon haze shared by ground, plants and clouds; terrain to 2.4 km**
  (2026-12-21, Tailfin comparison item 1): `haze_of()` in
  `shaders/sky_haze.gdshaderinc`, one file for the scene shaders (`FOG`)
  and the cloud resolve; parameters from `scripts/Haze.cs`. Frame +0.024 ms
  (clouds off), +0.048 (on); `docs/perf/2026-12-21-horizon-haze/notes.md`.
  Left: per-channel extinction, skybox/reflection clouds.
- [x] **Cheaper far terrain ring** (2026-12-21): the ring (instance uniform
  `far_ring`, same terrain.gdshader) skips the near detail layers, glints and
  the far relief's slope samples, all invisible past 600 m. Pixel-bound;
  0.118 -> 0.077 ms at 40 m, 0.311 -> 0.204 ms at 150 m;
  `docs/perf/2026-12-21-cheap-far-ring/notes.md`.
- [ ] **Tailfin comparison follow-ups** (`docs/clouds3-tailfin-comparison.md`,
  2026-12-21; in this order after the haze):
  - [x] Blue-noise ray jitter (golden-ratio per frame) instead of PCG white noise.
    Tried, no visible or measurable gain, not taken: docs/perf/2026-12-21-clouds3-blue-noise/.
  - [x] Longer steps as the ray grows opaque, exit at T < ~0.02: taken, step up to 8x, exit at 98 %, -0.65 ms (`docs/perf/2026-12-21-clouds3-adaptive-step/`).
  - [x] Skip detail noise in cloud cores: tried, no gain after the adaptive step (detail fetches are at the edges), not taken (`docs/perf/2026-12-21-clouds3-core-detail/`).
  - [x] Lower interlace while the camera turns: built as `meadow.turn_interlace`, off by default; the smear at interlace 8 measured under half a grey level, 4 costs +0.2-0.4 ms while turning (docs/perf/2026-12-21-clouds3-turn-interlace). Also fixed: movie runs read the player tuning.
  - [x] Sun light on a coarse grid (= the lighting cache): prototype built,
    off by default (`light_cache`). It looks the same as the march, and
    `shadow_samples=2` is worse at noon. Cost: +0.05 ms baked every frame,
    about −0.06 ms if amortised, so not a speed-up. Left open: a long sun
    path from the grid for low-sun shadows
    (`docs/perf/2026-12-21-clouds3-light-grid/`).
- [ ] **Clouds: next steps (2026-12-21, actionable, in this order).** Each as
  a perf/look change (CLAUDE.md): bench `--bench-quick --clouds=on`, poses
  noon / backlit `--sun=19.5,6,52` / side, before/after screenshots.
  1. [ ] **Long sun path from the light grid** (low-sun shadows). *Built 2026-12-22, off by
     default (F7, Clouds: quality and cost, or `--volumetric3=light_cache=true`; `docs/perf/2026-12-22-clouds3-long-sun-path/`):
     up to 16 km, long cloud-on-cloud shadows at a low sun, noon unchanged; −0.03 to +0.04 ms spread
     over 16 frames, +1.6 to +1.8 ms if rebaked every frame. Open: the user decides on the default.* Bake 12–18
     steps over 10–20 km into the `light_cache` grid (Tailfin's 21 km path);
     compare low-sun poses against the 2 km march. Done when: screenshots
     show longer cloud-on-cloud shadows at a low sun, cost stated; decide
     with the user whether the grid becomes the default.
  2. [x] **Grid code behind a shader define.** *Done 2026-12-22
     (`docs/perf/2026-12-22-clouds3-long-sun-path/`): off, the shader is byte for byte the
     unpatched march's; −0.012 ms, 0 px.* The `light_cache` patch costs
     0.018 ms when off; compile it out unless on. Done when: grid off is
     pixel-identical and cost-equal to the unpatched march.
  3. [x] **Per-channel haze extinction.** *Done by the Hillaire loose ends (1b item 5, acc80bc):
     `SCENE_HAZE_OUTPUT` (haze.gdshaderinc) tints ALBEDO/EMISSION by T_rgb / mean T in grass, cards,
     terrain, boulders, fade ball. 2026-12-23: the clouds' resolve runs the same `aerial_lookup()`
     (aerial_lookup.gdshaderinc; `haze_of()` is gone), numeric parity test against surfaces and the C# model in
     TestRunner.Haze.cs (clouds = surfaces within 1e-6; docs/visual/2026-12-23-haze-check/).* Godot's `FOG` takes one amount:
     write the hazed colour in the scene shaders instead (or `FOG.rgb` with
     a per-channel blend), keep `haze_of()` the single source; check far
     hills turn bluer than near ones. Done when: clouds and terrain use the
     same per-channel maths (parity test), cost stated.
  4. [x] **Haze on everything left.** *Done except two, on purpose (1b item 5, acc80bc/db8e1b8):
     the fade ball takes the scene haze; the motes still use Godot's fog (≤ 50 m, the haze there is
     invisible); the addon's reflection clouds are unused. Horizon check 2026-12-23, eye height to 1500 m, noon to
     moonless (docs/visual/2026-12-23-haze-check/): fixed a black band past 32 km under a full moon and a step there at
     low sun. Left, not the haze: the ground past the ring (2.4 km) is too dark at dusk and on moonless nights, as
     Godot counts the camera's exposure twice in the ambient light on the ring. (Fixed the same day,
     docs/visual/2026-12-23-ambient-exposure; what is left there is direct light: the ring takes 0.7 to 0.9 of the
     plane's under a high sun or a full moon. That too since, docs/visual/2026-12-23-small-faults: the plane takes the ring's
     light and colour patches.)* The addon's skybox/reflection clouds,
     the motes and the fade ball still use Godot's fog: move them onto
     `haze_of()` so nothing pops out of the haze. Done when: a horizon
     pose shows no object with a different haze.
  5. [x] **Warm sun scatter in the near haze.** *Hillaire sky: the froxels' Mie phase (step 7).* The grass lost Godot's
     `fog_sun_scatter` tint; add a sun-direction term to `haze_of()` (or
     check the glow lobes are enough). Compare a low-sun pose toward the
     sun against before 1a5fed4.
  6. [x] **Low-sun tint from cloud base to top** (orange base, white tops). *Done 2026-12-23
     (`docs/visual/2026-12-23-cloud-low-sun-tint/`), on by default: the clouds' direct light by the air's transmittance at
     each sample's height, the Earth's shadow included, so they glow red for ~20 minutes after sunset. +0.03 ms. F7,
     Clouds: look, "low-sun tint, base to top"; 0 is the old image.*
     The one-frame step at 20.27 h seen there was the moon's cloud shadow map dimming the haze the sun still lights: fixed the same day
     (`docs/visual/2026-12-23-small-faults/`).
  7. [x] **Varying cloud base height** and **coverage that doesn't tile**. *Done 2026-12-23
     (`docs/visual/2026-12-23-cloud-shapes/`): the bases undulate by up to 400 m, on by default, +0.06 ms (F7, Clouds: layer,
     "base undulation"). What repeated was the base noise, every 16.6 km; "no repeating pattern" there breaks it, off by default:
     +0.18 ms, visible only from high up, and every seed becomes another sky. Open: the user decides on that default.*
  8. [x] **Octave warping** (each noise octave warps the next) for detail. *Done 2026-12-23 (same notes), on by default: frayed,
     billowy edges, +0.05 ms. F7, Clouds: layer, "fine edges (octave warp)"; 0 is the image without it.*
     Found on the way: the haze and the ground step by a few levels at an origin shift under some skies (seed 496), as the lagging
     cloud shadow map is rendered anew; the smoke step `origin` fails there. *Fixed 2026-12-23 (`docs/visual/2026-12-23-small-faults/`).*
  9. [x] **Light shafts from the cloud-shadow map** *(Hillaire sky step 8)* (air between the clouds
     and the ground).
  10. [ ] **Speed, if needed:** empty-space probes with step-back; coarse-hit
     re-march only where dense (τ > 0.12). Details and Tailfin file:line for
     6–10 in `docs/clouds3-tailfin-comparison.md`.
  Not now: grass cards (postponed far, polygon grass is the focus).
- [ ] **SunshineClouds3: improvements from Tailfin.** Tailfin
  (https://github.com/felixpy/tailfin, MIT, three.js WebGPU, read on
  2026-12-19) has the best real-time cloud lighting we found; its cloud code
  is in `src/atmosphere/clouds/` (TSL shader code in TypeScript, well
  commented). Port its ideas, not its code, into our copy of SunshineClouds3
  (`addons/SunshineClouds3/`, vendored unchanged at `6d2d09a`). Mark each
  patch in the code ("Meadow patch") and list it in
  its `VENDOR.md` → "Our changes".
  Setup: Godot 4.8 at
  `~/projects/Godot_v4.8/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64`.
  Our wiring and defaults are in `scripts/VolumetricClouds3.cs`
  (`OurDefaults`: its atmosphere and skybox off, screen-space shadows);
  `--volumetric3=key=value,…` sets any setting for a run. Measure each step
  as a performance change (`CLAUDE.md`): `--bench=5 --bench-quick
  --clouds=on`, frame without grass against `--clouds=none`
  (baseline 2026-12-19: 5.34 vs 1.09 ms), two runs before and after, and
  before/after screenshots. Bench and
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
- [ ] **Look test: diffusion img2img on volumetric screenshots** (offline,
  Python, e.g. SD-Turbo) before any engine work on an asynchronous
  generated sky.
- [x] **Cloud phase function**: Jendersie & d'Eon 2023 (HG + Draine) instead of plain HG. *Built 2026-12-23
  (`docs/visual/2026-12-23-cloud-phase/`), off by default: F7, Clouds: look, "droplet size", or
  `--volumetric3=meadow.droplet_diameter=20`. Clouds beside and opposite the sun get darker, undersides too; it wants the
  postponed indirect light first. No cost. Open: the user decides on the default.*

- [x] **Sun and moon glowed through opaque clouds** (user, 2026-12-23; `docs/visual/2026-12-23-glow-through-clouds/`): about 90 % the
  clouds' backlit glow, about 10 % the haze in their shadow; not the disk or the bloom. Both now lose their peak toward the light
  behind thick cloud; silver linings and thin cloud stay. No cost. Smoke step `glow`.

- [ ] **Postponed (user, 2026-12-22): indirect light in the clouds**, needed before
  the long sun path can be the default: `docs/clouds-indirect-light-todo.md`.

## Not doing (for now)

- Moving to a Godot fork with a built-in atmosphere (XoDot): reference
  only.
- The Prague sky model in real time: 100 MB+ data; use it only as a
  ground truth for tests.
- Physical light units: every light and emission would need retuning;
  relative units plus an exposure curve give the same look.
- Photo clouds lit by the atmosphere, photo cards far with volumetric
  near, relightable six-way cloud cards (the relit towers): the photo
  clouds and towers were removed for SunshineClouds3 only (2026-12-21).
- Evaluating SunshineClouds2 against the photo clouds: settled,
  SunshineClouds3 is the cloud system; SunshineClouds2 removed
  (2026-12-21).
