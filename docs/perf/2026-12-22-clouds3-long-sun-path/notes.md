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
