# The moon's age in F7 (2026-12-23)

Sky, Sun position, "moon age (days, 0 new, 14.8 full)", 0 to 29.53, after the month (`f7-row.jpg`). `SceneSettings.MoonAge`,
saved with the tuned values; `--moon=` still sets it at the start. Default: the full moon, default pose 0 pixels different.

**Clouds.** Moon, light, sky and exposure followed a change in the same frame, the clouds did not: their history blends over
100 frames and more, so after full to new they glowed on in the old moonlight, and with time stopped (T) for good, as the history was held
again one frame after the change. Now `VolumetricClouds3` drops the history when the light jumps (over a stop in one frame,
moon, sun or sky light; with time stopped at any change), and `SunshineClouds3.gd` lets a change under stopped time blend for
48 frames before it holds the history again.

Mean grey (of 255) of the sky's top 400 rows, 23 h, December, 52 N, moon 14.77 -> 0, by frames after the change:

| | before it | 1 | 3 | 10 | 40 | 100 | 200 |
|---|---|---|---|---|---|---|---|
| running, before | 48.4 | 30.0 | 26.8 | 22.4 | 10.0 | 1.1 | 0.3 |
| running, now | 48.4 | 2.4 | 0.6 | 0.3 | 0.3 | 0.3 | 0.3 |
| stopped, now | 48.4 | 2.4 | 0.5 | 0.3 | 0.3 | 0.3 | 0.3 |

Stopped, before: the whole image stood at 13.0 from frame 10 on, against 1.0 for a start with the new moon. The three frames left
are the sky light's readback from the GPU. A whole day in a minute (moon 14.77 and 22 days) drops the history not once.

Bench (`--bench=5 --bench-quick`, RX 6800): with grass 1.662 / 1.658 ms, grass 0.477 / 0.475 (budget 0.52: OK).

`night-full-and-new-moon.jpg`: the same December night (cloud coverage 0.4), full moon left, new moon right.
