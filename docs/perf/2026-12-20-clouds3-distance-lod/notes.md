# SunshineClouds3: less detail with distance (Tailfin step 1)

2026-12-20, RX 6800 (RADV), Godot 4.8, 1600x900 window, `--clouds=volumetric3`,
our defaults. The to-do: `docs/sky-todo.md` → "SunshineClouds3: improvements
from Tailfin", step 1.

## What changed (`addons/SunshineClouds3/`, "Meadow patch (distance LOD)")

- **Footprint.** The view raymarch measures the angle a raymarch texel covers
  along its ray (the next full-res pixel row's ray, times
  `raymarch_resolution`); the footprint at distance t is t times it (at half
  resolution in this view about 3.4 mrad: 14 m at 4 km, 340 m at 100 km).
  Only the view march (and the sun march from its samples) uses it; the
  shadow map, skybox and sample points keep full detail.
- **Detail and curl fade out** between `detail_fade_start` (1) and
  `detail_fade_end` (8) footprints per detail-noise texel (detail tile
  1807 m / 128 texels = 14 m: from about 4 km to 33 km here). At 0 neither
  is read.
- **Steps grow** to `step_footprints` (1) footprints where that is longer:
  the cloud step (10 m) and the coarse step (3 to 103 m). The coarse hit's
  re-march compares with the grown cloud step. The multiple-scattering shape
  uses the step clamped at `cloud_step_size`, as upstream's skybox does, so
  that long steps don't brighten far clouds. At `step_footprints=0` the
  steps are upstream's.
- New settings in `SunshineClouds3.gd` → Quality: `detail_fade_start`,
  `detail_fade_end`, `step_footprints`, uploaded in the params block's
  formerly reserved bytes 192–200.

## Bench

`--bench=5 --bench-quick`, GPU median ms, two runs each (frame without
grass; cloud cost = volumetric3 − none):

| | before | after |
|---|---|---|
| frame without grass, volumetric3 | 5.347 / 5.342 | 3.430 / 3.429 (3.435 / 3.435 in two later runs, the last on the final code) |
| frame without grass, clouds none | 1.089 / 1.090 | 1.089 |
| **cloud cost** | **4.255** | **2.343 (−1.91 ms, −45 %)** |
| frame with grass, volumetric3 | 5.833 / 5.826 | 3.941 / 3.937 |
| grass (with − without), volumetric3 | 0.486 / 0.484 | 0.511 / 0.508 / 0.508 / 0.506 |
| grass over a clear sky | 0.494 / 0.492 | 0.493 |

Noise between runs: ≤ 0.006 ms. The grass budget (0.55 ms) holds and every
run exits with 0. Under the cheaper clouds the grass costs about 0.02 ms more,
close to what it costs over a clear sky (0.493). Under the heavier clouds
some of the grass cost overlapped with the clouds' compute.

Split (one run): detail fade alone (`--volumetric3=step_footprints=0`):
5.172, so −0.17 ms; the grown steps give the other −1.74 ms. Before the
change, the far rays at the horizon marched 10 m steps through cloud until
they ran out of `max_steps`.

No shader errors in any log. A changed `.glsl` only takes effect after a
reimport (`--headless --import`); a game run uses `.godot/imported`. A first
after-screenshot taken without one matched before.png exactly.

## Images

`before.png` / `after.png` (default view, gitignored; `before.jpg` /
`after.jpg` committed), `horizon-before.jpg` / `horizon-after.jpg` (crop
800x160+400+300), `diff-x8.jpg` (grey difference ×8).

Diff: 450 838 of 1 440 000 pixels differ at all, 23 237 by more than 2 %
(5/255), max 80/255:

| rows | > 2 % | max | what |
|---|---|---|---|
| 0–300 (nearer clouds) | 1 789 | 29 | edges of the mid-distance clouds (> 4 km), where the detail starts to fade |
| 300–420 (horizon) | 19 734 | 80 | the far deck: slightly smoother outlines, less fine detail |
| 420–440 | 1 714 | 74 | far clouds seen at the hill ridge |
| 460–900 (ground) | 0 | 5 | faint streaks of the sun shafts and screen-space cloud shadows, which read the cloud image |

Nothing differs near the camera beyond those 5 levels. In this scene no ray
meets the layer (floor 2000 m) closer than about 2 km. In the images the
change is hard to see: the far band is a little softer.

## Flicker: what could be measured

A still frame can't show flicker. `--write-movie` (180 frames, 60 fps, wind
on, still camera) measured the temporal noise, mean |frame − mean of its
two neighbours| in grey levels, frames 120–179. The far-cloud band is
rows 335–375, x 420–1180, clear of the grass ridge:

| | far clouds | mid clouds (rows 150–300) | top (60–150) |
|---|---|---|---|
| defaults, before | 0.368 | 0.182 | 0.122 |
| defaults, after | 0.376 | 0.183 | 0.123 |
| raw (`current_frame_weight=1,interlace=1`), before | 2.937 | 1.037 | 0.534 |
| raw, after | 3.048 | 1.081 | 0.541 |

With no detail at all (`layer.detail_strength=0`, defaults) the horizon rows
354–390 measured 0.882, against 0.888 with detail.

The "raw" rows have no accumulation, every texel traced each frame: a proxy
for what shows when the history is lost in motion. The change does **not**
reduce it; the larger steps add about 4 %. The detail noise isn't the source
of the horizon's per-frame noise (it is weak: `detail_strength` 0.099,
masked to the soft spans). The source is the sampling: jitter along the ray
and a random pixel per 2×2 block, over a base noise whose 130 m texels are
about 3 per footprint at the horizon.

Tried and dropped: Tailfin's wider edge. Averaging the cut `max(x, 0)` over
± `edge_softness` × the footprint in base-noise texels gives raw far-band
noise 2.684 at 0.05 and 2.187 at 0.15 (−9 % and −26 % against before). But
it fills the gaps between the far clouds: 82 151 and 274 955 pixels > 2 %,
and at 0.15 a hazy deck with vertical streaks. At the layer's extinction
(0.32/m) even the thin halo is opaque along a grazing path many km long.
Averaging the opacity, not the density, would be needed.

Whether the horizon flickers less in motion is for the user to judge in the
running game.
