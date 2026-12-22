# Old sky removed: Hillaire is the only sky (2026-12-22)

sky-todo 1b item 1. Everything of the hand-tuned sky went (list in docs/hillaire-sky-plan.md, "Old sky
removed"): `sky_model` and its branches, `SceneSettings.SkyModel`, `--sky`, F7 entries, the old sky
colour globals and preset fields, the old sun disk/glow uniforms, `CloudSkyLight.From`, the scene
shaders' `haze_of()` path, the bench step `sky`.

## Images

`before`: HEAD 61194ab with `--sky=hillaire`; `after`: this change (no flag). All
`--fixed-fps 60 -- --windowed --background --clouds=on` plus the plan's poses:

| pose | flags | differing pixels (of 1.44 M) | max diff (/255) |
|---|---|---|---|
| noon | `--sun=13,6,48` | 195 | 1 |
| golden | `--sun=19,6,48` | 339 | 1 |
| sunset | `--sun=19.7,6,48` | 466 | 2 |
| horizon-golden | `--sun=19,6,48 --pitch=2` | 349 | 2 |
| height150-golden | `--sun=19,6,48 --height=150` | 0 | 0 |
| twilight | `--sun=20.3,6,48` | 1 | 1 |
| night | `--sun=23,6,48` | 4 | 1 |

The differences sit in a band of far grass at the horizon (sunset: rows 402-597) and are 1-2/255. They
are no cloud effect (the same 476 pixels differ at sunset with `--clouds=off`) and deterministic (a
second run of the new build matches the first pixel for pixel): the grass/terrain shaders compile
differently without the `sky_model` branches (the plan's step 6 saw the branch move 30-50 grass pixels
by 1/255 the other way). No visible change. PNGs local only; `sunset-after.jpg` committed.

## Bench

`--bench=5 --bench-quick`, RX 6800, twice each:

| | with grass | without | grass |
|---|---|---|---|
| before (HEAD, `--sky=hillaire`) | 1.627 / 1.629 | 1.155 / 1.152 | 0.472 / 0.477 |
| after | 1.621 / 1.621 | 1.152 / 1.152 | 0.469 / 0.469 |

Noise ~0.005 ms. The grass got ~0.005 ms cheaper (the branch, ~0.007 ms estimated in step 7-8);
`GrassBudgetMs` 0.53 → 0.52 (about 10 % over 0.469). No shader errors.
