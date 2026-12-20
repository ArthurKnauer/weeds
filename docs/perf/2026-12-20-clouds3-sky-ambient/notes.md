# SunshineClouds3: ambient from our sky (Tailfin step 2)

2026-12-20, RX 6800 (RADV), Godot 4.8, 1600x900 window, `--clouds=volumetric3`.
The to-do: `docs/sky-todo.md` → "SunshineClouds3: improvements from
Tailfin", step 2. Result: C# only (`scripts/VolumetricClouds3.cs`,
`scripts/CloudSkyLight.cs`); the shader part (B) was tried, measured and
dropped, so the addon is unchanged by this step.

## What was wrong

With its atmosphere off, SunshineClouds3 lights clouds with:

- **sky light** = solar spectrum × (0.04, 0.06, 0.1) × its default
  `ambient_color` (1, 0.39, 0.26): a fixed grey of luminance 0.047, the same
  at noon, at dusk and at night;
- **sunlight** = solar spectrum × `light.color` (white) × the light's energy:
  our sun's colour was never used (`drive_light_color` off only stops it
  overwriting our light). The spectrum (1.47, 1.85, 1.91) is bluish, so the
  clouds were lit cool-white even at golden hour.

## Part A (C#)

Each frame `VolumetricClouds3.Update` sets:

- `ambient_color`, `ambient_energy`: the sky's light from
  `CloudSkyLight.From`: the cosine-weighted mean of our sky gradient over the
  upper hemisphere (the same globals as `sky_common.gdshaderinc`, night
  blended in): horizon averaged over azimuth with the sunset share
  (0.85 / 4), mixed towards the zenith by 2 / (falloff + 2), plus the sun
  glow's lobes. Divided by the addon's fallback basis (solar × 0.04/0.06/0.1),
  so the resolve adds exactly our sky's radiance (scene units) for a sample
  that sees the whole sky. That is 4.8× the addon's fixed value at golden
  hour (luminance 0.226), and bluer.
- `ground_color`: the meadow seen from above = the sky material's
  `ground_color` (linear, as albedo) × (sunlight × sin elevation + sky).
- `light.color`: our sun's colour (linear), white balanced by the solar
  spectrum's luminance over each channel (1.20, 0.96, 0.93), so a white sun
  lights the clouds white.

Switches (`--volumetric3=`): `meadow.sky_ambient=false` (the addon's ambient,
or the one given), `meadow.sun_color=false` (white or `light.color`),
`meadow.ambient_scale=<x>`. `meadow.sky_ambient=false,meadow.sun_color=false,
ambient_occlusion=0.99` gives the before image exactly (0 pixels differ).

**Final** = part A plus, learned from part B, `ambient_occlusion` 0.75 (was
0.99) in `OurDefaults`: a quarter of the sky light reaches a sample
regardless of the cloud above (the addon's density-free ambient mixed in).
The images and bench columns "part A" are without it.

## Part B (shader, dropped)

`partB-height-blend.patch` (against `bc0e96b`): Tailfin's `cloudRadiance`
colours the sky light by height in the layer, base colour to top colour,
times the sample's sky visibility with a floor. Ported as
`ambient_base_color` (the sky seen by a horizontal surface: more horizon) at
the layer floor to `ambient_color` (the sky from above) at the ceiling, by
`height_fraction`, the base share accumulated in the view raymarch and added
to the direct light; and `ambient_side_visibility` (0.25, Tailfin's floor
on its sky visibility works out to about a quarter): sky light that reaches
a sample past the cloud above.

- The height colour alone barely shows (241 pixels > 2 %, max 13 levels):
  near the base SunshineClouds3's sky visibility (transmittance through the
  cloud above) is about 0, so the base colour has nothing to tint.
- The visibility floor makes the look: the bases get sky light (blue-grey
  instead of ground-lit brown). It is free, but upstream's
  `ambient_occlusion` 0.75 gives nearly the same image (max 14 levels, a
  little darker as it also scales the ground bounce by 0.75), without a
  patch.
- With the floor, the height colour lifts the bases by about 12 / 9 / 1
  levels (265 k pixels > 2 %, max 22): subtle, and its accumulator costs
  0.035 ms (below). Not worth it.

## Bench

`--bench=5 --bench-quick`, GPU median ms (frame without grass; cloud cost =
volumetric3 − none). Every run exit 0 (grass within its 0.55 ms budget), no
shader errors.

| | before | part A | part B (patch) | final (A + ao 0.75) |
|---|---|---|---|---|
| frame without grass, volumetric3 | 3.423 / 3.426 | 3.432 / 3.424 | 3.461 / 3.467 | 3.425 / 3.427 |
| frame without grass, clouds none | 1.088 / 1.090 | 1.089 | 1.090 | 1.088 |
| **cloud cost** | **2.336** | 2.339 | 2.375 (+0.036) | **2.337** |
| grass (with − without), volumetric3 | 0.511 / 0.507 | 0.509 / 0.510 | 0.509 / 0.510 | 0.508 / 0.506 |
| grass over a clear sky | 0.491 / 0.490 | 0.490 | 0.492 | 0.493 |

Noise between runs ≤ 0.008 ms. Part B split (one run each): both settings
at 0 (same image as A) 3.462, floor only 3.467, the patch without the base
accumulator (floor only) 3.423: the cost is the extra accumulator in the
march loop, whatever the settings.

## Images

Same spawn pose, `--fixed-fps 60`. `noon`: `--sun=13,6,52 --lighting=Morning`;
`evening`: the default spawn (golden hour, 18:30, sun ~13° up, in view);
`dusk`: `--sun=19.75,6,52` (sun near the horizon). Committed: `*-before.jpg`,
`*-after.jpg`, crops (rows 0–440) `evening-partA.jpg`, `evening-partB.jpg`.

Pixel diff (max channel difference; "> 2 %" = more than 5 levels;
`magick compare -metric AE -fuzz 2%` in brackets, which counts fewer):

| pair | > 2 % (sky rows 0–440) | max | ground rows 440–900 > 2 % |
|---|---|---|---|
| evening before → part A, ambient only | 26 k [74] | 21 | 0 |
| evening before → part A | 595 k [51.7 k] | 64 | 309 k (max 36) |
| evening part A → B, floor only | 494 k [44.2 k] | 91 | 1.6 k (max 7) |
| evening part A → B, height colour only | 241 [1] | 13 | 0 |
| evening before → after | 600 k [40.5 k] | 76 | 284 k (max 31) |
| noon before → after | 470 k [49.6 k] | 101 | 0 |
| dusk before → after | 581 k [36.5 k] | 84 | 3.8 k (max 15) |

The ground changes only where the sun shafts carry the cloud image: with
`--sun-shafts=off` the evening pair differs by at most 4 levels below the
horizon (0 pixels > 2 %). Grass and terrain are otherwise unchanged.

How they look:

- **Evening:** before, white clouds with steel-grey to near-black bases under
  a lavender-pink sky. After, sunlit faces cream-gold, bases and the deck
  lavender-blue like the sky behind them, softer contrast. The ambient alone
  (part A1) hardly shows: the bases get almost no sky light through the
  cloud above, and the ground bounce is about the addon's old grey. Our sun
  colour alone turns the clouds sepia-brown (part A without the floor).
- **Noon:** before, very dark grey bases (stormy). After, light blue-grey
  bases, tops white with a faint cream from the Morning sun; flatter.
- **Dusk:** before, steel grey; after, golden rims round the sun, blue-violet
  shadows.

Open: the far deck on the right at evening and dusk is quite saturated blue
(our zenith colour through AgX); `meadow.ambient_scale` or a lower zenith
weight would tone it. The contrast of the bases is lower than before, a
taste call for the user (`ambient_occlusion` back towards 0.99 restores it).
