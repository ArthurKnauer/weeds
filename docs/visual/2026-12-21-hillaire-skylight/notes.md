# Hillaire sky step 6: everything lit by the sky follows the model

With `--sky=hillaire` the grass's sky light, Godot's ambient and reflections (the sky cubemap),
and the clouds' ambient and sun colour all come from the atmosphere model
(docs/hillaire-sky-plan.md step 6). The old sky (`--sky=old`, the default) is unchanged apart from
a 1/255 rounding in a few grass pixels (below).

- **The sky light LUT** (`atmo_ambient`, 8 x 1, pass 4 of
  `shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc`, every frame after the sky view): the sky's
  irradiance on an upward plane at the camera and at the clouds' floor (2 km), 256
  cosine-weighted directions each, plus the sky view's own texels at the zenith, the horizon (5 %
  up) toward and away from the sun and 45 deg up. Read back asynchronously
  (`TextureGetDataAsync`) into `AtmosphereSkyLight` (scripts/AtmosphereSkyLight.cs).
- **Grass:** `sky_common.gdshaderinc` (`sky_zenith`, `sky_horizon`, `sky_gradient`) reads
  `atmo_sky_zenith/horizon/sunset/falloff` in Hillaire mode: the gradient's colours and falloff
  fitted on the CPU (`AtmosphereSkyLight.Gradient`) to the sky-view texels; the gradient's height
  runs from the horizon texel (5 % up, where the fuzz looks lowest). No texture fetch in the grass.
- **Godot's ambient / reflections:** already the sky shader's cubemap pass (step 5). Now without
  the sun disk (the light is the sun) and with the meadow below the horizon
  (`atmo_ground_radiance`: ground albedo x (sun + sky irradiance / pi), as the old cubemap shows its
  ground). Noon grass now matches the old brightness (table below): not too dark.
- **Clouds:** `CloudSkyLight.FromModel`: ambient = the irradiance at 2 km / pi, ground light =
  albedo x (sun + ground irradiance / pi); the sun colour x T(2 km) / T(camera)
  (`AtmosphereLuts.CloudSunTint`, capped at 4), so the clouds see a less reddened sun.
- The haze keeps the hand-tuned colours (`haze.gdshaderinc` reads `sky_zenith_linear` directly)
  until the aerial perspective (step 7).

## The "dark navy clouds" at golden hour: cause and fix

Measured on step 5's golden pose at the navy patch (pixel 250,120, sRGB):

| run | value |
|---|---|
| old sky, clouds on | 157,159,188 |
| hillaire (step 5), clouds on | 59,61,75 |
| hillaire (step 5), clouds' ambient_scale 0 | 58,61,74 |
| old sky, clouds off | 150,154,187 |
| hillaire (step 5), clouds off | 24,44,68 |

The patch does not react to the clouds' ambient (0 or 1: under 1 level), and with the clouds off
it is the bare sky: **it was a gap of clear sky between clouds**, not a shaded cloud side, edged by
thin cloud. In the old mode the hand-tuned sky there is lavender, so gap and cloud read alike.

Why the gap was so dark: **a units error in the plan's brightness units, a factor pi.** A Godot
light of energy e lights a white Lambertian surface to radiance e·cos (Godot multiplies a light's
energy by pi against its BRDF's 1/pi); a physical irradiance E gives E·cos/pi. The sun light is
K·W·T (step 3), so its irradiance in the same units is pi·K·W·T, and the sky must be lit by
pi·K·W, not K·W: Godot's ambient is the cubemap's irradiance / pi, exactly the physical sky
light. The step-5 sky (and anything lit by it) was pi times too dark against the sun.
**Fix:** `AtmosphereLuts.SolarIrradiance = pi·K·W` (the sun light itself is unchanged; the sun
disk's intensity 18 → 5.73 keeps its look).

The clouds' own ambient, in the units of the old mode's `CloudSkyLight.Above` (luminance,
linear; sun = light colour x energy at the clouds):

| pose | old ambient | model ambient at 2 km | model without the pi fix | sky/sun old | sky/sun model |
|---|---|---|---|---|---|
| golden (7.8 deg) | 0.230 | 0.058 | 0.018 | 0.19 | 0.053 |
| sunset (1.7 deg) | 0.226 | 0.029 | 0.009 | (old sun) | 0.08 |

The model's sky light on the clouds is a quarter of the hand-tuned one at golden hour, but the
clouds' shaded sides read grey-blue against a sky of the same model (close-ups), not navy or
brown: **no floor was needed** (the plan's `FallbackSkyFraction` floor is not used). Without the
pi fix they would have been 12x below the old ambient. The gap itself (with the clouds on) is now 52,56,74 at
sunset (step 5: 20,20,30) and blue at golden hour.

## Parity (unit test `Sky light: one source: …`, reference air, sun 30 and 8 deg)

- Irradiance at the camera and at 2 km against a 16 x 48 C# integral of `Atmosphere.SkyRadiance`:
  0.2-0.8 % (tolerance 5 %; 64 directions at 20 steps had been 7 % low).
- Zenith, horizon toward and away from the sun against the C# sky: 0.1-0.5 % (tolerance 4 %);
  the zenith texel against the sky view's top row within 2 %.
- The fitted gradient: zenith and horizon away = the texels, toward the sun within 0.1 %, 45 deg
  up within 1 % in luminance (falloff 0.36 at 30 deg, 0.10 at 8 deg).
- The clouds' ambient = the irradiance at 2 km / pi; their ground light = albedo x (sun + sky / pi).
- In the game: the sky light is read back in Hillaire mode and cleared in the old one.

## Old mode

`--sky=old` against step 5's `-old` screenshots: height150-golden identical; noon 29, golden 48,
sunset 44, horizon-golden 32 differing pixels, all by 1/255, scattered over the grass. The grass
shader's sky gradient now has a uniform branch on `sky_model`; with the old `sky_common` (and
everything else new) the diff is 0, and it stays with a branch, selects or `if`s alike: the
compiler schedules the old path's maths a little differently. No logic change.

## Cost (RX 6800, `--fixed-fps 60 --disable-vsync --bench=5 --bench-steps=sky,fuzz`, GPU medians, default pose, x2)

| run | with grass | without grass | grass | blade fuzz and rim |
|---|---|---|---|---|
| old sky, before | 1.555 / 1.555 | 1.097 / 1.096 | 0.458 / 0.459 | 0.030 / 0.029 |
| old sky, after | 1.563 / 1.564 | 1.098 / 1.100 | 0.465 / 0.464 | 0.036 / 0.036 |
| hillaire, before | 1.568 / 1.568 | 1.108 / 1.110 | 0.460 / 0.457 | 0.027 / 0.029 |
| hillaire, after | 1.591 / 1.593 | 1.126 / 1.127 | 0.465 / 0.466 | 0.037 / 0.039 |

| step (x2) | before | after |
|---|---|---|
| `sky`: hillaire over old (frame) | 0.012 / 0.012 | 0.030 / 0.026 |
| sky view (+ sky light) compute, timestamps | 0.016 | 0.027 |

Noise ~0.002 ms. The sky light pass costs 0.011 ms per frame (two workgroups of 256 directions x
30 steps, one per thread; 64 threads x 4 directions each made it 0.027 alone). The fuzz's model branch costs ~0.007 ms in
both modes (the gradient reads its globals through a branch on `sky_model`); it goes with the
old sky once it is retired. The Hillaire path is now +0.028 ms over the old sky (plan budget
<= 0.1 ms). Budget holds (grass 0.465 <= 0.53). No shader errors.

## Look and brightness per pose

Fixed exposure (step 10 is the exposure curve; nothing here compensates). Mean luminance of the
whole 1600x900 frame, sRGB luma (0-255) / linear:

| pose | old | hillaire step 5 | hillaire step 6 |
|---|---|---|---|
| noon | 110.0 / 0.196 | 94.9 / 0.165 | 109.8 / 0.200 |
| golden | 113.8 / 0.224 | 88.1 / 0.160 | 95.2 / 0.175 |
| sunset | 101.3 / 0.185 | 63.7 / 0.098 | 63.5 / 0.098 |
| horizon-golden | 115.3 / 0.226 | 89.9 / 0.162 | 96.7 / 0.176 |
| height150-golden | 149.7 / 0.334 | 127.0 / 0.248 | 130.2 / 0.262 |

- **noon:** as bright as the old sky overall. A deep blue sky, white clouds with grey shaded
  sides, the grass as green and bright as the old (Godot's ambient from the model's cubemap is not
  too dark).
- **golden:** the sky gaps are blue, no longer navy; the clouds lit warm, their shaded sides
  grey-blue. The grass is darker than the old (the physical sky light is a quarter of the
  hand-tuned one) and warmer in its fuzz (the horizon toward the sun is orange).
- **sunset:** pink-orange lit clouds over a dusky blue sky; the scene is dark (a weak 1.7 deg sun
  and a weak sky: step 10). The grass fuzz is orange toward the sun instead of the old bluish grey.
- **horizon-golden:** as golden.
- **height150-golden:** the ground/sky seam at the horizon is still there (the haze is the old one:
  step 7).

Files: `<pose>-old.png` / `<pose>-hillaire.png` (local), side by side in
`<pose>-old-vs-hillaire.jpg`; close-ups of the clouds (top left of the frame, 700 x 400 at 1:1):
`golden-clouds-closeup-old-vs-hillaire.jpg`, `sunset-clouds-closeup-old-vs-hillaire.jpg`, and
`golden-clouds-closeup-step5-vs-step6.jpg` (the navy gap before and after the pi fix).
The plan's `sunset-clouds-backlit` pose is the sunset pose itself: the default camera faces the sun.
