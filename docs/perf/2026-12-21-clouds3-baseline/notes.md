# New baseline: SunshineClouds3 for every run, the grass bench under a clear sky (2026-12-21)

Step 1 of "SunshineClouds3 only" (`docs/sky-todo.md`, 3. Clouds).
`Clouds._mode` was SC3 for the player and photo cards for every automated
run; now it is SC3 everywhere except `--bench`, which starts with the
clouds off (`CloudMode.None`, steadier grass numbers; `--clouds=volumetric3`
still measures the clouds against it). Screenshots, unit and smoke tests
draw SC3.

## Bench

RX 6800, Linux/Vulkan, 1600x900, `--bench=5 --bench-quick`, clouds off, two runs:

| | run 1 | run 2 |
|---|---|---|
| frame with grass | 1.580 | 1.581 |
| frame without grass | 1.097 | 1.095 |
| grass | 0.483 | 0.486 |

Noise ~0.003 ms. No shader errors. Budget lowered 0.55 → 0.53 ms
(~10 % above). The grass cost matches the old photo-cloud baseline
(0.485 ms), as expected under a clear sky.

## Screenshot

`default.png` (local, gitignored): the default view with SC3 at 18:30.
New reference for the later steps; no "before" in this step (the old
automated runs drew photo cards, so a diff against them only shows the
mode change).
