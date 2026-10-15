# Canopy simulation near the player (R3, wind only)

`docs/wind-research.md`, option R3. A 256² grid of damped springs
(0.25 m cells, 64 m around the player) driven by the wind field and coupled
to its neighbours, stepped once per frame in two half-float SubViewports
(`CanopySim.cs`, `shaders/canopy_sim.gdshader`). Blades inside the window
take their field bend from it, fading to the plain wind field over the
outer 6 m. Natural frequency = the honami frequency (0.8 Hz), damping ratio
0.5, coupling 1.5 m/s. Key 3, the pause menu (Debug), F7 → Wind and
`--canopy-sim=off|on` toggle it; on by default.

## Images

`before`: HEAD (b48e359 + canopy factor commit). `off`: this change with
`--canopy-sim=off`. `after`: this change, simulation on. `meadow-*`:
default spawn and pose; `windview-*`: `--wind-view`.
`field-top-off-on.jpg`: the wind view from 12 m up looking down (temporary
camera lift, not in the code), simulation off (left) and on (right).

| pair | pixels differing |
|---|---|
| windview before / off | 0 |
| meadow before / off | 0 at fuzz 1 % (a strip of least-significant-bit differences without fuzz) |
| meadow before / after | 3.5 % |
| windview before / after | 2.4 % |

Off renders as before, so the plain wind field path is unchanged. On, the
near field differs as intended: from above, the honami crests are softer and
lag the driving field (the spring smooths their sharp harmonics; over 6 s
at one cell the simulated bend swings as much as the target, std 0.20 vs
0.20, with ~30 % less frame-to-frame change). No seam is visible where the
window ends.

## Cost

`--bench=5`, RX 6800, Balanced, two runs each:

| | grass (ms) | frame with grass (ms) | wind simulation step (ms) |
|---|---|---|---|
| before | 1.244, 1.245 | 2.426, 2.428 | — |
| after | 1.288, 1.281 | 2.482, 2.476 | 0.041, 0.036 |

The blades' extra texture read costs ~0.04 ms of grass time; the
simulation's own bench step (pass plus reads, switched off together)
0.04 ms. Noise ~0.01 ms. Budget 1.36 ms: OK. No shader errors.

## Tests

New unit test: with a still wind field the simulated bend at a windy cell
equals the CPU wind target (within the GPU/CPU parity tolerance); doubling
the wind gives a 16 % overshoot (a damped spring at ratio 0.5) and settles
at the new target.
