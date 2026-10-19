# HZB pyramid in two dispatches instead of ten

## What changed

The pyramid (`HzbEffect.cs`, `shaders/hzb_reduce.glsl`) was built with one
dispatch per level: 10 at 1080p. Timed alone, level 0 (from the 1920 × 1080
depth) took 0.013 ms and the nine small levels after it 0.017 ms, ~2 µs
each, mostly the barrier between dispatches. In Godot 4.7
`compute_list_add_barrier` ends and restarts the compute list
(`rendering_device.cpp`), so merging the lists would change nothing.

Now one dispatch writes up to 5 levels: its first level from the depth (or
the level above it), the next four from a 16 × 16 tile in shared memory.
So it takes 2 dispatches: levels 0–4 and 5–9.

Levels after level 0 now halve exactly (texel q of level k covers level-0
texels q·2^k to (q+1)·2^k − 1, sizes rounding up). Before, odd sizes gave
3-texel footprints. `behind_hzb` in `grass_cull.glsl.gdshaderinc` maps a
rectangle to level k as `ivec2(uv * size0) >> k` to match. Both are
conservative; the new mapping is tighter, so slightly more blades are
culled (23 920 → 25 561 at the spawn).

## Bench (`--bench=5`, RX 6800, MSAA 2× = project default, spawn)

| run | pyramid build | grass | frame | occlusion culling step |
|---|---|---|---|---|
| before (10 dispatches) | 0.029 / 0.029 | 0.677 / 0.658 | 2.084 / 2.064 | +0.007 / −0.013 |
| after (2 dispatches) | 0.016 / 0.015 | 0.639 / 0.642 | 2.089 / 2.048 | −0.026 / −0.034 |

The pyramid build is timed with GPU timestamps and is stable: −0.014 ms.
The frame times drift by up to ~0.04 ms within and between runs on this
machine today (the first "before" run went from 2.108 to 2.060 between its
first and last step), so the grass line and the bench's occlusion step
are the better numbers: occlusion now saves ~0.03 ms of frame at the spawn.

## Screenshots

`spawn-before.png` / `spawn-after.png`, `large-rock-before.png` /
`large-rock-after.png` (default flags, occlusion on in both).

- Large rock: identical. Also identical to occlusion off.
- Spawn: 8 pixels differ, at most 10/255: far grass blades that the tighter
  mapping culls. Against occlusion off
  (`docs/perf/2026-10-19-hzb-default-on/spawn-before.png`): 84 pixels, at
  most 21/255 (was 76), the averaged-MSAA-depth effect described there.

The screenshot runs crash at exit, as before this change.
