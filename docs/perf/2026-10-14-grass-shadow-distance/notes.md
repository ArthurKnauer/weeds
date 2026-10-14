# Grass shadows within 10 m instead of 20 m

**Change:** the Grass node's `ShadowCastingDistance` went from 20 m (the export
default) to 10 m in `main.tscn`. It is also tunable now, in F7 → Grass →
Field ("casts shadows within (m)"). The value is saved with the other tuned
values and included in "Copy values".

The distance is compared with each chunk's nearest point, so it acts in
steps of the 12 m chunks: 5 m and 10 m select the same chunks and measured
the same. Beyond the nearest chunks, grass shadows on grass don't show: the
blades there are thin, and the canopy-depth shading (`occlusion_depth`)
already darkens the lower grass.

**Experiments first** (2026-10-14, other options from the research review):

| variant | grass ms | change |
|---|---|---|
| baseline: shadows within 20 m | 1.151 | |
| shadows within 10 m | 0.975 | −0.18 ms, no visible change |
| shadows within 5 m | 0.982 | same chunks as 10 m |
| no grass shadows | 0.796 | field visibly lighter (mean 1.8/255) |
| half the blades cast shadows | 1.13 | −0.02 ms |
| no streak highlights (`ANISOTROPY`) | 1.065 | −0.085 ms, streaks toward the sun gone |
| edge-on blades culled beyond 12 m | 1.105 | −0.047 ms, 29 % fewer far blades |
| pixel shading reduced to a flat colour | 0.918 | pixel shading is about 0.23 ms in total |

**Bench:** `--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1600×900,
default spawn. GPU medians, two runs each; the noise is about 0.005 ms.

| | before (20 m) | after (10 m) |
|---|---|---|
| grass | 1.146 / 1.148 ms | **0.979 / 0.980 ms** |
| of which grass shadows | 0.355 / 0.353 ms | 0.189 / 0.180 ms |
| frame with grass | 2.345 / 2.347 ms | 2.179 / 2.180 ms |
| frame without grass | 1.199 / 1.199 ms | 1.200 / 1.200 ms |

Grass is 15 % cheaper. `PerfPanel.GrassBudgetMs` drops to 1.08 ms on the RX 6800.

**Image:** 30 k of 1.44 M pixels differ, with a mean of 0.037/255. Only 1 535
differ by more than 8/255, all in rows 438–524: the band 10–20 m away, where
grass no longer shadows grass. Before and after look the same. In morning
light the result is the same (mean 0.035/255,
`morning-horizon-20m-vs-10m.png`, 20 m on top).
`near-20m-10m-none.png` shows 20 m, 10 m and no grass shadows from top to
bottom: only the last differs visibly.
