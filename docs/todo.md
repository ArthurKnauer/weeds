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
  "2×2 while turning" looks clean in motion and is the default since
  2026-10-15.
- [ ] **GPU-driven per-blade culling** (G1, G10, Jahrmann). A compute shader
  writes the surviving instances and their count into an indirect MultiMesh
  (`MultimeshAllocateData(..., useIndirect: true)`). Estimated under 0.1 ms,
  since thinned blades already exit early. The biggest rework on this list.
- [ ] **Blades sorted spatially within a chunk** (Morton order; G10,
  Jahrmann). Possibly better cache behaviour; the benefit is unknown.

Measured, not applied (revisit if the trade-off changes):

- [ ] **No streak highlights** (`ANISOTROPY`): −0.085 ms. Removes the glossy
  streaks toward the sun, so it's an artistic choice.
- [ ] **Cull edge-on blades** (G1): −0.047 ms. Thins the far field by 29 %.
- [ ] **1-segment far blades** (`FarBladeSegments = 1`): −0.07 ms more than
  2 segments, with more visible change.
- [ ] **No HSV colour round trips**: −0.025 ms if removed entirely.
- [ ] **Terrain reads dryness and clump from the baked world data**: −0.002 ms.

## Look

- [X] **Re-test the pixel-width strips** (G5, Jahrmann) from an unobstructed
  view (`--pos`, `--yaw`, `--pitch`). The first test was rejected because
  flicker rose (`docs/visual/2026-10-14-pixel-width-strips`, with the patch),
  but near blades crossing the measured far band may have hidden the effect.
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
  grass canopy. Its material would need the grass's `blade_height`,
  `height_spread`, `height_noise_size` and `dry_growth`, copied like
  `Terrain.CanopyParameters`. Then compute the depth from the grass canopy
  height at the card's root.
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

## Code cleanup

From the code review of 2026-10-15. None of these change the image, so they
need no perf bench; run the unit tests and the smoke steps named.

- [X] **One description per tuning setting** (`TuningPanel.cs`). Each node
  setting (densities, card height, blade shadow distance, motes, canopy
  shadow, valley mist, roughness limiter) is spelt out five times: an
  `_initial*` field, its capture in `_Ready`, a row in `AddNodeRow`, a line
  in `ResetAll` and a `Tunable` in `Tunables()`. Missing one fails quietly:
  the value isn't saved, or Reset all skips it. Make `Tunable` the single
  description (get, set, default, range, label, tooltip) and drive the rows,
  Reset all, Copy and save/load from it. Saves about 200–250 lines. Smoke:
  `tuning`, `menu`; unit tests.
  Done 2026-10-15: `TuningPanel.NodeTunables`; a test checks every node row
  has exactly one setting.
- [X] **One place for command-line arguments.** Eleven scripts parse their
  own `--x=` flags (`Hud`, `SceneSettings`, `ShadingRate`, `SettingsMenu`,
  `PerfPanel`, `WindAudio`, `PlayerController`, `GrassDistanceMarkers`,
  `PlayerSettings`, `TuningPanel`). "Automated run" is defined twice and
  differently (`PlayerSettings.AutomatedRun` vs. `PlayerController`, which
  only checks bench and screenshot); `PlayerController` slices with fixed
  offsets (`arg[6..]`). Add a static `CommandLine` (`Has`, `Value`,
  `AutomatedRun`, `FixedFps`) whose doc comment lists every flag, and list
  them all in the README (`--vrs`, `--distances`, `--bench` are missing).
  Done 2026-10-15: `scripts/CommandLine.cs`; an automated run (bench,
  screenshot, perf dump, wind recording, Movie Maker) now also locks the
  player input.
- [X] **Shared `Variant` helpers.** `TuningPanel.CurrentValue` duplicates
  `MaterialValues.Value`. `Terrain.SameValue` (exact) and
  `TuningPanel.SameValue` (approximate) both compare Variants; move both to
  `MaterialValues` with names that say which is which.
  Done: the panel reads `MaterialValues.Value`; the comparisons are
  `MaterialValues.EqualExact` (Terrain) and `EqualApprox` (panel), with
  `ToColor` beside them, and a unit test pins the difference.
- [X] **Grass bench as its own class.** `PerfPanel.cs` is the F4 overlay, the
  `--perf-dump` run and the `--bench` runner with its budget. Move
  `CreateBench`, `BenchText` and `GrassBudgetMs` (about 70 lines) into a
  `GrassBench` (`FixedFps` is now `CommandLine.FixedFps`). Update
  CLAUDE.md, which names `PerfPanel.GrassBudgetMs`. Check: one `--bench=5` run still prints and
  exits as before.
  Done: `scripts/GrassBench.cs` holds the bench steps, its text and the
  budget; `PerfPanel` creates it, feeds it GPU times and quits with its
  exit code. Bench output and exit code unchanged.
- [X] **Shared code in the plant shaders.** `grass.gdshader` and
  `grass_cards.gdshader` repeat the per-plant randoms (`r0`/`r1`/`r2`, same
  seed offsets), the closing output block and the MSAA clamp comment. Add a
  `grass_randoms(seed)` to `grass_common.gdshaderinc` so the offsets can't
  drift, and an `is_shadow_pass()` for the three
  `PROJECTION_MATRIX[3][3] == 1.0` tests. A shader change: bench and
  screenshot diff, which should match pixel for pixel.
  Done 2026-10-15: `grass_randoms`, `is_shadow_pass` and
  `grass_height_fraction` (with the MSAA comment) in `grass_common`, the
  output block as the `GRASS_SHADING_OUTPUT` macro in `grass_shading`
  (functions cannot write built-ins). Screenshot identical, bench unchanged.
- [X] **Stale comments and docs.**
  - `grass_cards.gdshader` header: "F6 cycles grass variants" no longer
    exists.
  - `grass_canopy.gdshaderinc` header: Terrain copies changes, not "every
    frame"; it doesn't mention the height noise that now lives there.
  - README: `WindController.cs` is listed twice; the F7 tab list lacks Fog
    and Image.

  Done. Also in the README: settings persist (not "for the session"), the
  height noise row moved from grass_common to grass_canopy, the smoke test
  list, and the Layout table now lists every script and shader. The
  SmokeTest doc comment no longer claims "every grass type".
- [X] **Named numbers in `GrassField`.** The chunk bounds' `0.6f` is the
  shader's scatter jitter: name it and say where it is mirrored, as
  `MaxHeightNoiseFactor` does. `DrawDistance => Range` aliases a private
  property: keep one name.
  Done: the jitter cap is the tunable `scatter_jitter_max` uniform, not a
  constant, so `MaxScatterJitter()` reads it from the material (snapshotted
  with the plant height on rebuild); `Range` is gone in favour of `DrawDistance`.
