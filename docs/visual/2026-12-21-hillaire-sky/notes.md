# Hillaire sky steps 4-5: the LUTs on the GPU and the sky from them

`scripts/AtmosphereLuts.cs` builds the transmittance (256 x 64) and multiple-scattering
(32 x 32) LUTs when the air changes and the sky view (192 x 108) every frame, in compute
(`shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc`, shared maths in
`shaders/atmosphere_maths.gdshaderinc`). With `sky_model` 1 (`-- --sky=hillaire`, or F7 >
Sky > Sky model) `sky.gdshader` draws the sky from the sky-view LUT, plus a 0.27 deg
limb-darkened sun disk coloured by the transmittance along the eye ray. The grass's sky
light, the clouds' ambient and the haze are still the hand-tuned ones (steps 6-7).

Poses as in docs/hillaire-sky-plan.md (`--clouds=on`, 1600x900, `--windowed --background`),
plus `zenith-noon` (`--sun=13,6,48 --pitch=80`). `<pose>-old.png` / `<pose>-hillaire.png`
(local, gitignored), side by side in `<pose>-old-vs-hillaire.jpg` (committed).

## Old mode is unchanged

`--sky=old` against HEAD d5619d5 before the change: 0 differing pixels in all five poses.
No LUT is built and nothing is dispatched (unit test `Atmosphere LUTs: none built in the old
sky...`).

## Parity (unit tests, reference air)

- Transmittance LUT vs `Atmosphere.Transmittance` at 16 texels (4 x 4 over u, v): worst
  0.36 % (tolerance 0.5 %).
- Multiple scattering: every texel in [0, 1] (max 0.108 at albedo 0.6) and none lower at
  albedo 0.6 than at 0.1.
- Sky view vs `Atmosphere.SkyRadiance` (400-step single scattering + the MS LUT read back),
  sun 30 deg up: zenith 0.4 %, 22 deg toward the sun 0.9 %, 22 deg away 0.3 %, 2 deg to the
  side 0.0 %, the horizon toward the sun 1.5 % (tolerance 3 %). sebh's sample at 0.3 of each
  t²-spaced segment put the zenith 4.5 % high; the midpoint (0.5) fixed it.

## Cost (RX 6800, `--fixed-fps 60 --disable-vsync --bench=5`, GPU medians, default pose)

| run | with grass | without grass | grass |
|---|---|---|---|
| HEAD d5619d5 (before), quick, x2 | 1.554 / 1.555 | 1.096 / 1.096 | 0.458 / 0.459 |
| old sky, quick, x2 | 1.554 / 1.555 | 1.098 / 1.097 | 0.456 / 0.458 |
| hillaire sky, quick, x2 | 1.568 / 1.568 | 1.110 / 1.109 | 0.458 / 0.458 |

| step (x2) | cost |
|---|---|
| `sky`, from hillaire (frame with the old sky) | 0.013 / 0.014 ms (1.554 / 1.555) |
| `sky`, from old (frame with the hillaire sky) | 0.013 / 0.013 ms (1.567 / 1.566) |
| sky-view LUT compute, per frame (timestamps) | 0.016 ms |
| `atmoluts`: air LUTs rebuilt every frame, frame delta | 0.029 / 0.028 ms |
| air LUTs compute, per rebuild (timestamps) | 0.031 / 0.030 ms |

Noise ~0.001 ms. The Hillaire sky costs +0.013 ms per frame in steady state (the sky-view
compute 0.016, the sky shader's LUT read a hair cheaper than the old gradient and glow),
under the plan's 0.05 ms. A rebuild of the air LUTs costs 0.03 ms (plan est. 0.15), only when
the air changes. The `sky` step also switches the sun light (step 3), which costs nothing.
The grass budget holds (0.458 <= 0.53). No shader errors.

## Look per pose (mean abs. difference hillaire vs old, normalised)

The sky is in the plan's units (solar irradiance K·W, fixed exposure): physically the
zenith radiance is ~1 % of the sun's irradiance per sr, much darker than the hand-tuned
gradient, which was set for the fixed exposure. Exposure over the day is step 10.

- **noon (0.080):** a deep, saturated blue, darker than the old lavender (top centre sRGB
  (80, 101, 134) vs (154, 149, 185)), paling to a whitish horizon. The clouds read
  brighter against it. The grass is darker: Godot's ambient comes from the sky cubemap, now
  the darker physical sky (step 6 re-balances the sky light).
- **golden (0.091):** the sky toward the sun is a warm glow at the horizon, dark blue
  above. Thick clouds in shadow go dark navy: in the old mode they were lit mostly by the
  bright hand-tuned sky behind/through them; their ambient is still the old one
  (`CloudSkyLight`), so this is the Bruneton lesson for step 6, not a LUT fault (with the old
  sky shader and the LUTs running they look as before).
- **sunset (0.128):** blue-violet above, orange-pink at the horizon, the scene much darker
  (the physical sun at 1.7 deg is weak, step 3, and the sky light follows the dark sky).
- **horizon-golden (0.091):** as golden; the sun disk is small (0.27 deg) and orange,
  limb-darkened, with the bloom around it.
- **height150-golden (0.085):** **the expected ground/sky seam:** a dark band between the
  far ground (hazed by the old `haze_of()`, light) and the sky, because below the horizon
  the sky view shows only the air's in-scatter down to the (unlit) ground. Step 7's aerial
  perspective replaces both with one model.
- **zenith-noon (0.054):** a cleaner, bluer zenith than the old purple-grey.

Low sun: the colours are right (warm horizon, blue overhead, a deep orange sun), but
the sky above the horizon and the shaded clouds are far too dark at fixed exposure; the
grass loses its sky light with them. Step 6 (sky light from the model) and step 10
(exposure over the day) are where this is meant to come back.
