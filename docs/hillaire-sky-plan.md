# Hillaire sky: implementation plan

Step 1 of `docs/sky-todo.md` §1. This is research only: no Godot runs, no code changes. It is based on
voithos/godot-precomputed-atmosphere (Godot 4 compute LUTs plus a compositor
aerial-perspective pass, GDScript, RGBA32F, every LUT rebuilt in `_process`)
and sebh/UnrealEngineSkyAtmosphere (`Resources/RenderSkyRayMarching.hlsl`,
`SkyAtmosphereCommon.hlsl`, `RenderWithLuts.hlsl`), read against our
code at 19003e7. Estimates are marked *est.*; RX 6800 costs are guesses
scaled from voithos' RTX 4090 numbers (`docs/sky-research.md`) and from our
own compute passes.

## Decisions taken up front

### Brightness units and white balance

**We stay in our relative units, and the atmosphere does not bring physical radiance.**
In the Bruneton test (19003e7) the noon sky came out teal and the golden hour
brown. The addon fed a real solar spectrum and `radiance_scale = 1` into a scene whose
exposure, sun energy and tonemapper (`tonemap_mode = 4`, AgX) are tuned to
relative values. Hillaire's model is linear in the solar irradiance, so one
scalar and one RGB white point are enough to line the two up:

- **Solar irradiance at the top of the atmosphere** `E0 = K · W` (RGB).
  - **`W`, the white balance (von Kries):** `W = 1 / T(θ_ref)`, normalised to luminance 1,
    where `T(θ_ref)` is the transmittance from the ground to a sun at
    θ_ref = 60° elevation. The midday sun at the ground is then exactly white
    `(1,1,1)`, just as our presets author it today. Lower suns redden *relative to*
    that white, and the sky's blue is relative to it too. This is what an eye or a
    camera with daylight white balance sees. Without it the scene goes cyan or teal,
    as Bruneton did.
  - **`K`, the energy scale:** chosen so that the sun's `LightEnergy` at θ_ref equals
    today's daytime preset energy (Morning 1.9). `K = 1.9 / lum(W·T(θ_ref))`.
- **Sun light:** `Sun.LightColor = normalize_lum(W·T(θ))` and
  `Sun.LightEnergy = K · lum(W·T(θ))`. The colour is kept separate from the energy, so the
  Godot light keeps a colour ≤ 1. `CanopyShadow` gets the same pair (as it does today).
- **Sky radiance** from the LUTs is computed with `E0 = K·W`, so it is in the
  same units as the sun light. A Lambertian white surface lit by sky and
  sun then has the ratio between them that the model predicts. Today that ratio is set by hand
  (sky colours as global params and the environment's ambient).
- **Exposure** stays fixed (today's camera attributes) until step 10. Step 10
  adds a curve over sun elevation.
- **Clouds (SunshineClouds3):** the addon atmosphere stays off
  (`atmosphere_enabled=false`, as in `OurDefaults`) and `radiance_scale = 1`. The sun
  colour is ours (`meadow.sun_color`, already on). It reads colour × energy from our
  light, so it is in our units automatically. The ambient (`CloudSkyLight` /
  `meadow.sky_ambient`) is replaced by the model's sky irradiance divided by π in our units, at
  cloud height (step 6). `FallbackSkyFraction` stays only for the old sky.
  The unit test that guards it stays.

### Planet radius: one value

There is one constant, `Atmosphere.PlanetRadiusKm = 6360` (sebh and Bruneton use the same
value), and the atmosphere top is at +100 km. `VolumetricClouds3` pushes it to the addon's
`planet_radius` (the curvature `d²/2R` already uses that export). The LUT
compute gets it in its parameter buffer. A unit test checks that the two are equal.
The camera sits at `R + max(camera_y_world, 0)/1000 + 0.001` km. The world origin
shift (WorldOrigin) must be undone so that height is world height.

### The old sky stays selectable

*Superseded 2026-12-22: the old sky was removed, see "Old sky removed" after step 10.*

- A global shader parameter `sky_model` (int, project setting, default `0` until the user signs
  off, then `1`), set by `SceneSettings.SkyModel` (enum `HandTuned`,
  `Hillaire`). It has a CLI flag `--sky=old|hillaire`, an F7 tuning entry and a
  pause-menu toggle only if wanted.
- Every consumer branches on it uniformly (a coherent branch with negligible cost; benched
  in step 5): `sky.gdshader`, `sky_common.gdshaderinc` (`sky_gradient`),
  `haze_of()` callers through `haze.gdshaderinc`, `SceneSettings.ApplySun`,
  and `VolumetricClouds3.CloudSkyLight`.
- In the old mode the LUT passes don't dispatch, so its cost is zero and the image is
  identical to today's. This is checked by a pixel diff against a pre-change screenshot in every step.
- Screenshot pairs are named `<pose>-old.png` and `<pose>-hillaire.png`.

### Presets map to physical parameters

`LightingPreset` (scripts/Presets.cs) gets an `AtmosphereLook` record. It holds only things that are
not physics, or the knobs of the physics:

| field | maps to | default |
|---|---|---|
| `Turbidity` (1–10) | Mie scattering/extinction × turbidity (sebh base 3.996e-3 / 4.40e-3 km⁻¹) | 2 |
| `Humidity` (0–1) | Mie scale height 1.2 → 2.0 km, phase g 0.8 → 0.7, absorption share 10 % → 2 % (whiter, denser haze) | 0.3 |
| `Ozone` (0–2) | × ozone absorption (0.650, 1.881, 0.085)e-3 km⁻¹, tent at 25 km ± 15 km | 1 |
| `Tint` (RGB) | artistic multiplier on the sky and the AP in-scatter only (not the sun), default white | (1,1,1) |
| `MistHeight`, `MistDensity` | the inversion layer (step 7), replacing `FogHeight`/`FogHeightDensity` | as today |

`SunColor`, `SunEnergy`, `SkyZenith/Horizon/Sunset`, `FogColor` and `FogDensity` stay
in the record, but only the old sky reads them. Golden hour (captured from the
scene in `CaptureLighting`) keeps its captured old values and gets default
`AtmosphereLook`s. A "golden hour" is then a sun position, not a colour.
Smoke (step 9) is a Mie absorption tint (`SmokeTint`, an albedo per channel).

### LUTs (all RGBA16F unless noted, written by compute and published as global shader textures)

| LUT | size | format | rebuilt | global name | cost RX 6800 *est.* |
|---|---|---|---|---|---|
| Transmittance | 256 × 64 | RGBA16F | when the air parameters change | `atmo_transmittance` | 0.01 ms |
| Multiple scattering | 32 × 32 | RGBA16F | after transmittance | `atmo_multiscatter` | 0.1–0.2 ms (64 dirs × 20 steps) |
| Sky view | 192 × 108 | RGBA16F (R11G11B10 if it bands no worse) | every frame (camera height, sun) | `atmo_skyview` | 0.02 ms |
| Sky ambient | 8 × 1 | RGBA16F + async readback | every frame (or each 4th) | `atmo_ambient` | < 0.01 ms |
| Aerial perspective | 32 × 32 × 32 froxels, 0–32 km, squared slices | RGBA16F (rgb in-scatter, a = mean transmittance; per-channel T in a second 3D texture only if the hue at sunset needs it) | every frame | `atmo_aerial` | 0.03–0.05 ms, +0.02 with cloud shadows |

The total is ≤ 0.1 ms per frame *est.* in steady state. Bruneton cost +0.52 ms.
While the weather changes (step 9) the
transmittance + MS rebuild is amortised: at most one rebuild every 4 frames, and the parameters are
interpolated.

`atmo_ambient` texels: 0 = sky irradiance on an upward plane at the ground,
1 = the same at cloud height (2 km), 2–5 = horizontal planes facing ±sun and
the two sides, 6 = ground-reflected (albedo 0.3), 7 = sun transmittance at cloud
height. The C# side reads it back asynchronously (`rd.TextureGetDataAsync`, one
frame late) for the clouds' addon parameters and for the environment's
ambient colour. Shaders sample it directly.

Shared code, as one source of truth:
- `shaders/atmosphere_maths.gdshaderinc` holds the plain GLSL. That covers the density profiles, phase
  functions, ray/sphere intersection and the LUT UV mappings (sebh's
  `UvToLutTransmittanceParams`, `SkyViewLutParamsToUv` with its non-linear latitude,
  which is dense at the horizon). It has no Godot built-ins, by the same rule as `sky_haze.gdshaderinc`.
  The compute shaders include it through `GdShaderGlsl.Translate` (as `GrassGpuField` does), and
  `sky.gdshader` and the spatial shaders include it directly. The SunshineClouds3
  resolve can then use the same mappings if it ever needs to.
- `scripts/Atmosphere.cs` is a pure C# model with no Node: the same formulas,
  used for the sun on the CPU and as the parity reference.

### Order and agent grouping

| agent | steps | why together |
|---|---|---|
| A | 2 + 3 | pure C# model, then its first consumer (the sun). No GPU. Fast tests. |
| B | 4 + 5 | the GPU LUT host, then the sky that reads it. The toggle lands here. |
| C | 6 | every sky-light consumer, plus the low-sun cloud check. Its own step because it carries the highest risk. |
| D | 7 + 8 | the AP volume and its cloud-shadow sampling share the same pass. |
| E | 9 + 10 | weather blending and exposure, both tuning on top of the finished system. |

Each agent commits its step(s) with screenshots and notes, and the coordinator shows the
user the images before the next agent starts.

### Screenshot poses (all steps)

These are the ones from the Bruneton notes, so comparisons stay valid. Common flags: `--fixed-fps 60 --
--windowed --background --clouds=on --screenshot=…`:

| pose | flags |
|---|---|
| noon | `--sun=13,6,48` |
| golden | `--sun=19,6,48` |
| sunset | `--sun=19.7,6,48` |
| horizon-golden | `--sun=19,6,48 --pitch=2` |
| height150-golden | `--sun=19,6,48 --height=150` |

Each pose has `-old` / `-hillaire` versions, saved in `docs/visual/<date>-hillaire-step<N>/`. Steps that are
performance-relevant also get the `docs/perf/` before/after pair (CLAUDE.md).

---

## Step 2: `Atmosphere` model in C#, tested (agent A)

- **Add** `scripts/Atmosphere.cs`. It contains:
  - `record AtmosphereParams`: Rayleigh β (5.802, 13.558, 33.1)e-3 km⁻¹ with H 8 km, Mie
    scattering 3.996e-3 and extinction 4.40e-3 km⁻¹ with H 1.2 km and g 0.8, ozone absorption
    (0.650, 1.881, 0.085)e-3 km⁻¹ in a tent at 25 km of half-width 15 km, ground albedo 0.3,
    `PlanetRadiusKm` 6360 and top 6460 km. These are sebh's defaults. Plus `FromLook(AtmosphereLook)`.
  - `Vector3 Transmittance(float heightKm, float cosZenith, int steps = 40)`: an
    integration with the midpoint rule, returning 0 when the ray hits the ground.
  - `Vector3 SunAtGround(Vector3 sunDir, float heightKm)` = W·T, plus the `K`, `W`
    constants from the decisions above.
- **Tests** go in `tests/TestRunner.Atmosphere.cs`:
  - Vertical ray, closed form: `T = exp(-(βR·HR(1-e^{-100/HR}) + βMext·HM(1-e^{-100/HM}) + βO3·15 km))`, within 1e-4.
  - The sun at 60°, 10°, 2° and 0°: the colour is normalised and monotonically reddening, (r/b) rising.
    T at 0° stays > 0 (no NaN at the horizon). Values are compared with a 2000-step
    brute-force integral of sebh's formulas written in the test, within 0.5 %.
    Fixed expected numbers are written down once from that, with the source noted.
  - White balance: `normalize_lum(W·T(60°)) == (1,1,1)` within 1e-5.
  - Planet radius: `Atmosphere.PlanetRadiusKm` equals what `VolumetricClouds3` pushes to the addon's `planet_radius`.
- **Bench:** none (no runtime change). **Screenshots:** none.
- **Done when** the tests pass and `dotnet build` is clean.
- **As built (2026-12-21), deviations:**
  - The integration is a midpoint rule over `t = L·u²` (steps dense near the
    start, where the air is thickest), not uniform: 40 uniform steps are 0.8 % off a
    20000-step integral at 10°, the u² mapping stays within 0.25 % at 60/10/2/0°.
    **The GPU transmittance LUT (step 4) must use the same mapping** for parity.
  - Closed-form vertical test: within 1e-5 at 400 steps (the integrator converges) and
    2e-4 at the default 40 (the ozone tent's kink costs 1.5e-4 in blue), not 1e-4 at 40.
  - Reference values (sebh's air, 1 m up, 20000-step Python integral): T(60°) =
    (0.9316, 0.8489, 0.7311), T(10°) = (0.7132, 0.4596, 0.2217), T(2°) = (0.3313,
    0.0854, 0.00617), T(0°) = (0.1070, 0.00963, 5.24e-5).
  - `W` and `K` are fixed by the *default look's* air (turbidity 2, humidity 0.3), not
    by sebh's: hazier presets then dim and redden the sun against today's white (step 9).
    W = (0.918, 1.007, 1.170), K = 2.24.
  - `FromLook` at humidity 0 gives a Mie absorption share of 10 % (sebh's 4.40/3.996 is
    9.2 %), as the table says.
  - The planet radius reaches the addon through `VolumetricClouds3.OurDefaults["planet_radius"]`
    (it was the addon's default, also 6360).

## Step 3: Sun colour and energy from the atmosphere (agent A)

- **Change** `scripts/SceneSettings.cs` `ApplySun`. With `SkyModel == Hillaire`,
  `color, energy` come from `Atmosphere.SunAtGround(sun, cameraHeightKm)`, using the
  current preset's `AtmosphereLook`. The horizon fade (`SmoothStep(-MoonSwitchHeight,
  0.05, y)`) is replaced by the transmittance itself plus a small fade
  below 0° for the disk's own size. The moon branch is unchanged.
- **Change** `scripts/Presets.cs`: add `AtmosphereLook` (the table above), plus the
  `SceneSettings.SkyModel` property and the CLI `--sky=`. `CaptureLighting` keeps the old values.
- **Tests:** an extension of `TestRunner.Sun.cs`. The sun colour at golden hour (19 h) is warmer than at 13 h.
  The energy is monotonic in elevation. `--sky=old` gives exactly today's colour and energy.
  The smoke step `lighting` covers this (run it).
- **Bench:** `--bench-steps=` with/without grass only (CPU-only change, which should be noise).
- **Screenshots:** all five poses, old vs hillaire. Only the sun changes, and the sky is still the old one.
- **Done when** golden hour lands near today's look or the difference is
  explained in notes.md (expected: a deeper orange at 8°, since today's golden
  colour is hand-picked).
- **As built (2026-12-21), deviations:**
  - The light colour is `W·T` normalised by its **max channel**, not its luminance, and
    the energy is `K·max`: a luminance-normalised low sun has red > 1, which a Godot
    light colour should not. The product colour × energy is `K·W·T` either way. It is
    converted to sRGB (`LinearToSrgb`), as Godot reads light colours.
  - The height is a fixed 1 m (`Atmosphere.SunHeightKm`), not the camera's:
    `ApplySun` runs on sun changes, not per frame, so a camera height would depend on
    when it ran. The camera height comes with the per-frame LUTs (step 5); at 150 m
    the golden-hour (7.8°) sun is 1 % / 2 % / 4 % brighter in r / g / b (sebh's air).
  - The toggle is `SceneSettings.SkyModel` (enum `SkyModelKind { HandTuned, Hillaire }`)
    and `--sky=old|hillaire`, default HandTuned. The `sky_model` global shader
    parameter, the project setting and the F7 entry come with group B (steps 4-5),
    where the first shader reads it.
  - The presets' `AtmosphereLook` is an optional record parameter (`Look`, null =
    `AtmosphereLook.Default`, read through `LightingPreset.Air`); every preset uses
    the default for now. The mist fields join in step 7.
  - The smoke step `lighting` was not run: CLAUDE.md has the user run the smoke test
    (no `--background`). The unit test `Sky model: old keeps the preset's sun…` covers
    the old/Hillaire switch on the main scene.
  - Result (docs/visual/2026-12-21-hillaire-sun/notes.md): golden hour (7.8°) is
    (1, 0.82, 0.58) × 1.28 vs today's (1, 0.84, 0.64) × 1.70, the same hue, 25 % less
    energy; noon is white × 1.91; sunset (1.7°) a deep orange × 0.51.

## Step 4: Transmittance and multiple-scattering LUTs on the GPU (agent B) — done

- **Add** `scripts/AtmosphereLuts.cs` (a Node, autoload or child of `Main`, modelled on
  `GrassGpuField.cs`). It uses `RenderingServer.GetRenderingDevice()`, does its work on the render thread
  through `CallOnRenderThread`, keeps a dirty flag for the air parameters, holds one storage buffer
  with the `AtmosphereParams` (std430) and creates the textures as `Texture2Drd` published with
  `RenderingServer.GlobalShaderParameterSet("atmo_transmittance", …)`. The
  globals are declared in `project.godot` (`shader_globals`), with `sampler2D`
  defaults black/white. When `sky_model == 0` nothing is dispatched.
- **Add** `shaders/atmosphere/transmittance.glsl` (8×8 groups, 256×64, 40 steps)
  and `shaders/atmosphere/multiscatter.glsl` (32×32, 64 directions as one
  workgroup of 64 threads with a shared-memory reduction, 20 steps; sebh
  `NewMultiScattCS`). Both include `shaders/atmosphere_maths.gdshaderinc`.
- **Add** `tests/atmosphere_parity.gdshader` or a compute readback in
  `TestRunner.Atmosphere.cs`: read the transmittance LUT back
  (`TextureGetData`) at 16 (height, μ) texels and compare with `Atmosphere.Transmittance`.
  Tolerance: 0.5 % relative (fp16 plus the LUT's UV quantisation). For MS, check
  energy conservation (`ms ≤ 1` per channel) and that it is monotonic in ground albedo.
- **Bench:** add the step `atmoluts` to `GrassBench.StepNames`. It forces a rebuild
  every frame to measure the rebuild cost, timed with GPU timestamps like
  `grass compute`. Run `--bench-steps=atmoluts` plus with/without grass.
- **Screenshots:** none yet (nothing reads the LUTs). An old-mode pixel diff = 0.
- **Done when** parity holds within 0.5 %, the cost is measured (*est.* 0.15 ms per rebuild) and there are 0
  dispatches per frame in steady state.
- **As built (2026-12-21), deviations** (docs/visual/2026-12-21-hillaire-sky/notes.md):
  - One compute source, `shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc`, with
    `PASS` 1/2/3 (transmittance, MS, sky view), not three `.glsl` files: the
    `.gdshaderinc` extension keeps Godot from importing it (as `grass_cull`), and
    `AtmosphereLutKernels` compiles it at run time after `GdShaderGlsl.Translate`
    inlines the maths. The maths include declares no uniforms; the passes read one
    std140 uniform block (five vec4: air, view radius, sun cos(zenith), light).
  - `AtmosphereLuts` is a child `SceneSettings` makes (not an autoload or a `Main` child), and
    `SceneSettings.ApplySun` feeds it the air, tint and sun. The GPU work is in
    `AtmosphereLutKernels` (no Node), which the parity tests run on a local device.
  - The transmittance LUT uses the same t = L·u² midpoint rule, 40 steps; parity
    worst 0.36 % at 16 texels. Each pass is its own compute list (the graph orders
    the reads after the writes).
  - Cost: a rebuild of transmittance + MS is 0.03 ms (est. 0.15). `atmoluts` reports
    the frame delta with a rebuild every frame and the timestamped compute time.
  - The LUT textures are freed on exit, after the globals are pointed at a 1x1 blank.

## Step 5: Sky-view LUT per frame; `sky.gdshader` reads it (agent B) — done

- **Add** `shaders/atmosphere/skyview.glsl` (192×108, 30 steps, MS from
  `atmo_multiscatter`) and `shaders/atmosphere/ambient.glsl` (8×1, see the
  texel list). They are dispatched in `AtmosphereLuts` every frame after the camera and sun
  update, before the frame renders (`CallOnRenderThread` from `_Process`, as with the
  grass field).
- **Change** `shaders/sky.gdshader`: `if (sky_model == 1)` samples `atmo_skyview`
  (the sebh mapping, with the sun's azimuth as the u origin) × `Tint`. Then:
  - a sun disk at `sun_angular_radius` with a new default of 0.27° (the slider stays), with
    limb darkening `1 − 0.6(1 − √(1 − r²))` and colour from `atmo_transmittance` along
    the eye ray, energy `K·W` × a disk factor tuned so the disk saturates the AgX white;
  - below the horizon, the same AP colour at the far-ring edge (step 7; until then the
    sky-view LUT's below-horizon texels, which are ground-lit in sebh);
  - stars and moon unchanged, added on top. `sun_glow` and `sky_glow_lobes` only in the old mode.
- **Cubemap pass** (`AT_CUBEMAP_PASS`): the same LUT, so ambient and reflections follow at once.
- **Tests:** a sky parity check. Render one sky pixel through the C# model (a slow
  single-scatter + MS-from-LUT integral) vs the LUT at 5 directions, within 3 %.
- **Bench:** add the step `sky` to `StepNames` (switches `sky_model` 1 → 0, giving the cost of the
  whole Hillaire path). Run `--bench-steps=sky,atmoluts`.
- **Screenshots:** the five poses old vs hillaire, plus a zenith shot (`--pitch=80`) for blue
  saturation.
- **Done when** the sky comes from the LUT, the old sky is pixel-identical with
  `--sky=old`, and the cost is ≤ 0.05 ms *est.* over the old sky shader.
- **As built (2026-12-21), deviations** (docs/visual/2026-12-21-hillaire-sky/notes.md):
  - No `ambient.glsl` yet: its consumers (environment ambient, clouds' `CloudSkyLight`)
    and the readback come in step 6, which adds it.
  - The sky view samples each of its 30 t²-spaced segments at the midpoint, not sebh's
    0.3: 0.3 put the zenith 4.5 % over a 400-step reference; 0.5 is within 1.5 % at all
    five test directions (zenith 0.4 %). Sky parity is a GPU readback against
    `Atmosphere.SkyRadiance` (C#, with the MS LUT read back), not a render of the sky shader.
  - The sun for the sky is `-moon_direction` (the real sun even when the light is the
    moon); the camera radius is the global `atmo_view_radius_km`, the light
    `atmo_solar_irradiance` (= `AtmosphereLuts.SolarIrradiance`, K·W), the tint is baked
    into the sky view. The sun disk's uniforms are new (`physical_sun_angular_radius`
    0.27°, `physical_sun_disk_intensity` 18, F7 > Sky > Sky model); the old
    `sun_angular_radius` (1.3°) stays for the old sky, so it stays pixel-identical.
  - The toggle: `sky_model` (global int, its project.godot value is the project
    default, 0), `SceneSettings.SkyModel` (exported, F7 choice), `--sky=old|hillaire`.
    No pause-menu entry.
  - The sun's light still uses a 1 m height (`Atmosphere.SunHeightKm`); only the sky view
    follows the camera's height so far.
  - Cost: +0.013 ms per frame over the old sky (sky view 0.016 ms compute). Look: at fixed
    exposure the physical sky is much darker than the hand-tuned one, worst at low sun,
    and shaded clouds go dark navy (their ambient is still the old one): steps 6 and 10.
    The ground/sky seam at `--height=150` is there, as expected until step 7.

## Step 6: Everything lit by the sky follows (agent C) — done

- **`shaders/sky_common.gdshaderinc`:** in Hillaire mode `sky_zenith()` /
  `sky_horizon()` / `sky_gradient()` read the gradient colours from `atmo_skyview`
  (three fixed texels: zenith, horizon toward the sun, horizon away from it). The grass fuzz then keeps its
  cheap analytic gradient and its colours come from the model. The alternative of
  fitting on the CPU from the readback is kept as a fallback if a texture fetch in the grass is
  measurable.
- **Environment ambient:** the radiance cubemap is already done by step 5. Set
  `Environment.AmbientLightColor/Energy` from `atmo_ambient[0]` (readback) only
  if the cubemap path isn't used for ambient.
- **`scripts/VolumetricClouds3.cs` `CloudSkyLight`:** in Hillaire mode
  `ambient_color = atmo_ambient[1]/π` (cloud height), `ground_color =
  atmo_ambient[6]`, `ambient_energy = 1`. The sun colour stays from our light, but
  scaled by `atmo_ambient[7]/T_ground` so the clouds see the less-reddened sun at 2 km.
  `radiance_scale` stays 1. This is applied each frame from the readback.
- **Low-sun check (Bruneton lesson):** at golden and sunset, with clouds on,
  compare the clouds' sun/ambient ratio with the old mode's. They must not go dark brown.
  If they do: (a) check that the ambient isn't the fp16-underflowed or ground-hit value;
  (b) multiple-scattering lift on `ambient_energy`; (c) keep the old
  `FallbackSkyFraction` as a floor `max(model, floor·sun)`, documented as a
  deliberate deviation.
- **Tests:** in `TestRunner.Clouds.cs`, the clouds' ambient in Hillaire mode equals the
  readback × 1/π. Parity: the grass gradient's zenith equals the `atmo_skyview` zenith texel.
  Unit: `CloudSkyLight` in old mode is unchanged (the existing test).
- **Bench:** `--bench-steps=sky,fuzz` with/without grass (the fuzz's texture fetch).
- **Screenshots:** the five poses old vs hillaire plus `sunset-clouds-backlit`
  (`--sun=19.7,6,48 --yaw=<toward the sun>`).
- **Done when** grass, clouds and sky come from one source (the parity tests above)
  and no pose shows dark-brown clouds, or the floor is in and explained.
- **As built (2026-12-22), deviations** (docs/visual/2026-12-21-hillaire-skylight/notes.md):
  - **Units fix, a factor π:** a Godot light of energy e lights a white Lambertian surface to
    e·cos (Godot scales light energy by π against the BRDF's 1/π), a physical irradiance E to
    E·cos/π. With the sun light at K·W·T, the sky must be lit by **π·K·W**
    (`AtmosphereLuts.SolarIrradiance`), not K·W as "Brightness units" said; steps 4-5 had the
    sky π times too dark against the sun. The sun disk's intensity went 18 → 5.73 to keep its look.
  - The golden-hour "navy clouds" of step 5 were gaps of clear sky (they do not react to the
    clouds' ambient; with the clouds off the pixel is the bare sky), dark from the π error. With
    the fix and the model's ambient the shaded cloud sides read grey-blue: **no floor** (the
    `FallbackSkyFraction` floor of the low-sun check is not used). The model's sky light on the
    clouds is a quarter of the hand-tuned one at golden hour (sky/sun 0.053 vs 0.19).
  - `atmo_ambient` is pass 4 of `atmosphere_luts.glsl.gdshaderinc` (no `ambient.glsl`), 8 × 1:
    0 irradiance up at the camera, 1 at the clouds' floor (`AtmosphereLutKernels.CloudHeightKm`,
    2 km), 2-6 the sky view's zenith, horizon (5 % up) toward/away from the sun and 45° up
    toward/away; 7 is 0. 256 cosine-weighted directions × 30 steps per irradiance (64 × 20 was 7 %
    low). The texel list's horizontal planes, ground bounce and sun transmittance at cloud height
    are not in it: the ground light and T(2 km) / T(camera) (`AtmosphereLuts.CloudSunTint`, capped
    at 4) come from the C# model on the CPU. Read back with `TextureGetDataAsync` into
    `AtmosphereSkyLight` (a few frames late), not shader-sampled.
  - The grass's gradient is the plan's CPU fallback (no texture fetch in the grass): the CPU fits
    `atmo_sky_zenith/horizon/sunset/falloff` (`AtmosphereSkyLight.Gradient`) to the texels, and in
    Hillaire mode `sky_gradient` runs its height from the horizon texel (5 % up). The branch on
    `sky_model` costs ~0.007 ms in the fuzz in both modes and moves 30-50 grass pixels by 1/255 in
    the old mode (codegen, no logic change).
  - Godot's ambient stays the cubemap (no `AmbientLightColor`); its pass now drops the sun disk
    and shows the meadow below the horizon (`atmo_ground_radiance` = ground albedo × (sun + sky
    irradiance / π)).
  - The haze keeps the hand-tuned colours (`haze.gdshaderinc` reads `sky_zenith_linear` directly)
    until step 7.
  - The sun light still uses a 1 m height: `ApplySun` is not per frame, and at 150 m it is 1-4 %.
  - Cost: the sky light pass 0.011 ms per frame; the Hillaire path +0.028 ms over the old sky.
    Noon now as bright as the old sky at fixed exposure; golden 22 % and sunset 47 % darker
    (linear mean): step 10.

## Step 7: Aerial perspective volume (agent D) — done

- **Add** `shaders/atmosphere/aerial.glsl`: 32×32×32 froxels over the main
  camera's frustum (sebh `RenderCameraVolumePS`, as compute with 8×8×1 groups). The slices
  are squared over 0–32 km (`atmo_aerial_max_km`). It stores in-scatter rgb and mean
  transmittance in a. The camera's inverse view-projection goes in the param buffer from
  the same `_Process` that dispatches.
- **Change** `shaders/haze.gdshaderinc` `scene_haze()`: in Hillaire mode
  `FOG = vec4(inscatter · Tint, 1 − T)` from `texture(atmo_aerial, vec3(SCREEN_UV,
  sqrt(dist/max)))`. This is voithos' first-slice fade and layer-offset mapping. The old
  `haze_of()` path stays for `sky_model == 0`. Shaders without `SCREEN_UV` (or
  that render with another camera: reflection clouds, the cubemap) use an analytic
  fallback: the sky-view horizon colour × (1 − T from `atmo_transmittance` along the
  ray, clamped to the distance).
- **Valley mist / inversion:** an extra Mie density layer below `MistHeight`
  (an exponential with a ceiling) in `atmosphere_maths`, so it is in the froxels and in the C# model.
- **Consumers:** terrain, far ring, grass, flowers, boulders (all through
  `haze.gdshaderinc`), the clouds' resolve (the addon's patch `sky_haze` include →
  `atmo_aerial` at the cloud's depth, which needs a VENDOR.md patch), motes and the fade ball.
- **Tests:** parity, a froxel at the screen centre at 5 km against the C# model's
  in-scatter/transmittance along the same ray, within 5 % (froxel quantisation). Unit:
  the mist layer increases the optical depth only below `MistHeight`.
- **Bench:** add the step `aerial` (Hillaire AP → old `haze_of`). Run `--bench-steps=aerial,sky`
  plus with/without grass.
- **Screenshots:** the five poses, `height150-golden` matters most (the seam). Also
  `far-noon` (`--sun=13,6,48 --pitch=0` toward far hills) for blue distance and
  `valley-mist` (the mist preset).
- **Done when** far hills go blue at noon and orange at sunset, the horizon has no seam at
  `--height=150`, and the cost is ≤ 0.05 ms *est.*. This replaces cloud to-dos 3–5.
- **As built (2026-12-22), deviations** (docs/visual/2026-12-22-hillaire-aerial/notes.md):
  - The froxels are pass 5 of `atmosphere_luts.glsl.gdshaderinc` (no `aerial.glsl`): one thread per
    column (32 × 32, 8 × 8 groups) marching front to back, 3 steps per slice, writing each slice;
    the slice centres sit at max·((i + 0.5)/32)², so `w = sqrt(d / max)` hits them. A second uniform
    block (`AtmosphereLutKernels.AerialBlock`) carries the inverse view-projection, the sun, the mist
    and the cloud-shadow rows. Parity against `Atmosphere.AerialPerspective` (new, C#): ≤ 1.2 % at
    1-20 km, ≤ 2.8 % with mist; transmittance within 0.05 %.
  - **No lag, no compositor callback:** the shaders look the froxels up through the view-projection
    they were built with (global `atmo_aerial_view_proj`, from the same `_Process`), not `SCREEN_UV`,
    so build and lookup always agree, and `scene_haze()` keeps its signature. The columns reach 5 %
    past the view. Off the froxels (behind or beside the view, past 32 km) `aerial.gdshaderinc` falls
    back to the extinction at the camera thinning with its scale height (`atmo_aerial_fallback`) toward
    the sky view behind the point.
  - FOG takes one amount: `a = 1 − mean(T)`, rgb = in-scatter / a. The in-scatter is per channel, the
    extinction applied to the surface is the channel mean (so cloud to-do 3 is only half done).
  - The mist is `atmo_mist_extinction` (atmosphere_maths, C# `Atmosphere.MistExtinction`): extra Mie
    below the environment's `FogHeight`, rising over 20 m to 1000 × `FogHeightDensity` km⁻¹, in the
    froxels only (not in the transmittance/sky LUTs: metres are below their resolution). It reads the
    environment's height fog, so the valley-mist toggle and the presets drive it; no `AtmosphereLook`
    fields yet (step 9).
  - **Clouds:** the resolve keeps `haze_of()` (the existing test holds) and gets the plan's analytic
    fallback for all distances in Hillaire mode (`VolumetricClouds3.UpdateHaze`: the luminance of the
    extinction at the camera, its scale height, the model's sky gradient, no glow), not the froxels:
    binding a 3D texture and its matrix into the addon's resolve is a larger vendor patch. Motes, the
    fade ball and the reflection clouds are unchanged (they write no `FOG`).
    *Later (2026-12-22, docs/visual/2026-12-22-hillaire-loose-ends):* the resolve reads the froxels
    (binding 38, Params 640-735, `VolumetricClouds3.SetAerial`), `haze_of()` only past 32 km / off-view;
    surfaces get per-channel transmittance (`SCENE_HAZE_OUTPUT` tints ALBEDO/EMISSION by T_rgb / mean T,
    FOG keeps the mean); the fade ball is hazed.
  - The sky below the horizon (screen pass) is the meadow continued as the ground plane (world y 0)
    past the far ring, `atmo_ground_radiance` behind the froxels' air: the horizon is continuous, but
    a brightness step stays at the ring's edge (the rendered, backlit terrain is brighter than the
    estimate). The cubemap pass is unchanged.
  - Toggles: `AtmosphereLuts.AerialEnabled` (bench `aerial`, `-- --aerial=off`), `AerialShadows`
    (bench `apshadow`, `-- --ap-shadows=off`). Cost: AP 0.063 ms compute (incl. 0.029 for the
    shadows), the Hillaire path 0.092 ms over the old sky, the grass +0.007 ms (the branch).

## Step 8: Cloud shadows in the aerial perspective (agent D) — done

- **Change** `aerial.glsl`: the sun-visibility term per froxel step samples the
  cloud-shadow map (the `CloudShadows.cs` global, with its row transform) at the step's world
  position. The froxels are accumulated front to back (sebh does this per slice). This adds
  light shafts.
- **Tests:** unit, a fully shadowed map gives in-scatter ≤ the MS term only.
- **Bench:** add the step `apshadow` (shadow sampling on vs off).
  Run `--bench-steps=apshadow,aerial,shafts` (compare with the existing screen-space shafts, which
  may become redundant: the user decides).
- **Screenshots:** golden and sunset with broken clouds, toward the sun.
- **Done when** the shafts are visible and follow the clouds, the cost is ≤ +0.02 ms *est.*, and this
  replaces cloud to-do 9.
- **As built (2026-12-22):** each froxel step reads SunshineClouds3's shadow map through
  `CloudShadows.UvRows` (now also kept on the C# side with the map's RD texture), lit outside the map's
  one tile and above the clouds' floor (2 km), dimming the sun term only (unit test: a black map leaves
  exactly the multiple scattering). The shafts show from height and over distance (height150-golden:
  up to 69/255 in the band past the ring) but not at eye height (≤ 1/255): the screen-space shafts stay.
  Cost +0.029 ms (est. 0.02).

## Step 9: Weather parameters (agent E) — done

- **Change** `Presets.cs` / `SceneSettings.cs`: `Turbidity`, `Humidity`, `Ozone`,
  `SmokeTint`, `Tint` and the mist as F7 tuning values. A preset change interpolates over
  ~3 s, and `AtmosphereLuts` rebuilds transmittance + MS at most every 4th frame
  during the blend.
- **Tests:** unit, higher turbidity lowers the midday sun energy and whitens the
  horizon (a smaller b/r spread of the horizon texel). A blend is continuous (no
  jump between frames > ε).
- **Bench:** `--bench-steps=atmoluts` during a forced blend (worst case).
- **Screenshots:** noon and golden at turbidity 2 / 6, humidity 0.2 / 0.8, smoke.
- **Done when** the presets differ visibly and only through these parameters, and changes
  at run time are smooth.
- **As built (2026-12-22), deviations** (docs/visual/2026-12-22-hillaire-weather/notes.md):
  - `AtmosphereLook` gained `SmokeTint` (the aerosol's albedo per channel), `MistHeight` (m, world) and
    `MistDensity` (km⁻¹) as init properties. Smoke is extra Mie absorption σs·(1/albedo − 1) per channel
    (`AtmosphereParams.MieAbsorption`, a sixth vec4 in the LUTs' block, `mie_absorption` in `AtmoAir`),
    in the C# model too (GPU transmittance parity with smoke ≤ 0.5 % above 1e-4).
  - The mist comes from the look (`AtmosphereLuts.Mist`), no longer from the environment's height fog.
    While a look has no mist and the old valley-mist toggle is on, the toggle's density still drives it
    (`SceneSettings.MistFor`), so the toggle keeps working in both skies.
  - `SceneSettings.Weather` (0 = the lighting preset's own look, then `WeatherPreset.All`: Clear, Hazy
    summer, Humid morning, Smoky; `-- --weather=smoky`) and F7 Sky > Weather (turbidity, humidity,
    ozone, smoke, tint, mist ceiling/density; they edit the target look, defaults from the weather).
    Golden hour keeps the default look (turbidity 2, humidity 0.3); Morning has 1.8 / 0.5 (dew).
  - Blend: `AtmosphereBlend` (pure, tested), smoothstep over 3 s from wherever the air is, on unscaled
    time; at once while the scene starts (command line, screenshots) and in the old sky.
  - **No amortisation:** the air LUTs are rebuilt every frame of a blend, not every 4th: a change of
    weather every frame (bench step `weather`, turbidity swinging 2 → 6 → 2) costs 0.068 ms, of which
    0.031 the air LUTs; the rest is the sky's radiance cubemap and the CPU sun. Only during the 3 s.

## Step 10: Exposure over the day (agent E) — done

- **Add** `scripts/DayExposure.cs`: EV = f(sun elevation), a deterministic
  curve (a table over −6°…90°, interpolated) on `CameraAttributesPractical`.
  It is compared with Godot's auto exposure in screenshots and stays deterministic for
  bench and screenshot runs.
- **Tests:** unit, the curve is monotonic and continuous, and fixed in bench/screenshot runs.
- **Bench:** none (no GPU work). **Screenshots:** the five poses plus civil twilight
  (`--sun=20.3,6,48`), fixed vs auto.
- **Done when** noon and sunset read equally bright to the eye and twilight is not black.
- **As built (2026-12-22), deviations** (docs/visual/2026-12-22-hillaire-weather/notes.md):
  - `scripts/DayExposure.cs`: a piecewise-linear table, multiplier 1.1 above 40°, 1.25 at 20°, 1.7 at
    8°, 2.5 at 2°, 3.2 at 0°, 5 at −3…−6°, then **back down to 1.3 at −12°**: not monotonic past
    civil twilight, because the night is lit by the hand-tuned moon (tuned at exposure 1), which 3×
    turned into daylight. Monotonic on either side of −3° (unit test).
  - Applied as a `CameraAttributesPractical.ExposureMultiplier` on the WorldEnvironment in the Hillaire
    sky only (the old sky gets the scene's own attributes back, none). `--exposure=curve|fixed|auto|<x>`;
    `auto` is Godot's auto exposure (speed 4), for comparison only.
  - Aim "noon and sunset equally bright" was relaxed to the brief's "golden and sunset darker than noon
    but readable": linear mean noon 0.194, golden 0.176, sunset 0.078, twilight 0.015 (old 0.199 / 0.227 / 0.188 / 0.087). Twilight is dark (the physical sky at −4° is dim); moonlit clouds there show red-brown cut-outs (not from this step, see notes).

## Old sky removed (2026-12-22) — done

The user approved Hillaire as the only sky (sky-todo 1b item 1). Gone: `sky_model` and every branch
on it (`sky.gdshader`, `sky_common.gdshaderinc`, `haze.gdshaderinc`), `SceneSettings.SkyModel` /
`SkyModelKind`, `--sky`, the F7 "sky" choice and the "Sky colours" section, the globals
`sky_{zenith,horizon,sunset}_{color,linear}`, `sky_horizon_falloff`, `haze_mist`, `haze_glow`, the night
blend of the sky colours (`NightSky.Colors`, `ShaderGlobals.LinearCopies`), the presets' sun colour and
energy and sky colours, the old sun disk and glow uniforms (`sun_angular_radius`, `sun_disk_intensity`,
`sun_glow`), `CloudSkyLight.From` (the clouds' old sky light), the scene shaders' `haze_of()` path and
the bench step `sky`. With `--aerial=off` the scene now has no haze. Kept: `FallbackSkyFraction` (the
addon's own normalisation, `AddonAmbient` needs it), `haze_of()` in `sky_haze.gdshaderinc` (the clouds'
resolve still hazes with it, fed the analytic fallback), `Haze.cs` (the switch and the light's direction
for the clouds) (both gone since 2026-12-23: docs/visual/2026-12-23-haze-check), the environment fog fields of the presets. The clouds keep their light until the first
sky-light readback (no hand-tuned fallback). Images: pixel-identical to `--sky=hillaire` except ≤ 466
far-grass pixels by 1-2/255 (shader recompiled without the branches); grass 0.472 → 0.469 ms
(`docs/visual/2026-12-22-old-sky-removed/notes.md`).

---

## Risks

1. **Dark clouds against a low sun** (Bruneton: dark brown cut-outs). Cause:
   direct sun heavily attenuated while the ambient is too low or in other units.
   Mitigations are in step 6 (the sun at cloud height, the ambient from the same `K·W`, an optional
   floor). Check it in step 6, not later.
2. **The horizon seam between ground and sky** (Bruneton at `--height=150`). Hillaire's
   sky-view LUT is clean at the horizon, but our ground haze must come from the same
   model. Until step 7 the old `haze_of()` meets a new sky, so there *will* be a
   seam in steps 5–6. Accept it and say so in those notes. Fix: in step 7 the sky
   below the horizon uses the AP colour at the far ring's distance.
3. **White balance drift:** if `W` is not applied everywhere (sky, AP, clouds'
   ambient) one consumer goes cyan or orange. Guard it with one `AtmosphereLuts.SolarIrradiance`
   read by all, plus a unit test that noon sun = white.
4. **fp16 precision:** transmittance near the horizon and the AP at 32 km can band.
   Fall back to RGBA32F on the transmittance only (it is small).
5. **Off-frustum consumers:** cubemap, reflection clouds and the clouds' far samples
   have no froxel. The analytic fallback can differ from the froxels; diff them in step 7.
6. **Frame ordering:** the AP must be built with the same camera as the frame it
   hazes. A one-frame lag smears when the camera turns fast (motion blur hides some of it). If it
   shows, move the dispatch into a `CompositorEffect` PRE_OPAQUE callback (as in
   `HzbEffect.cs`) with the render data's camera.
7. **Cost budget, RX 6800 *est.*:** ≤ 0.1 ms per frame (sky view 0.02, ambient
   < 0.01, AP 0.03–0.05, AP shadows 0.02); 0.15 ms per LUT rebuild (on change only).
   This is well under Bruneton's measured +0.52 ms. Go over it and the step stops for the user.
8. **Look regression vs the hand-tuned sky:** the physical noon sky may be paler or
   less saturated than today's art. `Tint` and turbidity are the only knobs. The old
   sky stays selectable until the user signs off.
9. **Floating origin:** the atmosphere height must use world y, not the shifted
   scene y. Smoke step `origin` after step 3.
