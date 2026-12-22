# Screen-space sun shafts vs Hillaire AP cloud-shadow shafts (sky-todo 1b item 3)

For the user's decision; nothing ticked. 1600x900, all `-- --windowed --background --clouds=on`,
plus `--sun-shafts=on|off --ap-shadows=on|off` and the pose:

| pose | flags |
|---|---|
| eye-golden | `--sun=19,6,48` (faces the sun) |
| eye-sunset | `--sun=19.7,6,48` |
| eye-noon-cloudy | `--sun=15.5,6,48 --pitch=25` (sun behind the big cloud's edge) |
| height150-golden | `--height=150 --pitch=-5 --sun=19,6,48` |

Files: `<pose>-screen-{on,off}-ap-{on,off}.png` (local, gitignored), committed
2x2 grids `<pose>-grid.jpg` (labelled).

## What each shows (RMSE, normalised)

| pose | screen shafts on vs off (AP on) | AP shadows on vs off (screen off) |
|---|---|---|
| eye-golden | 0.072: strong bright rays fanning from the sun over the grass and sky | 0.00016: invisible |
| eye-sunset | 0.027: faint warm rays near the horizon | 0.00009: invisible |
| eye-noon-cloudy | 0.0046: a slight glow at the cloud rim, no rays | 0.00018: invisible |
| height150-golden | 0.064: strong rays over the terrain | 0.030: subtle darker/lighter streaks in the distant haze |

At eye height the AP cloud-shadow shafts add nothing visible (too little air
between the camera and the ground); only from height do they show, and then
much more softly than the screen-space rays. The screen-space shafts are the
only source of visible god rays at eye height. They are a stylised effect
(rays also cross the grass in front of the camera), the AP ones physical.

## Cost

`--bench=5 --bench-steps=shafts`, RX 6800, default bench pose: sun shafts
0.097 ms (frame 1.623 ms with, 1.526 without). Grass 0.471 ms (budget 0.52, OK).
Single run; usual noise ~0.01 ms.
