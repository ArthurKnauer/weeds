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
