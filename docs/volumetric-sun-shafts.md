# In-world volumetric sun shafts (research, sky-todo 1b item 8)

The question: can we show the huge lit columns of air (crepuscular rays) under broken cloud,
physically, rather than (or beside) the stylised screen-space shafts (`scripts/SunShafts.cs`)?
Research only: no code changed, no runs. Costs are *estimates* for the RX 6800 unless measured.

## Current state

- **Screen-space shafts** (`scripts/SunShafts.cs`, `SunShaftsEffect.cs`): radial blur from the
  sun's screen position, 0.097 ms measured (docs/visual/2026-12-22-sun-shafts/notes.md). Kept by
  user decision. Stylised: rays also cross the near grass; nothing when the sun is off screen.
- **Aerial perspective froxels with cloud shadows** (docs/hillaire-sky-plan.md As built 7–8):
  - `scripts/AtmosphereLuts.cs:21` `AerialSize = 32`: 32 × 32 columns × 32 slices, RGBA16F.
  - `scripts/AtmosphereLuts.cs:260` `AerialMaxKm = 32`; slices at `max·((i+0.5)/32)²`
    (`shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc:257-260, 313-316`), 3 steps a slice
    (`:276`). Slice centres: 8 m, 70 m, 195 m, 380 m, 630 m, 945 m, … 2.4 km (i = 8), 32 km.
  - The cloud term multiplies only the single-scatter sun term, not the multiple scattering
    (`atmosphere_luts.glsl.gdshaderinc:334-337`); lit above the cloud floor (`:282`).
  - The shadow source is SunshineClouds3's sun-space map handed over by `scripts/CloudShadows.cs`
    (`MapRd`), `cloud_shadow_resolution` 512 over `cloud_shadow_extent` 80 km × `cloud_scale`
    (`addons/SunshineClouds3/SunshineClouds3.gd:314-316`, driver `:407-419`): ~150 m a texel at
    scale 1, enough for km-wide cloud gaps.
  - Lookup: `shaders/aerial.gdshaderinc:21-44` `aerial_perspective()`, used by scene surfaces
    and, in `shaders/sky.gdshader:131-137`, only for the far ground **below** the horizon
    (`dir.y < 0`). The sky above the horizon is the sky-view LUT alone (`sky.gdshader:120`),
    which has no cloud shadows.
  - Air: `AtmosphereLook.Default` turbidity 2, humidity 0.3 (`scripts/Atmosphere.cs:19`),
    Mie g 0.7–0.8, scale height 1.2–2 km (`:75-76`). Exposure: fixed curve (`scripts/DayExposure.cs`).
- **SunshineClouds3**: no god-ray / shaft feature (grep for god ray, shaft, crepuscular finds none
  in the addon; it has screen-space cloud shadows only).

## Why the AP shafts are invisible at eye height

1. **The sky never gets them** (main reason). Real crepuscular rays are seen against the sky and
   the distant haze, along kilometres of air. Our shadowed in-scatter is applied only to geometry
   and the below-horizon far ground. At eye height the lower view is grass and terrain within a
   few hundred metres: little air, so little in-scatter to shadow. From 150 m the view looks down on
   km of terrain, which is why soft streaks appear there.
2. **Too coarse across the view.** 32 columns over the view plus margin is ~3.5° a column at the
   default FOV; a shaft a few km away a few hundred metres wide is one or two columns, then
   bilinearly smeared. Radially the squared slices are fine (sub-km out to 1 km).
3. **Clear air.** Turbidity 2 is a clear day (aerosol optical depth ~0.1 at 550 nm). Estimate:
   surface aerosol extinction ≈ AOD / H ≈ 0.1 / 1.2 km ≈ 0.08 km⁻¹ plus Rayleigh 0.012 km⁻¹.
   A 1 km shadow gap along a horizontal ray removes ~1 − e^(−0.09) ≈ 9 % of the single-scatter
   in-scatter there; against a horizon that is mostly saturated in-scatter that is a few % contrast
   away from the sun, more toward the sun (Mie forward peak, g 0.8: phase ~10–30× the side value
   within ~20° of the sun). At AOD 0.4 (hazy/humid) the same gap gives ~30 %. So in clear air real
   shafts are faint too, except near the sun or at low sun; our 0.00016 RMSE is far below even this,
   which points at 1–2 rather than the physics.
4. Minor: only the single scatter is shadowed (correct to first order; real shadows also dim the
   multiple scatter a little, so ours are slightly weaker).

## Physics: when shafts are strong

- **Aerosol / humidity:** shafts need scatterers; hazy, humid air (AOD 0.3–1, after rain, smoke,
  dust, evening boundary-layer haze) makes them bold. Clear mountain air shows almost none.
- **Haze layer depth vs cloud base:** the lit columns live between the cloud base and the ground;
  a deep, dense boundary layer under a low broken cumulus base (1–2 km) is ideal.
- **Sun elevation:** low sun (5–30°) means long slant paths through the haze and shadows cast far
  sideways, so the rays are long and visible across the sky; at noon they are short vertical
  columns mostly seen from height.
- **View angle:** strongest looking toward the sun (Mie forward scattering) with the sun behind
  a cloud (no glare); anticrepuscular rays opposite the sun are much fainter.
- **Contrast against the background:** dark shadowed air between lit columns; broken cloud
  (coverage ~0.4–0.7) with gaps the size of the cloud cells.

## Documented / implemented solutions

| technique | what it does | relevance | verified |
|---|---|---|---|
| Hillaire 2020 (sebh, UE4/5 Sky Atmosphere) AP froxels 32³ + shadowed in-scatter | what we have; UE samples the cloud shadow map ("Cast Cloud Shadows" on the light) in the AP and volumetric fog | AP alone gives faint shafts; UE relies on volumetric fog near the camera | paper yes; UE flag names from docs memory, not source |
| UE5 Volumetric Fog with cloud shadows | froxel fog (160×90×64-ish, exponential slices, ~up to a few km) shadowed by the cloud shadow map, temporal reprojection | the standard game answer for eye-height rays | not verified in source |
| Hillaire 2015, Frostbite physically based volumetric fog | froxel scattering/extinction volume, integrated front to back, temporal | same family; basis of UE's | paper (memory) |
| Wronski 2014, AC4 volumetric fog | 160×90×64 compute froxels, exponential depth, shadow map lookups | proves the cost scale (~1 ms on 2013 consoles) | paper (memory) |
| Nubis / Horizon (Schneider 2015–2023) | clouds plus "god rays" by ray marching / cloud-shadow-lit fog | similar outcome; not code | talks (memory) |
| Engelhardt & Dachsbacher 2010, epipolar sampling | samples along epipolar lines from the sun, interpolates | big win for per-pixel scattering, complex; mostly for sun on screen | paper (memory) |
| Godot 4 built-in volumetric fog | froxel fog, lit by lights' own shadow maps (directional cascades) | cannot take our cloud map: a DirectionalLight3D has no projector/cookie, and the clouds are not in its shadow maps; range limited (`volumetric_fog_length`) | engine docs memory, not checked in source |
| **Tailfin** (`src/atmosphere/clouds/cloud-shafts.ts`, called at `cloud-raymarch-shader.ts:508-518`) | in the clouds' low-res pass, marches the air between camera and the scene/cloud for each pixel: 3–14 dithered taps (`span·0.0011+3`), cloud `sunlight(p)` visibility per tap, aerosol extinction with 4.9 km scale height, stylised phase `pow(μ,7)·1.34 + pow(μ,34)·3.08 + 0.19`, rain curtains; composited into the cloud colour/transmittance | an existing, cheap, per-pixel in-world shaft: exactly the shape we need, and it covers the sky because it runs in the cloud pass | read in source (cloned, depth 1) |
| SunshineClouds3 | none | — | grep, verified |

## Options, ranked

| # | option | look | cost *est.* | effort | risk |
|---|---|---|---|---|---|
| 1 | **Apply the shadowed AP to the sky** above the horizon: in `sky.gdshader`, for `dir.y > 0`, take the froxel AP at the distance to the cloud floor (cap 32 km), and replace the sky-view LUT's in-scatter for that span by it (sky = AP(0..d) + T·LUT beyond; or simpler: scale the LUT colour by the ratio shadowed/unshadowed AP) | rays across the sky and horizon at eye height, physical, soft | +0.01–0.03 ms (one 3D lookup per sky pixel) | small (S) | double-counting the in-scatter if composited naively; the ratio form avoids it |
| 2 | **Raise the froxel resolution across the view**: 32×32 → e.g. 96×54 columns (keep 32 slices), maybe 4 steps a slice; with jitter + a temporal blend | sharper shafts for 1 and on the terrain | compute ×5: ~0.05–0.1 ms total | S (constants, uniform layout already general) | banding/aliasing of shadow edges without temporal blend |
| 3 | **Tailfin-style per-pixel air march** in a half/quarter-res pass (or inside SunshineClouds3's resolve, which already has the cloud depth): 8–16 dithered taps between camera and min(scene, cloud base), cloud-map visibility, composited like fog, denoised temporally | sharpest, works near the camera too, can be pushed (artistic phase boost, rain curtains) | ~0.2–0.5 ms at quarter res | M–L (new pass, depth, upsampling) | noise/temporal artefacts; overlaps the AP (must subtract or own the near span) |
| 4 | Godot volumetric fog | — | — | — | cannot read our cloud map; rejected |
| 5 | Epipolar sampling | sharp with the sun on screen | low | L | complexity; little gain over 3 |

Plus, for any option: a **hazier air preset** (turbidity 4–6, humidity ~0.6, or the existing mist
layer under the cloud floor) for "shaft weather" — physically the biggest lever; costs nothing.

## Recommendation

Do 1 + 2 together, then judge; keep 3 as the follow-up if they are still too soft at eye height.

1. In `sky.gdshader` (above horizon) look up `aerial_perspective(dir * d_cloud)` and apply the
   cloud shadow as `col *= mix(1, AP_shadowed / AP_unshadowed, …)`. That needs an unshadowed
   reference: store it in the froxel alpha-free channel or a second 32-slice texture, or compute
   the ratio in the compute pass (rgb shadowed in-scatter, plus a 2nd image of the lit in-scatter).
2. `AerialSize` split into columns (96×54) and slices (32); add jitter + history blend if edges flicker.
3. A "hazy" lighting/weather look (turbidity ~5, humidity 0.6) for the check.
4. Bench step `apshadow` exists; bench it before/after per CLAUDE.md.

**Check** (screenshots, 1600x900, `--clouds=on`, screen shafts off to judge the AP alone):
`eye-golden` (`--sun=19,6,48`), `eye-noon-cloudy` (`--sun=15.5,6,48 --pitch=25`),
`eye-sunset` (`--sun=19.7,6,48`), each at turbidity 2 and ~5, coverage ~0.5; compare with the
existing docs/visual/2026-12-22-sun-shafts/ shots. Pass: visible darker/lighter bands fanning
from behind the clouds toward the sun at eye height in the hazy case, faint in the clear case.

**Trivial?** Not quite trivial, but small: option 1 is a sky-shader change plus one extra
image/channel in the existing AP pass (a day), option 2 is mostly constants. A per-pixel march
(option 3, Tailfin's approach) is a real feature.
