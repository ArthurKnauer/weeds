# Damped sway per plant (R2)

`docs/wind-research.md`, option R2. The per-plant flutter used to be a sine.
It now comes from a motion texture (`assets/wind/blade_sway.exr`, baked by
`tools/build_sway_texture.py`) that each plant reads along its own line,
`grass_sway` in `shaders/grass_common.gdshaderinc`. The texture's spectrum
is high-passed turbulence with a Kolmogorov tail, times a damped
oscillator's response (damping 0.15, the canopy simulation's). So each
plant lags, overshoots and rings at its own resonance:
- the honami frequency (1 Hz) for a plant `blade_height` tall,
- scaled by `blade_height / height` (shorter plants sway faster),
- scaled by `1 / sqrt(wind_bend)` (stiffer plants: the flowers at 0.4 ring 1.6× faster),
- ±15 % at random.

Shorter plants are also stiffer in amplitude: the sway scales with
`(height / blade_height)^sway_height_stiffness` (same clamp, 0.5–2). The
default 1 models a blade whose thickness grows with its length (half as
tall, half the tilt). 0 gives every height the same bend. Tune it in F7 for
grass and flowers separately. The flowers are 0.58–1.65 m tall, so at 1
they sway up to 2× more than at 0 (their `wind_bend` 0.4 still applies).

Otherwise it keeps the sine's standard deviation and its 0.35 share across the wind.
Key 4, the pause menu (Debug) and `--blade-sway=off|on` toggle it. On by
default.

**Layout differs from Habel 2009.** Sampling a 2D field along a line gives
the 2D spectrum *projected* onto the line. Habel's isotropic field projects
its whole resonance ring onto the line, which leaves slow drift at about
35 % of the resonance peak (measured). The inverse Abel transform cannot
remove it, because that would need negative power. Instead, the spectrum
runs along x only and is narrow across (Gaussian, σ 3 cycles per tile).
Plants move along x and drift 0.1–0.2 rows per column, so each pass across
the tile crosses unrelated rows. Measured along those paths: the peak sits
at the resonance, power at 0.05–0.4 of it is 2 % of the peak (was ~35 %),
and after one pass (16 s at 1 Hz) a plant's motion has decorrelated (tests
in `tools/test_build_sway_texture.py`).

## Images

`before`: HEAD e25e158. `off`: this change with `--blade-sway=off`.
`after`: this change, sway on. Default spawn and pose.

| pair | pixels differing |
|---|---|
| meadow before / off | 190 at 1/255, all in the sky (rows 0–177); 0 at fuzz 1 % |
| meadow off / off (two runs) | 201 at 1/255, same band: run-to-run noise |
| meadow before / after | 53 % (the key hint also gained "4 sway") |

Off renders as before (the differences are run-to-run noise in the sky).
On, every near plant's pose differs: its flutter phase is now a different
signal. The look of a still frame is the same. The change is in the motion.

## Cost

`--bench=5`, RX 6800, Balanced, two runs each:

| | grass (ms) | frame with grass (ms) | blade sway over sine (ms) |
|---|---|---|---|
| before | 1.284, 1.287 | 2.478, 2.483 | — |
| after | 1.319, 1.329 | 2.514, 2.526 | 0.031, 0.032 |
| after, stiffness by height | 1.319, 1.329 | 2.514, 2.529 | 0.032, 0.033 |

One extra texture fetch per vertex costs ~0.03 ms of grass time; the
stiffness by height (a `pow`) is within noise. Noise
~0.01 ms. Budget 1.36 ms: OK, 0.03 ms of headroom left. No shader errors.

## Tests

- `python3 -m unittest discover tools`: the new spectrum, seam, loop,
  EXR round-trip and shader-constant mirror tests.
- Unit tests (75 pass): the EXR imports as signed floats with N(0, 1)
  statistics; the tuning layout knows the driven uniforms.
- Smoke test skipped: a shader change plus a toggle, which the bench and
  the screenshot diff cover.
- Motion not checked by tool: judge it in the game with key 4.
