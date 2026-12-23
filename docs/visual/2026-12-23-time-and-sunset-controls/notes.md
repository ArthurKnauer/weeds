# Day length, T, sunset and night blue controls (2026-12-23)

RX 6800, 1600x900, `--fixed-fps 60 -- --windowed --background`. PNGs local, JPEGs committed.

## Day length

- 0.5 min to 24 h (1440 min, real time) on a logarithmic slider, Esc menu World tab and F7 Sky; the lowest 5 % of the travel
  is the stop, and the grabber snaps to the end there. Read as "stop", "4 min", "2 h 05 min", "24 h"; F7 still takes typed minutes.
  Values between the slider's steps (old files, typed, `--day-length=`) stay as they are.
- `SunHours` counts in a double: at 24 h a frame moves the day by two steps of a float (none at 300 fps), so it ran wrong or not at all.
- **Jitter:** the row gave the slider what the text left over. Every slider in the menu now has its value in one column as wide as the
  longest text any of them shows, so all stand still and below each other (`menu-widths.jpg`: first row before, 4 and 119.5 min;
  then after: stop, 4 min, 2 h 05, 24 h). F7's number fields had a least width only, so long numbers pushed the slider: now fitted per row too.
- The time slider follows a running day while the menu is open; while it is dragged the day waits.

## T

- **T** stops the time of day alone: sun, moon and stars stand still; wind, clouds, grass and weather blends go on (`SceneSettings.DayStopped`,
  not saved; also a switch in the Esc menu, World). **Shift+T** is the old full freeze (`GameTime.Frozen`; benches and tests use it unchanged;
  Esc menu, Debug).
- With the day length at stop there is nothing for T to stop: a note says so and names the place to change it, and the menu's
  switch is greyed out. A day given a length runs, whatever T did before.
- Sprinting (Shift) while pressing T gives the full freeze; the note on screen says how to undo it.
- Smoke step `time`: with T alone 60 frames of nothing but sky differ by 0.45 (clouds), the meadow by 14; fully frozen .001 of 255.
