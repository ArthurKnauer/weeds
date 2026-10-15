# Wind field shaped like real wind (R1)

`docs/wind-research.md`, option R1. The single frozen gust noise (plus a
4.3× "ripple" sample) is replaced by:

- **Gusts:** two samples of the same noise in the frame of the mean wind
  direction, stretched 2× along the wind; the second 1.37× larger, turned
  90° and travelling at 0.7× the speed, so gusts form and fade as they move.
- **Honami:** `cos²` crests across the wind, 2.5 m apart, at 0.8 Hz
  whatever the wind strength (the plants set the rhythm), bent and grouped
  by a slow third sample (120 m tile), riding on the gusts, faded out from
  30 to 60 m from the player.

One `WindState` per frame feeds the shader globals and the CPU mirror
(sound); the GPU parity test covers three states (max error 0.015, limit
0.02 × strength). All settings are in F7 → Wind; key 2 or `--wind-view`
shows the field.

## Images

`meadow-*`: default spawn and pose. `windview-*`: `--wind-view`;
`windview-down-*`: also `--pitch=-50`. `field-top-after.jpg`: the wind
view from 15 m up, looking down (taken with a temporary camera lift, not
in the code): long gust streaks along the wind (top left to bottom right)
and honami crest groups across it.

| image | pixels differing (fuzz 2 %) |
|---|---|
| meadow | 4.5 % |
| windview | 5.9 % |
| windview-down | 12.3 % |

All differences are the new field, as intended. In `meadow-after` the spawn
point sits in a lull at the 4 s capture, so the near grass stands more
upright than in `meadow-before`; sky, light and colours are unchanged.

## Field statistics

Bend per unit strength over 200k random points (CPU mirror, scene noise):

| | 5th pct | median | 95th pct | mean |
|---|---|---|---|---|
| before | 0.159 | 0.401 | 0.826 | 0.435 |
| after, waves | 0.079 | 0.346 | 0.835 | 0.387 |
| after, no waves (far) | 0.064 | 0.300 | 0.720 | 0.334 |

Deeper lulls, same gusts. The motes' `reference_wind` (the median) went
from 0.40 to 0.35. The wind sound's `ReferenceWind` is a chosen level, left
as is: on average about 1 dB quieter, gusts as loud.

## Cost

`--bench=5`, RX 6800, Balanced, two runs each:

| | grass (ms) | frame with grass (ms) |
|---|---|---|
| before | 1.222, 1.222 | 2.401, 2.399 |
| after | 1.242, 1.253 | 2.423, 2.438 |

+0.02–0.03 ms (one more texture fetch and the wave maths per blade
vertex); noise ~0.01 ms. Budget 1.36 ms: OK. No shader errors.
