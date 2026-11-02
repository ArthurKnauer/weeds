# Mob collisions: what the capsules cost

Task 18 of `docs/spooky-mobs.md`: skeletons push each other apart (pairs
from a uniform grid of the near mobs, `MobGrid`, `MobCollision`) and out of
the player, and the player slides round them (`IBodies`). Not a performance
change, but the plan asks for the CPU at 1500 and 5000 mobs (as task 10)
and the `mobs` GPU step, before and after. The default mix is skeletons
only since 2026-11-02, so every mob collides.

## Setup

Ryzen 9 7950X, AMD Radeon RX 6800 (RADV NAVI21, Vulkan, Linux), Debug build
(`dotnet build`). Before: commit `d81637b`; after: the task 18 code.

- **CPU:** the `Mobs` line of the perf panel's CPU section,
  `-- --windowed --mob-count=N --no-focus-pause --perf-dump` (0.5 s window).
  Five runs at 5000 (the first two at 5000 disagreed), two at 1500.
- **GPU:** `--fixed-fps 60 --disable-vsync -- --windowed --bench=5
  --bench-steps=mobs` at the default 50 mobs, two runs each. No shader
  errors; all runs exited 0 (grass within budget).

## CPU (`Mobs` line)

| mobs | before (runs) | median | after (runs) | median |
|---|---|---|---|---|
| 5000 | 3.92, 2.90, 3.85, 3.93, 3.79 ms | 3.85 ms | 3.98, 3.91, 3.82, 3.97, 3.91 ms | 3.91 ms |
| 1500 | 1.28, 1.25 ms | | 1.33, 1.17 ms | |

The collisions add nothing measurable: +0.06 ms at 5000 against a run
spread of ~0.15 ms (one before run read 2.90 ms), and the 1500 runs overlap.
Only the near mobs (within `NearRadius`, 40 m: ~170 of 5000, ~50 of 1500
at the default spawn) go into the grid, and few of them touch. The player's
side (`Player controller` line) reads 0.01–0.02 ms before and after.
Managed allocation: 3.6 KB/frame before and after (one after run read 2.9),
the same as with `--no-mobs` in task 10: none of it is the mobs'.

(The 5000-mob `Mobs` line was 1.5 ms in task 10; the rig and echo since
then (`MobRig`, every near mob animated on the CPU, and 5000 skeletons
instead of the mix) account for the rest.)

## GPU (`mobs` step, 50 mobs)

| GPU median | before run 1 / 2 | after run 1 / 2 |
|---|---|---|
| frame with grass and mobs | 1.886 / 1.893 ms | 1.889 / 1.886 ms |
| frame without mobs | 1.865 / 1.869 ms | 1.865 / 1.857 ms |
| **mobs** | **0.021 / 0.024 ms** | **0.024 / 0.029 ms** |
| grass | 0.497 / 0.504 ms | 0.501 / 0.505 ms |
| budget (grass <= 0.55 ms) | OK | OK |

Noise: the with-grass baselines differ by up to 0.007 ms between runs, the
mobs line by 0.003–0.005 ms. Nothing changes on the GPU (the same mobs in
the same places, see the images); the mobs line moves within that noise.

## Images

`--fixed-fps 60 -- --windowed --screenshot=…`, default spawn
(`default-before.png` / `default-after.png`) and `--mob-near`
(`near-before.png` / `near-after.png`, a dozen skeletons at 5–30 m), local
(gitignored). **Both pairs match pixel for pixel** (`magick compare -metric
AE`: 0): no mob in view was pushed in the first 4 s (the spawner rarely puts
two within 0.9 m, and the player at the spawn touches none).
