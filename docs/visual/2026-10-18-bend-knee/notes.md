# Soft bend limit (bend_knee) and the bend view

The bend was cut hard at 1.25 (`grass_bend`). In strong gusts every blade
asked for more got exactly 1.25: the same lean everywhere, and no flutter
along the wind (the flutter is part of the clamped vector), a still carpet.

`bend_knee` (F7 → Wind → Blades and Flowers → Wind, "soft bend limit from (1.25 = hard)"): bends up to the knee
stay as asked; beyond it `knee + room · tanh((len − knee) / room)` rolls them
off toward 1.25 (`GRASS_BEND_MAX`, unchanged) without reaching it. Slope 1 at
the knee; at 1.25 (the default) it is the old hard limit.

Bend view (P → "bend"): the bend as drawn over 1.25, the room a stronger
wind still has: black upright to white at 0.9 of the limit, pink at 0.95,
red at the limit. Earlier versions coloured the ask over 1.25 (the knee
doesn't change it, so the red looked the same at any knee), then how much
the limit freezes the blade (its slope at the ask); both were harder to read
than the room left.

## Checks

- Default (knee 1.25): scene identical to the previous commit (AE 0).
- Bench: grass 0.663 / 0.676 ms (before: 0.674 / 0.681), within noise.
- `bend-views.jpg`, the spawn pose, top to bottom: normal wind (strength 1,
  knee 1.25): almost no blade near the limit. Strength 2.5 (set in code for
  these shots only), knee 1.25 / 0.9 / 0.25 (`bend-wind2.5-knee*.png`). 1.25:
  red everywhere the gusts reach, the blades pinned at the limit. 0.9: fewer
  red blades near, the far gust bands still red. 0.25: little red, but the
  field is less bent overall.
- Trade-off: a lower knee also compresses moderate bends (between the knee
  and 1.25), so the field stands a little more upright overall in strong
  wind (`scene-wind2.5-*`). Wind strength was set in code for these shots
  only.
