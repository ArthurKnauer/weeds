# SunshineClouds3: the light grid behind a define, and a long sun path from it, 2026-12-22

RX 6800, Linux, Vulkan, Godot 4.8, 1600x900, from 5a2c0e4. Follows
`docs/perf/2026-12-21-clouds3-light-grid/`; sky-todo section 3, "Clouds: next steps", items 2 and 1.
Every bench is `--bench=5 --bench-quick --clouds=on`, frame without grass, GPU median ms, two runs.

## 1. The grid behind a shader define

The view's grid code was a runtime branch in the light loop. It is now behind `LIGHT_GRID`, in two raymarch
versions of their own, compiled with the bake the first time `light_cache` is on. Off, nothing of the grid
is left: no binding, no stand-in texture.

| | run 1 | run 2 |
|---|---|---|
| grid off, before (runtime branch) | 3.253 | 3.253 |
| **grid off, after** | 3.239 | 3.244 |
| grid on (2 km, every frame), before | 3.368 | – |
| grid on (2 km, every frame), after | 3.371 | 3.375 |

- **Off = the unpatched march:** with the grid's code deleted from the source, `raymarch` and
  `raymarch_msaa` compile to the same SPIR-V, byte for byte (SHA-256). So the cost is the same by
  construction; against the branch it saves 0.012 ms (noise 0.005).
- **Images:** `<pose>-define-before.png` / `-after.png`, 0 px different in all five poses (noon, backlit, side,
  2 degree sun into and across the light), with the grid off and with it on.
- **Toggling at runtime** (`light_cache` set on the running effect, frame sequence): on at frame 110 matches a
  run that had it on from the start (0 px over 1 %, at frame 300), and off again at 310 matches a run that never
  had it (17 px over 1 %, MAE 0.003 %: the history still converging).

## 2. The long sun path (`--volumetric3=light_cache=true`, off by default)

Tailfin's idea (a 21 km path through its coarse grid), not its code:

- **Path:** 16 steps, each 1.26x the last, up to 16 km (`light_cache_steps`, `_growth`, `_distance`). Its length is
  `2 km / sin(sun height)`, at least 2 km (`light_grid_path()`): as deep down through the layers as the march goes at
  noon. So a high sun keeps today's look, and the full 16 km are reached below 7 degrees. The view sample keeps its own
  full-detail first step.
- **Grid:** still 256 x 256 x 64 R16F, now 82 km wide (320 m voxels; was 41 km, 160 m). The wider grid is closer to the
  reference below in every low-sun pose, since far clouds are shaded too. Over its outer 7.5 % samples go over to the 2 km
  march by a coin toss per sample, so there is no seam.
- **Amortised:** the bake fills a second texture in 16 frames (`light_cache_update_interval`), with the corner and sun
  fixed at its start, then the two swap. A sun jump over 3 degrees, a teleport or a new cloud seed rebakes at once
  (one frame of ~1.9 ms). Memory 2 x 8.4 MB, none while off.

### Cost (frame without grass, two runs)

| | default pose | noon | side, 5.5° sun | into a 2° sun |
|---|---|---|---|---|
| march, 2 km (default) | 3.239 / 3.245 | 3.060 / 3.071 | 3.169 / 3.162 | 3.167 / 3.174 |
| **long path, over 16 frames** | 3.245 / 3.247 | 3.045 / 3.046 | 3.173 / 3.175 | 3.213 / 3.212 |
| | **+0.004** | **−0.020** | **+0.009** | **+0.042** |
| over 8 frames | 3.353 / 3.352 | 3.145 / – | 3.290 / – | 3.336 / 3.335 |
| every frame | 4.826 / 4.826 | – | – | 4.998 / 5.008 (**+1.83**) |
| lookup alone (baked once) | – | – | – | 3.104 / 3.099 |
| every frame, 12 / 18 steps | – | – | – | 4.53 / 5.25 |
| 17 samples marched per view sample, 16 km | – | – | – | 5.551 / 5.554 |

Noise ≤ 0.011 ms. No shader errors. Grass 0.50–0.51 ms in the default pose, within the budget (0.52); in the low-sun
and noon poses it is 0.54–0.62 with the grid off as well (the budget is set for the default pose).

### Images

`<pose>-before.png` (2 km march), `-after.png` (grid), `-truth.png` (reference: 48 full-detail samples per view sample
over 16 km). Committed: `long-path-before-after.jpg` (backlit 5.5°, low-backlit 2°, low-side 2°, side 5.5°; left
march, right grid) and `high-sun-before-after.jpg` (18:00, noon). With the grid off all five poses are 0 px from 5a2c0e4.

| pose | grid vs march, MAE | march vs reference | grid vs reference |
|---|---|---|---|
| noon | 0.40 % | 0.37 % (reference 2 km) | 0.34 % |
| afternoon, 18:00 | 0.61 % | – | – |
| backlit 5.5° | 2.84 % | 3.06 % | 0.35 % |
| side 5.5° | 2.38 % | 2.68 % | 0.60 % |
| low-backlit 2° | 3.46 % | 3.79 % | 0.41 % |
| low-side 2° | 3.04 % | 3.27 % | 0.39 % |

- **Low sun:** clouds now shade each other over kilometres. Decks behind a tower go dark, with a clear shadow edge across
  the big cloud, and only what the sun reaches glows. The march lit nearly everything, also what stands behind 10 km of
  cloud. Into the sun the deck overhead loses its orange underside and the shafts stand out.
- **Shadowed clouds go nearly black at 2 degrees.** The reference does the same, so it is not the grid; part of it is
  the known gap that clouds ignore the camera's exposure at dusk, which the march's extra light hides.
- **Noon and afternoon:** practically today's image.

### Motion

Frame sequences (`--write-movie`, consecutive frames compared over the sky):

- **Running day:** at 10 min a day, 16 frames, 8 frames and every frame change the image alike from frame to frame, with
  no step at a swap. At 2 min a day (3 degrees a second) 16 frames show a slight ripple: 0.20–0.24 grey levels a frame
  against 0.21–0.23, worst 16 px block 3.3 against 1.4 levels.
- **Drift:** the difference to the reference stays 0.39–0.40 % while the clouds drift 8 to 240 m through the voxels: no
  swimming. No blockiness or leaks found; the hard shadow notches in the side pose are in the reference too.
- **Origin shift:** the lattice stays on the world (unit test). In the image, a shift tears the clouds for ~20 frames
  **also with the grid off and on 5a2c0e4**: the resolve reprojects the history with `wind_delta`, which then contains
  the 1024 m shift that the history was already moved by. With `+ state.origin_shift` added to `wind_delta`
  (`SunshineClouds3.gd`, "Layers, once a frame") the jump falls from 12.0 to 0.13 levels, and the grid shows
  nothing of its own (0.15). Not changed here.

### Limits

The addon's sky panorama and shadow map keep their own marches.
