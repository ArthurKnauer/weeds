# Occlusion probe: how much grass do the hills hide?

The "Cull blades hidden behind hills" item (`docs/todo.md`) says to measure
the gain before building the horizon pass. This is that measurement.

`--occlusion-probe` (measurement only, off by default) makes pass 1 of
`grass_cull.glsl.gdshaderinc` march each drawn blade's line of sight to the
eye in 1 m steps over the terrain mesh's heights, and count the blades whose
tallest possible top (`ground + max_plant_height + 0.1`) is hidden. Shadow
casters are left out. That is the exact answer a horizon test can only
approximate, so it bounds the gain from above. `--occlusion-probe=cull` also
drops those blades. Both print `occlusion probe: ...` every 30 frames, and the
bench prints the count. The brute force costs 0.06–0.11 ms of compute, so
only the draw part (grass − compute) and the compute difference count.

## Poses

`estimate_poses.py` (a CPU port of `WorldNoise.Height`) ranked 400 random
poses by hidden share. Its density weighting is a guess and puts more weight
far out than the real field does, so it overestimates. It was used only to
pick poses at the median, 75th and 90th percentile and the maximum. GPU counts, of
~144.6 k drawn blades:

| pose | `--pos`, `--yaw` | behind the terrain |
|---|---|---|
| default spawn | – | 0 (0 %) |
| median | 1824,-1220, 114 | 6.2 k (4.3 %) |
| 75th percentile | -1358,-232, 158 | 30.0 k (20.7 %) |
| 90th percentile | 228,1075, 103 | 41.6 k (28.8 %) |
| max (looking up at a crest, `max-count.jpg`) | -1590,96, 308 | 64.6 k (44.7 %) |

## Bench (`--bench=5`, RX 6800, default AA, two runs each)

| pose | mode | grass | compute | draw (grass − compute) |
|---|---|---|---|---|
| p75 | count | 0.805 / 0.805 | 0.187 / 0.186 | 0.618 / 0.619 |
| p75 | cull | 0.727 / 0.728 | 0.172 / 0.173 | 0.555 / 0.555 |
| max | count | 0.881 / 0.883 | 0.129 / 0.128 | 0.752 / 0.755 |
| max | cull | 0.725 / 0.732 | 0.106 / 0.106 | 0.619 / 0.626 |

Noise ~0.005 ms. Saved (draw + less pass-3 work): **p75 0.078 ms, max
0.155 ms**, about 2.5 µs per 1000 hidden blades (they are mostly far,
2-segment blades). At the median pose that is ~0.015 ms, at the spawn (the
budget pose) nothing. Hilly views are the expensive ones (0.80–0.88 ms
against ~0.68 at the spawn), and culling brings them back to ~0.73.

## Image diff

`p75-count.png` vs `p75-cull.png` and `max-count.png` vs `max-cull.png`
(local only): 0 pixels differ (AE 0). Probe off vs `main` at the spawn:
0 pixels differ. No shader errors. Unit tests: 88 passed.
