# Five small faults (2026-12-23)

RX 6800, 1600x900, `--fixed-fps 60 -- --windowed --background`. Differences are means over the frame's channels, levels of 255.

## 1. The haze and the ground stepped at an origin shift

**Cause.** The clouds' shadow map blends between two keys rendered 12 frames apart, so it shows the clouds up to an interval late. At a
shift both keys were thrown away, as they lay in the old scene coordinates, and one was rendered at once: the map jumped
from that blend to the clouds as they are now. How much it shows depends on the sky (seeds 3 and 496).

**Fix.** The keys stay and their light space moves along. Every next key takes the space of the last (`carried_light_space()` in
`SunshineClouds3.gd`), as they blend texel by texel. With a moving sun the space used to turn about the scene's origin, which jumps at a
shift; it now turns about the camera.

| seed 496, coverage 0.67, difference between two frames | usual | at the shift, before | after |
|---|---|---|---|
| sky, pitch 34 | 0.69 | 0.80 | 0.69 |
| from 250 m, pitch -20, yaw 250 | 0.048 | 0.155 (5113 px by over 8 levels) | 0.048 (2 px) |
| smoke step `origin` (real time, worst of 4), seed 496 | 0.50 | 1.08, failed | 0.50 |
| the same, seed 3 | 0.50 | 1.23, failed | 0.51 |

Tests: the smoke step now runs under seed 496; unit test "The cloud shadow map's next key lies where the last did". Default pose: 0 px
differ. A 5-minute day (17 h and 20 h): the same steps between frames as before. Bench with `--clouds=on`: frame 3.898 / 3.899 -> 3.897 ms.
`shift-ground-before-after.jpg`: the frame of the shift against the one before it, x16; before, after.
