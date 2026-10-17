# Blades shaded by their own facing only

**Change:** of the three `blade_shading` modes
(docs/perf/2026-10-17-blade-normal-own-facing), "own" looked best in the game:
blades to the sides catch the sun at a specular angle and glint too, not only
those under the sun. It is now the only behaviour: `view_thicken` turns the
geometry's width axis, and the normal, the rounding and the anisotropy
frame keep the blade's own. Removed: the mode uniform and its F7 row, the
split path in `fragment()`, `v_diffuse_normal` (a varying slot is free
again), `GRASS_DIFFUSE_NORMAL` and `canopy_light_split`
(`canopy_light.gdshaderinc` and `grass_shading.gdshaderinc` are back to
their state before the modes).

This changes the default image: the default was "turned".

## Bench

`dotnet build; godot --path . --fixed-fps 60 --disable-vsync -- --bench=5`,
RX 6800, default settings. "Before" is the code with the modes, set to
"own"; runs alternated in the third pair.

| GPU median, ms   | before (own mode)     | after                 |
|------------------|-----------------------|-----------------------|
| grass            | 0.695 / 0.679 / 0.689 | 0.664 / 0.667 / 0.679 |
| frame with grass | 2.056 / 2.087 / 2.054 | 2.076 / 2.078 / 2.043 |

Maybe ~0.015 ms cheaper (fewer registers), about the GPU's drift this
session (~0.02 ms). No shader errors; budget (0.70 ms) unchanged.

## Images

- `shading-own-before.png` / `shading-own-after.png`: identical but for one
  channel of a handful of pixels by 1/255 (compiler reordering).
- `shading-turned-before.png` (the old default) / `shading-own-after.png`:
  5.4/255 mean difference, all grass, sky identical. As in
  `../2026-10-17-blade-normal-own-facing/crop-turned-own-split.jpg`
  (top and middle strips).
