# SunshineClouds3: skip the detail noise in cloud cores (Tailfin), 2026-12-21 — not taken

RX 6800, Linux, Vulkan, Godot 4.8, 1600x900, from 743e16f (after the adaptive step).

## What was tried

After Tailfin's `cloud-scattering.ts:137` (fine octaves only near the contour):
in `sample_layer_density()` the detail fetch got `&& shape < CORE_DETAIL_SHAPE`
(shape: 0 at the surface, 1 deep in a puff). The function serves the view and
the sun-march samples alike, so both were covered.

## Bench (`--bench=5 --bench-quick --clouds=on`, frame without grass, ms, two runs)

| variant | ms | stills, px differing exact / >1 % (default, horizon, backlit) |
|---|---|---|
| before | 2.970 / 2.967 | – |
| CORE_DETAIL_SHAPE 0.85 | 2.976 / 2.979 | ~0 / 0 |
| CORE_DETAIL_SHAPE 0.7 | 2.963 / 2.967 | 3 / 9 / 4, 0 |
| CORE_DETAIL_SHAPE 0.5 | 2.963 / 2.967 | 54 / 46 / 56, 0 |
| no detail at all (bound) | 2.767 / 2.773 | – |

Clouds off: 1.095 ms, grass 0.462 (budget OK). Noise ~0.005 ms. No shader errors.

## Verdict

No measurable gain (<= 0.005 ms, within noise) at any threshold. The detail
fetch costs 0.20 ms in total, but nearly all of it is at the edges: the
adaptive step (`../2026-12-21-clouds3-adaptive-step/`) already makes core
samples few, and `detail_power` 1 had scaled them to almost nothing.
Not taken; code unchanged, so no motion-noise run. `<pose>-s<threshold>.png`
are the variant stills (local only).
