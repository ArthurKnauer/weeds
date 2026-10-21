# Relit towers shading each other

## What changed

- **50 towers** (`CloudField.TowerCount`, F7 → Sky → "More towers"): the
  first (35 km, 3×) and 49 copies of the card scattered around it by
  `TowerField.Scatter` (seed 1): ±40° bearing, 15–90 km, 0.4–2×, half
  mirrored. `MAX_CLOUDS` 200 → 256 (50 tower slots, the photo cards keep 206).
- **Cloud-on-cloud shadows** (`CardShadow`, `six_way_sun_through` in
  `shaders/sky.gdshader`): per pixel of a tower, the ray towards the sun is
  followed to the planes of the towers that may shade it; their alpha there
  (blurred by `TowerShadowSoftness`, 300 m: the cards are flat, the clouds
  deep) dims the sunlight, not the skylight. The offset falls out of the
  geometry: sun above → the shadow lands lower, below → higher; in front
  light the front towers shade the ones behind.
- **Occluder lists** (CPU, `CardShadow.Occluders`): up to 4 per tower; a
  pair is listed when the receiver's rectangle moved along the sun overlaps
  the occluder (conservative, tested). Rebuilt only when the sun or the
  towers' settings change: the towers move with the viewer, and the eye's
  height shifts them all alike, so walking never rebuilds them.
- `--tower-count=N`, `--tower-shadows=on|off`.

## Cost

`--perf-dump`, default view (50 towers filling the sky), RX 6800:

| | GPU total | relit towers | Clouds CPU |
|---|---|---|---|
| shadows off | 2.16 ms | 0.14 ms | 0.02 ms |
| shadows on | 2.20 ms | 0.18–0.19 ms | 0.03 ms |

Rebuilding the lists (2 450 pairs, when the sun or a tower setting changes)
costs ~0.8 ms once in the Debug build. Grass bench: budget OK (2.247 ms
frame with grass).

## Image

`towers-{255,290,110}-shadows-{off,on}.png` (gitignored; `towers-{290,110}-shadows-off-on.jpg`, off left): 255° (default view) and 290°
back light: towers in another's shadow lose their silver lining, lower
towers darken, the outer outlines keep theirs. 110° front light: the front
towers cast shadows onto the faces of the ones behind; these read as dark,
bluish blotches (only skylight left). Real ones would be greyer and softer:
light spreads into a cloud's shadowed part from its lit parts.
