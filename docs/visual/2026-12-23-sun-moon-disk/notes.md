# Size and brightness of the sun's and the moon's disk (2026-12-23)

F7, Sky, "Sun and moon disk": size and brightness of each, times the real one; all 1 by default. `--sun-size=`, `--moon-size=`.

- A larger disk keeps its brightness per area, and the light on the meadow stays as it is (mean of a strip of ground without
  bloom: the same at 1x, 2.5x and 4x for both). Only the bloom around it grows.
- The real sizes are constants in `sky.gdshader`; the four uniforms are factors on them. They replace the sun's radius in degrees
  and its radiance: a `tuning.cfg` with those is converted when read (unit test).
- 1 is the old image: 0 px differ for a low sun, the full moon and the default view (above the key help, whose text changed).
- Pictures: `sizes.jpg`, `sizes-crop.jpg` (middle, twice enlarged): sun 19.5 h June, moon 19 h December.
- Seen, unchanged by this: the full moon's disk is blown out to white, its maria hardly show, and its bloom is wider than high.

Grass budget after the change: 0.473 ms of 0.52 (`--bench-quick`), no shader errors.

# Fly speed by mouse wheel (same change)

A notch doubles or halves the speed, 3 m/s to 3.1 km/s from 12 m/s; Shift is 5x on top. The clouds end at 7000 m: 8 notches up, or 6
with Shift, are above them in 3 s (smoke step `movement`: 8496 m in 3 s, then 27 km level in 2 s over 26 origin shifts, and
back to the ground). Leaving fly mode cuts the speed to 60 m/s, or the player would sail on for kilometres. The speed is kept until
the game ends.
