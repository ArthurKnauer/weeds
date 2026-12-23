# Day length, T, sunset and night blue controls (2026-12-23)

RX 6800, 1600x900, `--fixed-fps 60 -- --windowed --background`. PNGs local, JPEGs committed.

## Day length

- 0.1 min (6 s; 0.5 min until later the same day) to 24 h (1440 min, real time) on a logarithmic slider, Esc menu World tab and F7 Sky; the lowest 5 % of the travel
  is the stop, and the grabber snaps to the end there. Read as "stop", "4 min", "2 h 05 min", "24 h"; F7 still takes typed minutes.
  Values between the slider's steps (old files, typed, `--day-length=`) stay as they are.
- `SunHours` counts in a double: at 24 h a frame moves the day by two steps of a float (none at 300 fps), so it ran wrong or not at all.
- **Jitter:** the row gave the slider what the text left over. Every slider in the menu now has its value in one column as wide as the
  longest text any of them shows, so all stand still and below each other (`menu-widths.jpg`: first row before, 4 and 119.5 min;
  then after: stop, 4 min, 2 h 05, 24 h). F7's number fields had a least width only, so long numbers pushed the slider: now fitted per row too.
- The time slider follows a running day while the menu is open; while it is dragged the day waits.

### Down to 0.1 min (added later the same day)

`DayClock.MinDayMinutes` is the one place; menu, F7 and tooltip follow it. Tenths of a minute up to 2, then as before. Saved and typed lengths
stay as they are; `--day-length=` never had a lower limit. "0.1 min" fits the column (unit test).

The sun moves 1 degree a frame at 60 fps. A whole 6-second day, mean step of the sky per frame, clear and cloudy (seed 496):

- Midnight: nothing to see (0.4 with clouds, 0.1 clear).
- Sun to moon and back: **the clouds flashed**, -18 levels in one frame at 20.33 h and +31 at 3.87 h. Their history blends over some
  20 frames, over an hour of such a day, so white afternoon clouds stood under the sunset until the light fell by more than a stop
  in a frame and the history was dropped. Now a sun that merely runs on drops nothing (`SunRanOn`), and past 0.15 degrees a frame new frames
  weigh more (`FastDayWeight`, about a half at 1 degree): -1.1 and +9.1, and the sunset has its colours. A one-minute day is untouched.
  The clouds are a little grainier in the shortest days.
- **Left:** a dip of the clear sky at 21.8 h (-11, then +4) and at 2.2 h (-8, then +6), where the eyes' dark adaptation moves fastest. It is there
  on a one-minute day too, about 1 level. Probably the sky's light, read back a few frames late; not traced.

## T

- **T** stops the time of day alone: sun, moon and stars stand still; wind, clouds, grass and weather blends go on (`SceneSettings.DayStopped`,
  not saved; also a switch in the Esc menu, World). **Shift+T** is the old full freeze (`GameTime.Frozen`; benches and tests use it unchanged;
  Esc menu, Debug).
- With the day length at stop there is nothing for T to stop: a note says so and names the place to change it, and the menu's
  switch is greyed out. A day given a length runs, whatever T did before.
- Sprinting (Shift) while pressing T gives the full freeze; the note on screen says how to undo it.
- Smoke step `time`: with T alone 60 frames of nothing but sky differ by 0.45 (clouds), the meadow by 14; fully frozen .001 of 255.

## Sunset brightness

- **New control** `SceneSettings.SunsetBrightness`, F7 Sky "sunset brightness" and `--sunset-brightness=`, 0.6 to 2, 1 the default. Full with the sun on
  the horizon, none from 12° up (the golden hour the game starts at) and from 10° down. Eye adaptation meters with it.
- **New default:** 0.7 of the tables' exposure at the horizon (`DayExposure.SunsetExposure`), so about 4.9x in all instead of 7x. A brightness of
  1.45 gives the old look. The tables themselves are unchanged.
- **Why 10° and a squared falloff, why not below 0.6:** a darker sunset has to give its gain back during the dusk, and that must stay
  slower than the light falls. Over the whole range the sky-lit ground now rises at most 3.1 % over its darkest so far (limit 4 %, ripple between
  the table's knots; 1.4 % at the default), the steepest step is x.88 (limit .86). At 0.5 it fails.
- `ExposureMonotonic` now asks it of both gains together: between 5.5° and 6° the pre-exposure alone rises by .05 % while the camera falls by .5 %.

June, 52° N, yaw 140, pitch 8; mean luma of the sRGB picture; ground = rows 60-89 %, sky = top 55 %; warm = sky pixels with red over blue
(the lit clouds), saturation (max − min) / max; clipped = pixels ≥ .98:

| h | sun | ground before → after | sky | warm clouds | their saturation | clipped % |
|---|---|---|---|---|---|---|
| 18.5 | 13° | .230 → .230 | .563 → .563 | pixel-identical | | |
| 19.5 | 5° | .234 → .202 | .569 → .522 | .712 → .670 | .200 → .221 | .9 → .5 |
| 20.0 | 1.5° | .164 → .121 | .539 → .460 | .618 → .540 | .405 → .466 | 3.1 → .9 |
| 20.25 | 0° | .125 → .087 | .478 → .395 | .522 → .437 | .518 → .583 | 5.3 → 1.7 |
| 20.5 | −2° | .094 → .061 | .301 → .239 | .411 → .338 | .511 → .560 | .5 → .2 |
| 21.0 | −5° | .075 → .052 | .264 → .220 | | | 0 |
| 22.0 | −10° | .048 → .048 | .206 → .206 | | | 0 |
| 23.0 | −13.5° | .023 → .023 | .191 → .191 | pixel-identical | | |

At 20.25 h: brightness 0.6 ground .043, sky .290, saturation .675; 2: .169, .560, .451 and 9.2 % clipped (`sunset-range.jpg`: 0.6, 1, 2).
Tried for the default at 20.25 h: 0.8 (saturation .559, 2.8 % clipped), 0.6 (.609, 1.1 %, meadow .072).

## Night blue

- `PurkinjeShift.Strength`, F7 Sky "night blue" and `--night-blue=`, 0 to 1, 1 the default: scales the rods' share per pixel; at 0 the pass doesn't run.
- At 1 the pictures at 21 and 23 h are pixel-identical to those without the control. `night-blue.jpg`: 0, 0.5, 1 at 23 h.
- `shaders/purkinje.glsl` changed: Godot uses the imported copy, so a run outside the editor needs `--headless --import` once.

## Cost and tests

Quick bench (`--bench=5 --bench-quick`, two runs, GPU ms): frame 1.658 / 1.659, without grass 1.183 / 1.183, grass .475 / .476 (budget .52, OK); the notes of
2026-12-23-ambient-exposure have .476 / .474 for the code before. Unit tests 178 passed; smoke steps `time`, `lighting`, `menu` passed.
The night pass (step `purkinje`, `--sun=23,6,52`, two runs each): .034 / .035 before and after. At that hour the grass costs .616 / .617 before and .615 / .617
after: over the budget, which is set for the golden hour, with the old code too. Smoke step `tuning` fails at its mouse-look check under `--background`, as known.
