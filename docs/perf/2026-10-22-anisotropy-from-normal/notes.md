# E2: the blades' anisotropy without `ANISOTROPY`

Experiment E2 of `docs/grass-shading-cost.md`.

## Change

The blades' strand shine is an anisotropic GGX along the blade, computed by
our own `light()` (`canopy_light`). Until now `fragment()` also set Godot's
`ANISOTROPY`, with `TANGENT`/`BINORMAL` from `vertex()`, and copied the
tangent frame into two varyings for `light()`. Setting `ANISOTROPY` makes
Godot interpolate the tangent and binormal and bend the normal for the
sky (IBL) reflection; with our `light()` the direct term never read it.

Now:

- `grass.gdshader` writes no `TANGENT`, `BINORMAL` or `ANISOTROPY`. The
  amount (`blade_anisotropy`, faded out far away) still goes to `light()`
  in `v_light_anisotropy`, under `#ifndef BENCH_NO_ANISOTROPY` as before.
- `canopy_light` takes the up direction and the flat blade's normal
  instead of `t` and `b`, and builds the frame itself where the anisotropy
  is on: `t` = up projected onto the flat blade (its long axis; the blade's
  side axis is horizontal), `b = cross(t, f)`.
- `grass_shading.gdshaderinc`: `GRASS_LIGHT(sun_through, glint,
  flat_normal)` passes `VIEW_MATRIX[1].xyz` and the flat normal in view
  space. The two `vec4` varyings `v_aniso_tangent_rim` and
  `v_aniso_binormal_f0` became one `vec2 v_light_rim_f0`.
- `grass_cards.gdshader` (anisotropy 0) passes any vector.

A first try projected up onto the shaded `NORMAL` (rounded across the blade
and blended with the field normal). Rounding (0.6) tilts that axis, which
visibly moved the shine (max diff 227/255). The flat normal reproduces the
old frame exactly.

## Image

`<view>-before.png` / `<view>-after.png` (1600x900, local only), diffed per
pixel (max channel difference). Views: `spawn`; `sunbehind`
(`--yaw=180 --pitch=-8`); `lowsun` (`--sun=19.6,6,52 --pitch=-12`).

| view | differing pixels | max | mostly |
|---|---|---|---|
| spawn | 224 544 (15.6 %) | 82 | 90 % by 1/255, darker |
| sunbehind | 248 914 (17.3 %) | 203 | 89 % by 1/255, darker; 5 px over 100 |
| lowsun | 276 778 (19.2 %) | 83 | 89 % by 1/255, darker |

- The broad 1/255 darkening is Godot's anisotropic bent-normal sky
  reflection, now gone (faint at the blades' f0).
- The few large pixels are single white sparkle specks, probably the sun
  disc in the sky radiance caught by the bent normal.
- Faint dots along the shine streaks: the frame is now built per pixel
  from the interpolated flat normal, not from the interpolated tangent.
- At 2x zoom the crops look identical: `lowsun-crop-before.jpg`,
  `lowsun-crop-after.jpg` and `lowsun-crop-diff-x8.jpg` (400x250 at
  700,280, diff amplified 8x).

Spawn screenshots repeat pixel for pixel, before and after.

## Bench

M5, default spawn, 4x MSAA (the project's), nominal thermal state
throughout every run, no shader errors.

### Steps for this change: `tools/metal_bench.sh 5 --bench-steps=unshaded,anisotropy`

Before (the four shaders from `HEAD`) and after (E2) alternated, 45 s
apart. ~1.5 min a run.

| run | with grass (start / end) | without grass | grass | frame with unshaded blades | frame without anisotropy |
|---|---|---|---|---|---|
| before 1 | 11.61 / 9.74 | 6.41 | 4.26 | 6.81 | 10.42 |
| after 1 | 11.40 / 9.63 | 6.38 | 4.14 | 6.71 | 10.40 |
| before 2 | 10.65 / 9.78 | 6.40 | 3.81 | 6.71 | 10.39 |
| after 2 | 11.39 / 9.58 | 6.33 | 4.15 | 6.76 | 10.49 |
| before 3 | 11.59 / 9.85 | 6.57 | 4.15 | 6.78 | 10.40 |
| after 3 | 11.41 / 9.59 | 6.36 | 4.14 | 6.71 | 10.45 |
| **mean before** | 11.28 / 9.79 | 6.46 | 4.07 | 6.77 | 10.40 |
| **mean after** | 11.40 / 9.60 | 6.36 | 4.14 | 6.73 | 10.45 |

- **Grass: no measurable change**, 4.07 → 4.14 ms (after: 4.14–4.15 in
  all three runs; before 3.81–4.26).
- The frames from the middle of the run, steady within ±0.05 ms, don't
  move either: unshaded blades 6.77 → 6.73 (the vertex side, geometry and
  interpolants without the lighting), the isotropic blades 10.40 → 10.45.
  So the two dropped `vec4` interpolants and the tangent outputs cost
  nothing measurable.
- The with-grass frame reads ~0.2 ms lower at both ends of every after run
  (start ~11.40 vs ~11.60, end ~9.60 vs ~9.79). But the frame without the
  grass, which E2 cannot change, also reads 0.05–0.1 ms lower, and the steps
  in between don't follow. At most a ~0.1–0.2 ms gain that this bench
  cannot resolve.
- The baseline drifts the other way from E1's runs: it falls by ~1.8 ms
  within each run, from 11.4–11.6 to 9.6–9.85, below the frame without
  anisotropy (~10.4). The "anisotropy" cost the bench prints (baseline
  minus that frame, −0.17 to 0.33) is meaningless here; compare the
  frames.

The budget stays at 5.7 ms: the grass total didn't drop.

### Earlier runs: `tools/metal_bench.sh 5 --bench-breakdown`

The first E2 session benched the full 20-step breakdown (~6–7 min a run
with Instruments' export). Raw outputs are in that session's notes, not
committed.

| run | with grass (start / end) | grass | unshaded blades | anisotropy (frame without) |
|---|---|---|---|---|
| before 1 | 11.56 / 11.65 | 5.10 | 4.89 | 1.10 (10.51) |
| before 2 | 10.64 / 11.71, drift | 4.79 | 4.42 | 0.68 (10.49) |
| before 3 | 11.57 / 10.06, drift | 4.40 | 4.10 | 0.34 (10.47) |
| before 4 | 11.59 / 12.01, drift | 5.29 | 5.02 | 1.31 (10.49) |
| after 1 | 11.41 / 11.69 | 5.22 | 4.79 | 1.07 (10.48) |
| after 2 | trace lost frames, invalid | | | |
| after 3 | 11.40 / 11.89, drift | 5.04 | 4.85 | 1.14 (10.51) |

Rejected for the comparison: only before 1 and after 1 have baselines that
agree (start and end within 0.3 ms), and one pair resolves nothing; the
other runs drift by 0.4–1.5 ms, which moves the grass and every term by up
to half that. The frames without anisotropy agree with the short runs:
10.47–10.51 before, 10.48–10.51 after. Nothing more was run: from now on a
change benches only its own steps (`CLAUDE.md`, "Bench only what you
change"), for which `--bench-steps` was added.

### RX 6800

Benched later, alternated with the base and E3 in three rounds
(`docs/perf/2026-10-22-strand-shine-per-vertex`, Bench): grass 0.541 →
0.526 ms (−0.015 ms, −3 %, noise ±0.003), the frame with unshaded blades
unchanged (1.478), the frame without anisotropy unchanged (1.828), so the
gain is in the anisotropic lighting. Measurable there, unlike on the M5.

## Decision

Kept. The image is the same but for the faint anisotropic sky reflection
(1/255 over ~16–19 % of the pixels, a few sparkle specks), and it removes
work: two `vec4` interpolants, the tangent outputs and Godot's bent-normal
IBL, for a few ALU ops in `light()` where the anisotropy is on. The gain is
below what the M5 bench resolves.

## Also in this change

- `--bench-steps=<names>` (`GrassBench.StepNames`): only those steps,
  between with and without the grass and with it again.
  `tools/metal_bench.sh` counts the steps from it for the banner and the
  trace's time limit, and `tools/metal_bench.py` finds the steps that ran
  from the bench's lines.
- `tools/metal_bench.sh`: the EXIT trap ends in `|| true`. Under `set -e`
  a failing `kill` (Instruments already stopped) ended the trap before its
  `rm`, leaving ~1.8 GB of trace in `$TMPDIR/metal_bench.*` per run (29 GB
  had piled up).
- `CLAUDE.md`: "Bench only what you change".
