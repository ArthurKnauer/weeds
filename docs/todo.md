# To do / to check

Documented ideas not yet done, from `docs/grass-rendering-research.md`
(G1–G12), the 2026-10-14 review and our own measurements. Costs are grass
GPU time on the RX 6800 (`--bench=5`). Each performance change follows the
perf rule in `CLAUDE.md`.

## Performance

- [X] **Hardware variable-rate shading** (G6). Tried 2026-10-15; it's a debug
  toggle, off by default (Esc → Debug, `--vrs=`). 2×2 saves 0.34 ms of the
  frame, all of it in the sky, clouds and ground; the grass gains nothing.
  It costs stair-stepped grass highlights and black pixels at the flower
  cards (`docs/perf/2026-10-15-variable-rate-shading`). Sky-only VRS would
  save only about 0.1 ms, and a half-resolution sky pass 0.05 ms with
  blurrier clouds, so a depth-driven rate image is not worth building.
  "2×2 while turning" looks clean in motion; it was the default for a
  while on 2026-10-15, then off again.
- [X] **GPU-driven blades: per-blade culling and per-blade work once per
  blade** (G1, G10, Jahrmann). Done 2026-10-16: a compute shader culls the
  blades each chunk's LOD submits (thinning, frustum, shadow casters) and
  works the survivors out once (`grass_blade.gdshaderinc`, shared with the
  vertex shader through `GdShaderGlsl.cs`) into four indirect MultiMeshes
  (near/far segments, with/without shadows). −0.65 ms (1.29 → 0.64 ms,
  compute 0.07 ms included); 20 % of the submitted blades are drawn; the
  segment count now follows each blade's distance
  (`docs/perf/2026-10-16-gpu-driven-blades`). The estimate before was
  −0.2 ms (`docs/perf/2026-10-16-per-blade-work-estimate`): it left out the
  prepass and the off-screen blades.
- [ ] **GPU-drive the flower cards too.** `grass_cards.gdshader` still
  draws per chunk with its setup per vertex. The compute side would need a
  card variant of `grass_blade` and its own pack layout.
- [ ] **Grass submit CPU** (0.14 ms a frame, perf panel): reading ~90
  material and global values into the compute's uniform block each frame.
  Could read only what changed, if the tuning panel and presets reported it.
- [X] **Blades sorted spatially within a chunk** (Morton order; G10,
  Jahrmann). Done 2026-10-16: sorted within each LOD band, so the prefixes
  are unchanged; −0.09 ms (1.33 → 1.24 ms), same image
  (`docs/perf/2026-10-16-morton-order`).

Measured, not applied (revisit if the trade-off changes):

- [ ] **No streak highlights** (`ANISOTROPY`): −0.085 ms. Removes the glossy
  streaks toward the sun, so it's an artistic choice.
- [ ] **Cull edge-on blades** (G1): −0.047 ms. Thins the far field by 29 %.
- [ ] **1-segment far blades** (`FarBladeSegments = 1`): −0.07 ms more than
  2 segments, with more visible change (measured drawing per chunk; re-measure
  GPU-driven, where the switch now follows each blade's distance).
  GodotGrass's far mesh is the same idea (`grass_low.obj`, one segment), and
  Hexaquo's far blades are a single triangle.
- [ ] **No HSV colour round trips**: −0.025 ms if removed entirely.
- [ ] **Terrain reads dryness and clump from the baked world data**: −0.002 ms.
- [ ] **Terrain reads its slope from the baked field** (R6): +0.016 ms, slower
  than evaluating it (cache misses in the 2.9 MB field texture).
- [X] **Merge far chunks into super-chunks** (R9): obsolete. GPU-driven
  blades draw in four draws whatever the chunk count (693 → 201 draws in
  the scene); the flower cards still draw per chunk.
- [X] **Smaller chunks** (R9 finding): `ChunkSize = 6` measured grass 1.30 →
  1.155 ms (−0.14 ms) drawing per chunk, from 11 % fewer blades (finer LOD
  steps), but 4x the chunk streaming. GPU-driven, the extra blades a coarse
  LOD submits are culled in the compute pass instead: a finer `LodStep`
  (0.7) no longer saves anything (docs/perf/2026-10-16-gpu-driven-blades).
- [ ] **Canopy values as material uniforms again** (R2 trade-off): −0.015 ms
  grass. R2 made the 15 canopy uniforms global shader parameters (one source
  for grass, flowers and ground) and the grass got 1.376 → 1.391 ms: about
  0.01 ms from reading globals (a storage buffer) in the pixel shaders, the
  rest from the changed shader code. Material uniforms with all 15 back
  measured 1.382 ms. To win it back without the old per-frame copy: keep
  material uniforms and let one owner push every change to the grass, flower
  and terrain materials (the tuning panel and presets set values through
  it). Risk: anything that sets one material directly drifts out of sync
  again. Moving only the four vertex-stage values back didn't help
  (`docs/perf/2026-10-15-canopy-globals`).

## Look

- [X] **Re-test the pixel-width strips** (G5, Jahrmann) from an unobstructed
  view (`--pos`, `--yaw`, `--pitch`). The first test was rejected because
  flicker rose (`docs/visual/2026-10-14-pixel-width-strips`, with the patch),
  but near blades crossing the measured far band may have hidden the effect.
- [X] **Wind field shaped like real wind** (R1 in `docs/wind-research.md`):
  gusts stretched along the wind that form and fade as they travel, plus
  honami waves (crests across the wind, a few metres apart, frequency set by
  the plants, not the wind speed). Stateless; GPU and CPU (sound) together.
  Done 2026-10-15 (`docs/visual/2026-10-15-wind-field`): +0.02-0.03 ms grass.
- [X] **Damped per-blade response** (R2): a precomputed spectral motion
  texture (Habel 2009) sampled per blade along its own line. Lag, overshoot
  and a resonance by blade height instead of the sine flutter.
  Done 2026-10-16 (`docs/visual/2026-10-16-blade-sway`): key 4 toggles it,
  +0.03 ms grass.
- [X] **Canopy simulation around the player** (R3): a grid of coupled
  damped oscillators driven by the wind field. Inertia, propagating waves and
  trampled grass that recovers over seconds; R1's field beyond the grid.
  Done 2026-10-15 without trampling (`docs/visual/2026-10-15-canopy-sim`):
  key 3 toggles it, +0.04 ms.
- [X] **Trampled grass in the canopy simulation** (R3, Jahrmann's force map):
  the player's push written into the grid, recovering over seconds, instead
  of the per-blade push that springs back at once.
  Done 2026-10-16 (`docs/visual/2026-10-16-trampling`): a trample pass over
  the simulation grid presses the plants away from where the player passed
  closest (to either side of the path), deepest at the player, none at
  0.6 m, and lets them rise (1/e after 8 s); the body push stays. F7 → Wind,
  key 0 shows it on the ground; +0.01 ms.
- [ ] **Wind response by blade orientation and uprightness** (G8, Jahrmann).
  Blades edge-on to the wind, or already pushed flat, move less.
  - **Source:** [PP] (see "From GPU-driven grass outside Godot")
    [`GrassPhysics.compute` L78–L84](https://github.com/shaderw1tch/unity-interactive-grass/blob/4efb5ffcbce62aeefc0f551f8f2ff0ec9c3f0ae8/Assets/Scripts/Shaders/GrassPhysics.compute#L78-L84),
    Jahrmann's terms: the wind force × `(1 - |dot(ŵ, normalize(v2 - v0))|)`
    × `dot(v2 - v0, up) / h`. The first term uses the direction of the tip
    (v2 − v0), not the blade's facing: a blade already bent along the wind
    takes less. The second is uprightness: a flattened blade takes less.
  - **Ours:** `grass_bend` (`grass_common.gdshaderinc` L209–L243) adds the
    sway to `lean`, the push and `trampled`, and only clamps the sum at
    1.25. So a trampled or pushed-flat blade sways as much as an upright
    one. Our bend is stateless, so take the tip direction from the part
    that isn't wind: `rest = lean + push + trampled`. With that, the first
    term adds little to the second (the horizontal part of the tip
    direction is about `|rest| / 1.25`), so use uprightness only.
  - **How:** compute the push before the sway line, then
    `float upright = 1.0 - smoothstep(0.0, 1.25, length(rest));` and
    multiply the sway (`sway + ... * flick.y * 0.35`) by
    `mix(1.0, upright, wind_upright)` before `* wind_bend`. Uniform
    `wind_upright : hint_range(0.0, 1.0, 0.05) = 0.0` in grass_common's
    wind group; a row in Wind → "Blades". The facing part (blades edge-on
    to the wind) is "Blades turn into the wind" below.
- [ ] **Length-preserving blade curve** (G4, Jahrmann, AMD). A quadratic
  Bézier with Gravesen's length correction. The current bend only roughly
  preserves length (the "sag" term).
  - **Measured 2026-10-17** (arc length of `grass_bent_point` for
    `height` 1, integrated numerically): `bend` 0.25 → 1.006, 0.5 → 1.027,
    0.75 → 1.071, 1.0 → 1.144, 1.25 (the clamp, reached under the push and
    trampling) → 1.254. So bent blades are too long, by up to a quarter,
    and they don't shrink: the error is all one way.
  - **Source:** [PP] (see "From GPU-driven grass outside Godot")
    [`GrassPhysics.compute` L23–L41, L158–L175](https://github.com/shaderw1tch/unity-interactive-grass/blob/4efb5ffcbce62aeefc0f551f8f2ff0ec9c3f0ae8/Assets/Scripts/Shaders/GrassPhysics.compute#L23-L41):
    the arc length by 3-point Gauss–Legendre quadrature
    ([Pomax](https://pomax.github.io/bezierinfo/#arclength): nodes 0 and
    ±0.7746, weights 8/9 and 5/9), then both legs scaled by
    `original / current`. On our curve this matches the numbers above
    within 0.02 %. (Its code measures the old control points in 2D, so it
    corrects a frame late; measure the current bend.)
  - **How:** we needn't change the curve, only scale it. Since `bend` is in
    units of height and `sag` depends only on `bend`, `grass_bent_point`
    with `height / L(bend)` has exactly the length `height`. Add to
    `grass_common.gdshaderinc`:
    ```glsl
    // Arc length of grass_bent_point per unit height (3-point Gauss-Legendre).
    float grass_bent_length(vec2 bend) {
    	return (8.0 / 9.0 * length(grass_bent_tangent(bend, 0.5))
    			+ 5.0 / 9.0 * (length(grass_bent_tangent(bend, 0.1127017))
    					+ length(grass_bent_tangent(bend, 0.8872983)))) * 0.5;
    }
    ```
    and divide `height` by it inside `grass_bent_point` (both callers,
    `grass.gdshader` L128 and `grass_cards.gdshader` L144, and the shadow
    passes follow), or once per blade in `grass_blade()`. Per vertex it costs
    3 square roots per vertex; per blade it is free in the compute pass but
    would also shrink `v_depth` (canopy depth uses `b.height`). Start per
    vertex; bench. `grass_bent_tangent` is per unit height already, so the
    normals don't change.
  - **Image:** an intended change: bent blades get shorter, most in gusts
    and around the player. Pushed-flat blades lose up to 20 % of their
    reach, so `push_strength` or the trample depth may need retuning by
    eye. A uniform (`length_keep`, 0–1, mixing the divisor with 1) keeps
    the old look at 0 for the before/after screenshots.
- [ ] **Tufts mixed with single blades** (G7, Jahrmann). Some blades belong to
  no tuft; currently every blade belongs to one.
- [X] **Tufts on/off checkbox** in F7, to compare the tufts easily. It should
  also skip the tuft lookup when off.
- [ ] **Flowers in the grass canopy.** Grass blades are shaded by their depth
  below the surrounding grass (`grass_light_at_depth`). The flower cards
  still use their own height fraction (`grass_light_at_fraction`, with
  `occlusion_top`). A flower standing in tall grass should be shaded by the
  grass canopy. The cards already see the canopy globals (`blade_height`,
  `height_spread`, `height_noise_size`; they keep their own `dry_growth`, so
  use the global one for the grass canopy). Then compute the depth from the
  grass canopy height at the card's root.
- [ ] **Screen-space contact shadows in the grass** (G11, Ghost of Tsushima).
  Partly covered by the canopy-depth darkening.
- [ ] **Persistent trampling** (G9, Jahrmann). Trails stay down and recover
  slowly, using a decaying force map. A gameplay-feel feature. Within 32 m
  of the player this is the trample pass with a long `TrampleRecovery`;
  what's left is keeping trails once they leave the simulation window.
- [ ] **Shape blending at the 5 → 2 segment switch** (G3, Ghost of Tsushima).
  Skipped so far, because no pop was visible.
- [ ] **Far grass as texture slices** (G12, Boulanger et al. 2009). Low
  priority. Assessed 2026-10-15:
  - **Nanite Voxels are out.** They are built into Unreal's renderer, and
    Godot has no voxel rasterizer.
  - **Boulanger's slices would work in Godot.** A grid of alpha-tested
    vertical and horizontal quads in a ring from about 60 m, with textures
    baked from the blades through an orthographic `SubViewport`. Blades
    would thin out where the slices fade in, both dithered. The slices would
    need the same palette, dryness, height patches and gust sheen; wind
    could only shift their texture.
  - **Little to gain in speed.** Measured with the 0.7 m / 70 per m² defaults:
    grass costs 1.582 ms at 180 m (707 k blades), 1.430 ms at 100 m and
    1.351 ms at 60 m (454 k). So the blades from 60 to 180 m cost only
    0.23 ms, and alpha-tested slices cost something too. Cards cost 7–44 %
    more than blades here, from overdraw.
  - **Grazing angles:** slices seen almost edge-on near the horizon show
    up as lines.
  - **Beyond the grass, the ground already plays the far tier** (canopy
    colour, fuzz, sheen).
  - **The only real gain would be the look:** fuzzy grass silhouettes on
    far hill crests, where the ground's outline is smooth. Cheaper ways to
    get that: a few alpha-tested shells over the far terrain, or drawing
    the grass a bit further near the horizon line.
- [ ] **Per-object motion blur, once something moves on its own** (animals).
  The blur (`MotionBlurEffect`) only reprojects with the camera, so a
  running or flying animal would stay sharp, or be smeared by the motion of
  what is behind it. Godot can provide a velocity buffer
  (`CompositorEffect.NeedsMotionVectors`), and an opaque animal gets correct
  vectors in it (Godot keeps previous node and bone transforms). The snag is
  the grass and the flower cards: they render in the alpha pass, which
  writes no velocity (Godot turns motion vectors off there), so their pixels
  would carry the motion of the terrain behind them, wrong as soon as the
  camera moves sideways or forward. So keep the camera reprojection as the
  base and take the velocity only where something moves by itself, which
  needs those pixels marked: e.g. a stencil value on the animals' materials
  (Godot 4.5+), if a compositor effect can read the stencil; to check. The
  velocity buffer also costs a write for everything opaque (mainly the
  terrain): bench it. Do it together with the first animal, to test on.

### From GodotGrass (2026-10-17)

Ideas taken from [2Retr0/GodotGrass](https://github.com/2Retr0/GodotGrass)
(`assets/shaders/spatial/grass.gdshader`; see `docs/reference-projects.md`).
Each new uniform defaults to its "off" value, so the before/after screenshots
match pixel for pixel before tuning. Then tune by eye in F7 and hand over
motion changes with the slider to compare. Shader-only changes: run the
bench (perf rule) and `run_tests.tscn` (the compute passes compile from
these includes); skip the smoke test.

- [ ] **Blades turn into the wind.** GodotGrass turns each blade around its
  vertical axis toward the wind as the wind strengthens
  (`rotate_y(mix(own_angle, wind_dir, strength))`). We never turn
  `facing`: `grass_bend` adds the bend in any direction, so a blade edge-on
  to the wind bends within its own plane, which is stiff on a real blade.
  Real blades twist and fold over their flat face. In a gust, whole patches
  would turn their faces alike and change brightness through the real
  normals, which `wind_sheen` only fakes now. Complements G8 (wind response
  by orientation) and may make it unnecessary.
  - **Where:** `grass_blade()` in `grass_blade.gdshaderinc`, right after
    `b.bend = grass_bend(...)`. `b.facing` is already packed
    (`grass_blade_pack` row0.x / row1.x), so the GPU-driven path and the
    per-chunk path both get it, with no change to the layout or the vertex
    shader. `side` in `grass.gdshader` follows from `b.facing`, so
    `view_thicken`, the normals and the shadows all follow.
  - **How:** `vec2 wind_part = b.bend - lean;` (the wind, the push and the
    trampling, but not the blade's own lean). Pick the target on the nearer
    side, because blades are double-sided:
    `target = normalize(wind_part + 1e-5); target *= dot(target, facing_xz) < 0.0 ? -1.0 : 1.0;`.
    Then `b.facing = normalize(mix(facing_xz, target, wind_twist * smoothstep(0.0, 0.6, b.sheen)) + vec2(1e-5, 0.0));`,
    the same mix-and-normalize style as `clump_facing`. Move the
    `b.sheen = ...` line above it. The amount comes from `b.sheen` (gust²
    × `wind_strength`, the slow travelling gusts), not from
    `length(wind_part)`. That part includes the 2–3 Hz flutter, which
    would spin blades back and forth and shimmer.
  - **Uniform:** `uniform float wind_twist : hint_range(0.0, 1.0, 0.05) = 0.0;`
    in the `blade` group of `grass_blade.gdshaderinc`.
    `GdShaderGlsl` parses it into the compute uniform block on its own.
    Add a row to `TuningLayout.cs` → Wind → "Blades"
    (`G("wind_twist", "blades turn into the wind")`); the test "Tuning
    layout places every grass and terrain uniform once" fails without it.
  - **Cards:** skip them (`grass_cards.gdshader` has its own facing). A
    flower card turned edge-on to the viewer disappears.
  - **After tuning:** compare against `wind_sheen` 0. The fake sheen
    probably needs lowering once the real normals carry the waves.

- [X] **Forward-scattering glow toward the sun.** Done 2026-10-17
  (`docs/visual/2026-10-17-forward-scatter`): globals `forward_scatter`
  (3) and `forward_scatter_power` (8), F7 → Light → "Blade surface";
  blades, cards and far ground; +0.005 ms. Tuned with `translucency` 0.33,
  `blade_specular` 0.15 and soft-light glow. Plan as written:
  GodotGrass adds
  `max(-dot(VIEW, LIGHT), 0) * sss_color`, so blades glow when the viewer
  looks toward the sun. Our `grass_transmission`
  (`grass_shading.gdshaderinc`) is Lambert by the plant normal only and
  ignores the view, so grass against a low golden-hour sun is no brighter
  than grass with the sun to the side.
  [EH] (see "From GPU-driven grass outside Godot") has the same lobe,
  [`IndirectDrawObject.shader` L373, L400–L402](https://github.com/EricHu33/UnityGrassIndirectRenderingExample/blob/8a8ebaac83df1e2b28bda302bec10f4d5fbded52/Assets/Shaders/ProceduralGrassRender/IndirectDrawObject.shader#L400-L402):
  `pow(saturate(dot(-(L + 0.2 * up), V)), sharpness)`, so the glow peaks a
  little below the sun, and it fades toward the root by height along the
  blade (our canopy `attenuation` does that).
  - **How:** make the lobe a multiplier on the existing back-side term. It
    stays 0 on the lit side, and `translucency` keeps its meaning with the
    lobe off. Add a view argument to `grass_transmission`:
    `float glow = 1.0 + forward_scatter * pow(max(-dot(v, l), 0.0), forward_scatter_power);`
    and `return light_color * (max(-dot(plant_n, l), 0.0) / PI) * glow * transmission * attenuation;`.
    `GRASS_LIGHT` passes `VIEW`; `VIEW`, `LIGHT` and `v_plant_normal` are
    all view space in `light()`. The canopy's `attenuation` already dims
    it deep in the grass, so roots don't glow. Blades and flower cards both
    use `GRASS_LIGHT`, so both get it.
  - **Far ground too, or there is a seam** where the blades end when
    looking toward the sun. In `terrain.gdshader` `light()`, scale the
    `BACKLIGHT` passed to `canopy_light` by the same `glow`. So make the two
    values canopy globals: `global uniform float forward_scatter;` and
    `forward_scatter_power` in `grass_canopy.gdshaderinc`, entries in
    `project.godot` `[shader_globals]` (0 and 8), and `C(...)` rows in
    `TuningLayout.cs` → Light → "Blade surface" next to translucency (0–4
    step 0.05; 1–32 step 0.5). The test "Canopy uniforms are project globals
    with a tuning row" enforces this. New globals: restart the editor
    before it saves `main.tscn` (it keeps a stale `project.godot`).
  - **Check:** screenshot at golden hour from a pose looking toward the sun
    (`--pos`, `--yaw`, `--pitch`; keep it the same before and after). Check
    the blade/ground boundary for a seam. Cost: one `pow` per light per
    pixel in the blades, cards and ground; bench it.

- [ ] **Stiffness per tuft.** GodotGrass varies the bend and the wind
  amplitude per clump (`clump_noise`). Our tufts share height, facing,
  splay and colour, but every blade gets the same `wind_bend`, so tufts
  don't sway as units.
  - **How:** add a `float stiffness` factor to `grass_bend` and
    `grass_sway` (`grass_common.gdshaderinc`). In `grass_bend` multiply the
    `* wind_bend` on the sway line (`vec2 bend = lean + (...) * wind_bend;`)
    by it; lean, push and trampling stay unscaled. In `grass_sway` use
    `wind_bend * stiffness` in the `inversesqrt(max(wind_bend, 0.1))`, so a
    stiffer tuft also sways faster (f ~ sqrt(stiffness)). Pass the factor
    from `grass_bend` to `grass_sway`. `grass_cards.gdshader` passes 1.0.
  - **In `grass_blade()`:** use a random that isn't the height's
    `tuft.z`, otherwise taller tufts would always be softer. Use the
    project's derived-hash idiom: `float soft = fract(tuft.z * 61.0);`, then
    `float stiffness = tufts ? mix(1.0 - clump_stiffness, 1.0 + clump_stiffness, soft) : 1.0;`.
    Pass it to `grass_bend`.
  - **Uniform:** `uniform float clump_stiffness : hint_range(0.0, 0.9, 0.05) = 0.0;`
    in the `clumping` group of `grass_blade.gdshaderinc`. Add a row to
    `TuningLayout.cs` → Blades → "Tufts"
    (`G("clump_stiffness", "stiffness spread")`).
  - **Cost:** on the GPU-driven path this runs once per blade in the
    compute pass, so it's nearly free; per chunk it runs per vertex. Bench
    `clump_stiffness` 0 against tuned. `gust`, the sheen and the field
    normal don't change.

- [ ] **Tip lags behind the middle (whip).** Decide on a design first: not
  ready to implement. GodotGrass samples the wind a second time at
  `TIME + height_factor² × 0.25`, so the tip follows the middle with a
  delay. Our curve (`grass_bent_point`) takes one bend vector per blade.
  A tip lag needs a second bend (2 floats) per blade. The per-chunk path
  could compute it in the vertex shader. The GPU-driven pack is full,
  though: 5 × vec4, Godot's MultiMesh transform + COLOR + CUSTOM, plain
  floats only (no bit packing, see `grass_blade_pack`), and the vertex
  shader can't recompute anything without the seed. Options:
  - (a) Recompute `field_normal` in the vertex shader. That needs the
    ground slope, one world-data fetch per vertex instead of per blade, and
    it frees only 1 float, so (a) alone is not enough.
  - (b) Lag only on the per-chunk path. The two paths would then differ.
  - (c) Skip it. Damped sway (R2) and the canopy simulation already give
    lag and overshoot between blades.

  Recommendation: (c) unless the motion still looks stiff after "blades
  turn into the wind" and "stiffness per tuft".

### From Hexaquo (2026-10-17)

Ideas taken from the
[Hexaquo grass rendering series](https://hexaquo.at/pages/grass-rendering-series-part-1-theory/)
(see `docs/reference-projects.md`). Its LOD tricks mostly match what the far
ground and the distance filter already do; the items below are what is new
or open.

- [ ] **Far ground seen from above.** Check first, then decide. The far
  ground's colour is "a grass canopy seen at a grazing angle"
  (`terrain.gdshader`: `far_col = mix(root, tip, mix(0.35, 0.6, mottle))`,
  `far_brightness` and `far_saturation` tuned by eye from the walking
  height). Hexaquo's impostor noticed that real blades look different by
  view angle: from above you see down between the blades (darker, more root
  colour and soil, more contrast), at a grazing angle only the tips. Flying
  (or a hilltop) looks down at the far ground, so it may look too bright and
  flat against the blades where they end.
  - **Check:** fly up 20–40 m and screenshot looking down across the end of
    the grass (`--pos`, `--yaw`, `--pitch`), and the same with the grass off
    (key 1). A brightness step where the blades end means the item is worth
    doing.
  - **How:** in `fragment()`, compute `view` before `far_col`, and
    `float top = max(dot(view, n), 0.0)` with `n` the smooth terrain normal
    in world space, before the detail relief tilts it: 0 at a grazing angle,
    1 looking straight down.
    Lower the tip share and mix toward `root` and `soil_color` by
    `top * far_top_view`. Use only the mean: at that distance a pixel
    covers many gaps, so Hexaquo's speckle (a high-frequency noise
    threshold) would only alias. The taller canopy (`grass_height_noise`,
    computed further down for `v_sun_through`; move it up) hides more
    ground, as in Hexaquo's
    `- patch_factor * 0.2`.
  - **Uniform:** `far_top_view` (0–1) in `terrain.gdshader`, default 0, so
    the grazing view and the screenshots stay identical. Add a row to
    `TuningLayout.cs` next to `far_brightness`.
  - **Cost:** a dot and a few mixes per far-ground pixel; bench it.
- [ ] **Wind-bent grass: brighter or darker?** Figure out which is right
  before tuning further; the two approaches are opposite.
  [Hexaquo part 3](https://hexaquo.at/pages/grass-rendering-series-part-3-animating-and-interacting-with-grass-in-godot/)
  ("Blowing Gusts of Wind Through the Grass", last paragraph) *darkens*
  bent grass: `AO = bottom_to_top - current_wind_bend * wind_ao_affect`,
  reasoning that pressed-down grass is denser, so it shadows itself more.
  We *brighten* it: `col *= 1.0 + v_sheen * wind_sheen * t` in
  `grass.gdshader` ("gusts flatten blades and expose their lighter sides"),
  the same on the far ground (`terrain.gdshader`, `far_col *= ...
  wind_sheen`), and the field normal tilts upwind in gusts so sheets of sky
  reflection move (`docs/grass-rendering-research.md`, "Shine").
  - **To weigh:** what photos and videos of honami show (do the waves read
    as light crests or dark troughs, and does it flip with the sun and view
    direction?); whether both happen at once (lighter, more reflective blade
    sides plus darker gaps between them); and whether our canopy-depth
    shading already darkens bent grass. It doesn't now: `v_depth` uses the
    unbent height (`b.canopy - t * b.height`).
  - **Possible outcomes:** keep the sheen; replace it with darkening; or
    both, each on its own uniform (e.g. `wind_ao` next to `wind_sheen`,
    default 0), and compare in F7 against a reference video.
  - The "Wandering Clipmap" shader darkens too (`wind_darken`: albedo ×
    the scrolling wind noise), but it is stylized and gives no reason.
- [ ] **Far grass: smooth or sparkling?** Figure out which is right; the
  two approaches are opposite.
  [Hexaquo part 4](https://hexaquo.at/pages/grass-rendering-series-part-4-level-of-detail-tricks-for-infinite-plains-of-grass-in-godot/)
  ("Lighting and Fine-Tuning", from "There's one more detail") argues that
  grass is *supposed* to be noisy at a distance: highlights flickering in
  and out on single blades are what make a field read as a volume of
  stalks rather than a plane, most of all against the light. Its far plane
  is smooth by default (mipmapped normal map), so it adds the noise back
  with a mip bias of −3 on the baked normals and the gap noise, and warns
  that this flickers when the camera moves. It also offers the opposite
  ("Using our Impostors in a LOD System"): flatten the blades' normals and
  AO as they fade, so the near grass gets less noisy instead.
  We do the opposite of the sparkle: between `filter_start` and
  `filter_end` the blade normals blend into the field normal
  (`far_normal_blend`), roughness rises to `far_roughness`, and the
  specular fades out from `specular_fade_start` to `specular_fade_end`
  (`grass_shading.gdshaderinc`: "far away it only adds glitter on
  sub-pixel plants"; `docs/grass-rendering-research.md`, "Specular
  filtering (G5)"). The far ground is smooth too.
  - **To weigh:** how a real meadow against a low sun looks at 30–150 m
    (glitter, or a smooth sheen?); whether sparkle that is right in a still
    photo becomes shimmer in motion, which we have rejected before (pixel-
    width strips, `docs/visual/2026-10-14-pixel-width-strips`); and with
    TAA/SMAA or MSAA on, whether the sparkle survives or turns to crawl.
  - **To try:** raise `specular_fade_end` and lower `far_normal_blend` in
    F7 against the light at golden hour, and compare standing still and
    walking. If sparkle wins, the far ground needs a matching
    high-frequency term where the blades end, or there is a seam.

### From the plugins (2026-10-17)

Ideas from the hand-placed grass plugins in `docs/reference-projects.md`.
None of them is faster than what we do: their LOD is per node or per cell,
with no per-blade culling. So these are all look items. Same rules as "From
GodotGrass": each uniform defaults to off, so the before/after screenshots
match pixel for pixel; then tune in F7 and hand motion changes over with the
slider. Shader-only items: run the bench (perf rule) and `run_tests.tscn`
(the compute pass compiles `grass_blade.gdshaderinc` and
`grass_common.gdshaderinc`); skip the smoke test.

Source links are pinned to the commits read:
[GP] = grass_painter `4e3e1be`
(`https://github.com/lgz4324/grass_painter/blob/4e3e1be38558b9d06b074ebaecdef8f4a66fe402/addons/grass_painter/`),
[SGT] = SimpleGrassTextured `88ff153`
(`https://github.com/IcterusGames/SimpleGrassTextured/blob/88ff153711dad115d42717542bb9009e1c862440/addons/simplegrasstextured/`).
Line numbers below are from those commits and from our tree on 2026-10-17.

- [ ] **Folded blades (midrib crease).** One half of each blade catches the
  light and the other doesn't, as on real keeled grass leaves. Our
  `normal_rounding` bends the normal linearly across the width, so a blade
  shades like a smooth half-cylinder.
  - **Source:** [GP] [`core/grass_leaf_mesh.gd` L160–L185](https://github.com/lgz4324/grass_painter/blob/4e3e1be38558b9d06b074ebaecdef8f4a66fe402/addons/grass_painter/core/grass_leaf_mesh.gd#L160-L185):
    3 vertices per ring (left edge, ridge raised by `face * w * ridge_ratio`,
    right edge), ridge_ratio 0.60–0.85. Each half gets its own analytic
    normal, `normalize(face * w/2 ∓ side * ridge)`; the ridge vertex gets
    `face`. With these numbers the halves tilt about 50–60° apart.
  - **Ours:** `shaders/grass.gdshader` L131–L135 build `blade_n =
    cross(side, along)`, then add `side * (UV.x - 0.5) * 2.0 *
    normal_rounding` per vertex. The mesh has vertices only at the two edges
    (`scripts/GrassBladeMesh.cs`), so the vertex shader can't place a
    crease. Do it per pixel instead, with no new geometry.
  - **How:** replace `varying vec3 v_blade_normal` with a world varying
    `v_side` (`own_side`: the shading ignores `view_thicken`), next to the
    existing `v_flat_normal` (the unrounded normal). In `fragment()`, before
    `blade_face_normal(...)`:
    ```glsl
    float u = UV.x * 2.0 - 1.0;
    float across = mix(u, sign(u), midrib_fold * (1.0 - v_far));
    vec3 blade_n = normalize(v_flat_normal + v_side * across * normal_rounding);
    ```
    and pass it to `blade_face_normal` (the back-face flip). With `midrib_fold` 0 this is what
    the vertex shader computes now (bar interpolating before normalizing,
    which should match within the screenshot diff; check). Fading by
    `v_far` keeps the per-pixel normal step from aliasing on far blades,
    whose normals blend into the field normal anyway. If the hard `sign`
    still sparkles near, use `clamp(u * 4.0, -1.0, 1.0)` (a soft crease).
  - **Uniform:** `uniform float midrib_fold : hint_range(0.0, 1.0, 0.05) = 0.0;`
    in grass.gdshader's `blade_shading` group. Row in `TuningLayout.cs` →
    Light → "Blade surface", next to `G("normal_rounding", ...)` (L171):
    `G("midrib_fold", "midrib fold")`. Cost: one more vec3 varying and a
    few ALU per pixel; bench.

- [ ] **Twist along the blade.** The light changes along each blade, and a
  blade turning edge-on narrows on screen partway up. Ours are flat ribbons.
  - **Source:** [GP] [`core/grass_leaf_mesh.gd` L133, L158–L162](https://github.com/lgz4324/grass_painter/blob/4e3e1be38558b9d06b074ebaecdef8f4a66fe402/addons/grass_painter/core/grass_leaf_mesh.gd#L158-L162):
    `twist = randf_range(-1.5, 1.5) * PI` per blade, then per ring
    `yaw_t = yaw + twist * t` and `side = (cos(yaw_t), 0, sin(yaw_t))`, in
    the mesh. ±270° is far too much for a meadow; aim for up to about ±90°.
  - **Ours:** `shaders/grass.gdshader` L104–L105 derive `facing` and
    `side` from `b.facing`, once per vertex but the same for all vertices.
  - **How:** between L104 and L105, turn `facing` by an angle growing with
    `UV.y` (the vertex shader reads it as `t` only at L117, below):
    ```glsl
    float h = fract(b.facing.x * 97.0 + b.facing.y * 61.0); // per-blade random
    float a = blade_twist * (h * 2.0 - 1.0) * PI * UV.y;
    facing.xz = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a))) * facing.xz;
    ```
    `h` comes from `b.facing` because the GPU pack is full and the root
    moves with the floating origin. `side`, `blade_n`, `TANGENT`, `BINORMAL`
    (L105–L133) follow on their own. `view_thicken` (L107–L115) then turns
    the twisted width per vertex, which is right. Shadow passes take it too,
    so shadows match. The bend (`grass_bent_point`) is not turned; only the
    width axis is.
  - **Uniform:** `uniform float blade_twist : hint_range(0.0, 0.5, 0.05) = 0.0;`
    (half turns over the blade) in grass.gdshader's `blade` group. Row in
    Blades → "Shape" (`TuningLayout.cs` L113): `G("blade_twist", "twist")`.
    Cost: a sin/cos per vertex; bench.

- [ ] **Postures: some blades upright, some flopped over.** Our lean is
  `blade_lean * (0.4 + r1)`, an even spread, so every blade leans about the
  same.
  - **Source:** [GP] [`core/grass_leaf_mesh.gd` L118–L130, L145](https://github.com/lgz4324/grass_painter/blob/4e3e1be38558b9d06b074ebaecdef8f4a66fe402/addons/grass_painter/core/grass_leaf_mesh.gd#L118-L145):
    20 % half flattened (bend 0.45–0.85 of the height), 18 % upright
    (0.02–0.12), the rest 0.12–0.42; 30 % also get an S-wave,
    `s_wave * t² * sin(1.5 π t)` added to the quadratic bend. Lean
    direction is the facing ± 80° (`randf_range(-1.4, 1.4)`).
  - **Ours:** `shaders/grass_blade.gdshaderinc` L154:
    `vec2 lean = facing_xz * blade_lean * (0.4 + r1) + out_dir * clump_splay;`.
    `r1` also sets the width (L144) and colour (L166).
  - **How:** a skewed random with the same mean, instead of three classes
    (no hard steps for the tuning slider):
    ```glsl
    float q = fract(r1 * 73.0 + r0 * 19.0); // not r1: that sets width and colour
    float own = (0.4 + r1) * mix(1.0, 0.2 + 2.4 * q * q, lean_spread);
    vec2 lean = facing_xz * blade_lean * own + out_dir * clump_splay;
    ```
    The mean of `0.2 + 2.4 q²` is 1: about 40 % of blades get under 0.6×
    (upright), 18 % over 1.8× (flopped). `grass_bend` clamps the total at
    1.25 (`grass_common.gdshaderinc` L241–L242), so flopped blades stay
    within what `grass_bent_point` can draw. The S-wave would need a second
    bend per blade, which the pack has no room for (see "Tip lags behind").
  - **Uniform:** `uniform float lean_spread : hint_range(0.0, 1.0, 0.05) = 0.0;`
    next to `blade_lean` (L23). Row in Blades → "Shape" (`TuningLayout.cs`
    L113): `G("lean_spread", "lean spread")`. Computed once per blade on
    the GPU-driven path: nearly free.

- [ ] **Dry tips.** A random share of blades brown from partway up. Our
  blades run from the root colour to the tip colour only, so a green patch
  has no blade in between.
  - **Source:** [GP] [`shaders/grass_procedural.gdshader` L99–L103 (per-blade randoms), L184–L224 (fragment)](https://github.com/lgz4324/grass_painter/blob/4e3e1be38558b9d06b074ebaecdef8f4a66fe402/addons/grass_painter/shaders/grass_procedural.gdshader#L184-L224):
    tip start `mix(0.58, 0.82, rand)`;
    `dry_amt = dry * smoothstep(start, start + 0.2, t)`; on a third of those
    blades also a band `1 - smoothstep(w, w + 0.06, abs(t - c))` with
    centre 0.35–0.68 and width 0.05–0.12, only within `detail_dist`; then
    `col = mix(col, dry_tint * (0.85 + 0.3 * rand), dry_amt * 0.92)`.
    Which blades are dry and how much (`dry` 0.45–1) is rolled on the CPU
    per instance ([`core/grass_region.gd` L291–L310](https://github.com/lgz4324/grass_painter/blob/4e3e1be38558b9d06b074ebaecdef8f4a66fe402/addons/grass_painter/core/grass_region.gd#L291-L310)).
  - **Ours:** `shaders/grass.gdshader` L160:
    `vec3 col = mix(v_root_color, v_tip_color, smoothstep(-0.15, 0.7, t));`.
    The dry gold is `MEADOW_DRY` (`meadow.gdshaderinc` L43).
  - **How:** in the vertex shader, next to `v_far` (L137), roll the blade
    from `b.facing` as in the twist (a different multiplier):
    `float h = fract(b.facing.x * 41.0 + b.facing.y * 89.0);` and
    `v_dry_tip = vec2(step(1.0 - dry_tip_share, h), mix(0.58, 0.82, fract(h * 13.0)));`
    (`varying flat vec2 v_dry_tip;`). In `fragment()`, after L160:
    ```glsl
    float dry = v_dry_tip.x * smoothstep(v_dry_tip.y, v_dry_tip.y + 0.2, t) * (1.0 - v_far);
    col = mix(col, MEADOW_DRY * (0.85 + 0.3 * fract(v_dry_tip.y * 7.0)), dry * dry_tips);
    ```
    Skip the mid band at first (needs another random; adds little at our
    blade sizes).
  - **Far ground:** browned tips shift the field's mean colour. The
    `(1.0 - v_far)` above fades them out before the blades end, so no seam
    with `far_col` (`terrain.gdshader` L154). If that fade itself shows,
    add the mean (`dry_tips * dry_tip_share * ~0.15`) to `far_col` instead.
  - **Uniforms:** `dry_tips : hint_range(0.0, 1.0, 0.05) = 0.0` (strength)
    and `dry_tip_share : hint_range(0.0, 1.0, 0.05) = 0.3` in grass.gdshader.
    Rows in the Colour tab (`TuningLayout.cs` L136). Later perhaps more
    where `meadow_dryness` is high: the dryness doesn't reach the fragment
    shader now (it is folded into `tip_color`).

- [ ] **Spring-back after the push.** Check first. Our push is stateless:
  blades lean away by the player's distance and stand up exactly as the
  distance grows, with no lag and no overshoot.
  - **Source:** [SGT] `shaders/distance.gdshader` L31–L47 (a camera
    below the ground renders the meshes on layer 17; the per-texel gap to
    the terrain height map, 0 = touching, saturating at 0.35 m),
    [`shaders/motion1.gdshader` L42–L51](https://github.com/IcterusGames/SimpleGrassTextured/blob/88ff153711dad115d42717542bb9009e1c862440/addons/simplegrasstextured/shaders/motion1.gdshader#L42-L51)
    (the state: `value = min(gap_now, previous + 40000 * delta)` in 16 bits,
    so a released cell counts up to 1 within about 1.6 s; scrolled by the
    player's movement), `shaders/normal.gdshader` L38–L46 and `blur1/2`
    (the push direction: gradient of the gap, blurred),
    [`shaders/grass.gdshaderinc` L124–L134](https://github.com/IcterusGames/SimpleGrassTextured/blob/88ff153711dad115d42717542bb9009e1c862440/addons/simplegrasstextured/shaders/grass.gdshaderinc#L124-L134)
    (`time` = that 0–1 phase; `VERTEX.xz += push * (sin(time² × 15) / 2 × (1 − time))`
    plus a constant `push * 0.5`), wired in `singleton.gd` L104–L175.
    So: about 1.2 swings over 1.6 s, quickening and fading.
  - **Ours:** `shaders/grass_common.gdshaderinc` L236–L239, the push
    `smoothstep` over `push_radius`, in `grass_bend` (runs per blade in the
    compute pass, per vertex per chunk). The canopy springs:
    `shaders/canopy_sim.gdshader` (RGBA = bend, velocity: full; ring at
    `natural_frequency` = the honami frequency, too slow for a brushed
    blade). The trample pass: `shaders/canopy_trample.gdshader` (RGBA =
    offset × bend, bend, peak: full), driven by `scripts/CanopySim.cs`
    L157–L175.
  - **Check:** walk through tall grass and watch the blades behind the legs
    (user judges motion). Skip the item if the push doesn't read as stiff.
  - **If needed, recommended (b):** a third ping-pong pass beside the
    trample pass in `CanopySim.cs`: an RGBA16F texture per
    cell (bend xy, velocity zw), a damped spring at about 2–3 Hz (the
    flutter's `sway_frequency`), damping ratio ~0.3, pulled towards the
    push target the shader computes now (move the push term from
    `grass_bend` into this pass; it needs the player position and
    `push_radius` / `push_strength` as pass uniforms). Use the semi-implicit
    Euler step of `canopy_sim.gdshader` (L69–L74) and `dither_half` from
    `canopy_trample.gdshader` (L45–L49). `grass_bend` then reads it like
    `canopy_trample_bend` (`canopy_sim.gdshaderinc` L62), under the same
    `sim` weight, keeping the stateless push outside the window. A new
    `sampler2D` in `canopy_sim.gdshaderinc` reaches the compute pass by
    itself (`GdShaderGlsl` parses it; `GrassGpuField.cs` L504–L553 binds
    material samplers), but set it on the materials in `CanopySim.cs`
    L108–L113. Per-blade push height (`grass_push_reach`) and the vertical
    falloff stay in `grass_bend`, multiplied onto the sampled bend.
    Option (a), adding the push to the canopy springs' target, needs no new
    texture but rings at the honami frequency.
    Option (d), cheapest, for the trail only: a shiver while the trampled
    plants rise again, with no new state. [EH] (see "From GPU-driven grass
    outside Godot") stores per texel a push direction and an amount that
    eases back to 0
    ([`ImagePaint.compute` L86–L96](https://github.com/EricHu33/UnityGrassIndirectRenderingExample/blob/8a8ebaac83df1e2b28bda302bec10f4d5fbded52/Assets/Shaders/ProceduralGrassRender/Resources/ImagePaint.compute#L86-L96)),
    and adds `dir * sin(root.xz * 3 + TIME * wiggle_frequency) * amount *
    (1 - 2 * push)`
    ([`ShaderInclude_ProceduralInstancingGrass.hlsl` L331–L332, L394](https://github.com/EricHu33/UnityGrassIndirectRenderingExample/blob/8a8ebaac83df1e2b28bda302bec10f4d5fbded52/Assets/Shaders/ProceduralGrassRender/ShaderInclude_ProceduralInstancingGrass.hlsl#L331-L332)):
    nothing while pressed down, most halfway up. Ours: in
    `canopy_trample_bend` the bend `b` decays the same way, so add, along its
    direction, `sin(TIME * 2π f + r * TAU) * trample_shiver * b * (1 - b /
    trample_depth)` (f near `sway_frequency`). It is not a spring (no
    overshoot after the body push), but costs only a sine per blade.
    (c) Skip.

- [ ] **Trampling by things other than the player**, once something else
  moves through the grass (animals; see "Per-object motion blur").
  - **Source:** [SGT] a 50 × 50 m orthographic camera follows the player
    and renders everything on visual layer 17 (cull mask 65536 in
    `singleton.tscn` L75/L84) into the gap map above; anything on that
    layer parts the grass. General, but costs a render pass and a 16-bit
    pack per frame.
  - **Ours:** one mover. `canopy_trample.gdshader` L26 (`player_world`),
    L64–L70 (the press), fed by `CanopySim.cs` L169–L170; the push in
    `grass_common.gdshaderinc` (`away` at L212, the push at L236–L239) reads `player_position`.
  - **How:** a uniform array instead of a camera, enough for a few animals:
    `uniform vec4 movers[8];` (xy world position, z radius, w contact) and
    `uniform int mover_count;` in the trample pass; loop over them where it
    now uses `player_world`, keeping the strongest `asked` (as it keeps the
    peak now). The player becomes mover 0. In `grass_bend`, sum the pushes
    of the same movers (a loop per blade: on the GPU-driven path once per
    blade, cheap; per chunk once per vertex). `CanopySim.cs` collects the
    movers from a node group (e.g. `"grass_movers"`) each step.

### From the smaller projects (2026-10-17)

From the "Smaller items" in `docs/reference-projects.md`. All four are
simpler than our field, so only two ideas are new: one for the sky and one
for the blade colour. Source links are pinned to the commits read:
[FD] = godot-forest-demo `623212f`
(`https://github.com/GamesNotDeveloped/godot-forest-demo/blob/623212ffeb4efbf4c95323a4a6a57e726be4f6e9/`),
[KY] = kyecedar/godot4.1-grass `e72e70e`
(`https://github.com/kyecedar/godot4.1-grass/blob/e72e70ea04aa47ea8340c20fec51f7b45c417439/`).

- [ ] **Sun shafts (screen-space light rays).** At golden hour, looking
  toward a low sun, the light would stream through gaps in the clouds and
  over hill crests and grass tips. We have glow, but no rays.
  - **Source:** [FD] [`scenery/SunShaftsCompositorEffect.gd` L22–L70](https://github.com/GamesNotDeveloped/godot-forest-demo/blob/623212ffeb4efbf4c95323a4a6a57e726be4f6e9/scenery/SunShaftsCompositorEffect.gd#L22-L70):
    a compute `CompositorEffect` (post-transparent, resolved colour). Each
    pixel takes 40 samples along the line toward the sun's screen
    position (`density` 0.92 of the way). Each sample adds
    `smoothstep(threshold 0.7, 1, luminance) × weight 0.028`, and each step
    multiplies the weight by `decay` 0.95. The sum is faded radially
    (`max_radius` 0.9) and added in the shaft colour.
    [`SunShaftsController.gd` L366–L394](https://github.com/GamesNotDeveloped/godot-forest-demo/blob/623212ffeb4efbf4c95323a4a6a57e726be4f6e9/scenery/SunShaftsController.gd#L366-L394)
    projects a point 10 km toward the sun to screen space each frame, and
    turns the effect off when that point is behind the camera.
  - **Ours:** `MotionBlurEffect.cs` is already a compute `CompositorEffect`
    with resolved colour and depth, installed on the camera by
    `MotionBlur.cs`. Use it as the template, and run the shafts before
    the blur in the effect list.
  - **How:** take the occluders from depth, not from a luminance
    threshold: a sample emits only where the depth is the sky's (the far
    plane), weighted by the sky's luminance there. Bright blade
    highlights and the sunlit ground then cast no rays, and clouds hide
    the sun because the sky shader already darkens it behind them.
    Start at full resolution and bench it. If it costs too much, gather
    at half resolution and upsample bilinearly. Scale the strength
    with the sun's elevation (none at noon) and with the lighting
    preset.
  - **Not Godot's volumetric fog:** it would cast real shafts from the
    shadow maps, but our sun shadows end after a few metres (grass shadows,
    canopy shadow), and it costs far more.
  - **Toggle and check:** a toggle in Esc → Graphics and a row in F7,
    defaulting to off at first. Screenshot at golden hour toward the sun
    (`--pos`, `--yaw`, `--pitch`). Add a bench toggle for the frame with
    and without it (the perf rule). In motion: rays from a fixed sun
    stay put while the camera moves, which the user judges.

- [ ] **The tallest blades paler (gone to seed).** In a real meadow the
  stems that stand above the rest are flowering stalks, paler and
  straw-coloured. Ours get the tip colour of their patch whatever their
  height.
  - **Source:** [KY] [`scenes/grass/grass_material.gdshader` L43–L47](https://github.com/kyecedar/godot4.1-grass/blob/e72e70ea04aa47ea8340c20fec51f7b45c417439/scenes/grass/grass_material.gdshader#L43-L47):
    blades taller than `old_grass_height` fade from root to a straw
    `tip_color`, the rest to a green `mid_color` (a hard threshold).
  - **Ours:** `grass_blade.gdshaderinc` L141–L142 computes `grown` from
    `canopy` (the patch's height), the blade's own random and its tuft's.
    L166: `b.tip_color = meadow_tip_color(dryness, ...)`.
  - **How:** a smooth step on how far the blade stands above its canopy,
    passed in as extra dryness so the meadow palette and tone stay in
    charge:
    ```glsl
    float above = smoothstep(1.15, 1.5, grown / max(canopy, 1e-3));
    b.tip_color = meadow_tip_color(min(dryness + tall_dry * above, 1.0), ...);
    ```
    With `blade_height_variation` 0.35 and `clump_height` 0.5 the ratio
    reaches about 1.6, so a few percent of the blades qualify. Tall tufts
    turn pale together, as a clump of flowering stems does. It runs once
    per blade (compute pass), so it is nearly free.
  - **Uniform:** `uniform float tall_dry : hint_range(0.0, 1.0, 0.05) = 0.0;`
    in `grass_blade.gdshaderinc`. Add a row in Colour → "Variation"
    (`TuningLayout.cs` L149) or Blades → "Tufts":
    `G("tall_dry", "tallest blades dry")`.
  - **Far ground:** the shift in mean colour is small, but check for a
    seam where the blades end. Goes well with "Dry tips" (random blades);
    this one follows the height.

Looked at in the smaller projects and not taken:
- kyecedar's `GPUParticles3D` grid follows the camera, snapped to the
  blade spacing, with 1 M particles redrawn every frame. Our chunks and
  compute culling do more with less.
- The Wandering Clipmap shader's ideas we already have: Bayer dither
  fade, blades lit by the terrain normal (our field normal), wind
  darkening (see "Wind-bent grass: brighter or darker?").
- ChaoticByte:
  - Blades shrink under the camera. The player push already parts the
    grass, and the eye is above the blades.
  - The light through a blade keeps at least 20 % in shadow
    (`max(0.2, ATTENUATION)`, `procedural_grass.gdshader` L45–L46). A
    shadowed blade has no direct sun to pass through.
  - Prism-shaped blades.
- The forest demo:
  - Its grass is SimpleGrassTextured's (read above).
  - Its density LOD keeps instances by a hash priority. Our rank-aware
    thinning does the same.
  - Its fog density follows a painted biome mask. Our valley mist follows
    the height.
  - Its sky is a panorama with scrolling cloud layers; ours is
    procedural.

Looked at and not taken: Terrain3D's shadow impostors (a lower LOD draws
the shadow); our blade shadows already end at a few metres. Its particle
example's wind computed per instance at a low process rate, which our
per-blade compute pass does better. Its slope filter, since our terrain has
no cliffs. grass_painter's vertex-shrink fade, which we already use for
thinning. Proton Scatter's relax and Poisson placement, which our rank-aware
`grass_scatter` covers for an endless field.

### From GPU-driven grass outside Godot (2026-10-17)

From the two Unity projects in `docs/reference-projects.md` → "Outside
Godot". Both cull in a compute shader and draw indirectly, as we do, but on
a fixed terrain and with less per-blade work. Source links are pinned to the
commits read:
[EH] = EricHu33/UnityGrassIndirectRenderingExample `8a8ebaa`
(`https://github.com/EricHu33/UnityGrassIndirectRenderingExample/blob/8a8ebaac83df1e2b28bda302bec10f4d5fbded52/Assets/`),
[PP] = shaderw1tch/unity-interactive-grass `4efb5ff`, the code behind
Phuong Pham's write-up
(`https://github.com/shaderw1tch/unity-interactive-grass/blob/4efb5ffcbce62aeefc0f551f8f2ff0ec9c3f0ae8/Assets/Scripts/Shaders/`).
One idea is new: occlusion culling, below. The rest adds to items above:
G4 "Length-preserving blade curve" (measured: bent blades are up to 25 %
too long; a fix), G8 "Wind response by blade orientation", "Spring-back
after the push" (a cheap option) and "Forward-scattering glow" (a second
source).

- [ ] **Cull blades hidden behind hills** (occlusion culling). Measure the
  gain first. Both projects cull what the scene hides, and we cull only by
  the frustum. Our hills rise ±17 m with a wavelength of about 220 m, and
  the grass reaches 180 m. So from a valley or a slope the grass behind the
  next crest is drawn and then lost in the depth test. The prepass
  (`depth_prepass_alpha`) keeps its pixel cost low, but each of those
  blades still costs its vertices, its rasterization and its prepass depth.
  - **Sources:** [EH] `Shaders/ProceduralGrassRender/Resources/FrustrumCulling.compute`
    [L41–L91](https://github.com/EricHu33/UnityGrassIndirectRenderingExample/blob/8a8ebaac83df1e2b28bda302bec10f4d5fbded52/Assets/Shaders/ProceduralGrassRender/Resources/FrustrumCulling.compute#L41-L91),
    a Hi-Z test (after ellioman's Indirect-Rendering-With-Compute-Shaders).
    It projects the 8 corners of a fixed 0.75 × 1.6 m box per blade, picks
    the depth-pyramid mip from the screen rectangle, and samples it 8 × 25
    times. The pyramid keeps the farthest depth per texel
    (`ShaderInclude_HiZ.cginc` L52–L72, a `GatherRed` min). It comes from the
    last frame's depth. [PP] `GrassCulling.compute`
    [L41–L53, L83–L111](https://github.com/shaderw1tch/unity-interactive-grass/blob/4efb5ffcbce62aeefc0f551f8f2ff0ec9c3f0ae8/Assets/Scripts/Shaders/GrassCulling.compute#L41-L111)
    is simpler: it tests the root, the curve's midpoint and the tip against
    the camera depth texture, and drops the blade only if all three are in
    front of the depth there.
  - **Ours:** `classify()` in `shaders/grass_cull.glsl.gdshaderinc`
    L105–L134: LOD thinning, then a sphere against the frustum, widened along
    the sun for shadow casters. The compute runs on the render thread before
    the frame draws (`GrassGpuField.Dispatch`, `CallOnRenderThread`), so this
    frame's depth doesn't exist yet.
  - **Why not Hi-Z:** a depth pyramid would come from the last frame (a
    `CompositorEffect` copying and reducing the depth, like
    `MotionBlurEffect`) and would need reprojecting with the last frame's
    camera. When turning fast, after a teleport or after a floating-origin
    shift, grass that the last frame hid would be missing for a frame: holes
    at the screen edge. It is also a full extra pass each frame.
  - **Recommended: a horizon test against the terrain.** The terrain is our
    only large occluder, and it is a height field, so its occlusion can be
    computed exactly for this frame, before culling. A small pass 0 before
    pass 1: one thread per azimuth column around the camera (e.g. 2048
    columns, or only those within the horizontal field of view plus a
    margin). Each thread marches outward over `world_sample(xz).height`
    (steps growing with distance, e.g. 0.5 m near and 4 m at 180 m; the
    baked heights inside `world_data`, analytic outside) and writes, per
    distance ring, the largest elevation slope so far,
    `(height - eye_y) / d`, into a small image (columns × rings, R16F or
    R32F). In `classify()`, a blade is hidden when the slope of its highest
    point, `(ground + max_plant_height - eye_y) / dist`, is below the
    horizon slope at its column and at the ring just before
    `dist - max_reach`. Stay conservative: take the maximum of the
    neighbouring columns the plant's radius covers, and subtract a small
    margin. Shadow casters skip the test: they all stand within
    `shadow_fade_end` of the player (`grass_casts_shadow`), where hardly
    anything hides them, and a hidden caster's shadow can still fall into
    view.
  - **Measure first:** count the blades the test would drop (a fifth class
    in pass 1's counts, read back like the drawn count) at a few poses: in
    a valley looking at a slope, on a crest looking down, on flat ground.
    The cost saved is about that share of the drawn blades' cost. If the
    share is small (flat poses dominate), skip the item.
  - **Flower cards too:** they still draw per chunk. A chunk-level version
    on the CPU (the same horizon over chunk corners) could hide whole card
    chunks; `WorldNoise.cs` mirrors the height.
  - **Cost:** 2048 columns × ~150 steps ≈ 300 k height lookups per frame
    in one dispatch, plus one image fetch per blade in pass 1. Bench it
    with the perf rule and compare the screenshots: identical, unless the
    test hides something visible (then the margin is too small).

Looked at in the two projects and not taken:
- [EH]'s cell culling on the CPU before the compute (to bound the memory
  of the instance buffers): our chunks with their LOD submit counts do
  that. Its painted detail map and terrain-layer include/exclude: our field
  is procedural. Its distance bands (fewer blades per texel far away), its
  "grows in with distance" shrink (Breath of the Wild), its widening with
  distance: we have all three (rank-aware thinning, the shrink fade,
  `density_base` widening and `view_thicken`).
- [EH]'s ground tint, blending the blade roots toward the terrain's
  colour: our roots and our ground both take `meadow_root_color`, so they
  match already.
- [EH]'s "length correction" in `ProceduralBezierMotion_float`
  (`subRootY * sphereDir * 0.5`): a rough fix for its own curve; the G4
  fix is exact for ours.
- [EH]'s interaction types (`InteractMotionBufferController.cs`:
  explosion, absorb, burning, freeze; fire and frost colours in the pixel
  shader): gameplay effects. If something ever burns or pushes the grass
  outward, it is a mover in "Trampling by things other than the player".
- [EH]'s note that alpha clipping almost halved its frame rate: our near
  fade modes (pixel dither / MSAA coverage) are measured by the bench.
- [PP]'s per-blade physics (Jahrmann's v1/v2 state with stiffness,
  gravity, wind and sphere collisions, 121 blades): our canopy simulation
  and trample pass do this per cell, which scales to a field. Its
  tessellation shader: Godot has no tessellation stage. Its
  orientation culling (`|dot(view, blade_dir)| > 0.98`): "Cull edge-on
  blades" above.

## Code review 2026-10-15

Improvements to the current state (no new features), in working order.
Performance items follow the perf rule in `CLAUDE.md`.

- [X] **R1 UI scales with resolution.** Set `display/window/stretch/mode`
  (`canvas_items`, aspect `expand`) and move the colours, fonts, styles and
  spacing of `SettingsMenu`, `TuningPanel` and `PerfPanel` into one shared
  `Theme` resource instead of per-control overrides.
  Done: stretch `canvas_items` / `expand` at the 1600x900 base;
  `scripts/UiTheme.cs` builds the shared themes (palette, font sizes, type
  variations for title, heading, note, dialog and overlay panels, plain tabs,
  spacing), set on each panel's root; PerfPanel draws with the theme's font,
  colours and overlay style box. Menu pixel-identical at 1600x900; the tuning
  panel gained the overlay style (10 px margin), the perf panel rounded corners.
- [X] **R2 One owner per value, no polling.** The sun's energy is written by
  `SceneSettings` and rewritten by `CanopyShadow`, which detects outside
  changes with `IsEqualApprox`: give it one owner. `Terrain._Process` copies
  15 canopy uniforms from the grass material every frame and `CanopyShadow`
  reads a material parameter every frame: make the canopy uniforms global
  shader parameters (or push changes) so there is a single source.
  Done: `CanopyShadow` owns the sunlight (`TotalEnergy`, `SunColor`, set by
  the lighting presets; `Factor`, `Enabled` and the new `FadeEnd`, which sets
  the terrain's `canopy_shadow_end`, push the split at once; no `_Process`).
  The 15 canopy uniforms are global shader parameters in project.godot, on
  F7 global rows (`fuzz_color` stored linear, the picker shows sRGB); the
  flowers keep their own `dry_growth` (`CANOPY_OWN_DRY_GROWTH`).
  `MaterialValues.Value` falls back to the global, so the chunk bounds and
  distances still read them. Image: 2 and 1 pixels differ by one level
  (golden hour, morning); cost +0.015 ms, the global reads in the pixel
  shaders (`docs/perf/2026-10-15-canopy-globals/`).
- [X] **R3 Deterministic update order.** `Terrain`, `WorldData` and `Grass`
  read the player's position from the previous frame because of tree order.
  Set an explicit `ProcessPriority` so the player moves first.
  Done: `scripts/ProcessOrder.cs` (player, floating origin, wind, default,
  motion blur last); bench and screenshot unchanged
  (`docs/perf/2026-10-15-process-order/`).
- [X] **R4 Input in one place.** `WindController` polls +/- directly (works
  with the pause menu open); `Hud` also handles the grass toggle, fullscreen
  and screenshots; the fullscreen check differs between `Hud` and
  `SettingsMenu`. One node for app/debug commands; `Hud` only displays,
  `WindController` only simulates.
  Done: `scripts/AppCommands.cs` (node `Commands` in `main.tscn`) handles wind
  +/- (only while `PlayerController.InputEnabled`, so not with the menu open;
  runs before the wind, `ProcessOrder.Commands`), grass toggle, fullscreen,
  screenshots and the `--screenshot` run; `AppCommands.IsFullscreen` (incl.
  exclusive) is shared with `SettingsMenu`. `Hud` keeps the hint and F3 stats;
  `WindController.MaxStrength` is the one wind limit. Smoke `menu` step checks
  the wind keys and the grass toggle; screenshot pixel-identical.
- [X] **R5 Validate node references once.** `SettingsMenu`, `PerfPanel` and
  `TuningPanel` (and others) treat every export as optional (`?.`, `!`), so a
  missing wire silently does nothing. Check required references in `_Ready`,
  report an error, and treat them as non-null afterwards.
  Done: `scripts/NodeRefs.cs`. The declaration decides: a non-nullable export
  (`= null!`) is required, `NodeRefs.Validate` checks it in `_Ready` (error
  naming node and export, processing and input off), then it is used without
  guards. Optional, documented: `PlayerController.Head`/`Camera` (unit tests
  build a bare player), `SceneSettings.CanopyShadow`, `PerfPanel.Above`.
  `GrassField` keeps nullable references (built off-tree in tests) and now
  reports a missing `Target` too. Unit tests: bare nodes miss exactly their
  required exports; `main.tscn` wires all. Screenshot pixel-identical.
- [X] **R6 Terrain reads the baked heights.** `terrain.gdshader` evaluates the
  analytic height and slope per vertex (also in shadow passes) although
  `world_data_heights` holds exactly those node heights for the inner square.
  Fetch them there, analytic outside. Measure.
  Done: `world_node_height` (`world_data.gdshaderinc`) fetches the node height
  inside the bake, analytic outside; the normal stays analytic, so depth and
  shadow passes skip the noise for baked vertices. −0.025 ms (frame without
  grass 1.312 → 1.287 ms); fetching the slope from the field texture as well
  was slower (+0.016 ms). Shadow-filter pixels differ by one level (CPU vs GPU
  rounding of the heights). `docs/perf/2026-10-15-terrain-baked-heights`.
- [X] **R7 No large allocations per rebake.** `WorldData` allocates ~3 MB of
  arrays (plus Image copies) per rebake, about twice a second when flying.
  Reuse buffers. Measure frame-time percentiles while flying.
  Done: heights baked straight into the texture bytes, the bake before the
  current one is the spare the next rebake writes into, `Image`s reused with
  `SetData`. Flying 20 s at 60 m/s (36 rebakes): 3.17 MB → 19 KB per bake,
  133 → 33 MB allocated, gen-2 GCs 18 → 0, `Use()` 1.05 → 0.5 ms; p50/p99
  unchanged. Worst frame 9 → 24 ms: the rest of the game's garbage (R7b)
  now gets collected in rare, long GCs, as it already did when standing
  still. Bench and screenshot unchanged
  (`docs/perf/2026-10-15-world-data-buffers/`).
- [X] **R7b Per-frame finalizable garbage.** Even standing still the game
  allocates ~1.65 MB/s, ~5500 finalizable Godot wrapper objects per second
  (110 000 pending after 20 s). Every ~10 s a GC processes them and pauses
  13-30 ms: a visible hitch. Find the source with an allocation profiler
  (`dotnet-trace`, gc-verbose; not the `StringName`s of `CloudField`,
  `MotionBlur` and `ShaderGlobals`, tried) and remove it.
  Done (`dotnet-trace` gc-verbose): `StringName`s converted from strings
  (shader parameter names in six nodes, every input action check) and array /
  `Projection` Variants (clouds, motion blur) left for the finalizer. Action
  names and per-frame parameter names are now cached `StringName`s, the
  Variants are disposed at once, `WorldData` no longer makes a closure per
  frame. Standing still 1.51 → 0.16 MB/s (4.2 → 0.45 KB/frame), flying
  1.18 → 0.35 MB/s; 20 s each: GCs 1 → 0, pause 9-18 → 0 ms, worst frame
  19-29 → 4-9 ms, p99 unchanged or better. F4 shows managed KB/frame and GCs.
  Bench and screenshot unchanged (`docs/perf/2026-10-15-managed-garbage/`).
- [X] **R8 Triangle blade tip.** While `width_strips` is off the two tip
  vertices coincide; a single tip vertex saves a vertex and a triangle per
  blade. Measure.
  Done: the blade ends in one vertex at UV (0.5, 1) (near 11 vertices / 9
  triangles instead of 12 / 10, far 5 / 3 instead of 6 / 4). Grass 1.385 →
  1.30 ms (−0.084 ms, −6 %), budget lowered to 1.43 ms. Image: tips now get
  the centred normal (the old last triangle used the left tip vertex, so tips
  were lit rounded to one side); same look by eye. `width_strips` keeps a
  pointed last segment. `docs/perf/2026-10-15-blade-tip-vertex/`.
- [X] **R9 Chunk draw calls.** ~750 grass and ~120 flower chunk nodes. Measure
  render-thread CPU (F4); if it matters, merge far chunks at coarse LOD levels.
  Measured: ~417 visible chunk draws cost ~0.15 ms render-thread CPU, hidden
  behind the GPU-bound frame; 3.4x the draws (`ChunkSize = 6`) cost nothing
  on the GPU, so no merging (see "Measured, not applied"). The flying hitch
  was streaming: every update set `CastShadow` on every chunk, and pooled
  nodes always got their MultiMesh again (a rendering-server instance rebuild).
  Chunks now remember both and only touch the node on a change. Flying
  60 m/s: frame p99 3.75 → 3.2 ms, render CPU p99 1.33 → 0.44 ms, streaming
  p99 0.8 → 0.5 ms. Bench and screenshots unchanged
  (`docs/perf/2026-10-15-chunk-streaming/`).
- [X] **R10 Scene file hygiene.** `main.tscn` serialises three 192-element
  zero arrays (`cloud_dir`, `cloud_size`, `cloud_rect`) filled at runtime;
  several `ext_resource` entries lack a `uid`.
  Done: removed the arrays, `cloud_count` and `horizon_dip` (set by
  `CloudField` every frame, equal to the shader defaults); added the missing
  uids (also in `tests/*.tscn`) and the editor's `unique_id`s. Image
  unchanged. Any editor save writes every shader default back, for all
  materials (Godot caches uniform defaults); trim them before committing.
  See `docs/perf/2026-10-15-scene-hygiene/`.
- [X] **R11 Screenshots out of the git history's growth path.** `docs/` holds
  ~73 MB of PNGs; set up Git LFS for `docs/**/*.png` (or commit crops/JPEGs).
  Done: new PNGs in docs/perf and docs/visual are gitignored (the pair stays
  local for the diff); illustrations go in as JPEG (~85 % smaller) or forced
  crops. No LFS: git-lfs isn't installed and there is no remote; lossless
  recompression saves only ~3 % (PNG) / ~23 % (WebP) on grass frames.
- [X] **R12 Tests not in the game build, discovered automatically.** `tests/*.cs`
  compile into the game assembly; exclude them from Release/export builds.
  Tests are registered by hand in `TestRunner._Ready`; discover them by
  attribute instead.
  Done: `GrassField.csproj` drops `tests/**` from every configuration but
  Debug (exports build ExportDebug/ExportRelease); README names the export
  exclude filter `tests/*` (no export preset in the repo). Tests carry
  `[Test("name")]` and run by file, then line; same 70 tests, no orphans.
