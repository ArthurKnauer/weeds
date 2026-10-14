# Grass shadows fade out instead of switching per chunk

**Problem:** reported while walking. Grass shadows ended at `ShadowCastingDistance`
(10 m), measured to each 12 m chunk's nearest point, so whole chunks switched
their shadows on and off. Patches of shadow popped in and out.

**Change:** the usual remedy, a dithered or stochastic LOD crossfade, as done
for the grass density itself. In shadow passes (orthographic projection)
each plant stops casting at a random distance between
`ShadowDistance − ShadowFadeLength` and `ShadowDistance`: 6 m to 10 m
(`grass_shadow_keep` in grass_common.gdshaderinc). The shadows thin out one
blade at a time. `GrassField` drives the band (`shadow_fade_start` / `_end`,
driven parameters).

A chunk now casts while its nearest point is within `ShadowDistance + UpdateDistance`.
- **Switching on:** a chunk only starts casting when all its plants are at
  least `ShadowDistance` away, where none casts anyway.
- **Switching off:** it only stops casting when none of its plants can still
  cast.

So the chunk switches themselves are invisible. The flowers (cards) use the
same fade.

**Bench** (`--bench=5`, RX 6800, two runs, the new grass defaults: 0.7 m
blades, 70/m²):

| | grass ms |
|---|---|
| before (chunk switch at 10 m) | 1.585 / 1.587 |
| after (fade 6–10 m) | **1.549 / 1.547** |

It's slightly cheaper: plants past 10 m in casting chunks used to cast too,
and now they collapse early in the shadow pass. Budget: 1.70 ms.

**Image:** at the default spawn, 56 k pixels changed, mean 0.07/255 (morning:
47 k, mean 0.075/255). These are the shadows of blades 6–10 m away thinning
out. Before and after look the same. The popping itself only shows while
moving.
