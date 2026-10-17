# Shading debug views (key P)

P steps through the parts of the shading on the grass, flowers, ground and
the fade ball (key 5);
Shift+P steps back, Ctrl+P goes to the scene. The pause menu's Debug tab also has the list,
and `-- --shading-view=<key>` starts in a view. Code: `scripts/ShadingView.cs`
and `shaders/debug_view.gdshaderinc`.

| # | view | shows |
|---|------|-------|
| 1 | scene | the normal image |
| 2 | albedo | ALBEDO as colour |
| 3 | normals | final world normal (after the blend toward the field normal), xyz as rgb |
| 4 | plant normals | the plant's own normal, before that blend |
| 5 | roughness | ROUGHNESS, 0..1 as black..white |
| 6 | specular (F0) | SPECULAR input |
| 7 | ambient occlusion | AO |
| 8 | diffuse light | sun, canopy shadow, rim, light through plants and sky ambient, on a white albedo |
| 9 | specular light | sun highlights and sky reflections only |
| 10 | light through plants | the light from the side away from the sun (blades, far canopy BACKLIGHT), on a white albedo |
| 11 | emission (fuzz) | EMISSION: the sky fuzz |

## How it works

Each view is a variant of the shader, built again with one `DEBUG_VIEW_*`
define (`ShaderVariants`, the same mechanism as `NEAR_FADE_COVERAGE` and
`GPU_DRIVEN`). The macros in `debug_view.gdshaderinc` are empty when no
define is set, so the scene view keeps the unchanged shaders. The first switch
to a view compiles its variant, which causes a short hitch.

- **Data views** (2–7, 11) write the value as EMISSION. They set albedo,
  specular, rim, transmission and the light from `light()` to zero, so nothing
  else reaches the pixel. SPECULAR = 0 also removes the sky reflection,
  because Godot's f0 and f90 are both 0 then. Scalar and direction values are
  sRGB-decoded first, so 0.5 shows as 0.5 on screen.
- **Light views** (8–10) keep part of `light()`'s output through
  `DEBUG_VIEW_LIGHT`, which accumulates correctly over both suns. The
  terrain's light through the canopy is found by running `canopy_light`
  again without BACKLIGHT and subtracting.
- During a view the camera gets its own environment: a black background, a
  linear tonemap, and no fog, glow or adjustments. The ambient and reflection
  still come from the sky (named explicitly, because "background" would now
  be black). The WorldEnvironment is untouched, so the tuning panel and the
  lighting presets keep writing to the real one. The motes sit on render layer
  20, which the camera leaves out during a view.

The fade ball has its own small shader (`shaders/fade_ball.gdshader`,
StandardMaterial3D's defaults with a colour). It has a `light()` only in a
view, so the scene view lights it the way Godot lit the StandardMaterial3D:
`ball-before.png` (StandardMaterial3D) and `ball-after.png` match pixel for
pixel (AE 0). `ball-sheet.jpg`: the ball in the scene and in each view.

Not covered: the sky and clouds (drawn black in a view), the motes (hidden)
and the distance markers (they still draw normally). Motion blur still runs
while you turn.

## Cost: none for the scene view

Bench (`--fixed-fps 60 --disable-vsync -- --bench=5`, RX 6800, 1920×1080),
GPU medians in ms:

| | frame with grass | frame without grass | grass |
|---|---|---|---|
| before (old code, re-run after the after runs) | 2.051 / 2.055 | 1.410 / 1.415 | 0.641 / 0.640 |
| after | 2.053 / 2.052 | 1.411 / 1.411 | 0.642 / 0.641 |

The noise between runs is about 0.005 ms. The first "before" runs measured
1.366 ms without grass, while the first "after" runs measured 1.41. Bisecting
(motes layer, HUD hint, terrain shader, each reverted alone) did not move it,
and re-running the old code then gave 1.41 as well: the GPU's clock state had
drifted between sessions. The table compares runs from the same session.
Budget: OK (0.70 ms).

Image diff: `scene-before.png` and `scene-after.png` match pixel for pixel
(AE 0). The after shot was taken before the HUD hint gained "P shading view",
so the diff compares the 3D scene alone.

`sheet1.jpg`: scene, albedo, normals, plant normals, roughness, specular.
`sheet2.jpg`: AO, diffuse light, specular light, light through plants, emission.

Tests: unit tests (85 passed; a new test checks that each view's define is in
the include), smoke `shading` (new: P, P, Shift+P, then Ctrl+P restores the shaders,
environment and motes) and `menu` passed.
