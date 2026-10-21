# Tower shadows: occluders turned towards the sun

## What changed

- **Sun-facing occluders** (`CardShadow.Hit`, `six_way_shadow_hit`): for its
  shadow, a tower stands as a billboard turned towards the sun (the
  shortest rotation from facing the viewer), so the sun sees it face-on.
  Before, the sun ray met the occluder's own (viewer-facing) plane, which
  in side light is seen nearly edge-on: its silhouette smeared into long,
  distorted shadows. The silhouette is still the one the viewer sees: right
  in back and front light, plausible in between.
- **Depth fade**: the plane through the occluder's centre cut the towers
  around it in straight lines (shadow on one side, none on the other). The
  billboard now stands for a cloud as deep as it is wide: the shadow builds
  up over that depth past the centre. The card's edges (the bake's flat
  base, a clipped wisp) fade out too.
- **Flat occluder lists**: 4 occluders per tower dropped 157–215 of them
  with 50 towers (up to 23 candidates each); now a start/count per tower
  into one array of 1 024 indices (`occluder_indices`), mapped to this
  frame's slots every frame (drifting photo cards move them), searched only
  when the sun or the towers' settings change.

## Cost

`--perf-dump`, default view (50 towers filling the sky), RX 6800:

| | GPU total | relit towers |
|---|---|---|
| shadows off | 2.16 ms | 0.14 ms |
| shadows on, 4 occluders (before) | 2.20 ms | 0.18 ms |
| shadows on, all occluders (after) | 2.36 ms | 0.33 ms |

Clouds CPU 0.03 ms. Grass bench budget OK.

## Image

`towers-{200,110,290,255}-before-after.jpg` (before left; full PNGs
gitignored): side light (200°) without smeared or straight-edged shadows;
front light (110°) soft shadows on the towers behind; back light (290°,
255°): with every occluder counted, most of the 50-tower wall stands in
another tower's shadow and loses its lining, the sunward outlines keep it.
