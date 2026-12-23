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

## 2. The edge at 2.4 km

**Cause.** The plane the sky draws past the ring was lit as a bare flat surface. The ring stands for a grass canopy: it shades itself
(at noon it keeps about half of the direct light), lets light through, and has the fuzz's sheen. The plane had none of it, and the colour patches of the 1 to
100 m noise were left out as "finer than a pixel", which the 10 and 100 m ones are not.

**Fix.** Only the plane changes. It now takes the ring's own light (`shaders/far_meadow_light.gdshaderinc`: `canopy_light()`, the canopy's
self-shadow, the sheen) and the colour variation, averaged over the pixel's length on the ground. At a flat view it leans its normal by
the slope of the ground as seen from there (measured on the terrain: 0.067), or the sheen is far too strong. Nothing is tuned by eye.
`atmo_ground_sun` became `atmo_ground_light` (the scene's light, without the cosine).

Luminance just inside the ring over just outside, from the picture (linear, haze included; clouds and Purkinje off), before -> after:

| | noon | golden, 19 h | dusk, 20.6 h | full moon | moonless |
|---|---|---|---|---|---|
| 150 m | 1.08 -> 0.99 | 1.50 -> 1.02 | 2.54 -> 0.98 | 1.15 -> 1.00 | 2.35 -> 0.97 |
| 1500 m | 0.79 -> 1.01 | 0.88 -> 1.01 | 1.22 -> 1.04 | 0.69 -> 1.01 | 1.21 -> 0.94 |

(At 150 m hills cross the edge, so those rows are not the numbers of `2026-12-23-ambient-exposure`, taken another way.)

The ring and the meadow keep their pixels: 0 differ from 1500 m; from 150 m up to 11 of 414 000, at golden hour 6140 by at most 6 levels
(not traced; probably the screen-space sun shafts and the bloom, which spread the plane's light). Default pose: 0 px differ.

GPU ms, two runs: default pose, frame 1.661 / 1.661 -> 1.664 / 1.663, grass 0.477 / 0.476 -> 0.478 / 0.476. From 1500 m with clouds, where the
plane fills much of the picture: 2.881 / 2.880 -> 2.912 / 2.912, **+0.03**.

Test: "The far ground plane past the ring leans its normal by the slope the ring's ground has". The match itself has no test.
`far-edge-before-after.jpg`: noon and full moon from 1500 m, toward the low sun from 1500 m, golden hour from 400 m.

## 3. A step of the picture at 20.27 h

**Cause.** The haze is lit by the sun and the moon, but there is one cloud shadow map, made for whichever of the two is the scene's light, and
it shaded both. At sunset the sun's map has faded out; when the light turns to the moon (20.278 h) the moon's map came on in one frame
and also dimmed the air the sun still lights. In the morning it was the other way round.

**Fix.** The map shades only the haze of the light it was made for (`CloudShadows.OfMoon`, read from the map's own axes).

5-minute day, sky (rows 0-500, pitch 20, yaw 140), difference in that frame -> frames beside it 0.12 (evening), 0.19 (morning):

| | before | after |
|---|---|---|
| 20.278 h, seed 496 | 0.646 | 0.121 |
| 20.278 h, seed 0 | 0.588 | 0.12 |
| 3.729 h, seed 496 | 1.043 | 0.19 |

20.17 to 20.97 h now runs without a step over 0.02 above the frame before. Stills, seed 496, sky: 20.3 h brighter by 0.80 (at most 11 levels), as the
wrong shadow is gone; 20.6 h, 21 h and 23.9 h at eye height and from 1500 m: 0 px.
Bench with `--clouds=on`: 3.900 / 3.904 ms against 3.897 before (noise); at night (23.9 h) 3.895 both. Default pose: 0 px differ.
Test: "The clouds' shadow map in the haze shades the light it was made for".

## 4. The sparkle toward the sun changed at every shift

**Cause.** It is the far ground's glints. They number their cells from the scene position plus the origin modulo 1024 m, and hash that number.
The sum was not wrapped again, so a shift of 1024 m gave the same ground other numbers, and other glints. (A shift of 256 m did not, which
told it from a precision fault.)

**Fix.** Cells are numbered from the world's origin in whole numbers (`glint_cell_of()` in `glints.gdshaderinc`), exact at any distance.

Toward the sun at 17 h from 250 m, no clouds, all frozen, difference over one shift; the last line is what float rounding on the cells' edges leaves:

| shift | before | after |
|---|---|---|
| 1024 m, x | 1.119 (91 276 px by over 8) | 0.006 (40 px) |
| 1024 m, z | 1.122 (91 518 px) | 0.003 (24 px) |
| 1024 m back, both | 1.124 (91 459 px) | 0.007 (45 px) |
| 256 m, x | 0.003 (20 px) | 0.003 (23 px) |

Until the first shift the picture is the same: 0 px differ in this view and in the default pose. Grass 0.472 / 0.472 / 0.473 / 0.471 ms
(before 0.474 / 0.475); a further run read 0.516 and did not come back in four repeats.
Test: "The far ground's glints stay on their ground over an origin shift" (fails without the origin's cells).

## 5. The smoke step `time` that failed once (13.5 at "nothing may move")

Not reproduced, no cause found, nothing changed. Ten runs alone and two after `origin` passed: 0.001 with everything frozen, every time.

What the code says: 13.5 is about what 30 running frames change (14.4 to 14.5), but the check just before it, that the hour stood still on a
one-minute day, had passed, so the day did not run on. That leaves something that goes on in frozen time: the player (it moves on real
time; a key or the mouse reaching the window would do it) or a frame read back wrong. A guess. If it comes back, compare the camera's transform in the
two frames first.
