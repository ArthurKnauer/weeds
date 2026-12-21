# Cloud shadows in the grass: one read per blade

2026-12-21, RX 6800 (RADV), Godot 4.8, 1600x900 window, `--bench=5 --bench-quick`,
GPU idle (gpu_busy_percent 0) before each set.

## Change

`shaders/grass.gdshader`: the cloud-shadow map (`cloud_sun()`) was read per
pixel in `fragment()` (GRASS_CLOUD_SUN). Now it is read once per blade at its
root in `vertex()` and passed in the spare `z` of the flat varying
`v_dither_keep_roll` (vec2 -> vec3, no new slot); `fragment()` copies it into
`v_cloud_sun` for `light()`. The cards keep the per-pixel read.

## Grass cost (ms, two runs each)

| | before | after |
|---|---|---|
| clouds on (`--clouds=on`) | 0.532 / 0.537 | 0.514 / 0.516 |
| clouds off (budget run) | 0.493 / 0.494 | 0.486 / 0.484 |

Noise ~0.005 ms. Clouds-on cost of the shadows in the grass: ~0.04 -> ~0.03 ms
(about half the clouds-on extra gone). Budget 0.53 ms OK (clouds off; already
~10 % above 0.485, left as is). No shader errors in the logs.

## Image diff

- `clouds-before/after.png` (default pose, clouds on): identical (AE 0).
- `noon-before/after.png` (`--sun=13,6,52 --pitch=-12`): 1 pixel differs
  (AE 0.99, RMSE 5e-5).

Neither pose has a cloud-shadow edge crossing the near grass, so the diff
shows that nothing else changed, not the edge itself. Expected there: a blade
straddling an edge takes its root's value instead of a gradient along it. The
map's edges are metres wide (texel size and softness), blades a few cm, so
the step is at most a fraction of the edge per blade; judged invisible.
