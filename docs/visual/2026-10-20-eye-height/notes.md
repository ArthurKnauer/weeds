# Eye height of a 1.85 m person, 2026-10-20

The camera stood at 1.65 m and crouched to 0.41 m (`CrouchEyeFraction`
0.25), which is about where the eyes are lying on your belly. For a 1.85 m
person the eyes sit about 12 cm below the top of the head:

| | before | after |
|---|---|---|
| standing eye height | 1.65 m | **1.73 m** (`PlayerController.StandingEyeHeight`) |
| crouched (squatting on the heels) | 0.41 m (×0.25) | **1.00 m** (×0.58) |

`StandingEyeHeight` is now the one source for the systems tuned to standing
height: the wind audio normalises its loudness there
(`WindAudio.ReferenceEarHeight`), and the motes' densest height
(`spawn_eye_height`, steps of 0.05) went from 1.65 to 1.75 m.

## Bench (default spawn, now 8 cm higher)

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1080p.

| | before (run 1 / 2) | after (run 1 / 2) |
|---|---|---|
| frame with grass | 2.092 / 2.088 | 2.094 / 2.112 |
| grass | 0.641 / 0.637 | 0.642 / 0.660 |
| sun shafts step | 0.141 / 0.141 | 0.119 / 0.137 |

The grass cost is unchanged within noise (the second "after" run was noisy:
2.119 at the start of the run, 2.105 at the end). Budget 0.70 ms: OK.

## Images

`default-before.png` / `default-after.png` (local, gitignored): the same
view from 8 cm higher, RMSE 0.091. That covers the whole image because the
camera moved, as intended; the grass reaches less high into the picture.
