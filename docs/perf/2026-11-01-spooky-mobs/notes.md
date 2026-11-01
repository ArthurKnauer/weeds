# Spooky mobs: what the four kinds cost

Task 10 of `docs/spooky-mobs.md` compares the mobs' cost before the
rendering change (spooky task 3) with after phase 1. This file holds the
**before** half, measured by task 3 on commit `3280773` (task 2): one
MultiMesh of the new 1394-triangle skeleton (`assets/mobs/skeleton.obj`
from task 1) for every kind, grey material.

## Setup

AMD Radeon RX 6800 (RADV NAVI21, Vulkan, Linux). `dotnet build`, then
`--fixed-fps 60 --disable-vsync -- --windowed --bench=5 --bench-steps=mobs`
(with grass, without grass, without mobs, with grass again; 300 frames per
step, GPU medians), 1600x900 window, banner shown, two runs each, the same
with `--mob-count=1500`. No SHADER ERROR lines; all runs exited 0 (grass
within budget).

## Before (task 2 code)

| GPU median | 50 mobs run 1 | run 2 | 1500 mobs run 1 | run 2 |
|---|---|---|---|---|
| frame with grass and mobs | 1.883 ms | 1.884 ms | 2.578 ms | 2.572 ms |
| frame without mobs | 1.867 ms | 1.865 ms | 1.864 ms | 1.865 ms |
| **mobs** | **0.017 ms** | **0.019 ms** | **0.715 ms** | **0.707 ms** |
| grass | 0.500 ms | 0.499 ms | 0.514 ms | 0.510 ms |
| budget (grass <= 0.55 ms) | OK | OK | OK | OK |

Noise: the baseline's before/after steps differ by 0.000–0.004 ms; the
mobs line repeats to 0.002 ms (50) and 0.008 ms (1500).

Compared with the original mobs bench (`docs/perf/2026-11-01-mobs`, 364 /
416 triangles a mob: 0.001 ms at 50, 0.18 ms at 1500), the task 1 skeleton
(1394 triangles) already costs ~4x as much: 0.018 ms at 50 and 0.71 ms at
1500, still under the plan's 0.05 ms threshold at 50.

## Images

`--fixed-fps 60 -- --windowed --screenshot=…` at the default spawn:
`default-before.png` (50 mobs) and `mobs1500-before.png`
(`--mob-count=1500`), both local (gitignored). Task 10 takes
`default-after.png` and `mobs1500-after.png` the same way and diffs them;
the after images differ on purpose (colours, kinds, sizes).

## After (task 10)

Measured on commit `28f98a7` (task 9, end of phase 1): four MultiMeshes
(skeleton 1401, zombie 1665, mummy 1384, tree 1506 triangles), the atlas
material, the spawn mix 0.35/0.3/0.2/0.15. Same setup and commands as the
before half (after `dotnet build --no-incremental`), two runs each. No
SHADER ERROR lines; all runs exited 0. The 1500-mob runs printed Godot's
`1 ObjectDB instance was leaked at exit` warning at quit (seen before in
the original mobs bench too).

| GPU median | 50 before (run 1 / 2) | 50 after (run 1 / 2) | 1500 before | 1500 after |
|---|---|---|---|---|
| frame with grass and mobs | 1.883 / 1.884 ms | 1.889 / 1.891 ms | 2.578 / 2.572 ms | 2.619 / 2.615 ms |
| frame without mobs | 1.867 / 1.865 ms | 1.870 / 1.870 ms | 1.864 / 1.865 ms | 1.872 / 1.870 ms |
| **mobs** | **0.017 / 0.019 ms** | **0.019 / 0.021 ms** | **0.715 / 0.707 ms** | **0.748 / 0.745 ms** |
| grass | 0.500 / 0.499 ms | 0.504 / 0.505 ms | 0.514 / 0.510 ms | 0.519 / 0.518 ms |
| budget (grass <= 0.55 ms) | OK | OK | OK | OK |

Noise: the after runs' before/after steps differ by 0.000–0.003 ms; the
mobs line repeats to 0.002 ms (50) and 0.003 ms (1500). The frame without
mobs is ~0.005 ms higher than in the before session (1.870 vs 1.865 ms),
the same shift as in the grass line: session drift, not the mobs.

- **50 mobs: 0.020 ms, +0.002 ms**, within the noise. Below the plan's
  0.05 ms threshold, so **no MultiMesh split and no LODs** (task 10's
  second box: not needed).
- **1500 mobs: 0.747 ms, +0.036 ms (+5 %)**. The mix averages ~1490
  triangles a mob against the task 1 skeleton's 1394 (+7 %), and the trees
  are 2.5x as tall: the extra triangles account for the rise, so the four
  draws instead of one add little if anything.
  The shadow cascades still take most of it (`docs/todo.md`, "split the
  MultiMesh"): that item stays the first step before raising the count.
- Grass budget, `--bench-quick`: grass 0.503 ms <= 0.55 ms, OK.

### CPU

The `Mobs` line of the perf panel's CPU section, `--mob-count=5000
--no-focus-pause --perf-dump` (0.5 s window, Debug build, Ryzen 9 7950X),
two runs each. The task 2 code was measured in the same session from a
temporary worktree on `3280773` (removed again):

| `Mobs` CPU, 5000 mobs | run 1 | run 2 |
|---|---|---|
| task 2 code (before) | 0.94 ms | 0.91 ms |
| task 9 code (after) | 1.48 ms | 1.51 ms |

The behaviours (tasks 4–8: senses, startle, copycat, chase, bonk and nap,
the tree's watched test) and the per-mob pose (`MobPose.Of`, the general
basis for posed mobs, four buffers) add **~0.57 ms at 5000, ~0.11 µs a
mob**: +60 %. Not broken down further. At the default 50 the `Mobs` line
reads 0.03 ms. Time stands still during the GPU bench, so the behaviours
don't move the GPU numbers above. Managed allocation: 3.6 KB/frame with
5000 mobs, 50 mobs and `--no-mobs` alike, so none of it is the mobs'.
(The original mobs code read 0.85 ms at 5000, `docs/mobs.md` task 4 notes.)

### Image diff

`default-after.png` and `mobs1500-after.png`, taken the same way as the
before images (local, gitignored); `mobs1500-band.jpg` (committed) is the
horizon band y = 340–540 of the 1500-mob pair, before above after.
Counted per pixel (any channel):

- **Default (50 mobs): 370 pixels differ, 285 by more than 2 %**, all in
  the horizon band y = 381–462: seven clusters of 13–108 pixels (x ≈ 662,
  1492, 1133, 65, 1424, 1067, 942), the far mobs half hidden in the grass
  (e.g. a brown tree at x ≈ 680), plus nine single pixels changed by 1/255
  around them (their shadows, the grass beside them). The near ground,
  sky and clouds match pixel for pixel: the grass did not change.
- **1500 mobs: 31,994 pixels differ, 16,092 by more than 2 %.** Every
  difference above 1/255 lies in the horizon band y = 316–500: the mobs
  themselves, now white skeletons, zombies, mummies and brown trees
  (taller, so the far ones stick out of the grass: the row of trees on
  the right horizon), where before grey skeletons stood, at other places
  (task 2 notes: the kind draw shifted every mob's random stream, and the
  paths changed since). Below y = 500 8,117 pixels change by exactly 1/255
  (7,961 darker), all in streaks radiating from the sun's spot behind the
  clouds (≈ 800, 290): the screen-space sun shafts, which the taller trees
  near the sun now block a little more. Nothing else changes.
