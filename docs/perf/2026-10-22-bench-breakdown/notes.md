# Bench breakdown (`--bench-breakdown`)

The bench split the grass by feature (shadows, canopy shadow, wind, tufts,
occlusion, near fade, sun shafts, compute), but drawing the blades stayed
one number. `--bench-breakdown` adds nine steps after the sun shafts:

| step | what it switches |
|---|---|
| half render scale | `Scaling3DScale` × 0.5 (a quarter of the pixels) |
| half render scale without grass | the same, grass hidden: the grass at half scale is the difference |
| blade shading (unshaded blades) | blade shader variant `BENCH_UNSHADED`: `render_mode unshaded`, colour only. Keeps geometry, depth prepass, raster (Godot cannot draw only the prepass) |
| blade anisotropy | `BENCH_NO_ANISOTROPY`: no `ANISOTROPY` write |
| blade transmission | `BENCH_NO_TRANSMISSION`: no `grass_transmission` in `GRASS_LIGHT` |
| blade fuzz and rim | `BENCH_NO_FUZZ`: no `grass_fuzz` emission, no `RIM` |
| blade glints | `BENCH_NO_GLINTS`: no `glint_blade` in `vertex()`, glint 0 in `light()` |
| flowers | flowers node hidden |
| terrain shading (unshaded terrain) | terrain variant `BENCH_UNSHADED`, flat colour. The terrain stays drawn: hiding it would change what the occlusion culling hides |

The defines are prepended through `ShaderVariants` (as the near fade
coverage variant). They only guard code, so the game's shaders are
unchanged.

## Setup

Apple M5 (Apple9), Metal, `tools/metal_bench.sh 5 --bench-breakdown`
(Instruments, GPU busy medians; 19 steps), 1600x900 window, project
antialiasing (MSAA 4x), AC power, thermal state nominal throughout. Two
runs. No SHADER ERROR lines in either.

## Results (ms, run 1 / run 2)

| | run 1 | run 2 |
|---|---|---|
| frame with grass (first → last step) | 11.593 → 11.633 | 11.608 → 11.933 |
| frame without grass | 6.549 | 6.365 |
| **grass** | **5.064** | **5.405** |
| grass at half render scale | 0.618 (12 %) | 0.625 (12 %) |
| blade shading (unshaded blades) | 4.858 | 4.901 |
| blade anisotropy | 1.149 | 1.235 |
| blade transmission | 0.913 | 0.939 |
| blade fuzz and rim | 1.031 | 0.973 |
| blade glints | 0.189 | 0.815 |
| flowers | 0.799 | 2.453 |
| terrain shading | 0.220 | 0.216 |
| (existing) grass shadows | 0.829 | 0.295 |
| (existing) canopy shadow | 1.886 | 1.115 |
| (existing) tufts | 1.715 | 1.633 |
| (existing) sun shafts | 0.880 | 0.989 |

Noise: much larger than the ~0.2 ms per feature in `CLAUDE.md`. In run 2
the baseline drifted 0.33 ms over the 19 steps, and some steps disagree
across runs by 0.5–1.7 ms (glints, flowers, grass shadows, canopy
shadow). Agreeing within ~0.1 ms: half scale, unshaded blades,
anisotropy, transmission, fuzz and rim, terrain, tufts. Repeat runs
before acting on the unstable ones.

## What it says (M5)

- **The blade lighting is the grass cost.** Unshaded blades save
  4.86–4.90 ms of the 5.1–5.4 ms. Geometry, prepass and raster together
  are ~0.2–0.5 ms.
- **It goes with the pixels.** At half render scale the grass costs 12 %
  of the full, below the 25 % that pure pixel cost would give. That is not
  linear, so the bench prints the ratio, not a per-pixel/per-blade split
  (the linear split came out negative). Likely 4x MSAA and the tile memory
  at full size.
- **Shading terms:** anisotropy ~1.2, fuzz and rim ~1.0, transmission
  ~0.93, glints 0.2–0.8. Together ~3.3–3.9 of the ~4.9 ms lighting; the
  rest is Godot's own lighting (diffuse, specular, shadow lookups, canopy
  light).
- **Terrain pixel shader: 0.22 ms.** The to-do item that splits it into
  near and far halves can win at most part of that.

On the RX 6800 the anisotropy cost 0.085 ms of a 0.55 ms grass
(`docs/todo.md`); the M5's share is far larger, so check there before
deciding anything for both GPUs.

## Image

`spawn-before.png` (HEAD) and `spawn-after.png` (with the breakdown and
defines): byte-identical files (`cmp`), so the default shaders are
unchanged.
