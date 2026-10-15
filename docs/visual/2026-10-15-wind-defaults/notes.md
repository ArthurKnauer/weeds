# Wind defaults from measured plants

Defaults retuned from field measurements (sources and reasoning:
`docs/wind-research.md`, "Defaults and where they come from"):

| setting | before | after |
|---|---|---|
| honami / sway frequency | 0.8 Hz | 1.0 Hz |
| canopy damping ratio | 0.5 | 0.15 |
| spread to neighbours | 1.5 m/s | 1.0 m/s |

The simulation now drives the springs with the waves' swing scaled by
2 × damping (mean push unchanged), so the resonance brings the near waves
back to the wind field's strength instead of 3.3 times it.

## Images

Default spawn and pose (`meadow-*`) and `--wind-view` (`windview-*`),
before (7730fee) and after. Pixels differing at fuzz 2 %: meadow 3.3 %,
wind view 1.6 %: a different moment of the wind (new frequency, ringing),
same character, nothing else changed.

## Cost

`--bench=5`, RX 6800: grass 1.281 before, 1.286 and 1.283 after (noise
~0.01 ms); wind simulation 0.038 before, 0.038 and 0.041 after. Budget
1.36 ms: OK. No shader errors.

## Checks

Unit tests 72/72; the step-response test now waits 8 s for the slower
decay and checks the 62 % overshoot of damping 0.15. Bend at three cells
over 10 s, simulated against the wind field: means 0.275 / 0.391 / 0.317
vs 0.276 / 0.398 / 0.316, std 0.15 / 0.24 / 0.23 vs 0.13 / 0.24 / 0.20.
