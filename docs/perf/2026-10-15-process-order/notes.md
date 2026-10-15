# Deterministic update order (R3)

**Change:** code review item R3. `Terrain`, `WorldData`, `Grass`, `Flowers`,
`Clouds` and others sit before `Player` in `main.tscn`, so their `_Process`
read the player's position from the previous frame. `scripts/ProcessOrder.cs`
now holds the `ProcessPriority` values: `PlayerController` first, then
`FloatingOrigin` (its shift moves the player, so followers see the post-shift
position), then `WindController` (before `WindAudio`, which samples the
gusts), everything else at the default 0, `MotionBlur` last (as before, now
named `ProcessOrder.Last`). CPU-side only; no shader or draw changes.

**Bench** (`--bench=5`, two runs each, default spawn, Balanced, golden hour,
RX 6800 / RADV):

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before | 2.700 / 2.707 ms | 1.309 / 1.311 ms | 1.391 / 1.396 ms |
| after  | 2.694 / 2.696 ms | 1.311 / 1.310 ms | 1.383 / 1.386 ms |

Noise between runs about 0.005-0.01 ms; the difference is within it. No
shader errors in either run. Budget (1.52 ms) OK.

**Image diff:** `before.png` and `after.png` are identical, pixel for pixel.
Expected: in the screenshot run the player stands still, so the followers'
one-frame lag on the player's position made no difference to the frame.
