# Wind turn: target the wind's axis, not the bend (flicker fix)

`wind_turn` (key 4, `docs/visual/2026-10-17-wind-turn`) turned each blade
toward `b.bend - lean`, with the side picked by
`dot(target, facing_xz) < 0`. That bend still holds the per-blade flutter
across the wind (`flick.y`, 2-3 Hz noise around zero). For a blade standing
across the wind the along-wind part adds almost nothing to the dot product,
so the flutter's sign picked the side. The blade jumped between turned
+theta and -theta (about 90 degrees apart in a full gust at `wind_twist` 0.5)
several times a second, and its shading flickered with it.

Now the target is the wind's axis (`wind_direction`), on the side nearer the
blade's own facing. With a steady wind each blade turns the same way in every
gust. The amount still follows the slow gusts. The push and the trampling no
longer turn blades (they only bend them).

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, two runs each.

| | grass (ms) | grass compute (ms) | frame with grass (ms) |
|---|---|---|---|
| before | 0.678 / 0.675 | 0.074 / 0.074 | 2.123 / 2.124 |
| after | 0.675 / 0.676 | 0.074 / 0.074 | 2.119 / 2.118 |

Noise about 0.003 ms: no measurable change. No shader errors. Budget
(0.70 ms): OK. Unit tests: 88 passed.

## Image diff

`scene-before.png` against `scene-after.png` (spawn, default pose): the sky
and hint bar match. Over the field mean 0.3 % difference, at most 184/255:
blades that turn differently because their target is now the wind's axis
instead of the gust's instantaneous bend direction, a few to the other side.
Expected; the look of the turn in a still frame is the same. The flicker
itself is motion; judge it in the game with key 4.
