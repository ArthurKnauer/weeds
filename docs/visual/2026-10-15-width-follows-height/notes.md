# Blade width follows blade height

**Problem:** a blade's width did not depend on its height. The height varies
with the patch noise (0.3–1.6 × `blade_height`, more when dry), ±35 % per
blade and the tuft factor, while the width only had its own ±30 % random. The
taper runs over the normalised t, so a short blade was a tall blade squashed
vertically: just as wide, so short patches looked stubby.

**Change:** `width_follows_height` (grass shader, tuning panel under
Blades → Shape, default 0.5) scales the width by
`(grown / blade_height)^width_follows_height`. `grown` is the height before
the LOD `keep` shrink, so blades fading out before the cull keep their width
(the distance widening stays as before). At 0 nothing changes. At 1 the
blade's shape stays the same whatever its height. 0.5 is in between: a
blade at 0.5 × the height is 0.71 × as wide.

## Images

Spawn (`spawn-*`) and the spawn at `--pitch=-50` (`down-*`), `--fixed-fps 60`.
`*-comparison.jpg`: left before, right after. `down-crop.jpg`: a full-res
crop of the near grass.

**Diff:**
- **spawn:** 44 % of pixels differ, mean 2.8/255.
- **down:** 66 % differ, mean 3.8/255.

This is the intended change. In the crop, the short blades are visibly
narrower and the tall ones a little wider. Slightly more ground shows
through, and the mean luma rises a little: spawn 0.491 → 0.497, down
0.238 → 0.244.

## Bench

`--bench=5`, `--fixed-fps 60 --disable-vsync`, RX 6800, two runs each:

| | grass (ms) | frame with grass | without grass |
|---|---|---|---|
| before | 1.234 / 1.235 | 2.416 / 2.418 | 1.183 |
| after | 1.175 / 1.181 | 2.356 / 2.363 | 1.181 / 1.183 |

−0.057 ms (noise ±0.003). Most blades are below `blade_height`, so on
average they are narrower and cover fewer pixels. Budget lowered 1.33 → 1.30 ms (about 10 % above). No
shader errors. Unit tests: 70 passed.
