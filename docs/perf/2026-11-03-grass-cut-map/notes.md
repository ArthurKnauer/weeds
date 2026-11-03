# Grass cutting: the cut map lookup

**What changed:** the scythe cuts grass (`scripts/GrassCutting.cs`, `GrassCutMap.cs`,
`GrassClippings.cs`). The grass compute pass (write pass) reads one key per surviving
blade from a 4 MB storage buffer (1024² world cells of 0.25 m, wrapping) and draws a cut
blade as flat-topped stubble (`grass_cut` in grass_cull.glsl.gdshaderinc; the stubble
flag rides in the canopy's sign, grass_blade.gdshaderinc). The avatar is now posed in
first person too (hidden), so its scythe cuts there as well (CPU only).

**Setup:** AMD Radeon RX 6800 (RADV), 1600x900 window, `--fixed-fps 60 --disable-vsync`,
`--bench=5 --bench-quick`, golden hour, first person, nothing cut. Before: the bloom
change's runs on the same build (docs/perf/2026-11-03-anamorphic-bloom). No screenshots
(the user asked for benches only).

| | before | after |
|---|---|---|
| frame with grass | 1.601 / 1.601 | 1.601 / 1.599 |
| frame without grass | 1.097 / 1.097 | 1.097 / 1.097 |
| grass | 0.504 / 0.504 | 0.504 / 0.502 |
| grass compute | 0.084 | 0.086 / 0.085 |

Noise: ~0.002 ms. The lookup costs about 0.002 ms of compute; the grass total is
within the noise. Budget (0.55 ms) OK. Not measured: a field with many cut cells
(stubble draws the same vertices as a full blade, so no change expected).
