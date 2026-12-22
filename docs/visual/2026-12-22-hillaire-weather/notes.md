# Hillaire steps 9-10: weather and exposure over the day (2026-12-22)

With `--sky=hillaire` the air now has a weather (turbidity, humidity, ozone, smoke, tint, valley mist), as
lighting-preset values, named weathers and F7 values (Sky > Weather). It changes smoothly at run time, and the
exposure follows the sun's elevation (docs/hillaire-sky-plan.md steps 9-10). `--sky=old` (the default) is
unchanged: all five plan poses are pixel-identical to step 7-8's `-old` screenshots (AE 0). With
`--exposure=fixed` the Hillaire poses are also pixel-identical to step 7-8's (AE 0), so the new smoke and mist
plumbing changes nothing at the default air.

All shots: `--fixed-fps 60 -- --windowed --background --clouds=on --sky=old|hillaire` plus

| pose | flags |
|---|---|
| noon | `--sun=13,6,48` |
| golden | `--sun=19,6,48` |
| sunset | `--sun=19.7,6,48` |
| horizon-golden | `--sun=19,6,48 --pitch=2` |
| height150-golden | `--sun=19,6,48 --height=150` |
| twilight | `--sun=20.3,6,48` (civil twilight, the sun about 4° down) |

Committed JPEGs:
- `<pose>-old-vs-hillaire.jpg`: old left, Hillaire with the exposure curve right.
- `exposure-fixed-vs-curve-vs-auto.jpg`: Hillaire per pose (rows as in the table), fixed exposure 1 left, the curve
  in the middle, Godot's auto exposure right.
- `golden-weathers.jpg`, `noon-weathers.jpg`: the lighting preset's own air (top left), Clear (top right), Hazy
  summer, Humid morning (middle), Smoky (bottom).

## Mean luminance (linear Rec. 709 mean of the PNG)

| pose | old | hillaire, fixed 1 | hillaire, curve | exposure | hillaire, auto |
|---|---|---|---|---|---|
| noon (64°) | 0.199 | 0.185 | 0.194 | 1.10 | 0.157 |
| golden (7.8°) | 0.227 | 0.147 | 0.176 | 1.72 | 0.122 |
| sunset (1.7°) | 0.188 | 0.052 | 0.078 | 2.56 | 0.094 |
| horizon-golden | 0.230 | 0.148 | 0.176 | 1.72 | 0.123 |
| height150-golden | 0.335 | 0.164 | 0.201 | 1.72 | 0.127 |
| twilight (~-4°) | 0.087 | 0.011 | 0.015 | 5.0 | 0.071 |
| night (23 h) | 0.011 | - | 0.012 | 1.3 | - |

The mean is dominated by the sky and the clouds, which the tonemapper (AgX) saturates, so it moves less than
the exposure: at sunset an exposure of 2.56 lifts the mean by only 1.5×, while the meadow gets visibly brighter.

## Exposure curve (scripts/DayExposure.cs)

| sun elevation | −12° and below | −6° | −3° | 0° | 2° | 5° | 8° | 12° | 20° | 40° and up |
|---|---|---|---|---|---|---|---|---|---|---|
| exposure × | 1.3 | 5 | 5 | 3.2 | 2.5 | 2.0 | 1.7 | 1.45 | 1.25 | 1.1 |

Piecewise linear, a `CameraAttributesPractical.ExposureMultiplier` on the WorldEnvironment in the Hillaire sky
only. It depends on the sun alone, so benches and screenshots stay fixed. Golden hour and sunset come out
darker than noon but readable (golden at 91 % of noon's mean, sunset 40 %). Noon is within 3 % of the old
look. The curve closes again past civil twilight: the night is lit by the hand-tuned moon (energy 0.3, tuned
at exposure 1), and the twilight exposure of 5 made the moonlit meadow look like daylight (night mean 0.040 at
3.5, 0.012 at 1.3; the old night is 0.011).

**Godot's auto exposure** (speed 4, default scale 0.4) for comparison: it pulls noon and golden *down*
(0.157 / 0.122) and sunset and twilight up (0.094 / 0.071). It evens out the day, which the brief does not want
(sunset should read darker than noon). It also depends on the frames before, so it is not deterministic for the
bench. Kept as `--exposure=auto` only.

**Twilight is dark but not black:** the meadow reads under the moon, and the sky is a dark blue near the zenith
(sRGB ~40 blue at exposure 10, ~15 at the curve's 5). The physical sky at −4° is about 1/10 of the sunset's at
the zenith (the C# model at −3° vs +2°) and much less lower down, while the old sky kept a bright blue. Raising
the exposure further mostly blows out the moonlit clouds. Found along the way (not from this step, also
at fixed exposure): at twilight the **moonlit clouds show dark red-brown cut-outs** in the Hillaire sky (see
`twilight-old-vs-hillaire.jpg`). The moon (energy 0.3, 1/6 of the sun) is also far too bright for a physical
sky. Both are worth a look in the moon/night work.

## Weathers (`--weather=`, F7 Sky > Weather; only the air's knobs, never colours)

| weather | turbidity | humidity | smoke albedo | mist | golden mean | noon mean |
|---|---|---|---|---|---|---|
| lighting preset (golden hour: default) | 2 | 0.3 | white | none | 0.176 | 0.194 |
| Clear | 1 | 0.1 | white | none | 0.174 | 0.189 |
| Hazy summer | 7 | 0.6 | white | none | 0.182 | 0.220 |
| Humid morning | 5 | 0.95 | white | 4 /km below 4 m | 0.180 | 0.216 |
| Smoky | 10 | 0.2 | (0.85, 0.65, 0.42) | none | 0.166 | 0.205 |

Lighting presets: Golden hour keeps the default air (2 / 0.3). Morning gets 1.8 / 0.5 (a fresh, dewy morning).
Both have the mist ceiling at the old fog's −4 m and no mist (the old valley-mist toggle still adds it).

Look: Clear has a deeper blue and a whiter low sun. Hazy summer has a milky, bright horizon, softer contrast
and paler blue. Humid morning has white haze, and mist in the hollows below 4 m. Smoky has a brown-orange sky
and horizon, a dimmer, redder sun and a browner meadow light.

## Blend and cost

A change of weather, lighting preset or any F7 air value blends over 3 s (smoothstep, from wherever the air
is). The air LUTs are rebuilt on each blend frame, with no every-4th-frame amortisation: the cost is small
and only lasts the 3 s.

`--fixed-fps 60 --disable-vsync -- --windowed --background --clouds=on --bench=5`, RX 6800, two runs each.
Before = 33c4fb7, after = this commit.

| | before | after |
|---|---|---|
| grass cost, `--sky=old` (`--bench-quick`) | 0.505 / 0.508 | 0.506 / 0.504 |
| frame with grass, old | 3.516 / 3.521 | 3.519 / 3.517 |
| grass cost, `--sky=hillaire` | 0.518 / 0.513 (`atmoluts`) | 0.512 / 0.510 (`atmoluts,weather`) |
| frame with grass, hillaire | 3.614 / 3.609 | 3.610 / 3.610 |
| `atmoluts`: air LUTs rebuilt every frame | 0.032 / 0.031 | 0.030 / 0.028 |
| air LUTs compute per rebuild (timestamps) | 0.031 | 0.031 |
| `weather`: the weather changing every frame (new) | - | 0.068 / 0.067 |

Noise ~0.003-0.005 ms. The budget (0.53 ms) holds. In steady state nothing changed: the smoke's sixth vec4 in
the LUTs' block costs nothing measurable. A weather changing every frame (turbidity swinging 2 → 6 → 2) costs
0.068 ms, of which 0.031 is the air LUTs. The rest is the sky's radiance cubemap redrawn as the sky changes,
plus the sky light and the CPU sun.

## Tests

132 unit tests pass, 7 of them new or extended: turbidity dims the midday sun and whitens the horizon, and
humidity whitens it too (C# sky). Smoke absorbs only with a coloured albedo, reddens the sun, and the GPU block
carries it. GPU transmittance parity with Smoky's air (≤ 0.5 % above 1e-4). The blend is continuous (per-frame
change ≤ smoothstep's slope), survives a new target mid-blend and ends on the target. The weathers differ and use
no tint. The mist comes from the look, else from the toggle. The exposure curve is monotonic on either side of
twilight and continuous. The main scene's Hillaire sky sets the curve's exposure and the old sky drops it again.
