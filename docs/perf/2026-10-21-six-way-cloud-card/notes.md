# Six-way cloud card: the relit tower

## What changed

The first relightable cloud card in the game (`docs/six-way-cloud-cards.md`):
the `f165_cloud7` cumulonimbus (10.9 × 9.6 km) as one more card in
`CloudField`, drawn by the photo-cloud loop of `shaders/sky.gdshader`
(`cloud_dir.w < 0`). It blends its six baked lightmaps by the sun direction
in card space (`shaders/six_way.gdshaderinc`), times `scale`, π (Cycles →
Godot light units) and the sun colour, plus skylight times alpha, and
composites premultiplied with the photo cards' haze and fade. It stands
35 km away at bearing 255° (left of the golden-hour sun in the start view),
its base at 1.5 km. `MAX_CLOUDS` 192 → 200 (one slot for the tower).

## Bench

RX 6800 (RADV), default spawn, `--bench=5`, `--fixed-fps 60 --disable-vsync`,
two runs each.

| | frame without grass ms | grass ms | frame with grass ms |
|---|---|---|---|
| before | 1.724 / 1.724 | 0.566 / 0.563 | 2.290 / 2.287 |
| after | 1.738 / 1.739 | 0.557 / 0.559 | 2.295 / 2.298 |

Noise: 0.000–0.003 ms between runs. The sky with the tower costs about
0.014 ms more (frame without grass); `--perf-dump`'s toggle measures the
tower at 0.04 / 0.05 ms (in the start view, where it covers about 2.5 % of the
screen). Grass cost unchanged (budget 0.70 ms: OK). No shader errors.

## Image

`default-before.png` / `default-after.png`: 137 814 pixels differ (6.6 %).
The tower itself (upper left, behind the nearer photo puffs), and up to
2 levels of 255 elsewhere (85 682 pixels outside the tower's box): the sky's
radiance map now holds the tower, so the ambient light on the grass and
hills shifts slightly. With the tower switched off the new build matches
`default-before.png` pixel for pixel (`default-tower-off.png`), so nothing
else changed.

`tower-110.png`, `tower-200.png`, `tower-290.png` (`--tower-bearing=B
--yaw=-B --pitch=8`, crops in `tower-front-side-back.jpg`): the tower with
the sun (bearing 290°, 14° up) behind the viewer (front-lit, uniformly
white), to its right (lit right side, shaded left) and behind it (dark core,
bright rim: the silver lining). `default-after-crop.jpg`: the start view's
tower, lit from behind and the right.
