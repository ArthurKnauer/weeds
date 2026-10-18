# Blades fold over in the wind (shading), instead of turning (key 4)

`wind_turn` turned each blade's facing toward the wind in gusts. Together
with `view_thicken` it flickered (either alone did not): the turn sweeps
blades through edge-on, where view_thicken mirrors the drawn width axis and
`FRONT_FACING` flips, so a blade still about 70 % wide swaps between its lit
and its shadowed face.

`wind_fold` (grass.gdshader) keeps the geometry and changes only the
shading. A blade bent across its face is shaded as if it had folded over
it: after the face is picked, the normal blends toward the upper-face normal
of a blade bent the same way (`up - along * along.y`), by
`wind_fold_amount x |bend direction . width axis| x sin(lean)`. The root stays,
the tip folds most, and it scales with the actual bend (wind force, flutter,
push). The lean along the face already tilts the real normal, so it adds
nothing. Both faces tilt toward the same up, so nothing flips.

The vertex shader passes one float (the share); the fragment shader rebuilds
the folded normal from `TANGENT`. `wind_turn` is now off by default (F7 →
Wind → Blades, or Esc → Debug); key 4 toggles the fold. `wind_fold_amount` 1.0 is
a first guess, to tune by eye.

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800. The machine drifted
during these runs; fold off and on alternately:

| | grass (ms) |
|---|---|
| before (turn on, commit 07b0720) | 0.675 / 0.676 |
| fold off | 0.675 / 0.697 / 0.677 |
| fold on | 0.695 / 0.665 / 0.658 |

Noise about 0.02 ms today; the fold's cost is below it. No shader errors.
Budget (0.70 ms) OK in every run of this version. Unit tests 88 passed; smoke
`menu` passed.

## Image diff

Spawn, default pose.
- `scene-none.png` (fold and turn off) against `scene-after.png` (fold on):
  mean 1.2 % (MAE), the field 1.3/255 lighter on average. Bent blades are
  lighter and flatter toward their tips, upright ones unchanged.
- `scene-before.png` (turn on, the old default) against `scene-after.png`:
  mean 1.7 %, at most 218/255: the turned blades are back at their own
  facing.
How it looks in gusts is motion; judge it in the game with key 4.

## Squared (wind_fold_power)

In the game every slightly bent blade got a little lighter, so the whole
field brightened. The share now goes with the lean's sine to the power
`wind_fold_power` (default 2), and `wind_fold_amount` went from 1 to 2 so a
blade laid over at sin 0.5 folds as before: sin 0.2 now folds 0.08 instead
of 0.2, sin 0.7 0.98 instead of 0.7.

Spawn, against `scene-none.png` (luma change, share of pixels):

| | > 0.5/255 | > 3/255 | > 10/255 | > 25/255 | mean (lighter) |
|---|---|---|---|---|---|
| linear, amount 1 (`scene-linear.png`) | 38.9 % | 20.6 % | 9.0 % | 2.7 % | 1.27/255 |
| squared, amount 2 (`scene-squared.png`) | 35.3 % | 17.9 % | 8.5 % | 3.2 % | 1.29/255 |

Fewer small changes, more large ones; the mean is unchanged at these
values. Bench: grass 0.679 / 0.683 ms, within budget, no shader errors.
