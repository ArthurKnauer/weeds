# E1: the fuzz's sky colours in linear once

Experiment E1 of `docs/grass-shading-cost.md`.

## Change

`sky_common.gdshaderinc` converted the three sky colours (global shader
parameters, authored in sRGB) to linear on every call: `sky_gradient` and
`sky_horizon` did it three times, a `pow(vec3, 2.4)` each, so 9 scalar
`pow`s per call. `grass_fuzz` calls them once per blade fragment (and,
under 4x MSAA, about three times per grass pixel:
`docs/perf/2026-10-22-shading-redundancy`), and the terrain's far-ground
fuzz once per ground pixel.

Now `ShaderGlobals` keeps a linear copy of each: setting, resetting or
publishing `sky_zenith_color` (and the horizon and sunset colours) also
publishes `sky_zenith_linear` (etc.), converted with Godot's
`Color.SrgbToLinear` (the same formula). Every path that changes the sky
colours (lighting presets, the tuning panel, scene resets) already goes
through `ShaderGlobals`, so the sRGB values stay the one source. project.godot
declares the linear copies with the converted values for the editor; a unit
test checks they match and that the copies follow sets and resets. The sky
shader reads the same functions, so it uses the copies too.

## Image

`<view>-before.png` / `<view>-after.png` (1600x900, local only), diffed per
pixel (max channel difference):

| view | differing pixels | max |
|---|---|---|
| spawn, facing the sun (`sun-*`) | 36 of 1 440 000 | 1 of 255 |
| `--yaw=180 --pitch=-8`, sun behind (`away-*`) | 57 of 1 440 000 | 1 of 255 |

Rounding: the conversion now runs in single precision on the CPU instead of
the GPU's `pow`. Nothing visible.

## Bench

`tools/metal_bench.sh 5 --bench-breakdown`, M5, default spawn, nominal
thermal state throughout. Before: the two 4x runs of E0 (same code but for
the shader change). After: two runs with three minutes of cool-down before
each.

| run | with grass (before / after) | grass | fuzz and rim | anisotropy | transmission | unshaded blades |
|---|---|---|---|---|---|---|
| before 1 | 11.59 (11.56 / 11.63) | 5.14 | 0.96 | 1.14 | 0.86 | 4.88 |
| before 2 | 11.37 (10.68 / 12.06) | 5.03 | 0.38 | 0.87 | 0.35 | 4.60 |
| after 1 | 11.79 (11.59 / 12.00) | 5.34 | 0.49 | 1.33 | 1.07 | 5.01 |
| after 2 | 11.22 (10.40 / 12.04) | 4.77 | 0.56 | 0.78 | 0.38 | 4.47 |

Grass: 5.09 ms before, 5.06 ms after (means). No shader errors.

**Within the noise.** The grass total moves by 0.03 ms between means whose
runs spread 0.1–0.6 ms. The fuzz-and-rim step reads lower after (0.49–0.56
vs 0.38–0.96), but the other terms swing as much between runs of the same
code. The budget stays at 5.7 ms.

Kept anyway: identical look, strictly less work per pixel (9 `pow`s, three
`step`s and three `mix`es per fuzz call), and the terrain gains the same.

## Bench noise found on the way

The with-grass frame at the start of a run is bimodal, 10.4–10.7 ms or
~11.6 ms, while the one at the end is ~12.0 ms in five runs of six, and in
nominal thermal state too. That is likely the GPU's clock state (Apple GPUs
pick their frequency from the load), not heat. Every term is the baseline
(the mean of the two) minus a frame from the middle of the run, so a run
that drifts by 1.5 ms moves each term by up to ~0.75 ms. Until the bench
handles it, use runs with before ≈ after, or compare runs of the same
drift. See the to-do list.
