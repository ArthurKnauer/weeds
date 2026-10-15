# Canopy shadow: the lifted ground shadows the grass instead of the blades

(Final version: no dither, lift 0.78; see the follow-up at the end.)

**Change:** research doc G11, Ghost of Tsushima as reported. The grass no
longer casts its sun shadows blade by blade. In the shadow pass only
(orthographic projection) the terrain's vertex shader lifts the ground near
the player to `canopy_lift` (0.85) × the canopy height. The canopy height is
`blade_height` × `grass_height_noise`, at mip 1.5 so the 3 m grid doesn't
alias the 1.5 m patches. The terrain's pixel shader discards all but
`canopy_shadow_cover` (0.85) of that lifted ground in a world-fixed dither
of 1/32 m cells, which the shadow filter averages into partial shade. The
lift is full up to 20 m from the player and gone by 35 m. Normal rendering
keeps the real ground. The grass's own shadows are off
(`ShadowCastingDistance` 0; at 0 no chunk casts any more, before the
player's own chunk still did).

For the ground's shadow pass, the height-noise uniforms and
`grass_height_noise` moved from grass_common.gdshaderinc to
grass_canopy.gdshaderinc. `Terrain` now copies `height_noise_size`,
`height_spread` and `dry_growth` from the grass.

Controls: F7 → Light → "Sun shadows of the grass": blades cast within (m),
canopy shadow on/off, height share, full up to / gone at.

**Variants** (`--bench=5`, RX 6800, two runs; grass at 0.7 m / 70 per m²):

| variant | frame with grass | grass |
|---|---|---|
| A: blade shadows within 10 m (before) | 2.829 / 2.824 ms | 1.551 / 1.546 ms |
| B: canopy (lift 0.6, cover 0.6) + blade shadows 10 m | 2.841 / 2.835 ms | 1.547 / 1.541 ms |
| C: canopy, no blade shadows | 2.581 / 2.580 ms | 1.285 / 1.284 ms |
| **after:** canopy (lift 0.85, cover 0.85), no blade shadows | **2.581 / 2.575 ms** | **1.284 / 1.280 ms** |

The frame is 0.25 ms (9 %) cheaper. The canopy costs the ground +0.016 ms
(frame without grass 1.278 → 1.295 ms). The budget drops to 1.41 ms.

**Tuning the look:** the canopy has to darken the grass as the blade shadows
did. Median brightness of the grass (rows 450–840), golden hour:

| | median |
|---|---|
| blade shadows (A) | 0.222 |
| no grass shadows at all | 0.253 |
| canopy lift 0.6, cover 0.6 | 0.244 (a third of the blades' darkening) |
| canopy lift 0.85, cover 0.85 | **0.223** |
| canopy lift 1.0, cover 1.0 | 0.200 |

**Images:**
- `near-blades-canopy-none.png`: near grass with blade shadows, the
  canopy, and no grass shadows, left to right. The canopy reads like the
  blade shadows; without either, the grass brightens and the ground
  speckles through.
- `before.png` / `after.png` and the morning pair. Diff: golden hour mean
  1.2/255; morning mean 2.8/255, slightly darker
  (`morning-blades-vs-canopy.png`).
- Lost: the crisp shadows of single blades right at the feet.

## Follow-up: no dither

In the game the dither flickered in some patches while moving. The holes
are fixed to the world, but Godot re-fits the shadow cascades as the camera
moves, so their texel grid slides over the 3 cm pattern: where a texel is
about the size of a cell, it lands on a hole in one frame and on ground in
the next. Without the dither the canopy looked fine, so it was removed: no
cover slider, no `discard` in the ground shader.

Without holes the canopy darkens a little more, so the lift went from 0.85
to 0.78 to match the blade shadows again. Median of the grass: 0.222
(blade shadows: 0.222); morning 0.366 (0.369). `after.png` and
`morning-after.png` show this final version.

Same-session bench, two runs each:

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before: blade shadows within 10 m | 2.799 / 2.793 ms | 1.212 / 1.211 ms | 1.587 / 1.582 ms |
| **canopy (lift 0.78), no dither, no blade shadows** | **2.521 / 2.523 ms** | 1.214 / 1.214 ms | **1.308 / 1.309 ms** |

The frame is 0.27 ms (10 %) cheaper, and the canopy costs the ground
nothing measurable. (The dithered version's +0.016 ms on the ground came
from the `discard`.) Budget: 1.44 ms.

## Follow-up: soft canopy shadow with two suns

The solid canopy shadow is all or nothing, and dithering it into partial
shade failed:
- **Random dither:** flickered while moving.
- **Ordered (Bayer) dither:** steady, but under a low sun the periodic holes
  stretch into parallel bright and dark stripes ("rays").

What we want instead is `sun × shadow × (1 − factor × canopy shadow)`.
Godot gives a light one shadow map and no way to weight a second one, but
light adds up. `CanopyShadow` (on the new `Sun/CanopySun` node) therefore
splits the sun into two lights with the same direction:

| light | energy | casts shadows from |
|---|---|---|
| Sun | (1 − factor) × total | everything except layer 20 |
| CanopySun | factor × total | layer 1 (ground, flowers) and layer 20 (the canopy) |

- **The canopy:** a shadow-only copy of the terrain grid (84 m, 3 m steps)
  on layer 20, a child of the Terrain so it follows its snapping. It uses
  the terrain material with `instance uniform canopy_caster`, which lifts
  it to `canopy_lift` × the canopy height. The real ground's shadow pass is
  no longer lifted.
- **Shadow range:** the canopy sun casts shadows within `canopy_shadow_end` +
  5 m (two cascades).
- **Lighting presets:** they keep setting the Sun. When its energy changes
  from outside, the controller takes it as the new total. The split starts
  on the first frame, after SceneSettings has captured golden hour from the
  whole sun.
- **The sky:** it read only the first directional light, so the clouds went
  grey; it now sums the two suns.

Controls: F7 → Light → "Sun shadows of the grass" → canopy shadow on/off and
canopy shadow strength (0.75 by default).

**Result, factor 0.75:**
- **Brightness:** grass median 0.232 in golden hour (solid canopy 0.222,
  blade shadows 0.222) and 0.368 in morning light. Factor 1.0 gives 0.208,
  factor 0.5 gives 0.235 (`two-suns-factor-*.png`, measured before the sky
  fix).
- **Sky and far field:** identical to the solid version.

**Cost** (`--bench=5`, two runs):

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| blade shadows within 10 m (the original) | 2.796 ms | 1.212 ms | 1.585 ms |
| solid canopy, one sun | 2.522 ms | 1.214 ms | 1.309 ms |
| **two suns, factor 0.75** | **2.689 / 2.694 ms** | 1.310 / 1.316 ms | 1.379 / 1.378 ms |

The second sun costs 0.17 ms over the solid canopy: a second shadow render
and a second directional light in every lit pixel. It is still 0.10 ms
cheaper than the blade shadows. Budget: 1.52 ms.

**Watch for:**
- **Far hill shadows:** beyond 40 m the canopy sun casts no shadow, so its
  share also lights far hill shadows. Not visible from the default spawn.
- **Main shadows:** the main sun now shares the directional shadow atlas with
  a second light, so its own shadows may be slightly coarser.
