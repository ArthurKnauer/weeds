# SunshineClouds3: fixed overhead, fixes (2026-12-20)

RX 6800 (RADV), Godot 4.8, 1600x900 window, from HEAD 05b9d61 (Tailfin steps
1–3). Profile and ranked fixes: `../2026-12-20-clouds3-fixed-overhead/notes.md`.
"No layer" = `--clouds=volumetric3 --volumetric3=layer.enabled=false,cloud_shadows=false`.
`--bench=5 --bench-quick`, frame without grass, GPU median ms. All runs exit 0
(grass in budget), no shader errors.

## Kept

1. **Resolve far pass** (`Compute/SunshineClouds3Resolve.glsl`, `SunshineClouds3.gd`):
   with MSAA the far-surface reconstruction of silhouette pixels moves into a
   second dispatch (specialization constant `FAR_PASS`; groups without a
   silhouette pixel return before the tile load), and the main pass writes the
   identity (a = 1, b = 0) without `composite_affine()` where there's no cloud,
   no shadow and no atmosphere.
4. **Skip when idle** (`SunshineClouds3.gd`): no layer, no cloud shadows, no
   atmosphere, no reflections (and no pending density queries): no pass runs,
   the viewport's history is dropped.

## Dropped (no measurable saving)

2. **MSAA depth read once**: sample count as a specialization constant
   (`MSAA_SAMPLES`), loops unrolled, the four depths kept in an array instead of
   loaded twice. No layer 1.824 → 1.823, default 3.306 → 3.304.
3. **Composite only where needed**: (a) discard where the resolve's result is
   the identity: 1.827 (no change). (b) per-pixel shading with `gl_SampleMask`
   per surface: Godot rejects the pipeline ("Mismatch fragment shader output
   mask (2147483649) and framebuffer color output mask (1)": its reflection
   counts the builtin as a colour output). (c) per-pixel draws for pixels
   without far samples plus per-sample draws for the rest: 1.928 (+0.10).
   (d) experiment, wrong image: the per-pixel draws alone, no per-sample ones:
   1.825, the same as today's per-sample draws. So the composite's cost is not
   its shading rate (likely the MSAA render pass itself); nothing to gain here
   without removing the pass.
5. Raymarch pass 2 into the resolve (optional): not tried.

## Bench

| setup | before (two runs) | after fix 1 | after fixes 1 + 4 (final) | saving |
|---|---|---|---|---|
| `--clouds=none` | 1.095 / 1.095 | | 1.096 / 1.097 | |
| no layer, 4x MSAA | 2.028 / 2.024 | 1.820 / 1.827 | **1.099 / 1.099 / 1.098** | −0.93 (over none 0.93 → 0.00) |
| default, 4x MSAA | 3.510 / 3.510 | 3.299 / 3.313 | **3.312 / 3.310** | −0.20 (over none 2.42 → 2.21) |
| `--clouds=none`, MSAA off | 0.947 | | 0.951 | |
| no layer, MSAA off | 1.421 / 1.421 | 1.417 | 0.950 | −0.47 (over none 0.47 → 0.00) |
| default, MSAA off | 2.823 | | 2.829 | (+0.006, noise; path unchanged) |

Noise ≤ 0.007 ms within a setup, ~0.015 between sessions for the default.

## Image diff (`magick compare -metric AE`, before vs after)

| view | AE |
|---|---|
| evening (default spawn, 4x MSAA) | 0 |
| dusk `--sun=19.75,6,52` | 0 |
| noon `--sun=13,6,52 --lighting=Morning` | 0 |
| no layer | 0 |
| evening, `--msaa=off` | 86 channel values off by 1/255 |
| dusk, `--msaa=off` | the same, by 1/255 |

The MSAA-off differences are run-to-run noise: two screenshots of the same
build without MSAA differ the same way (1/255, ~90 values). The non-MSAA path
is unchanged code. With MSAA every view is pixel-identical.

`evening-after.jpg`: the view (identical before and after).
