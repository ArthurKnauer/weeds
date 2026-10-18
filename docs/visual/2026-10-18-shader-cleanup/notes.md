# Shader cleanup after the wind fold work (2026-10-18)

A cleanup with no change in behaviour, after a day of iterating on the blade
shaders:

- `wind_dir()` in `wind.gdshaderinc` replaces four copies of
  `normalize(wind_direction + vec2(1e-5, 0.0))` (grass_common, grass_blade,
  canopy_sim, motes' `mote_wind_dir`).
- `grass_plant_gradient` and `grass_sheen_factor` in `grass_shading` replace
  the root-to-tip blend and the gust sheen, which were copied in
  `grass.gdshader` and `grass_cards.gdshader`.
- `BLADE_VIEW_*` constants name `blade_view`'s values (they follow
  `ShadingView.BladeViewDefines`, which now points at them).
- `grass_sway_relative_height` is computed in one place; the `grass_sway`
  comment is back above `grass_sway`, not above the frequency factor.
- The out-of-date header of `grass_blade.gdshaderinc` (it still described
  the CPU-driven chunks running it per vertex) and the unevenly wrapped
  comments are fixed.

## Bench

`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800 (RADV), GPU medians.

|              | before | after (run 1) | after (run 2) |
|--------------|-------:|--------------:|--------------:|
| frame        | 2.115  | 2.116         | 2.115         |
| grass        | 0.671  | 0.671         | 0.671         |
| grass compute| 0.073  | 0.073         | 0.073         |

Noise ~0.005 ms. Within budget (0.70 ms).

## Image diff

`spawn-before.png` vs `spawn-after.png`: 0 pixels differ (AE).
