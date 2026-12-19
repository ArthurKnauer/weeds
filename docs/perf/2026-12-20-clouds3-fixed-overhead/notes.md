# SunshineClouds3: where the fixed overhead goes (profile, no code change)

2026-12-20, RX 6800 (RADV, Mesa RGP captures), Godot 4.8, 1600x900 window,
project AA (4x MSAA), HEAD 1780812 (step 1, distance LOD). The to-do:
`docs/sky-todo.md` → "SunshineClouds3: improvements from Tailfin".

"No layer" = `--clouds=volumetric3 --volumetric3=layer.enabled=false,cloud_shadows=false`.

## Bench (`--bench=5 --bench-quick`, frame without grass, GPU median ms)

| setup | 4x MSAA (two runs) | over none | MSAA off | over none |
|---|---|---|---|---|
| `--clouds=none` | 1.091 / 1.088 | | 0.949 / 0.949 | |
| no layer | 2.016 / 2.018 | **0.93** | 1.424 / 1.424 | **0.48** |
| `--clouds=volumetric3` (default) | 3.428 / 3.434 | **2.34** | 2.726 (one run) | 1.78 |

Noise ≤ 0.006 ms. Half the fixed cost (0.45 ms) is the MSAA handling.

## Per pass (RGP, one frame, work duration in ms)

Captures: `MESA_VK_TRACE=rgp MESA_VK_TRACE_FRAME=600`, read with
`tools/rgp_read.py events` / `event`. Thread tracing inflates them: the pass
sums are ~10–15 % above the bench differences. Captures kept out of git.

| pass | resolution | no layer | default | VGPR (occupancy) |
|---|---|---|---|---|
| shadow map (keyed, 512²) | 512² | – | 0.015 | |
| raymarch, interlace pass 1 (traced texels) | half, half the texels | 0.009 | **1.512** | 40 no layer / 80 (6/16) |
| raymarch, interlace pass 2 (reprojected rest) | half, half the texels | **0.206** | 0.192 | 40 (12/16) / 80 (6/16) |
| resolve, MSAA version | full | **0.600** | **0.631** | **256 (2/16)** |
| MSAA composite (2 full-screen draws, per sample) | full ×4 samples | 0.108 | 0.167 | |
| barrier after the composite | | 0.006 | 0.009 | |
| transparent pass after the clouds, slower by | | +0.117 | +0.199 | |
| sum | | 1.05 | 2.74 | |

Without MSAA (no layer): raymarch pass 2 0.159, resolve (non-MSAA version,
96 VGPRs, 5/16) 0.299, no composite, transparent pass +0.084.

## Why

- **Resolve (0.60 ms, fixed).** Runs every pixel through the whole path
  with no clouds: a 3×3 reconstruction from LDS, history reprojection (up
  to two candidates × `sample_history`, 8 fetches each) and `composite()`
  twice (`composite_affine`). Its MSAA version has no early-out (the
  non-MSAA one returns where there is no cloud and no shadow), and the
  far-surface branch (a second `reconstruct` + `composite_affine`, only for
  silhouette pixels) is compiled into the same shader: 256 VGPRs, 2 waves
  per SIMD, against 96 VGPRs and half the time without MSAA. 49 % VALU,
  23 % waiting on memory; the costliest waits are the MSAA depth loops.
- **MSAA depth loops.** `msaa_nearest_depth` and `msaa_far_samples`
  (`SunshineClouds3Common.glslinc`) loop to `textureSamples()`, a runtime
  value, so each sample's load waits on its own (`s_waitcnt vmcnt(0)` per
  iteration), and `msaa_far_samples` loads all four twice. These waits are
  31 % of raymarch pass 2 and ~14 % of the resolve. The resolve also reads
  them for its 36-texel LDS tile per group (`scene_distance(traced)`).
- **Raymarch pass 2 (0.16–0.21 ms, fixed).** The reprojected texels: a
  chain of dependent fetches (depth → history → two refinement rounds of
  `sample_history` → `history_b`); 79 % of its time is waiting on memory.
  The resolve reprojects the same history again per pixel.
- **MSAA composite (0.11–0.17 ms).** Two full-screen draws, both forced to
  per-sample shading by `gl_SampleID`, over every pixel, also where the
  resolve's result is the identity.
- **Transparent pass slower (+0.12 / +0.20 ms with MSAA, +0.08 without).**
  Mostly 42 instanced draws (432 indices) after the clouds. Not pinned
  down: likely the per-sample composite writes expanding the MSAA colour
  compression (the MSAA-only part) plus cache eviction. RGP work durations
  overlap, so this is an upper bound.
- Not the cause: curl noise (a baked texture, built only by an editor button), uniform sets
  (cached, rebuilt only on change), texture clears (only on creation or a
  shadow key switch), the shadow map (0.015 ms, every 12th frame keyed),
  skybox and reflection (off in our setup), barriers (< 0.01 ms).

## Fixes, ranked (expected saving, file)

1. **Resolve: far surface out of the main shader** (a second dispatch over
   silhouette pixels only, or a pass that exits where `far_samples == 0`),
   to get the MSAA version near the non-MSAA 96 VGPRs. ~0.2–0.3 ms, at any
   cloud cover. `Compute/SunshineClouds3Resolve.glsl`, `SunshineClouds3.gd`
   (overlaps step 2: same file).
2. **MSAA depth once:** a constant sample count (specialization constant)
   so the four loads go out together, the four depths kept in registers;
   better a small pre-pass writing nearest / farthest depth and the far
   mask per pixel for the raymarch and the resolve. ~0.1–0.15 ms.
   `Compute/SunshineClouds3Common.glslinc` (included by Raymarch and
   Resolve), `SunshineClouds3.gd` for the pre-pass.
3. **Composite only where needed:** per-pixel shading with `gl_SampleMask`
   (Vulkan has it; the author avoided it for D3D12), the far draw only on
   silhouette pixels, and the resolve marking identity pixels (no cloud, no
   shadow) for the composite to discard. ~0.05–0.1 ms, possibly part of the
   transparent-pass slowdown. `Compute/SunshineClouds3MsaaComposite.glsl`,
   `SunshineClouds3.gd`, the resolve's early-out in `Resolve.glsl`.
4. **Raymarch pass 2 into the resolve** (it already reprojects per pixel),
   or at least gathers instead of 8 `texelFetch` per `sample_history`.
   Up to ~0.15–0.2 ms. `Compute/SunshineClouds3Raymarch.glsl` and
   `Resolve.glsl` (overlaps steps 2–3: after them).
5. **Skip all passes with no layer and no shadows** (`SunshineClouds3.gd`):
   the whole 0.93 ms, but only for clear-sky weather.

For the default setup the march (pass 1, 1.5 ms, 47 % waiting on noise
fetches, 80 VGPRs) stays the largest item: steps 2–4 should watch it.
