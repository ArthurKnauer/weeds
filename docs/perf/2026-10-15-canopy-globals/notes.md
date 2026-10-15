# Canopy uniforms as globals, CanopyShadow owns the sun (R2)

**Change (a refactor, the image is meant to stay):**

- The 15 uniforms of `grass_canopy.gdshaderinc` (fuzz, occlusion, height
  noise, `blade_height`, far shading filter) are global shader parameters in
  project.godot instead of material uniforms that `Terrain._Process` copied
  from the grass material every frame. Grass, flowers and ground read the
  same values; the flowers keep their own `dry_growth` (0.1,
  `CANOPY_OWN_DRY_GROWTH`). `fuzz_color` is stored linear (the F7 picker shows
  sRGB) so the shaders need no per-pixel conversion.
- `CanopyShadow` owns the sunlight: lighting presets set `TotalEnergy` and
  `SunColor` through it, and its setters push the split at once. It no longer
  has a `_Process` (no `IsEqualApprox` change detection, no per-frame copy of
  colour, shadow blur and `canopy_shadow_end`). The canopy fade-out distance
  is its `FadeEnd`, which sets the terrain's `canopy_shadow_end`.

**Bench** (`--bench=5`, RX 6800, 1600x900, Balanced, golden hour; two runs each):

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before | 2.683 / 2.682 ms | 1.308 / 1.306 ms | 1.376 / 1.376 ms |
| after | 2.697 / 2.703 ms | 1.308 / 1.311 ms | 1.390 / 1.392 ms |

Noise between runs: about 0.003 ms (a third baseline run: 2.680 / 1.374).
No shader errors. The grass costs about 0.015 ms more. Experiments:

| variant | frame with grass | grass |
|---|---|---|
| globals, `fuzz_color` sRGB converted per pixel | 2.703 / 2.704 ms | 1.388 / 1.389 ms |
| globals, `fuzz_color` linear (**after**) | 2.697 / 2.703 ms | 1.390 / 1.392 ms |
| the four vertex-stage values (height noise) as material uniforms | 2.703 / 2.706 ms | 1.396 / 1.396 ms |
| all 15 as material uniforms again (same shader otherwise) | 2.688 / 2.688 ms | 1.382 / 1.382 ms |

So the cost is reading the globals (a storage buffer) in the pixel shaders,
about 0.01 ms; the remaining ~0.007 ms comes with the changed shader code.
Within the budget (1.52 ms).

**Images:** `before.png` / `after.png` (golden hour) and `before-morning.png`
/ `after-morning.png` (`--lighting=Morning`). Two identical before runs match
pixel for pixel. Before vs after: 2 pixels (golden hour) and 1 pixel
(morning) of 1.44 M differ, each by one level in one channel, scattered in
the mid-distance grass: the shaders now read the values from the global
buffer, and the compiled code rounds differently in rare cases. (Storing
`fuzz_color` in sRGB and converting it in the shader gave 6 and 7 such
pixels: the GPU's `pow` differs from the CPU conversion Godot applies to a
`source_color` material uniform.)
