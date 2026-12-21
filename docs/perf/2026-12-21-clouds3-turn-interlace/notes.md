# SunshineClouds3: lower interlace while the camera turns (Tailfin), 2026-12-21

RX 6800, Linux, Vulkan, Godot 4.8, 1600x900, from dd8b70c. Tailfin
`cloud-sampling.ts:133` traces every ray while the camera moves.

## What changed

- `scripts/TurnInterlace.cs`: turning starts above 10°/s camera angular
  speed and ends after 0.25 s below 5°/s (hysteresis; unit test
  "Cloud interlace drops while turning fast…"). `VolumetricClouds3.Update`
  feeds it the camera's forward-vector change per frame and sets the
  addon's `interlace` (runtime-safe: the history is the resolved image, the
  same at any interlace; no reset, no pops seen).
- Setting `meadow.turn_interlace` (0 = off). **Default 0 (off)**: the gain
  measured below is invisible, the cost is real. Try it with
  `--volumetric3=meadow.turn_interlace=4`.
- `CommandLine.AutomatedRun`: Godot 4.8 gives no engine args to
  `OS.GetCmdlineArgs()`, so `--write-movie` runs were not automated: they
  loaded (and saved) the player's `user://tuning.cfg` (here interlace 1,
  raymarch resolution 4, max_steps 620…). Now `Engine.GetWriteMoviePath()`
  also marks a run automated. **The motion numbers in earlier notes
  (adaptive step, frame reuse on 4.8) were taken with that tuning, not the
  defaults**; the numbers below are with the defaults.

## Bench (`--bench=5 --bench-quick`, frame without grass, ms)

| | before | after |
|---|---|---|
| clouds on, still (2 runs) | 2.972 / 2.970 | 2.975 / 2.972 |
| clouds off | 1.093 | 1.096 |
| grass (clouds on) | 0.494 / 0.497 | 0.493 / 0.500 (budget OK) |

Still cost unchanged (noise ~0.003 ms); no shader errors.

While turning (`--turn=<deg/s>` in the bench; the view moves, so grass is
over budget there, exit 1, not meaningful):

| turn | turn_interlace 0 (interlace 8) | 4 | 2 |
|---|---|---|---|
| 20°/s | 2.753 | 2.977 (+0.22) | 3.582 (+0.83) |
| 90°/s | 2.778 | 3.160 (+0.38) | – |

Static for reference: interlace 4 3.273 (+0.30), interlace 2 3.897 (+0.93).

## Motion (`--write-movie`, 130 frames, `--turn=20` and `--turn=90`, defaults)

`motion_noise.py` (frames 70–128, 20°/s): clouds / horizon
0.390 / 0.386 (off), 0.391 / 0.389 (4), 0.393 / 0.392 (2), 0.391 / 0.390
(interlace 1). Flat: the metric does not see smear.

Smear as distance from an interlace-1 turn (same deterministic frames,
rows 110–335, every 4th frame, mean |diff| grey levels, % px > 3 levels):

| | 20°/s | 90°/s |
|---|---|---|
| off (8) | 0.165, 0.084 % | 0.115, 0.005 % |
| 4 | 0.097, 0.033 % | 0.050, 0.003 % |
| 2 | 0.048, 0.001 % | 0.029, 0.002 % |

The worst 320x160 window (frame 120, 20°/s, x 1260 y 240) differs by 0.45
grey levels on average: `turn-before.png` (off), `turn-after.png` (4),
`turn-interlace1.png`, crops 2x. They look the same.

## Verdict

Interlace 8's smear while turning is below visibility with the sturdy
history and weight cap, so lowering it buys nothing measurable for
+0.2–0.8 ms during turns. Kept as an opt-in setting (off), for a look in
the real game with fast mouse turns.
