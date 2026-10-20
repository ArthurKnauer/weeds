# Cloud mode switch (2026-10-20)

A `Clouds` node (`scripts/Clouds.cs`) picks the cloud system: Photo (the
sky shader's photo cards and noise layer, `CloudField`, now its child
`Clouds/Photo`) or None. F7 → Sky → Clouds, `--clouds=photo|none`. Preparation
for SunshineClouds2 (`docs/sky-todo.md`), which becomes a third mode.

In None the sky shader skips the noise layer (new uniform `noise_layer`) and
the cards (`cloud_count` 0); `CloudField` also skips its per-frame sort.

- `default-before.png` / `default-after.png`: default view, old and new
  code: identical (`magick compare -metric AE`: 0 pixels).
- `none-after.png`: `--clouds=none`, a clear sky; everything else is the same.

Bench (`--bench=5`, RX 6800): grass 0.561 ms, budget 0.70 ms OK, no shader
errors. Unit tests: 103 passed.

## Volumetric mode (SunshineClouds2)

Third mode, `--clouds=volumetric`: `Clouds.cs` makes SunshineClouds2's
driver and effect on first use, puts the effect into the camera's
compositor (Godot uses it instead of the WorldEnvironment's, where the
driver would put it), and hands the driver the floating origin and the
whole sun's energy (split sun). Plugin defaults except: no ground haze
(`fog_effect_ground` 0: the grass draws after it) and no own atmosphere
(`atmospheric_density` 0: it veiled our whole sky).

`volumetric-after.png`: works; untuned. The default coverage (0.874) is a
heavy overcast that hides the sun, and the shadow sides are grey-blue (fixed
ambient colour).

Frame time, `--bench=5 --bench-quick --clouds=…`, RX 6800, default view,
GPU median ms, two runs each:

| mode | frame | cost over none |
|---|---|---|
| none | 2.111 / 2.111 | |
| photo | 2.294 / 2.296 | 0.18 |
| volumetric (defaults: half resolution, 300 steps) | 4.606 / 4.605 | 2.49 |

Noise ≤ 0.002 ms. The volumetric cost includes the motion-vector buffer the
effect requests. Quitting with it on leaks its GPU resources (it frees them
on the render thread when deleted); harmless at exit, upstream behaviour.
