# Blades look convex from the back too

**Bug:** `normal_rounding` tilts a blade's normal outwards across its width,
`flat + side * (UV.x - 0.5) * 2 * normal_rounding`. On back faces the fragment
shader negated the whole normal, the tilt included, so every blade seen from
its back was shaded as concave: lit on the edge away from the sun. Seen with
the "Blade debug" tuning preset (wide, still blades, rounding 4): two upright
blades side by side, one lit on the sun's side, the other on the far side.
At the default rounding (0.6, edges tilted ~30°) it is subtle.

**Fix:** a second varying carries the flat blade normal. Back faces mirror
the interpolated normal across the blade's plane (negate only its flat part),
so the tilt still points outwards. Front faces keep exactly the old normal.

It also matters for `view_thicken = 1`: an edge-on blade that turns past the
camera swaps its width axis by 180°, i.e. the same quad mirrored, front and
back swapped. With this fix its normals are the same on both sides of the
switch, so the swap is invisible.

## Bench

`dotnet build; godot --path . --fixed-fps 60 --disable-vsync -- --bench=5`,
RX 6800, default settings.

| GPU median, ms   | before        | after                 |
|------------------|---------------|-----------------------|
| grass            | 0.639 / 0.644 | 0.668 / 0.652 / 0.653 |
| frame with grass | 2.052 / 2.056 | 2.079 / 2.064 / 2.061 |

Noise between runs ~0.01 ms (one outlier after: 0.668). About +0.01 ms for
the extra varying, within the budget (0.70 ms). No shader errors.

## Image diff

`before.png` / `after.png` at the default spawn: 28 % of pixels differ by
more than 1 %, mean absolute difference 3.7/255. Only grass changes (the sky
is identical): the blades that show their back face, about half of them, now
have their lit edge on the other side. `crop-before-after.jpg`: near blades,
before left, after right.
