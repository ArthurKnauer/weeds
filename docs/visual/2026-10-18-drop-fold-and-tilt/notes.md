# Drop the wind fold and the gust shine tilt

Removed:
- `wind_fold`, `wind_fold_amount`, `wind_fold_power` (grass.gdshader): the
  shading-only fold, see `docs/discarded.md`.
- `field_tilt` ("gust shine tilt", grass_common.gdshaderinc) and
  `grass_field_normal`: the field normal tilted upwind in big patches by
  the gusts, a workaround for travelling shine from before the real blade
  normals carried it. The field normal is now the ground's slope normal, for
  blades and flower cards.

`wind_turn` stays off by default; key 4 toggles it again (as before the
fold). It made the field shinier under the sun, but it fights
`view_thicken` (blades swept through edge-on flip their face).

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, two runs each.

| | grass (ms) | grass compute (ms) | frame with grass (ms) |
|---|---|---|---|
| before (fold on, tilt 0.8) | 0.665 / 0.694 | 0.073 / 0.073 | 2.105 / 2.089 |
| after | 0.673 / 0.671 | 0.073 / 0.073 | 2.120 / 2.120 |

The before runs drifted within themselves (2.128 → 2.081); no measurable
change. No shader errors. Budget (0.70 ms) OK.

## Image diff

`scene-before.png` against `scene-after.png` (spawn): sky identical, hint
bar reads "4 wind turn". The field differs by 2.1 % (MAE), 3.0/255 darker on
average, at most 217/255: gust patches lose the upwind tilt's shine and bent
blade tips the fold's lightening.
