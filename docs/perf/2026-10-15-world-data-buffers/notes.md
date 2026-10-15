# World data rebakes reuse their buffers (R7)

**Change:** code review item R7. `WorldData` rebakes on a worker every 32 m.
Each bake allocated a `float[]` of heights (201², 161 KB), a 2.9 MB `byte[]`
field and, in `Use()`, a byte copy of the heights and two new `Image`s. Now:

- the heights are baked straight into the texture's bytes (`byte[]`, little-endian
  floats via `BinaryPrimitives`), so `Use()` makes no copy;
- double buffering: `_spare` is the bake shown before the current one. Its
  arrays are free because the textures hold copies. A rebake takes it
  (`_spare = null` while the worker owns it) and `Compute(..., reuse)` writes
  into its arrays when the size fits;
- `Use()` keeps the two `Image`s and refills them with `Image.SetData`.

CPU-side only; the textures get the same bytes as before.

## Fly measurement

Temporary harness (a smoke-test step, removed again): fly with sprint
(60 m/s) in a straight line for 20 s from the default spawn, counting frame
times by wall clock (`Time.GetTicksUsec`), `GC.CollectionCount`,
`GC.GetTotalAllocatedBytes(true)` and `GC.GetTotalPauseDuration()`. Then 20
`Compute` + `Use` in a row (with reuse after) for the bytes per bake and the
main-thread time of `Use()`. 36 rebakes in the 20 s, 1200 m. Two runs each,
results agree within the noise shown.

| 20 s flying, vsync off | before | after |
|---|---|---|
| allocated (all managed code) | 133 MB | 33 MB |
| allocated per bake (`Compute` + `Use`) | 3.17 MB | 19 KB |
| GCs gen0 / gen1 / gen2 | 20 / 19 / 18 | 2 / 1 / 0 |
| total GC pause | 37.7 ms | 28.3 ms |
| `Use()` on the main thread | 1.05 ms | 0.47-0.54 ms |
| frame p50 / p95 / p99 | 2.85 / 3.20 / 3.7 ms | 2.85 / 3.21 / 3.8 ms |
| worst frame | 8.8-9.3 ms | 23.4-26.3 ms |

With vsync (144 Hz): p50 6.94 / p99 8.93 ms both times; worst 9.6-12.6 ms
before, 19.1 ms after.

**The worse worst frame is not caused by the bake.** The rest of the game
allocates about 1.65 MB/s, mostly finalizable Godot wrapper objects (110 000
pending finalization after 20 s; `GC.GetGCMemoryInfo`). Standing still for
20 s with the **old** code shows the same thing: 33 MB allocated, 2 GCs
pausing 15 and 13 ms, worst frames 16.5 and 24 ms. Before R7, flying hid it:
the large bake arrays triggered a background gen-2 GC about once a second,
which also processed the finalizable objects in small batches (about 2 ms
each). Now flying behaves like standing still. Removing that churn is
follow-up item R7b in `docs/todo.md`. (Caching the `StringName`s of the
per-frame `SetShaderParameter` calls in `CloudField`, `MotionBlur` and
`ShaderGlobals` was tried and changed nothing: 110 000 finalizable objects
again. The source is elsewhere and needs an allocation profiler.)

## Bench

`--bench=5`, two runs each, default spawn, Balanced, golden hour, RX 6800 /
RADV:

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before | 2.667 / 2.673 ms | 1.286 / 1.288 ms | 1.381 / 1.385 ms |
| after  | 2.668 / 2.671 ms | 1.286 / 1.286 ms | 1.382 / 1.385 ms |

Noise about 0.005 ms; no change, as expected (CPU only). No shader errors.
Budget (1.52 ms) OK.

**Image diff:** `before.png` and `after.png` are identical, pixel for pixel.
