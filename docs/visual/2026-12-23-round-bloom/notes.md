# Our bloom alone, and round (2026-12-23)

Godot's glow is off by default (its F7 groups stay); ours no longer smears sideways.

- **Why it smeared:** the blur ran 2.5 times wider across than down by design. Even at spread 1 it was not round: a Gaussian of
  one texel across against a 1-2-1 tent (0.71) down. The spread now counts in widths of that tent, so 1 is round; a spread of
  3.5 looks like the old 2.5. The slider stays.
- **Tight ring:** a new weight (F7 "tight ring (x)") for the three smallest of the six sizes.
- **Defaults** 0.7 intensity, spread 1, ring 2: the best of 20 pairs of values against the old pair (ours + Godot's glow), by the mean
  brightness in eight rings 12 to 300 px around a full moon and a sun 9.5° up. Off by 4.8 of 255 (moon) and 0.7 (sun).
  Around the moon across / down at 15, 25, 40 and 80 px: 186/184, 115/109, 69/70, 39/39 (the pair: 204/181, 147/104, 98/59, 50/33).

| GPU ms, two runs, clouds on | |
|---|---|
| our bloom, before | 0.08 |
| our bloom, now | 0.059, 0.065 |
| Godot's glow, no longer on | 0.123, 0.127 |

The bench step `glow` now switches the glow the other way and restores what it found; it used to leave it on.
A saved `glow_enabled=true` in a player's tuning.cfg keeps the glow on for them: F7, "Godot's glow", off.

Images: `moon-*`, `sun-*` (`before-after.jpg`), clear sky; before is the pair.
