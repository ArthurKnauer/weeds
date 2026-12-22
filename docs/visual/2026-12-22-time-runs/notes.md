# Time runs (2026-12-22)

`SceneSettings.DayLength`: real minutes per 24 h of `SunHours`; 0 = stopped (default).
Set by `-- --day-length=<min>`, F7 ("day length", under "time of day"), and the pause menu World tab
("Day length", 0–120 min, saved with the player's settings). `DayClock.Advance` steps the
hours on the scaled frame step, so T (`GameTime.Frozen`) stops the day; the tree pause too.
Each step goes through `ApplySun()`, the one place that sets sun, moon, stars, LUTs and
exposure. Midnight wraps without a jump (unit test: sun, moon and stars at 24 h = 0 h).

## Default unchanged

`golden-hour-before.png` (HEAD) vs `golden-hour-after.png` (this change, day length 0):
`magick compare -metric AE` = 0 pixels differ.

## Running day

`--day-length=1` (1 min per day, the screenshot is taken after 4 s = +1.6 h):

| image | start `--sun` | shown at |
|---|---|---|
| running-a-morning.jpg | 5.5,6,52 | ~7.1 h |
| running-b-noon.jpg | 11,6,52 | ~12.6 h |
| running-c-sunset.jpg | 17.6,6,52 | ~19.2 h |

Not checked frame by frame for pops (no recording). Possible spots: the light switching from
sun to moon where the moon outshines the sun (`ApplySun`, both faint then), and the sky
radiance cubemap lagging a moving sun (sky-todo section 2, next item).

## Bench (`--bench-quick`, RX 6800)

Without grass 1.188 ms, grass 0.478 ms (budget 0.52: OK). No cost with day length 0
(one float compare per frame); a running day calls `ApplySun()` every frame, as a weather
blend already does.
