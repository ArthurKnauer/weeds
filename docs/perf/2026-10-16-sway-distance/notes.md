# Blade sway only near the player: rejected

Tried limiting the damped sway per plant (`docs/visual/2026-10-16-blade-sway`)
to a radius around the player. Beyond it, plants blend back into the sine
flutter and skip the motion texture fetch (`grass_sway`). Reverted: a fade
far enough out to be invisible saves nothing.

## Bench

`--bench=5`, RX 6800, Balanced, two runs each. "Sway" is the bench's
blade-sway step: the frame with the sway minus the frame with the sine.

| sway radius | sway over sine (ms) | grass (ms) |
|---|---|---|
| everywhere (kept) | 0.032, 0.033 | 1.319, 1.329 |
| fade 20–30 m | 0.037, 0.035 | 1.330, 1.327 |
| fade 5–10 m | 0.020, 0.021 | 1.312, 1.313 |

Noise ~0.01 ms. No shader errors.

Most blades are close: density stays full out to `lod_full_distance`
(16 m) and is boosted inside 10 m. So nearly all the fetches happen within
30 m, and the 20–30 m fade adds work instead: blades in the fade zone
compute both the sine and the sway, plus a branch. Only 5–10 m saves
anything (~0.012 ms), but at 10–20 m a blade's flutter is still visible, so
the sway would visibly turn into the sine there.

## Images

`meadow-before.png`: sway everywhere. `meadow-after.png`: fade 20–30 m.
They differ in 4.4 % of pixels: the plants beyond 20 m, back on the sine.
After the revert, the render matches `meadow-before` apart from 246 sky
pixels at 1/255 (run-to-run noise).
