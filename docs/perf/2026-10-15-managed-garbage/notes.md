# Per-frame managed garbage (R7b)

**Problem:** standing still, the game allocated ~1.5 MB/s of managed memory,
~4.2 KB per frame, most of it finalizable. Every ~10-20 s a GC had to process
~100 000 finalizable objects and paused the game for 9-30 ms: a visible hitch.

## Finding the sources

`dotnet-trace collect -p <pid> --profile gc-verbose` (installed as a global
dotnet tool) on a running smoke-test instance, 12 s standing still; the
`GCAllocationTick` samples (one per ~100 KB, with managed stacks) grouped by the
first game method on the stack with a small TraceEvent script. Every sample led
to one of two Godot C# interop costs:

- **`StringName` from a `string`** (implicit conversion) on every call that
  takes a name: `SetShaderParameter`, `GlobalShaderParameterSet`,
  `Input.IsActionPressed` / `GetVector`. Each conversion makes a finalizable
  `StringName` and registers it in Godot's `DisposablesTracker` (a
  `WeakReference` plus a `ConcurrentDictionary` node, which also keeps
  growing its table while the garbage waits for finalization).
  Per frame: `MotionBlur` (4 names), `PlayerController` (`player_position`,
  4 move actions, sprint, jump), `CloudField` (5), `WindController` (4),
  `AppCommands` (wind keys), `SunGlobals` (1); per placed chunk
  `GrassField.PlaceChunk` (`chunk_cell`); per input event every
  `_UnhandledInput` `IsActionPressed`.
- **`Variant`s that own native memory** (`Vector4[]` -> packed array,
  `Projection`): `CloudField` passes three 192-element arrays per frame,
  `MotionBlur` a `Projection`. Each gets a finalizable `Variant.Disposer`.
- Smaller: `WorldData._Process` allocated the `Task.Run` lambda's closure on
  every call (the compiler creates it at method entry), not only per rebake.

(R7 had cached the shader `StringName`s of `CloudField`, `MotionBlur` and
`ShaderGlobals` alone and saw no change: the array Variants, the input action
names and the other nodes' names kept the finalizer queue just as full.)

## Changes

- `InputActions`: the action names are `static readonly StringName`s instead
  of `const string`s (`SettingsMenu.Trigger`, `CloseThen` and the tests take
  `StringName`).
- Per-frame shader parameter names are `static readonly StringName` fields in
  `CloudField`, `MotionBlur`, `WindController`, `SunGlobals`,
  `PlayerController`, and `GrassField` (`chunk_cell`).
- The array and `Projection` Variants are disposed right after the call
  (`using (Variant v = ...)`): no finalizer, the native copy is freed at once.
  They still allocate ~100 B each (disposer, tracker entry), about 450 B per
  frame in all, short-lived gen-0 garbage.
- `WorldData`: `Task.Run` moved into `StartBake`, so the closure is only made
  per rebake.
- F4 perf panel: a note row "managed X KB/frame  GC g0/g1/g2  pause N ms"
  (allocations over the panel's window; GC counts and pause since startup).
  With the panel open it reads ~0.8 KB/frame (the panel's own text).

## Measurement

Temporary harness (a smoke-test step, removed again), vsync off, default
spawn, RX 6800: `GC.Collect()`, then 20 s standing still, then 20 s flying
with sprint (60 m/s) in a straight line; `GC.GetTotalAllocatedBytes(true)`,
`GC.CollectionCount`, `GC.GetTotalPauseDuration()`, wall-clock frame times
(`Time.GetTicksUsec`); at the end a forced full GC reports how many
finalizable objects were waiting (since the last GC in the window). Two runs
each.

| 20 s, vsync off | before | after |
|---|---|---|
| standing still: allocated | 1.51 MB/s (30.2 MB, 4.2 KB/frame) | 0.164 MB/s (3.3 MB, 0.45 KB/frame) |
| flying: allocated | 1.16-1.19 MB/s | 0.35 MB/s |
| GCs gen0/1/2, still / flying | 1/0/0 / 1/0/0 | 0/0/0 / 0/0/0 |
| total GC pause, still / flying | 9.2-10.0 / 8.3-18.5 ms | 0 / 0 ms |
| finalizable objects waiting at the end, still | 85 500-86 200 (+ ~110 000 the in-window GC took) | 99-154 |
| still: frame p50 / p99 / worst | 2.73 / 3.01-3.08 / 18.7-21.6 ms | 2.72-2.73 / 2.84-2.90 / 3.6-5.0 ms |
| flying: frame p50 / p99 / worst | 2.89-2.92 / 4.7-6.1 / 13.1-29.0 ms | 2.84 / 3.69-3.77 / 8.9-9.1 ms |

The remaining garbage while flying is streaming (new chunk nodes, the
19 KB of each world-data rebake); the flying worst frame (~9 ms) is chunk
streaming work, not a GC. At 0.16-0.35 MB/s and no finalizers, a gen-0 GC
comes about once a minute or less and has nothing to finalize.

## Bench

`--bench=5`, two runs each, default spawn, Balanced, golden hour, RX 6800 /
RADV:

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before | 2.663 / 2.664 ms | 1.284 / 1.284 ms | 1.379 / 1.380 ms |
| after  | 2.668 / 2.663 ms | 1.286 / 1.285 ms | 1.382 / 1.378 ms |

Noise about 0.005 ms; no change, as expected (CPU only). No shader errors.
Budget (1.52 ms) OK.

**Image diff:** `before.png` and `after.png` are identical, pixel for pixel.
