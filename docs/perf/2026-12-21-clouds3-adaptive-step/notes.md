# SunshineClouds3: in-cloud step grows with opacity, earlier exit (Tailfin), 2026-12-21

RX 6800, Linux, Vulkan, Godot 4.8, 1600x900, from b795588.

## What changed

Tailfin's `cloud-raymarch-shader.ts:354-366` lengthens the step as the ray
gets opaque and stops at T < 0.019 (:346). Ported into the view raymarch
(Meadow patch "adaptive step"): the in-cloud step `min(cloud_step,
coarse_step)` is multiplied by `1 + min(MAX - 1, OPACITY * light_absorption)`,
and the loop stops at opacity `OPAQUE_EXIT` instead of 0.995. The empty-run
term of Tailfin's formula was not added (we already leave cloud stepping
after `cloud_exit_steps` empty samples).

## Tuning (`--bench=5 --bench-quick --clouds=on`, frame without grass, ms, two runs)

| variant (OPACITY / MAX / exit) | ms | stills, px > 1 % off (default / horizon / backlit) | motion clouds / horizon |
|---|---|---|---|
| before (none / 1 / 0.995) | 3.610 / 3.641 | – | 0.355 / 0.349 |
| a: 1 / 2 / 0.98 | 3.275 / 3.272 | 0 / 4 / 2 | – |
| b: 3 / 4 / 0.98 | 3.113 / 3.115 | 1 / 5 / 3 | – |
| **c: 8 / 8 / 0.98 (taken)** | 2.971 / 2.973 | 3 / 12 / 9 | 0.360 / 0.354 |
| d: 16 / 16 / 0.98 | 2.888 / 2.886 | 16 / 49 / 38 | 0.367 / 0.362 |

Taken c: d saves 0.08 ms more but triples the still differences and the
motion noise rise.

## Final bench (same runs, ms)

| | before | after |
|---|---|---|
| clouds on, frame without grass | 3.610 / 3.641 | 2.966 / 2.972 |
| clouds on, grass | 0.491 / 0.495 | 0.497 / 0.498 |
| clouds off, frame without grass / grass | 1.093 / 0.462 | 1.094 / 0.461 |

Clouds cost (on minus off) 2.53 -> 1.88 ms, **-0.65 ms (-26 %)**.
Run-to-run noise 0.03 ms before, 0.006 after. Grass within budget (exit 0),
no shader errors.

## Motion (`--write-movie`, 130 frames, `--turn=20 --no-focus-pause`, default lighting)

`../2026-12-20-clouds3-frame-reuse/motion_noise.py`, mean |diff| in grey
levels, frames 70-128: clouds 0.355 -> 0.360, horizon 0.349 -> 0.354
(+1.4 %, the deterministic runs repeat exactly). No banding seen, so the
blue-noise jitter (`../2026-12-21-clouds3-blue-noise/blue-noise.patch`) was
not tried on top.

## Still images

`<pose>-before.png` / `<pose>-after.png`: `default` (toward the golden-hour
sun), `horizon` (`--yaw=270 --pitch=-2`), `backlit` (`--sun=19.5,6,52`,
default view into a 5.5° sun). `magick compare -metric AE` (of 1.44 M px):
exact 741 / 611 / 822, with 1 % fuzz 3 / 12 / 9; MAE 0.05 % of full scale.
The backlit silver rims are unchanged side by side: the step grows only
where the ray is already opaque, and rims are thin. What moves is the
light deep inside thick cores, behind most of the opacity, by under a grey level.
