# Why the grass seems to cost more at night (2026-12-23, diagnosis only)

**It is the heading, not the night.** Without `--yaw` the player starts facing the sun, at night the moon (`PlayerController.FaceAtStart`), so a
bench at another hour looks at another part of the meadow. The 0.52 ms budget was set looking into the evening sun, the cheapest view.
RX 6800, 1600x900, clouds on, month 6, latitude 52. The sun at 18.5 h and the moon at 23 h stand equally high (about 13.7°).

| grass, GPU ms, two runs | evening 18.5 h | night 23 h |
|---|---|---|
| each at its own start heading | 0.491, 0.492 | 0.611, 0.613 |
| both at the evening's (`--yaw=70`) | 0.498, 0.489 | 0.540, 0.540 |
| both at the night's (`--yaw=195`) | 0.707, 0.712 | 0.633, 0.629 |

| one run each | noon | evening | night |
|---|---|---|---|
| yaw 0 | 0.558 | 0.552 | 0.576 |
| yaw 90 | 0.556 | 0.538 | 0.568 |
| yaw 180 | 0.621 | 0.687 | 0.593 |
| yaw 270 | 0.641 | 0.701 | 0.649 |
| mean | 0.594 | 0.620 | 0.597 |

**Of the 0.12 ms between 0.49 and 0.61:**
- **0.09 is the heading** (night, yaw 70 to 195). More blades are drawn there (100,000 against 91,000; at 25 to 100 m 44,000 against 33,000,
  since the ground hides fewer), and they cost more to shade: 0.44 against 0.38, received shadows 0.15 against 0.12.
- **0.035 is the sun shafts.** They run only when looking at a low sun and cost less with grass in the picture, which the bench books as
  cheaper grass: 0.53 without them, 0.49 with.
- **The Purkinje shift works the same way, it does not add:** without it the night's grass reads 0.573 instead of 0.540 (yaw 70) and 0.667 instead of
  0.631 (yaw 195). So compositor passes do leak into the number, but make it smaller.
- **Not the low light:** the sun at the moon's height is not dearer on average.
- **Not explained:** with both passes off and the same heading, evening and night still differ by 0.04, either way round (yaw 70: 0.529, 0.573;
  yaw 195: 0.71, 0.667). The frame without grass changes too, as the ground behind is lit differently.

Night terms at the start heading: shading 0.439, received shadows 0.152, fuzz 0.032, glints 0.010, transmission 0.006, anisotropy and the grass's
own and canopy shadows 0 within the noise. Noon has the same (0.434, 0.149, 0.033, 0.010, 0.011).

**Ideas**
1. The bench: a fixed `--yaw` and the shafts and Purkinje shift off while it measures the grass. Saves no frame time, but makes
   the numbers comparable; the budget would then have to be set again (about 0.6 to 0.7 for the dear headings).
2. Real saving, at any hour: received shadows are the largest single term (0.12 to 0.16). Leaving the sun's shadow map out
   for blades past some 25 m, where the canopy shadow and the ground's shade could stand in, might save 0.05 to 0.08 ms. An estimate, not measured.
