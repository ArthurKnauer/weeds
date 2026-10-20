# Glints: far blades and far ground sparkle toward the sun

## What changed

Far away a pixel covers many blades, and the few that mirror the sun light
it up. The far ground had a dim, smooth specular and the far blades' own
specular faded out (10 → 60 m) because, sub-pixel, it only shimmered.
`shaders/glints.gdshaderinc` (globals `glint_strength` 0.1,
`glint_density` 1 per m², `glint_roughness` 0.5, `glint_twinkle` 0.5
redraws/s; F7 → Light → Glints) draws them statistically:

- **Far ground** (`terrain.gdshader`, where it stands for the canopy): cells
  fixed in the world, about a pixel across (powers of two, blended between the
  two nearest), up to 2 along the footprint's long axis; each draws a Poisson
  count around density × area. The sun's reflection off a facet (GGX,
  f0 0.04) is scaled by count / mean: 1 on average, 0 in most cells, bright in
  a few. Skipped where the facet lobe is under 1 % of its peak.
- **Far blades** (`grass.gdshader`, per vertex): each blade is a facet that
  glints with probability density / blades per m² there (after the distance
  thinning), over its mean. It fades in exactly as the blade specular fades
  out (`specular_fade_start` → `_end`), so the sparkle continues where the
  sheen ends.
- **Twinkle:** each cell or blade redraws at its own phase, crossfading.

Found on the way: `PROJECTION_MATRIX[1][1]` is negative in Godot's
fragment shader (Vulkan y flip); the pixel angle takes its `abs`.

First versions, both too slow: per-pixel cells on the blades too
(+0.23 ms at the spawn, +0.34 ms facing the sun, 4 cells per footprint,
no lobe cut-off); with cut-off and 2 cells +0.07 ms, all of it the blades'
fragments (the ground's share hid behind the grass pass).

## Bench

RX 6800 (RADV), `--fixed-fps 60 --disable-vsync -- --bench=5 --bench-quick`,
old and new shaders alternated (the GPU drifts ~0.05 ms over an hour).
Sunward: `--pos=96.5,87.9 --yaw=344 --pitch=0`.

| | frame with grass, old | new | cost |
|---|---|---|---|
| default spawn | 2.113 / 2.114 | 2.125 / 2.129 | +0.013 |
| facing the sun | 2.114 / 2.123 | 2.141 / 2.139 | +0.022 |

Without grass the ground's glints cost +0.08 ms (1.49 → 1.57 at the spawn),
hidden behind the grass pass when it draws. Full `--bench=5`: grass 0.555 /
0.552 ms (the grass number drops because the ground it hides got dearer),
budget OK. Unit tests: 100 passed.

## Image

`yaw<deg>-before/after.png` at the sunward spot, `default-before/after.png`:

| view | pixels differ | RMSE |
|---|---|---|
| yaw 74 | 0.46 % | 0.0002 |
| yaw 164 | 0.35 % | 0.0001 |
| yaw 254 | 0.23 % | 0.0006 |
| yaw 344 (toward the sun) | 1.47 % | 0.0070 |
| default spawn (sun in view) | 1.01 % | 0.0061 |

Sparkles on the blades and the far ground below the sun, nothing away from
it. Crops: `sun-crop-before.jpg` / `sun-crop-after.jpg`. Defaults from a sweep:
strength 1 (density 8, roughness 0.3) and 0.2–0.3 (density 0.5–2, roughness
0.35–0.4) looked like glittering water; 0.1 / 1 / 0.5 kept. Not judged in
motion (twinkle).
