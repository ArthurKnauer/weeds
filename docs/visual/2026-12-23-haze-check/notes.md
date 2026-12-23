# Haze: a numeric parity test, and what pops out of the haze at the horizon (2026-12-23)

Closes the two gaps of sky-todo section 3, items 3 and 4. RX 6800, 1600x900, `--fixed-fps 60 -- --windowed --background`.

## Faults found and fixed

All three were in the air past the froxels (31 km), which the surfaces and the clouds each worked out in their own way:

1. **Full moon: a black band** from 32 km to the horizon. The surfaces' haze there took the sun's sky only, not the moon's.
   Clear from 1500 m, a thin black line from 150 m (`h1500-fullmoon`, `h150-fullmoon`).
2. **A step at 32 km** at golden hour and dusk (`h1500-golden`): the froxels hold the clouds' shadows in the air, the
   analytic haze past them did not.
3. **Clouds against ground**: past the froxels a cloud got one grey extinction and a fitted sky gradient, the ground an
   extinction per channel and the sky view. Far clouds are now less pink and closer to the sky behind them.

**Fix, one source:** `shaders/aerial_lookup.gdshaderinc` (`aerial_lookup()`), called by `SCENE_HAZE_OUTPUT` and the sky (through
`aerial.gdshaderinc`) and by the clouds' resolve (`SunshineClouds3HostHaze.glslinc`). Up to the froxels' last slice nothing
changed. Past it: that slice, plus what the sky behind (sun's and moon's, less the clouds' shadow loss) has over it, times the
share of the air beyond that is in front of the point. So it is continuous at the froxels' end and ends in the sky drawn behind.
Below the horizon it takes the sky at the planet's edge, not 0.57° up. Gone: `haze_of()`, `scripts/Haze.cs` (its node, globals
and `--haze-height`), the sun glow lobes, `AtmosphereLuts.AirLight`. The clouds' haze no longer follows the environment's fog
switch, only the aerial perspective's, as the surfaces'.

## The parity test (`tests/TestRunner.Haze.cs`)

In the running scene, time stopped, at 16 directions (1.1° under the horizon to 17° up, one behind the camera) × 96
distances (10 m to 120 km), per channel: `SCENE_HAZE_OUTPUT` itself in a canvas shader, composed as Godot does;
`host_haze()` in a compute shader on the main device with the running effect's own Params buffer and textures; the C#
model (`Atmosphere.AerialPerspective`, sun and moon), which shares no code with them. Ten cases: noon, low sun, sunset, full
moon, moonless twilight, moonless; eye height, 150 and 1500 m; cloud-haze exposure 1, 0.5 and 0; pre-exposure 1 to 318 000.

| | largest error | limit |
|---|---|---|
| cloud against surface, transmittance and light | 0.0000009 | 0.001 |
| step between points 10 % apart | 0.091 | 0.1 |
| C# model to 31 km: transmittance / light | 0.045 / 0.083 | 0.05 / 0.1 |
| C# model past 31 km: transmittance / light | 0.129 / 0.203 | 0.15 / 0.25 |

Transmittance is absolute (0 to 1), light relative to the haze's full light in that direction. The limits against the model were
set from the measured errors, which are known approximations, the same for clouds and surfaces: the froxels keep one mean
transmittance, spread over the channels as at the camera (blue is 0.045 high for a cloud 17° up), and have few columns near the
horizon; past them the air thins by one scale height. **Not held to a limit:** the far light in the two moonless cases, printed
only (error up to 1): the afterglow comes from hundreds of km away and the lookup spreads it over all the air, so clouds past
~50 km in front of the afterglow are too bright. The clouds took the sky's light there before too.

Checked that it can fail: a grey extinction in `host_haze()` alone fails it at 54 m.

## Horizon check

Noon `--sun=13,6,48`, golden `19,6,48`, dusk `20.5,6,48`, full moon `19,0,52`, moonless the same with `--moon=0`; eye height
(`--pitch=2`), `--height=150 --pitch=-3`, `--height=1500 --pitch=-4`; boulders `--preset=large-rocks --height=12 --pitch=-4`.

- Grass, cards, flowers, terrain, far ring, boulders and the fade ball all write `SCENE_HAZE_OUTPUT`; nothing stands out of the haze.
  There are no trees or other scenery. The fade ball was not photographed.
- 32 km: no seam left. Far clouds against the sky: none seen.
- **Ring's edge (2.4 km), left as is:** by day the brightness meets; the ring's mottling stops there, plain from 1500 m. At
  dusk and on a moonless night the ground past the ring is much darker (150 m, dusk: sRGB 20/27/8 against 2/6/7,
  `h150-dusk-after.jpg`). Not the haze: with one flat albedo on both sides the step stays, and without ambient light the ring
  is black. Godot counts the camera's exposure multiplier (3.2 then) twice in the sky's ambient light (`DayExposure.cs`), the ground
  plane once; at `--exposure=1 --night-brightness=3.2` the step is gone.
- Motes: still Godot's fog, `visible = false` in main.tscn. The addon's reflection clouds: `reflection_global` is empty and nothing uses it.

## Image difference (before to after, of 255)

| pose | max | mean | pixels over 1 % |
|---|---|---|---|
| eye noon / golden / dusk | 31 / 40 / 17 | .59 / 1.03 / .31 | 5.2 / 9.3 / 2.3 % |
| eye full moon / moonless | 9 / 2 | .01 / .00 | .1 / 0 % |
| 150 m noon / golden / dusk | 33 / 70 / 17 | 1.02 / 1.99 / .92 | 7.9 / 19.1 / 6.9 % |
| 150 m full moon / moonless | 78 / 2 | .50 / .00 | 4.7 / 0 % |
| 1500 m noon / golden / dusk | 39 / 63 / 17 | .70 / 1.80 / .56 | 6.7 / 7.3 / 6.0 % |
| 1500 m full moon / moonless | 78 / 2 | 1.82 / .00 | 5.2 / 0 % |
| boulders noon / golden / full moon | 32 / 38 / 18 | .94 / 2.14 / .21 | 7.5 / 24.4 / 3.0 % |

The haze changes only the far clouds and the ground past 31 km. The near meadow moves with them at golden hour (up to ~20 of
255 in streaks from the sun): the screen-space sun shafts take their light from the far clouds' colour, now less pink. At eye
height with `--clouds=none` the lower half is pixel-identical; with `--sun-shafts=off` and clouds it moves by 5 at most (bloom). PNG pairs are local, `*-before-vs-after.jpg` committed.

## Cost (GPU ms, two runs each, noise ~0.005)

| | before | after |
|---|---|---|
| clouds on: frame with grass | 3.745 / 3.751 | 3.739 / 3.741 |
| clouds on: frame without grass | 3.240 / 3.243 | 3.232 / 3.233 |
| clouds on: grass | 0.505 / 0.508 | 0.507 / 0.507 |
| clouds on: haze over none | 0.130 / 0.129 | 0.131 / 0.135 |
| clouds off: grass (budget 0.52, OK) | 0.473 / 0.474 | 0.473 / 0.475 |
| clouds off: frame without grass | 1.185 / 1.184 | 1.183 / 1.180 |

`--bench=5 --bench-steps=aerial --clouds=on` and `--bench=5 --bench-quick`.
