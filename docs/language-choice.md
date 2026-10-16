# Language choice: C#, GDScript or C++

Assessed 2026-10-15, after the garbage-collector hitches fixed in R7b
(`docs/perf/2026-10-15-managed-garbage`). Decision: **stay on C#**; move hot
paths to compute shaders, not to C++, when they become a limit.

## The GC trouble was the engine boundary, not C#

The 13–30 ms pauses every ~10 s came from finalizable Godot wrappers created
every frame: strings converted to `StringName` on each engine call (shader
parameter names, input actions) and arrays or a `Projection` passed as
`Variant`s and left for the finalizer. With those cached or disposed, 20 s
standing still run with zero collections. Rules that keep it so:

- Cache `StringName`s for anything called per frame (`static readonly`).
- Dispose `Variant`s holding arrays or matrices right after the call.
- No allocations in per-frame code (closures, LINQ, string formatting outside
  visible debug UI).
- Watch the F4 perf panel's `managed KB/frame  GC g0/g1/g2  pause` row.

The remaining single 7–9 ms frames happen with zero collections, even standing
still with the grass hidden, so they are not the GC and no language change
would remove them. Suspects: driver, pipeline compilation, compositor, OS
scheduling, the audio thread; find them with a profiler capture of a spike.

## C# vs GDScript

| | C# | GDScript |
|---|---|---|
| Own logic (maths, loops, noise) | JIT-compiled, roughly 10–100× faster | Interpreted; typed GDScript helps, still much slower |
| Engine calls | Cross an interop boundary; careless calls make garbage | Cheap; reference counted, no GC pauses |
| Threads | `Task`, `Parallel.For`, locks | `Thread` / `WorkerThreadPool`, clumsier |
| Tooling | IDE, refactoring, nullable analysis, reflection-based tests | Built-in editor, instant reload |
| Export | Bundles the .NET runtime; web export long unsupported for C# in Godot 4 (check the current version) | Every platform, web included |

The CPU-heavy parts of this project would not fit GDScript: `WorldData`
bakes ~360 000 texels of noise in parallel, `WindSynth` synthesises audio
sample by sample at 44.1 kHz on its own thread, and `WorldNoise` mirrors the
shader maths for the parity tests. Most of the frame is GPU time in shaders,
which no scripting language changes.

## C++ (GDExtension) for the heavy calculations?

Not for speed, today:

- The world-data bake already runs on a worker thread; the frame pays only
  the upload (`Use()`, ~0.5 ms per rebake). A faster bake makes a new bake
  ready sooner after moving; it doesn't show up in frame time.
- The wind synth runs on its own thread and allocates nothing.
- For numeric loops like these the .NET JIT is within roughly 1–2× of C++;
  explicit SIMD (`System.Numerics.Vector`) closes much of that gap in C#.

Costs of C++:

- A third copy of the world maths (shaders, `WorldNoise.cs`, C++), held in
  step by parity tests.
- A second toolchain: per-platform GDExtension builds, compile and restart
  instead of a quick rebuild, and crashes that take the editor down.

## What looking ahead favours: the GPU

The bake computes what the shaders already compute. A compute shader could
write `world_data_heights` and `world_data_field` on the GPU directly: no
bake thread, no upload, no 2.9 MB buffers, and the bake would use the
shaders' own functions instead of a CPU copy. `WorldNoise.cs` would remain
only for what the CPU itself needs (the player's ground height, chunk
bounds). The GPU-driven grass (`GrassGpuField.cs`) already runs the
shaders' own functions in compute: `GdShaderGlsl.cs` turns the Godot
includes into GLSL, so a bake shader could reuse them the same way.

## When C++ would be the right call

- **Platform reach:** exporting where .NET is not supported (web, possibly
  consoles depending on Godot's support at the time).
- **A measured main-thread bottleneck:** CPU work that must run every frame
  at scale (many interacting objects, per-blade CPU logic) and that profiling
  shows C# cannot carry. Then move that one hot path to GDExtension and keep
  the rest in C#.

Before deciding anything on the bake, measure how long one rebake takes on
the worker thread.
