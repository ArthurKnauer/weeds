# Clouds: drift and morphing speed (2026-12-23)

The user saw no movement. Checked in the normal game (not an automated run, their settings, copied): the clouds moved 477 m in 60 s,
8 m/s as set, and the evolution's clock ran. It was only slow: after 30 s under 1 % of the sky's pixels had changed by more than 10 %.

- **Drift** `meadow.drift_speed` 8 -> **15 m/s**, the upper end of real cumulus: about 24 degrees a minute overhead.
- **Morphing** `meadow.morph_speed`, new, **4**: how fast whole clouds form and fade, lean, swell and sink, in multiples of what it
  was at 8 m/s. No longer tied to the drift: at drift 0 the clouds still change, at morphing 0 they only drift.
- The small bumps at the edges keep their old pace from 1 up; they used to go faster with the drift and would boil.
- F7: Sky, "Clouds: drift and morphing". Also `--volumetric3=meadow.drift_speed=8,meadow.morph_speed=1` (the old speeds: the
  same sky as the old code's after 10 minutes, but not pixel for pixel: 23 % of the pixels differ, 1 % by more than 2 levels, at most
  29; probably the driver's wind easing in over the first seconds, which the morphing no longer follows).

## Why 4

Noon, `--sun=13,6,48 --pitch=20`, drift taken out (`--cloud-time-aligned`), sky crop, RMSE to the start:

| morphing | 1 s | 60 s | 120 s | 300 s |
|---|---|---|---|---|
| 1 (as before) | 0.005 | 0.083 | 0.105 | 0.174 |
| 2 | | 0.109 | 0.160 | 0.220 |
| **4** | 0.008 | 0.163 | 0.205 | 0.273 |
| 6 | | 0.186 | 0.235 | 0.326 |
| 8 | 0.010 | 0.203 | 0.253 | 0.271 |

At 4 a minute brings what took five, while from one second to the next hardly more changes than before: no boiling in the
stills. The user to judge it in motion.

`before-after.jpg`: top before, bottom after, at 0, 60 and 120 s. No GPU cost (only offsets change), so no bench.
Unit test "Cloud morphing"; smoke steps `origin` and `time` pass.
