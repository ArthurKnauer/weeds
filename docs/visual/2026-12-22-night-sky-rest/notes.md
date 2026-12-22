# Night sky, rest: moonlit haze and sky light, Purkinje shift (2026-12-22)

Sky-todo 2 "Night sky, rest" without the Milky Way. Month 6, latitude 52, full moon, yaw 140 pitch −10,
1600x900, `--windowed --background --fixed-fps 60`; "height" is `--height=40`. PNGs local (gitignored),
`night-before-after.jpg` committed (rows: eye 21.4 h, eye 23.0 h, height 21.4 h, height 23.0 h; before left).

## What changed
1. **Moon in the froxels and the sky light** (`AtmosphereLuts`, `atmosphere_luts.glsl.gdshaderinc`). Not the
   planned switch of the froxel pass to the moon's block but the sum, which needs no cross-fade: the aerial
   march adds the moon's single scattering (own phase, planet shadow, the one cloud-shadow map) and MS beside
   the sun's; the sky-light pass adds the moonlit sky's irradiance (at the camera and the clouds: the clouds'
   ambient) and the moon's sky view in the gradient texels (the grass's sky gradient). Both × a weight
   `AtmosphereLuts.MoonLightWeight` (moon's / sun's direct light on the ground: 0 under 1/1000, 1 from 1/100,
   smoothstep): 0 by day (a full moon is 1/400 000 of the sun), 1 from just before sunset. The moon's code is
   a shader variant (`ATMO_MOON`) dispatched only while the weight is > 0: a uniform branch cost 0.012 ms by
   day for nothing and changed 4 sky pixels by 1 level; the variant leaves the day pixel-identical.
2. **Purkinje shift** (`Purkinje`, `PurkinjeEffect`, `PurkinjeShift` node under the camera after Bloom,
   `shaders/purkinje.glsl` + `purkinje_copy.glsl`). Jensen et al. 2001 §7: per pixel on the HDR image
   before tonemapping, the rods' share from the absolute luminance (smoothstep in log10 between 0.01 and
   10^0.6 cd/m²), scotopic luminance V = Y(1.33(1 + (Y+Z)/X) − 1.68) normalised to white, shown at
   chromaticity (0.25, 0.25). Absolute luminance = HDR × 10⁵ lux / π / 1.9 / (pre-exposure × exposure
   multiplier). Checked: the noon meadow reads roughly 160–1600 cd/m² (a coarse bracket); Godot multiplies the HDR image by the camera
   attributes' exposure multiplier before post effects (a 21.4 h frame at `--exposure=1` vs `8` moved the
   ground from < 3 to > 10 cd/m²), so it is divided out. Runs only with the sun below 2°.

## Numbers (RX 6800, `--bench=5`, GPU medians ms, two runs each, noise ≤ 0.003)
| | before | after |
|---|---|---|
| day: frame with grass / without / grass | 1.655 / 1.181 / 0.474 | 1.655 / 1.183 / 0.472 |
| day: sky view + sky light / aerial (compute) | 0.035 / 0.036 | 0.036 / 0.036 |
| night 23 h (`--sun=23,6,52`): frame with grass / without / grass | 1.598 / 0.985 / 0.613 | 1.658 / 1.042 / 0.616 |
| night: sky view + sky light | 0.035 | 0.052 (+0.017, the moonlit sky's irradiance) |
| night: aerial perspective | 0.036 | 0.042 (+0.006) |
| night: Purkinje shift (step `purkinje`) | – | 0.033–0.036 |

Night total +0.06 ms. Budget OK by day (0.472 ≤ 0.52); the night bench is over budget before and after
alike (grass 0.613 / 0.616: more blades drawn in that pose's view, not this change).

## Images (ground = bottom 40 %, sky = top 20 %, mean sRGB)
| pose | ground before → after | ground rgb after (before) | sky before → after | diff |
|---|---|---|---|---|
| day 13 h | 0.1654 → 0.1654 | | 0.6362 → 0.6362 | identical |
| eye 20.5 h | 0.0528 → 0.0528 | | 0.0779 → 0.0779 | 522 px, max 1 |
| eye 21.4 h | 0.0871 → 0.0944 | .101 .100 .082 (.116 .104 .042) | 0.1022 → 0.1084 | max 25 |
| eye 23.0 h | 0.0145 → 0.0160 | .015 .015 .018 (.015 .015 .013) | 0.0457 → 0.0632 | max 66 |
| height 21.4 h | 0.0874 → 0.0946 | .093 .129 .061 (.103 .139 .020) | 0.1031 → 0.1093 | max 26 |
| height 23.0 h | 0.0147 → 0.0176 | | 0.0458 → 0.0632 | max 76 |

The 20.5 h difference (≤ 1 level, < 0.04 % of pixels) was not traced to one of the two changes. At 21.4 h the
gold grass turns near neutral (b/r 0.36 → 0.81): the mesopic grass keeps some warmth, dim parts go blue.
At 23.0 h the moonlit clouds turn blue-grey (from red-brown); of the sky's +0.018, ~+0.004 is the moonlit
haze/sky light alone (measured without the Purkinje step), the rest the Purkinje shift.

**Found problem 3 (black ground at 23 h) is not fixed by this**: Godot's ambient (the sky cubemap) already
had the moonlit sky (sky.gdshader adds the moon's sky view), and the moon's direct light at 14° is right for
its height. Checked with `--exposure=5` instead of the curve's 1.3: ground 0.016 → 0.127, sky 0.063 → 0.132.
The ground's darkness is the exposure at −12°..−15° (pre-exposure and DayExposure curve); left
to the user's exposure decision (found problem 1). This change does not touch either curve.

## Pops: dusk sweep 20.0–21.0 h (yaw 140)
Ground and sky means before → after at 20.0, 20.1, 20.2, 20.24, 20.26, 20.28, 20.30, 20.32, 20.4 … 21.0 h:
identical to 4 decimals up to 20.8 h, 20.9 h sky 0.0977 → 0.0978, 21.0 h sky 0.1099 → 0.1102. No step
anywhere; the switch (~20.28 h) is unchanged. (The rise from 20.7 h to 21.0 h is found problem 1, as before.)

## Tests
Unit tests 146 passed (new: moon weight, moon-in-sun-frame, moonlit sky light GPU vs C# 0.9 % / zenith
0.3 %, moonlit haze = sun's haze at the moon's share, Purkinje share and colour, GLSL constants in step).
Smoke test skipped (rendering-only change plus a camera child node).
