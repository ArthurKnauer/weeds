# RX 6800 recheck after the Mac commits

The commits made on the Apple M5 (`dde356b`..`09b6bee`) re-run on the AMD
Radeon RX 6800 (RADV NAVI21, Vulkan, Linux): the grouped shader varyings
and the bench with time frozen.

## Setup

`dotnet build`, then `--fixed-fps 60 --disable-vsync -- --windowed
--bench=5`, 1600x900 window, banner shown, two runs each. "Before
grouping" is HEAD with the four shaders from `abd94aa`
(`grass.gdshader`, `grass_cards.gdshader`, `grass_shading.gdshaderinc`,
`terrain.gdshader`); "time running" is HEAD with `GrassBench.cs` from
`abd94aa`. No SHADER ERROR lines in any run.

## Varyings grouped

| GPU median | before grouping | after (HEAD) |
|---|---|---|
| frame with grass | 1.944 / 1.939 ms | 1.940 / 1.940 ms |
| frame without grass | 1.388 / 1.388 ms | 1.387 / 1.386 ms |
| grass | 0.556 / 0.551 ms | 0.554 / 0.553 ms |
| sun shafts | 0.097 / 0.097 ms | 0.096 / 0.096 ms |
| grass compute | 0.084 ms | 0.083–0.084 ms |

No difference within the noise (~0.005 ms on the grass).

Image, `--fixed-fps 60 -- --windowed --screenshot`, the four views of
`2026-10-22-varyings-other-shaders` (spawn; `--pitch=-35`;
`--preset=blade-debug --pitch=-15`; `--pos=96.5,87.9 --yaw=344
--pitch=0`), diffed with `magick compare -metric AE`: 0 differing pixels in
each. Spawn vs down gives 326 716, so the diff sees differences.

## Time frozen during the bench

| GPU median | time running (old bench) | time frozen (HEAD) |
|---|---|---|
| frame with grass, first → last step | 1.924 → 1.901 / 1.931 → 1.907 ms | 1.939 → 1.940 / 1.940 → 1.941 ms |
| grass | 0.526 / 0.530 ms | 0.554 / 0.553 ms |
| wind simulation | 0.016 / 0.018 ms | 0.009 / 0.008 ms |
| sun shafts | 0.105 / 0.107 ms | 0.096 / 0.096 ms |

With time running, the frame got ~0.024 ms cheaper over the bench; frozen,
it stays within 0.001 ms. The frozen frame costs ~0.025 ms more grass than
the average over the running bench: it is one moment of the wind and
clouds, not an average. Compare against fresh before-runs, not older notes.

**Budget:** `GrassBudgetMs` for the RX 6800 0.70 → 0.61 ms (~10 % above
0.553 ms).
