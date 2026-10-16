# GPU-driven blades: culled and worked out once per blade: kept

Godot has no per-blade stage, so every vertex of a blade (11 near, 5 far)
repeated the blade's whole setup (scatter, terrain, tufts, palette, wind),
in the depth prepass and the main pass alike, and thinned or off-screen
blades still ran the vertex shader before collapsing. Now a compute shader
does that work once per blade and per frame, and draws only the survivors
(estimate before: `docs/perf/2026-10-16-per-blade-work-estimate`).

## What changed

- **One copy of the maths.** The per-blade work moved out of
  `grass.gdshader` into `shaders/grass_blade.gdshaderinc` (`grass_blade`,
  `grass_blade_lod`, the instance layout `grass_blade_pack`/`unpack`).
  `GdShaderGlsl.cs` turns the Godot includes into GLSL for the compute
  shader: it inlines them and moves their `uniform`/`global uniform`
  declarations into a std140 block and samplers, filled each frame from the
  material and the globals (`ShaderUniformValues.cs`). The refactor alone
  was pixel-identical. `field_tilt`, the root fade and `grass_far_root`
  moved from `grass_shading` to `grass_common` (the compute needs them).
- **Compute** (`shaders/grass_cull.glsl.gdshaderinc`, `GrassGpuField.cs`),
  three passes over the blades each chunk's LOD submits, in batches of 256:
  count (LOD thinning, frustum, shadow class), offsets (scan, indirect draw
  counts), write (survivors packed to the first lanes of each batch work
  out `grass_blade` and write 5 vec4 per blade into an indirect MultiMesh).
  The order is fixed (chunks near to far, blades in layout order), so runs
  are deterministic.
- **Four draws** instead of a MultiMeshInstance3D per chunk: near blades
  (5 segments) and far blades (2 segments), each with and without shadow
  casting. The segment count now follows each blade's own distance
  (`FarBladeDistance`), not its chunk's LOD level, and shadow passes draw
  only the casters. Blades outside the view whose shadow can reach it stay.
- **The vertex shader** (`GPU_DRIVEN` variant) unpacks the instance and does
  only what depends on the vertex or camera: view thickening, taper, the
  bent point, normals.
- `GrassField.GpuDriven` (default on, `--gpu-grass=off`) switches back to
  per-chunk drawing; the flower cards always draw per chunk.
- **Measurement:** the viewport's measured GPU time does not include
  compute dispatched before it renders. The field brackets its passes with
  GPU timestamps and the perf panel/bench add that span. Without this the
  first run read 0.545 ms (compute missing).

## Bench

`--bench=5`, RX 6800 (RADV), project antialiasing (MSAA 2x, near fade as
coverage), GPU medians, two runs each. Noise ~0.01 ms; one `without grass`
step read 1.366 instead of ~1.41 (seen before too).

| | grass (ms) | of which compute | frame with grass (ms) | frame without (ms) |
|---|---|---|---|---|
| before, per chunk (47ae55a) | 1.288, 1.296 | - | 2.697, 2.703 | 1.409, 1.407 |
| first GPU version (workgroup per chunk) | 0.919, 0.919 | 0.388 | 2.328, 2.329 | 1.409, 1.410 |
| **after** (workgroup per batch) | **0.635, 0.639** | **0.072** | 2.049, 2.050 | 1.414, 1.411 |

**−0.65 ms (−51 %) of grass time**, compute included. The bench's new
step draws per chunk within the same run: frame 2.710 / 2.712 ms, so
GPU-driven saves 0.66 ms of the frame. Budget lowered 1.43 → 0.70 ms.

- Blades drawn: 144,618 of the 706,632 submitted (20 %): the rest are
  thinned out or out of view.
- With a workgroup per chunk, the write pass took 0.325 ms: the full near
  chunks were 25 batches in a row on one workgroup. A workgroup per batch
  and survivors packed to the first lanes: 0.072 ms for all three passes.
  Running the passes twice per frame doubles the span (0.140), so the
  timestamps catch them.
- Feature costs moved: blade sway −0.009 (was +0.03), the wind simulation
  −0.001 (was +0.02 to 0.04), near fade as coverage −0.012 over the dither
  (was +0.07): all three were vertex work. Tufts off now costs 0.061
  instead of saving 0.04: their lookup is nearly free once per blade, and
  the frame differs only in how the blades stand.
- Scene (perf panel, still view): 693 → 201 draws, render submit CPU
  0.22 → 0.13 ms, grass submit (uniform block, chunk culling) 0.14 ms CPU,
  managed garbage 1.0 → 0.5 KB/frame (1.8 while the perf panel reads
  timestamp names), VRAM +37 MB. The instance buffers grow to what the views
  so far needed (80 bytes per blade: 228k near, 295k far), all of the field
  only when it is all in view.
- Not applied: `LodStep` 0.7 submits 3 % fewer blades, compute unchanged
  (0.072), grass 0.640 / 0.646, and reorders a few draws (38 px differ).

## Images

`before.png` (per chunk) and `after.png` at the default spawn, local only
(gitignored). Two GPU-driven runs match pixel for pixel.

Diff: 50,436 of 2,073,600 px (2.43 %), 1,566 above 32/255, max 172.

- **~46,800 px in the 25-40 m band** (`far-band-before.png`,
  `far-band-after.png`, `far-band-diff.png`, ×8): intended. Every blade past
  `FarBladeDistance` has 2 segments; before, only blades in chunks whose LOD
  level started past it did, so most of that band kept 5.
- **The rest is rounding.** With 5 segments everywhere in both builds,
  6,663 px differ (0.3 %), as thin lines along blade edges: the compute
  places the roots with float rounding a little different from Godot's
  matrix multiply. A few near-boost blades sit at a coverage step and flip
  whole (strips, mean 17/255). Seven more camera poses (yaw 0/90/180/270
  looking down, up, straight down, dither mode) differ by 0.04-0.6 %, the same kinds.
- **Shadow casters** (the scene's blades cast none; tested with
  `ShadowCastingDistance` 20 at four poses looking down, sun low behind one
  of them): 0.5-0.9 % differ, as speckle in the soft-shadow filtering. No
  shadow is missing.

Tests: unit tests for the translator, std140 block, shader variants and
frustum maths; every pass compiles from the real includes; the main
scene's field draws within its buffers and switches to per chunk and back.
Smoke steps origin, teleports, blur, menu, tuning and lighting pass.
