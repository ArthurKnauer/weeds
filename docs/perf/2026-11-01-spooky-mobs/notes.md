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

(To do.)
