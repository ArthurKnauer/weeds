# SunshineClouds3 defaults: full resolution, interlace 8, 400 steps, 3 sun samples (2026-12-21)

Picked by the user in F7: raymarch_resolution 1 (full); no visible difference
between interlace values; no difference above 400 max steps; 3 sun samples
good (4 only slightly better). Interlace 8 chosen as the cheapest.

## Bench

RX 6800, 1600x900, `--bench=5 --bench-quick`, frame without grass (ms), two runs.
Clouds cost = frame − clear sky (`--clouds=none`: 1.101 / 1.094).

| settings | run 1 | run 2 | clouds cost |
|---|---|---|---|
| old default (res 2, interlace 2, 600 steps, 4 samples) | 3.369 | 3.364 | 2.27 |
| res 1, interlace 2, 400 steps, 3 samples | 5.661 | 5.647 | 4.56 |
| res 1, interlace 4, 400, 3 | 4.492 | 4.491 | 3.39 |
| **res 1, interlace 8, 400, 3 (new)** | 3.655 | 3.628 | **2.54** |

Noise ≤ 0.03 ms. New default: +0.27 ms over the old one. The grass bench is
unaffected (clouds off).

## Image

`default-before.png` / `default-after.png`, crops `crop-*.png` (local):
RMSE 0.0104; same cloud shapes, crisper edges and detail at full
resolution. Interlace 8 and its history: the user checked in motion in F7.
