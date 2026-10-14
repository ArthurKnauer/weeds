# LOD step and floor level

**Change:** review item 2 suggested a finer LOD ratio (0.7 instead of 0.5) so
chunks submit fewer blades than they can show. `GrassField.LodStep` makes the
ratio an export, and `PlanLods` now always ends with a level exactly at the
minimum density fraction. Before, the coarsest level was the last step still
above it, and far chunks, most of the field, all use that level.

**Bench:** `--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1600×900,
default spawn. GPU medians, two runs each; noise about 0.01 ms.

| variant                    | blades submitted | grass ms      |
|----------------------------|------------------|---------------|
| before: step 0.5, no floor | 448 272          | 1.829 / 1.828 |
| step 0.7, no floor         | 465 172          | 1.911 / 1.914 |
| step 0.7 + floor           | 432 532          | 1.878 / 1.877 |
| **after: step 0.5 + floor**| 444 464          | 1.820 / 1.816 |

Frame without grass: 1.26–1.27 ms in every run.

The 0.7 step is slower even though it submits fewer blades. Without a floor
its coarsest level is 0.7⁹ ≈ 4.0 % against 3.1 % for halving, so far chunks
submit more. With the floor it is still about 0.05 ms slower than halving.
A likely cause: since the thinned-blade early out, extra blades past the
thinning are cheap, while the finer step has 11 separate instance buffers
instead of 6, so neighbouring chunks share less cached data. That is not
verified. Kept: step 0.5 + floor, about 0.01 ms (under 1 %) cheaper.

**Image:** identical to before, pixel for pixel (also for step 0.7): LOD
choice only changes which blades are submitted, not which are drawn.
