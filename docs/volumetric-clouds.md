# Volumetric clouds (SunshineClouds3): integration and findings

State on 2026-12-21. SunshineClouds3 is the game's only cloud system
(`docs/sky-todo.md` → "SunshineClouds3 only", done 2026-12-21: the photo
clouds, the relit six-way towers and SunshineClouds2 are gone; git history
keeps them). Background: `docs/sky-research.md`; open items:
`docs/sky-todo.md`.

## What is in place

- **The addon, vendored** in `addons/SunshineClouds3/` (MIT, upstream
  `6d2d09a`, needs Godot 4.8). Our changes are marked "Meadow patch" in the
  code and listed in its `VENDOR.md` → "Our changes".
- **Wiring** (`scripts/VolumetricClouds3.cs`, `scripts/Clouds.cs`): effect
  in the camera's compositor, the driver made at run time, floating origin
  and split sun handed over each frame. `OurDefaults` holds our settings
  (guarded by a test against upstream renames).
- **On or off**: the player always sees the clouds (no cloud mode).
  `Clouds.Shown` / `--clouds=on|volumetric3|none|off` is a bench-only
  switch: `none` is the clear-sky reference for measuring the clouds'
  cost. The grass bench (`--bench`) runs with the clouds off, for steadier
  grass numbers.
- **F7 → "clouds3:" rows** (`GameTuningPanel.cs`, `main_tuning.json`):
  quality, look, drift, frame reuse, layer. A test checks every row names
  an addon setting and starts at its default.
- `--volumetric3=key=value,…` sets any setting for a run (`layer.`,
  `light.`, `driver.` prefixes; numbers, true / false, #rrggbb).

**Defaults** (2026-12-21, picked by the user in F7,
`docs/perf/2026-12-21-clouds3-full-res/notes.md`): `raymarch_resolution` 1
(full), `interlace` 8 (no visible difference between interlace values, so
the cheapest), `max_steps` 400 (no difference above), `light.shadow_samples`
3 (4 only slightly better). Cost **2.54 ms** over a clear sky (frame without
grass 3.655 / 3.628 vs 1.101 / 1.094 ms, RX 6800, 1600x900); the old default
(half resolution, interlace 2, 600 steps, 4 samples) cost 2.27.

## SunshineClouds3: findings

What it has (from its code): Beer-Lambert along the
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
*Since 2026-12-22 the light is the physical sky's only (`CloudSkyLight.FromModel`, Hillaire plan
step 6); the hand-tuned average described here was removed with the old sky.*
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

History of the cost (`--bench=5 --bench-quick`, frame without grass, GPU
median ms; before the photo clouds were removed the clear sky was ~1.09):

| clouds | frame | over clear sky |
|---|---|---|
| SunshineClouds3, its defaults + ours (2026-12-19) | 5.342 / 5.339 | 4.25 |
| with our distance LOD (2026-12-20) | 3.430 / 3.429 | 2.34 |
| with scattering orders and backlit glow | 3.521 / 3.518 | 2.42 |
| with the resolve's far pass | 3.312 / 3.310 | 2.21 |
| with sturdy history (default res 2, interlace 2) | 3.348 / 3.339 | 2.25 |
| **current default** (2026-12-21: res 1, interlace 8, 400 steps, 3 samples) | 3.655 / 3.628 | **2.54** |

- **About 0.93 ms is fixed**: with no cloud layer and no shadows it still
  costs that much, in its full-resolution passes.
  Fixed 2026-12-20 (`docs/perf/2026-12-20-clouds3-fixed-overhead-fixes/`):
  with no layer, no shadows, no atmosphere and no reflections nothing runs
  (1.099 ms, as none); the resolve's far surface in its own pass saves
  0.20 ms at any cover (MSAA only). Both Meadow patches, image identical.
- The march itself scales with steps and sun samples far more than with the
  share of pixels traced.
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

Look: puffy tops, flat bases and a deck towards the horizon. Our motes draw
in front of the clouds, as they should. With the light from our sky:
cream-gold sunlit faces and lavender-blue bases at golden hour, light
blue-grey bases at noon; the far deck turns quite saturated blue at evening
(`meadow.ambient_scale`).

## Cloud shadows on the meadow

2026-12-21 (`docs/perf/2026-12-21-cloud-shadows-meadow/`).

**What SunshineClouds3 did.** It already renders a sun-space shadow map:
512² over 80 km of light space (156 m texels), each texel marched 32 steps
along the sun through the clouds' own noise, drift and coverage, re-rendered
every 12 frames into two keys blended in between, wrapping. In screen-space
mode (ours) the resolve looked it up at each opaque pixel and darkened the
*whole* composited colour (sky light, specular and translucency included) by
at most `cloud_shadow_strength × screen_space_shadow_strength` (0.55 × 0.6).
On the meadow that was hardly visible (mean darkening 2 % in a noon view,
even at full screen-space strength) and could not tell the sun from the sky
light.

**What we do.** No second map and no copy of its noise: the map matches the
visible clouds because it is theirs. A Meadow patch (`get_meadow_shadow()`)
hands the map (as a `Texture2DRD`) and its light space to C#;
`scripts/CloudShadows.cs` turns world-to-light ÷ extent into two UV rows
(globals `cloud_shadow_x` / `_y`, map `cloud_shadow_map`, repeat sampler),
and `shaders/cloud_shadow.gdshaderinc` → `cloud_sun(world)` gives the share
of the direct sun left. Terrain (with the far relief's shadow), grass and
flowers (`GRASS_CLOUD_SUN` in `fragment()`, a fragment-to-light varying, no
interpolator) multiply it into the sun's attenuation in their `light()`
only: the sky light stays, so shadowed grass keeps its colour, and the
translucency and glints go with the sun. The addon's screen-space shadows
are off while ours are on (else both would darken). Floating origin: an
origin shift makes the addon render the map anew (it is in scene
coordinates). A unit test checks our UV against the resolve's lookup.

Tunables: F7 → "Cloud shadows on the meadow": `strength` (0.85, share of
the sun a thick cloud takes), `softness` (1: the map's own gradient eased;
small = hard edges), and the addon's map steps and update interval. The
addon's `cloud_shadow_horizon_fade` (45°) fades its shadows out towards a
low sun, so at golden hour (the default view) they are faint; its
`cloud_shadow_extent` (80 km) sets the texel size (smaller = crisper edges,
but the map repeats sooner). Settings menu → Graphics → "Cloud shadows on
the meadow" (off: the addon's screen-space shadows);
`--volumetric3=meadow.shadows=false` for a run.

Cost (RX 6800, 1600x900, `--bench=5 --bench-quick`, two runs each): clouds
off, the grass +0.006 ms and the frame without grass +0.004 ms (a uniform
branch, `cloud_shadow_on` 0); clouds on, the frame with grass unchanged
(4.086 → 4.08): the grass costs 0.028 ms more (one texture read per
fragment), the resolve 0.03 ms less (no screen-space shadows). The
boulders have them too (`shaders/boulder.gdshader`, their former
StandardMaterial3D as a shader, no measurable cost:
`docs/perf/2026-12-21-boulder-cloud-shadows/`); the include's header says
how to give any other object the same.

## Earth curvature

The layers used to lie on a flat plane out to max_distance (150 km), so far
clouds sat too high and never met the horizon. Now (Meadow patch, after
Tailfin's `cloud-raymarch-shader.ts:58`) the height the layers are found by
is `y + d²/(2R)`, d the horizontal distance from the camera and R the
addon's `planet_radius` (6360 km): a layer sinks 8 m at 10 km, 197 m at
50 km, 786 m at 100 km, 1.77 km at 150 km. World and noise coordinates stay
flat (the addon's `spherical_planet` breaks the coverage noise). The curve
is defined once, in `SunshineClouds3Common.glslinc` (`curved_planet()`,
`planet_height()`, `planet_up()`, `height_crossings()` solving the ray's
quadratic, `planet_lowest_along()`); the view march, its layer clip (two
stretches as for the spherical shell), the sun march, the light grid, the
reflection/skybox pass and the cloud-shadow map and its lookup all go
through them. The light grid's floor is lowered by the drop at its corners.
The haze is distance-based and unchanged. Setting `meadow.curvature`
(on; off for comparison), the addon's `curvature` export. Cost +0.02 ms,
`docs/perf/2026-12-21-clouds3-curvature/notes.md`.

## Horizon haze

*Since 2026-12-22 the scene shaders write the aerial perspective instead and the clouds get the
physical sky's analytic fallback through the same `haze_of()` (Hillaire plan step 7); the sky colours
and the glow below are gone with the old sky.*

Since 2026-12-21 the resolve hazes each cloud with the meadow's haze
(Meadow patch): `haze_of()` from `shaders/sky_haze.gdshaderinc`, the same
function the terrain, grass, cards and boulders write as `FOG`, at the
opacity-weighted cloud distance. Its values (density from the environment's
fog, scale height 60 m, the sky colours and the sun glow) come from
`scripts/Haze.cs` through the global shader parameters;
`VolumetricClouds3.UpdateHaze()` copies them into the addon's
`meadow_haze` (Params 512-607). The haze thins with height, so a cloud
overhead keeps its contrast while the deck near the horizon fades into the
horizon colour. `docs/perf/2026-12-21-horizon-haze/notes.md`.

## Next

In `docs/sky-todo.md` → "3. Clouds": the remaining Tailfin ideas (a lighting cache, `docs/clouds3-lighting-cache.md`).
