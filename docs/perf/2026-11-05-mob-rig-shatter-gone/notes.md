# Mob rig shader: the shatter's branch gone (2026-11-05)

Not a performance change: a cleanup in task 1 of `docs/soccer.md`. The stomp
and its shatter went, so `shaders/mob_rig.gdshader` no longer reads
`INSTANCE_CUSTOM.x` (1 meant "broken apart": each vertex went with its main
bone only). The skin share is now always `CUSTOM0.z`. `Mobs.PackInstance`
no longer writes the custom data (it stays 0, as `InitInstance` leaves it),
so the shader took the same branch before and after.

## Setup

RX 6800 (RADV NAVI21), Linux, Debug build, 1600x900 window, both runs with
the same C# (task 1's), only the shader differing:
`--fixed-fps 60 --disable-vsync -- --windowed --background --bench=5 --bench-steps=mobs`,
twice before and twice after.

## Numbers (GPU medians, ms)

| | before (2 runs) | after (2 runs) |
|---|---|---|
| frame with grass | 1.684, 1.682 | 1.681, 1.682 |
| frame without grass | 1.135, 1.132 | 1.131, 1.132 |
| grass (incl. compute) | 0.549, 0.550 | 0.550, 0.550 |
| mobs (frame without them) | 0.102 (1.582), 0.101 (1.581) | 0.101 (1.580), 0.102 (1.580) |

Noise about 0.002 ms. No change from the shader, as expected. No shader errors.

**Budget (0.55 ms):** OK, OVER, OVER, OVER: the grass sits right at it. That
comes from task 1's ball, not the shader. The one ball now lies on the centre
spot, which is where the player spawns, so its omni light (5 m, energy 1.5)
lights the grass under the camera. With the ball moved 26 m off the spawn
(a temporary edit, `--bench-quick`, reverted): **grass 0.494 ms**, frame
1.595 / 1.101 ms, budget OK, as on 2026-11-04 (0.499 ms,
`docs/perf/2026-11-04-pitch-markings`). Left for the user to decide: a
smaller light for the 0.55 m ball, or waiting for soccer task 5, which moves
the player off the centre spot.

## Image diff

`default-before.png` / `default-after.png` (default view, `--screenshot`):
**identical, 0 pixels differ** (`magick compare -metric AE`).
