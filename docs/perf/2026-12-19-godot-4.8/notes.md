# Godot 4.7.2 → 4.8

Engine upgrade, 2026-12-19: Godot 4.8-stable (mono, Linux), `Godot.NET.Sdk`
4.8.0, `config/features` 4.8. Not a performance change, but an engine
upgrade can change both cost and image, so it is measured like one.

## What changed in the project

- `GrassField.csproj`: SDK 4.7.2 → 4.8.0. Builds with no warnings; the C#
  API we use is unchanged.
- `project.godot`: the version tag, as the 4.8 editor writes it. A headless
  4.8 editor run reimported nothing: 4.8 keeps the 4.7 import files as they
  are.
- `scripts/GrassGpuField.cs`, `FreeMultiMesh`: the 4.7.2 workaround that
  freed a MultiMesh's indirect command buffer by hand is gone. 4.8 frees it
  itself (`MeshStorage::multimesh_allocate_data` now frees `command_buffer`,
  and `_multimesh_free` goes through it), so the manual free failed 172
  times per test run ("Attempted to free invalid ID").
- `README.md`: 4.8.

Checked and unchanged:
- `shaders/canopy_light.gdshaderinc` copies Godot's `light_compute`.
  Between 4.7.2 and 4.8 that function changed only for area lights
  (`area_diffuse`/`area_specular` became `vec3`), which the meadow doesn't
  use.
- SunshineClouds2's camera block uses public API only (our patch), so it
  doesn't depend on Godot's private SceneData layout.

## Bench

`--bench=5`, full, RX 6800 (RADV NAVI21), 1600x900 window, GPU median ms,
two runs per engine on the same commit (4.7.2 with the 4.7.2 SDK, 4.8 with
this branch).

| | 4.7.2 run 1 | 4.7.2 run 2 | 4.8 run 1 | 4.8 run 2 |
|---|---|---|---|---|
| frame with grass | 1.800 | 1.799 | 1.807 | 1.807 |
| frame without grass | 1.295 | 1.295 | 1.310 | 1.310 |
| **grass** | **0.505** | **0.504** | **0.497** | **0.497** |
| grass compute (part of it) | 0.084 | 0.083 | 0.083 | 0.083 |
| canopy shadow | 0.001 | 0.000 | 0.002 | 0.003 |
| wind simulation | 0.009 | 0.009 | 0.011 | 0.012 |
| near fade as MSAA coverage | 0.006 | 0.006 | 0.006 | 0.009 |
| tufts | −0.014 | −0.013 | −0.016 | −0.011 |
| occlusion culling | −0.047 | −0.046 | −0.049 | −0.047 |
| sun shafts | 0.094 | 0.093 | 0.092 | 0.093 |

Noise between runs: 0.001 ms on the frame and on the grass. Within a 4.8
run, "with grass" at the start and end of the bench differs by 0.006 ms
(4.7.2: 0.002 ms).

- The rest of the scene costs 0.015 ms more on 4.8 (frame without grass).
- The grass costs 0.008 ms less (0.505 → 0.497).
- The whole frame is 0.008 ms slower (1.800 → 1.807).
- Budget 0.55 ms: OK. 10 % above 0.497 is 0.547, so it stays at 0.55.

## Images

`before.png` (4.7.2) and `after.png` (4.8), default view, photo clouds:

- 100 426 of 1 440 000 pixels differ, by at most 2/255 per channel; 19
  pixels by more than 1/255.
- All of them are in the lit ground and grass (rows 388–899), scattered
  single-step noise, denser towards the horizon. The sky is identical and
  no blade moved.
- Rounding from slightly different shader code, not a visible change.

`volumetric-before.png` / `volumetric-after.png` (`--clouds=volumetric`):

- 305 668 pixels differ, at most 18/255; 432 by more than 5/255, all in
  the clouds near the horizon (rows 281–423), as faint speckles.
- Two 4.8 runs match pixel for pixel, so the difference comes from the
  engine, not the clouds' frame blending.
- Likely the longest rays (300 steps) building up rounding from differently
  compiled compute code (inferred, not traced). No visible change.
- Both engines report SunshineClouds2's GPU resources as leaked at exit
  (known, `docs/volumetric-clouds.md`); 4.8 lists fewer of them.

## Tests

- Unit tests on 4.8: 118 passed, 0 failed; no errors after the
  `FreeMultiMesh` fix.
- Smoke test: for the user to run (all steps, engine upgrade).
