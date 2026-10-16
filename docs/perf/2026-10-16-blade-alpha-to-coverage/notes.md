# Near-boost fade as alpha-to-coverage instead of a dither

The blades only the near density boost adds (5–10 m) faded out with a
screen-space dither (interleaved gradient noise, `discard`). This tries
alpha-to-coverage: `ALPHA = v_dither_keep` with `render_mode alpha_to_coverage`,
so with MSAA (4× by default) a pixel gets 0–4 samples instead of on or off.

## The catch: Godot puts A2C materials in the alpha pass

From the 4.5 renderer source (`scene_shader_forward_clustered.h`,
`uses_alpha_pass()`): a material that writes `ALPHA` without an alpha scissor,
or uses `ALPHA_ANTIALIASING_EDGE`, renders in the transparent pass. With a
scissor and no edge, the shader forces alpha to 1, so A2C has no effect. The
edge AA (`compute_alpha_antialiasing_edge`) divides by `fwidth(alpha)`. That is
0 for a flat per-blade alpha, so it turns back into on or off. So all
700k blades move into the alpha pass, not only the dithered ones:

- **A** `alpha_to_coverage`: no depth prepass, **no grass shadows**
  (`casts_shadows()` is false for alpha materials).
- **B** `alpha_to_coverage, depth_prepass_alpha`: the prepass and shadows come
  back. This is the coverage variant behind key 7 (below).

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, default detail, RX 6800 (RADV), 1600×900.

| | grass | frame with grass | frame without grass | grass shadows |
| --- | --- | --- | --- | --- |
| before (IGN dither + `discard`) | 1.234 / 1.235 ms | 2.430 / 2.434 ms | 1.196 / 1.199 ms | 0.008 ms |
| A: A2C only | 2.936 / 2.952 ms | 4.136 / 4.153 ms | 1.200 / 1.201 ms | -0.021 ms (none) |
| **B: A2C + depth_prepass_alpha** | 1.309 / 1.309 ms | 2.505 / 2.510 ms | 1.195 / 1.201 ms | 0.017 / 0.015 ms |

Noise ~0.01 ms. No shader errors. B costs **+0.075 ms** of grass (+6 %),
within the 1.36 ms budget. A runs over budget (exit 1).

## Image diff

Against `a2c-before.png` (both at the default spawn):

- B (`a2c-after.png`): 17 % of pixels differ, mean 0.44/255
  (`a2c-diff.jpg`, amplified). Most of it is in the 5–10 m band (rows
  400–500: mean 3.1/255), where the checker turns into softer coverage
  (`a2c-band-crop.jpg`, top before, bottom after). There is a faint change
  at the horizon too (mean 0.5/255) where nothing is dithered. Probable cause,
  not verified: alpha-pass surfaces skip the normal/roughness buffer that the
  screen-space roughness limiter reads.
- A (`a2c-noprepass-after.png`): 46 % differ, mean 9.5/255. The grass
  shadows are gone.

`--detail=Performance` (MSAA off): mean diff 0.19/255. A2C does nothing
without MSAA, so the boost-only blades would draw solid instead of fading.
This screenshot shows no visible change, probably because that preset has
little near boost. Not checked further.

## Open

- Judge it in motion: the coverage pattern is fixed per alpha level, so
  overlapping blades with the same alpha cover the same samples, as the IGN
  dither does.
- With MSAA off, the fade would need the IGN discard again (a second material
  or a shader variant).

## Toggle: two shader variants (key 7)

At first a uniform switched between the two modes in one shader. That kept
both in the alpha pass, so the dither lost its speed. Now the mode is
a compile-time define: `grass.gdshader` wraps the render mode and the fade
code in `#ifdef NEAR_FADE_COVERAGE`. Without the define it is the original
opaque dither shader. `GrassField.NearFadeCoverage` builds a second `Shader`
from the same code with `#define NEAR_FADE_COVERAGE` prepended and swaps the
material's shader (the material keeps its parameters). One source, two
pipelines. Key 7, settings menu → Debug, `-- --fade-dither` to start with the dither.
**Default: MSAA coverage** (AppCommands sets it at start).
`GrassBench.GrassBudgetMs` 1.36 → 1.43 ms (about 10 % above 1.30 ms).

The bench has a new step, "the other near fade mode".

| | grass | near fade as coverage, over the dither |
| --- | --- | --- |
| original (before this work) | 1.234 / 1.235 ms | |
| dither | 1.235 / 1.237 ms | +0.069 / +0.069 ms |
| coverage | 1.299 ms | +0.058 ms |

No shader errors. 76 unit tests pass; the `menu` smoke step passes.

Image diff (above the key hint, which changed):

- dither against the original `a2c-before.png`: 0.013 % of pixels, max 0.93/255.
  Two dither runs differ by 0.015 % of pixels between themselves: noise, so the
  dither variant renders like the original.
- coverage against `a2c-after.png` (B): 0 pixels.
- dither against coverage: 19 % of pixels, the alpha pass's side effects plus
  the 5–10 m band.

## Without MSAA: the dither

Without MSAA there are no samples to drop, so coverage drew the boost-only
blades solid. `AppCommands.NearFadeCoverage` (key 7, menu) now only sets the
preference. The grass uses coverage while the viewport has MSAA and the
dither otherwise. It watches `Msaa3D` every frame, so a preset (Performance
turns MSAA off) or anything else that changes it switches the mode.

- `--detail=Performance` default against `--detail=Performance --fade-dither`:
  0.016 % of pixels (two identical runs: 0.014 %), so the dither is used. Against
  the coverage variant without MSAA (`perf_after`, earlier): 13 %.
- Default detail: unchanged (0 pixels against the A2C default); bench grass
  1.299 ms, coverage +0.060 ms.
- 77 unit tests and the `menu` and `detail` smoke steps pass.
