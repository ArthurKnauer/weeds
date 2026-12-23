# Removing macOS, and refactoring steps 1 to 5 (2026-12-23)

From `docs/refactoring-plan-2026-12-23.md` (items 1, 2, 3, 7 and the test of 10); one commit each.

| Commit | What |
|---|---|
| df42686 | Settings and tuning files are only read and saved by the normal game, not by tests and background runs |
| b306f30 | Everything macOS removed; references to deleted notes removed |
| 3e65860 | Item 1: Purkinje's undisposed wrapper, dead code, stale texts |
| def7040 | Item 2: `CommandLine.Flags`, `Float`, `Numbers`; unknown and malformed flags warn |
| 69bf663 | Item 3: `PostEffect`, base of the sun shafts, motion blur, bloom and Purkinje shift (1168 lines to 852) |
| 24626ea | Item 7: `AtmosphereLuts.CloudBaseKm` from the clouds' settings |
| 17b99dc | Item 10, test only: std140 offsets of the clouds' three uniform blocks |

## Setup

RX 6800, 1600x900 window, `--fixed-fps 60`, own `XDG_DATA_HOME`. Pictures: noon (`--sun=13,6,48`), golden (default),
torch (`--sun=23,6,52 --torch`), turn (`--turn=20 --sun=19.3,6,52 --clouds=on`). Speed: `--bench=5 --bench-quick --clouds=on`,
two runs; noise about 0.004 ms.

## Image

All four pictures are pixel-identical (AE 0) to the start after the macOS removal and after each of items 1, 2, 3 and 7.
Item 10 only adds a test, so no pictures or bench.

Item 7 is meant to change the picture with a moved base (`--volumetric3=layer.cloud_floor=…,layer.cloud_ceiling=…`, 3 km thick):

| Base | noon, mean difference | evening (18.7 h) |
|---|---|---|
| 1000 m | 0.34 % | 1.6 % |
| 4000 m | 0.72 % | 2.6 % |

Haze shadows, shafts and the clouds' tint shift slightly; `noon-1000-before.png` and so on.

## Speed (ms, two runs)

| | with grass | without | grass |
|---|---|---|---|
| start | 4.025 / 4.026 | 3.530 / 3.529 | 0.496 / 0.497 |
| macOS removed | 4.027 | 3.531 | 0.496 |
| item 1 | 4.029 / 4.027 | 3.531 / 3.530 | 0.498 / 0.497 |
| item 2 | 4.027 / 4.027 | 3.532 / 3.533 | 0.495 / 0.494 |
| item 3 | 4.025 / 4.029 | 3.532 / 3.532 | 0.493 / 0.496 |
| item 7 | 4.027 / 4.028 | 3.534 / 3.530 | 0.493 / 0.498 |

Item 3, night (`--sun=23,6,52`), start against after (two runs): with grass 4.099, then 4.094 / 4.094; bloom 0.061, then
0.056 / 0.060; Purkinje shift 0.039, then 0.038 / 0.041.

Managed garbage at night (`--perf-dump`): 13.2 / 13.4 KB/frame at the start, 13.7 / 13.4 after item 1, 13.7 / 13.7 after
item 3, the same garbage collections (5/4/3). So item 1's fix shows no measurable gain, and item 3 adds at most noise.

## Checks

Unit tests 194 passed. Smoke steps `blur,glow` passed after item 3. The new layout test fails, as it should, when a field is
put into `CloudLayer`.

Left in place: the unused global `atmo_multiscatter`, as removing it means editing `project.godot`.
