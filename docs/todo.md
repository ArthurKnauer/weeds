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
- [ ] **GPU-driven per-blade culling** (G1, G10, Jahrmann). A compute shader
  writes the surviving instances and their count into an indirect MultiMesh
  (`MultimeshAllocateData(..., useIndirect: true)`). Estimated under 0.1 ms,
  since thinned blades already exit early. The biggest rework on this list.
  It shares its compute pass with the next entry (tier 2).
- [ ] **Per-blade work once per blade.** Godot has no per-blade stage, so
  every vertex of a blade (11 near, 5 far) repeats the blade's own work.
  Measured by stubbing it out and adding the fetches a cache would cost:
  about −0.1 ms for the static work and −0.14 ms for the bend, about −0.2 ms
  of 1.29 ms together, net of an estimated 0.02–0.03 ms compute pass
  (`docs/perf/2026-10-16-per-blade-work-estimate`).
  - *Tier 1, static, computed when a chunk streams in:* root with terrain
    height, grown height, base width, facing, lean + splay, randoms, slope
    normal, tip and root colour, canopy. A compute pass writes them into a
    `Texture2DArrayRD` (one layer per chunk-pool slot, 2–3 RGBA32F texels
    per blade); the vertex shader reads them with `texelFetch` by
    `INSTANCE_ID` and a new `chunk_slot` instance uniform. The shared
    per-LOD MultiMeshes stay. Recompute on a world rebake and when a tuning
    value they depend on changes; store positions chunk-local so a
    floating-origin shift needs nothing. Distance-dependent parts (widening,
    far root colour, `v_far`) stay per vertex.
  - *Tier 2, per frame:* LOD keep, `grass_bend` (wind, sway, canopy sim,
    push), gust and sheen in one compute pass per frame, together with the
    GPU culling above. That needs a per-chunk instance buffer in place of
    the shared MultiMeshes.
  - *Prerequisite:* the world, meadow and wind functions live in
    `.gdshaderinc` (Godot's shader language); a compute shader needs GLSL.
    Move the plain functions into dialect-neutral includes, declare the
    uniforms per dialect, and extend the parity tests to the compute output,
    so there is no second copy of the maths.
- [X] **Blades sorted spatially within a chunk** (Morton order; G10,
  Jahrmann). Done 2026-10-16: sorted within each LOD band, so the prefixes
  are unchanged; −0.09 ms (1.33 → 1.24 ms), same image
  (`docs/perf/2026-10-16-morton-order`).

Measured, not applied (revisit if the trade-off changes):

- [ ] **No streak highlights** (`ANISOTROPY`): −0.085 ms. Removes the glossy
  streaks toward the sun, so it's an artistic choice.
- [ ] **Cull edge-on blades** (G1): −0.047 ms. Thins the far field by 29 %.
- [ ] **1-segment far blades** (`FarBladeSegments = 1`): −0.07 ms more than
  2 segments, with more visible change.
- [ ] **No HSV colour round trips**: −0.025 ms if removed entirely.
- [ ] **Terrain reads dryness and clump from the baked world data**: −0.002 ms.
- [ ] **Terrain reads its slope from the baked field** (R6): +0.016 ms, slower
  than evaluating it (cache misses in the 2.9 MB field texture).
- [ ] **Merge far chunks into super-chunks** (R9): fewer draw calls saves at
  most ~0.05-0.1 ms render-thread CPU, which the GPU-bound frame doesn't wait
  for; the GPU showed no per-draw cost.
- [ ] **Smaller chunks** (R9 finding): `ChunkSize = 6` measured grass 1.30 →
  1.155 ms (−0.14 ms), from 11 % fewer blades (finer LOD steps), but 4x the
  chunk streaming (flying p99 frame 12 ms). Worth it only with cheaper
  streaming, or get the finer LOD steps another way.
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
- [ ] **Trampled grass in the canopy simulation** (R3, Jahrmann's force map):
  the player's push written into the grid, recovering over seconds, instead
  of the per-blade push that springs back at once.
- [ ] **Wind response by blade orientation and uprightness** (G8, Jahrmann).
  Blades edge-on to the wind, or already pushed flat, move less.
- [ ] **Length-preserving blade curve** (G4, Jahrmann, AMD). A quadratic
  Bézier with Gravesen's length correction. The current bend only roughly
  preserves length (the "sag" term), so strongly bent blades stretch or
  shrink a little.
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
  slowly, using a decaying force map. A gameplay-feel feature.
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
