# Done

Finished items moved from `docs/todo.md`, under the same headings. The
numbers are as measured at the time; the details are in the `docs/perf/`
and `docs/visual/` notes they name.

## Gameplay

- [X] **Soccer: skeletons against zombies.** Done 2026-11-05 (commits from
  `575b7e1`, the plan, to the docs of soccer polish task 7; the smoke test
  is polish task 8). The mobs play an 11-a-side match on a level 105 × 68 m
  pitch with 20–30 cm grass (`PitchSurface`): skeletons against zombies,
  each ten field players in a 4-4-2 and a goalie, with one 1.2 m pumpkin.
  The tree, the copying, acts, stomp and steal went. A team brain
  (`SoccerTeams`) moves home spots with the ball, picks one chaser and a
  presser per team, offers support spots with the ball and leaves the
  human room. The ball sits on a spring in front of the dribbler; NPCs
  shoot (8 points across the mouth), pass (led, low or lobbed over a cut
  line) or dribble on, with stats and random errors. Kicks are shared by
  NPCs and the human: planned, charged (the arms rise like a snow angel),
  swung, checked at the contact, launched outright. Jumps and cheating
  headers, slide tackles, stuns with immunity, catches that trap the ball.
  Goalies guard, catch slow balls, hold them 1.5 s and punt upfield, and
  take goal kicks. Out of play after 0.3 s over a line; last-touch
  kick-ins, corners and goal kicks; after 2 s the ball and its taker
  teleport to the spot in a puff of smoke; goals only from the front, the
  ghost carries the scored ball to the centre spot and play goes on as it
  lands; score cards above the goals. The human is the left central
  midfielder of a random team (Esc → Match): WASD, tap LMB to pass, hold
  to charge, RMB slide, Space jump, B the ball debug view; 1.5× pace, never
  stunned, no kick error. Death walks round the pitch; six mummies wander
  outside it. F7 → Mobs → Soccer has thirteen sections. Polish
  (`docs/soccer-polish.md`): the three old test failures fixed, tap to
  pass, the goalie's hold, support spots (passes 5/10 → 14/18 completed
  over three 90 s matches; goals still rare) and physics-side tests; full
  suite 299 pass. The pitch took the grass from 0.192 to 0.211 ms on the
  RX 6800 (`docs/perf/2026-11-05-soccer-pitch/notes.md`). Plan,
  overview (*How it works now*) and notes: `docs/soccer.md`.
- [X] **Skeleton: rig, echo, collisions, attack, stomp, acts.** Done
  2026-11-02 (commits from `b2a996f`, "Skeletons only, 1.5x larger", to
  "Skeleton wrap-up (spooky task 23)"). The skeleton is the only kind
  spawned, 1.5x its model, and faces the player. It is rigged
  (`tools/export_spooky_mobs.py` writes `assets/mobs/skeleton.glb`, six
  bones) and animated on the CPU (`MobRig`: springs, a walk cycle, jump
  anticipation and landing, a lagging head), skinned in one MultiMesh draw
  (`shaders/mob_rig.gdshader`). It mirrors the player's steps, crouch and
  jumps 10–200 ms late (`PlayerEcho`). Tasks 18–22: skeletons are solid
  bodies (radius 0.45 m, 2.15 m tall) that push each other apart through a
  grid of the near mobs (`MobGrid`, `MobCollision`) and stop the player
  (`IBodies`); the touch-to-collapse is gone; the left mouse button
  stuns the skeletons in a sphere in front for 2 s, shaking as if hit by
  electricity (`PlayerAttack`, the rig's shock layer); landing on a skull
  squashes it flat (a jelly wobble, the player bounces and falls through),
  gone after 2 s and replaced out of sight; standing still in view, a
  mirroring skeleton plays head bobs, waddles and head spins every 1–4 s
  (`MobActs`, a rig layer). F7 → Mobs → Skeleton has *Copycat*, *Acts*,
  *Stun*, *Stomp* and *Animation*. Bench (RX 6800, Ryzen 9 7950X): 50 mobs
  0.02 ms GPU, the grass within budget; CPU `Mobs` 1.3 ms at 1500 and
  3.9 ms at 5000 mobs in Debug (the rig; the collisions add nothing
  measurable). Plan and notes: `docs/spooky-mobs.md` (*Behaviours*, *Rig
  and echo*, tasks 18–23); measurements:
  `docs/perf/2026-11-02-mob-collisions/notes.md`,
  `docs/perf/2026-11-02-skeleton-wrap-up/notes.md`. Open follow-ups
  (a skull out of reach from level ground, inspector-only attack numbers,
  …) are in `docs/todo.md`.
- [X] **Spooky mobs, phase 1.** Done 2026-11-01 (commits from
  `c30f1a5`, the plan, to "Spooky mobs task 11"): the mobs are four kinds from
  "Stylized Halloween Characters" by WillowBoxArt (CC BY 4.0,
  `assets/mobs/LICENSE.md`), exported by `tools/export_spooky_mobs.py` at
  ~1.4–1.7k triangles each, textured from one shared atlas, not rigged.
  `MobKind` in the store, per-kind settings (`MobKindSettings`), a spawn mix
  (skeleton 0.35, zombie 0.3, mummy 0.2, tree 0.15), one MultiMesh per kind
  and whole-body poses (`MobPose`: hop, pitch, roll, spin, squash). The
  brain senses the player and the camera (`MobSenses`): a player jump
  within 6 m makes mobs hop; the skeleton copies the player (hop, crouch,
  heading; it also collapsed when bumped, removed again on 2026-11-02); the zombie chases at 3.4 m/s, gives
  up confused after 5–8 s, ignores the player for 10 s and hugs within 1 m;
  the mummy walks long straight lines, bonks on boulders and spins dizzy,
  naps on its back and jumps up when the player comes within 4 m; the tree
  freezes while watched and creeps towards the player (to 6 m) while not.
  F7 → Mobs has a page per kind; `--mob-kind=NAME`, `--mob-near`,
  `--tune=skeleton|zombie|mummy|tree`. Bench (`--bench-steps=mobs`, RX
  6800): 50 mobs 0.02 ms GPU, 1500 mobs 0.75 ms; CPU 1.5 ms for 5000 mobs
  in Debug. Plan and notes: `docs/spooky-mobs.md`; measurements:
  `docs/perf/2026-11-01-spooky-mobs/notes.md`. Phase 2 (tasks 12–17) and
  the known limits are in `docs/todo.md`.
- [X] **Mobs: wandering placeholders.** Done 2026-11-01 (`scripts/Mobs.cs`):
  50 capsules with eyes (416 triangles, vertex colours, the eyes show which
  way each faces) wander around the player. The state is data-oriented: a
  `MobStore` of arrays, one per field, with a PCG stream per mob and no
  allocation per frame. A weighted decision table picks walk (3–15 m),
  turn (`180° · Beta(2, 6)`, mode 30°, at 90°/s) or wait (1–5 s); a walk a
  boulder blocks ends in a turn. The first fill covers 15–200 m, then mobs
  despawn beyond 210 m and respawn in the 120–200 m ring. Within 40 m they
  slide along the boulders and follow the ground every frame; beyond it
  they take the terrain height in staggered groups. All draw as one
  MultiMesh. They step with the scaled frame time (T freezes them), follow
  the floating origin and refill on a far teleport (code and unit tests
  only so far; the in-game check is in `docs/todo.md`). F7 → Mobs tunes count, seed,
  radii, speed and the table; `--no-mobs`, `--mob-count=N`. Bench step
  `mobs` (`--bench-steps=mobs`, not in the default bench): 50 mobs cost
  ~0.001 ms GPU on the RX 6800, 1500 mobs ~0.18 ms, ~0.14 of it shadows;
  CPU 0.85 ms for 5000 mobs in Debug (Ryzen 9 7950X). Plan and notes:
  `docs/mobs.md`; measurements: `docs/perf/2026-11-01-mobs/notes.md`;
  look: `docs/visual/2026-11-01-mobs/notes.md`. Follow-ups in
  `docs/todo.md`.

## Performance

- [X] **Segment tiers, 16 segments near** (and 1-segment far blades).
  Done 2026-10-20: 1 to 8 tiers of blade segments by distance
  (`SegmentTiers`, optionally scaled by blade height), each a mesh and two
  draw classes. Default `16@3.75,5@11,3@25,2@100,1` instead of `5@25,2`:
  16 segments for the ~1 % of blades within 3.75 m, 1 segment from 100 m;
  0.662 → 0.648 ms. Within 4 m it matches a 16-segment-everywhere
  reference (error 0.54 vs 10.76), and no popping showed in motion. The sweep
  (tier counts, starting counts 4–32, by height) is in
  `docs/perf/2026-10-20-segment-tiers`, the switch in
  `docs/perf/2026-10-20-segment-tiers-default`.
- [X] **Occlusion culling against last frame's depth (HZB).** Built
  2026-10-19 as a runtime toggle, off by default (O, `--occlusion`;
  `HzbEffect.cs`, `behind_hzb`). It hides 18–86 % of the blades in view.
  With MSAA it costs +0.02 to +0.09 ms in open views (the 0.10 ms depth
  resolve) and saves 0.21 ms at a large rock. Without MSAA it saves 0 to
  0.30 ms. Why it is off: `docs/grass-culling.md`; measurements:
  `docs/perf/2026-10-19-hzb-probe`. Debug views: Shift+H pyramid, Ctrl+H
  culling radii, H tints hidden blades red. Follow-ups in `docs/todo.md`.
- [X] **Occlusion culling: no extra MSAA depth resolve.** Done 2026-10-19.
  Godot's Forward+ has no in-pass depth resolve, but it resolves the depth
  at the end of every MSAA frame anyway. The effect after the opaque pass
  had made it resolve twice more (~0.10 ms). Now it runs after the
  transparent pass and adds none: with MSAA 2× occlusion goes from +0.10 to
  −0.03 ms of frame at the spawn, −0.09 at the median pose, −0.16 at the
  crest, −0.32 at a large rock. Image identical
  (`docs/perf/2026-10-19-hzb-post-transparent`).
- [X] **Occlusion culling on by default.** Done 2026-10-19, after no holes
  showed in motion (walking and turning fast at a large rock). Measured in
  the same session, MSAA 2× at the spawn: −0.015 ms of frame (2.124 →
  2.110), grass 0.674 → 0.659 ms. 76 scattered far-grass pixels differ,
  at most 21/255 (Godot's averaged MSAA depth resolve). `--no-occlusion`
  starts with it off; the bench measures it as a step
  (`docs/perf/2026-10-19-hzb-default-on`).
- [X] **HZB pyramid in two dispatches.** Done 2026-10-19: 5 levels per
  dispatch through shared memory instead of one dispatch per level (the
  barriers cost ~2 µs each). Pyramid build 0.029 → 0.015 ms; 8 far-grass
  pixels differ (the levels now halve exactly, which culls a little more)
  (`docs/perf/2026-10-19-hzb-pyramid-dispatches`).
- [X] **Teleport key** (G): 100 m to the right and turned around, to check
  the occlusion culling after a jump (`PlayerController.TeleportSide`).
- [X] **Tighter plant bounds.** Done 2026-10-19: the culling sphere sits on
  the root, with the blade's own height (plus half its width) as its radius
  (`grass_blade_reach`), instead of the tallest plant at half height with
  the height counted ~1.5 times (radius 4.0 m → typically ~1 m). Drawn
  blades at the spawn 144.6 k → 126.1 k, grass 0.672 → 0.666 ms, image
  identical. It makes occlusion culling work: the HZB probe now hides 8 %
  at the spawn (was 0), 24 % at the median pose (was 0) and 73 % next to a
  large rock (was 34 %) (`docs/perf/2026-10-19-tight-cull-bounds`).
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
- [X] **Blades sorted spatially within a chunk** (Morton order; G10,
  Jahrmann). Done 2026-10-16: sorted within each LOD band, so the prefixes
  are unchanged; −0.09 ms (1.33 → 1.24 ms), same image
  (`docs/perf/2026-10-16-morton-order`).

Measured, not applied (revisit if the trade-off changes):

- [X] **Merge far chunks into super-chunks** (R9): obsolete. GPU-driven
  blades draw in four draws whatever the chunk count (693 → 201 draws in
  the scene); the flower cards still draw per chunk.
- [X] **Smaller chunks** (R9 finding): `ChunkSize = 6` measured grass 1.30 →
  1.155 ms (−0.14 ms) drawing per chunk, from 11 % fewer blades (finer LOD
  steps), but 4x the chunk streaming. GPU-driven, the extra blades a coarse
  LOD submits are culled in the compute pass instead: a finer `LodStep`
  (0.7) no longer saves anything (docs/perf/2026-10-16-gpu-driven-blades).

## Look

- [X] **Far grass: smooth or sparkling?** Sparkle, done 2026-10-20 as
  glints (`glints.gdshaderinc`, F7 → Light → Glints, shading view
  "glints"): far-ground cells about a pixel across, fixed in the world, draw
  a Poisson count of glinting facets; far blades glint per blade with the
  matching probability, taking over as their specular fades. Each scales a
  sharp sun reflection by count over mean, so the mean stays. +0.013 ms at
  the spawn, +0.022 ms facing the sun (`docs/visual/2026-10-20-glints`).
- [X] **Far ground: canopy relief.** Done 2026-10-20: past the blades the
  ground was a smooth carpet. A relief height field (the blades' tall and
  short patches plus 0.5 m deep-grass clumps, mipmapped through an
  anisotropic sampler) darkens hollows, tilts the normal and lets taller
  patches shade the ground behind them from the sun. +0.02 ms at a spot
  facing far hills (`docs/visual/2026-10-20-far-relief`).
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
- [X] **Tufts on/off checkbox** in F7, to compare the tufts easily. It should
  also skip the tuft lookup when off.

- [X] **Length-preserving blade curve** (G4, Jahrmann, AMD). Done
  2026-10-18 (`docs/visual/2026-10-18-keep-length`): `grass_bent_point`
  multiplies the height per vertex by `grass_bent_length_inv`, a quadratic
  in `dot(bend, bend)` within 0.5 % of the exact 1 / length, always on (the
  toggle used to compare was removed); +0.006 ms (the exact Gauss–Legendre
  cost +0.010 ms). Push and trample
  depth not retuned yet. Plan as written: a quadratic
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
### From GodotGrass (2026-10-17)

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

- [X] **Blades turn into the wind.** GodotGrass turns each blade around its
  vertical axis toward the wind as the wind strengthens
  (`rotate_y(mix(own_angle, wind_dir, strength))`). We never turn
  `facing`: `grass_bend` adds the bend in any direction, so a blade edge-on
  to the wind bends within its own plane, which is stiff on a real blade.
  Real blades twist and fold over their flat face. In a gust, whole patches
  would turn their faces alike and change brightness through the real
  normals, which `wind_sheen` only fakes now. Complements G8 (wind response
  by orientation) and may make it unnecessary.
  - **Done 2026-10-17** (`docs/visual/2026-10-17-wind-turn`): `wind_turn`
    on (key 4, Esc → Debug, F7 → Wind → Blades), `wind_twist` 0.5;
    +0.002 ms. Subtle; in gusts more blades catch highlights under the sun
    together. `view_thicken` stays as it is: it turns the width of the
    turned blade toward the camera, and the shading keeps the turned
    facing. The `wind_sheen` comparison below is still open.
  - **Fixed 2026-10-18** (`docs/visual/2026-10-18-wind-turn-axis`): blades
    across the wind flickered. The target came from the bend, whose
    flutter across the wind picked the side for them and flipped them
    between two turned facings several times a second. Now the target is
    the wind's axis.
  - **Off by default 2026-10-18** (`docs/visual/2026-10-18-wind-fold`):
    the turn still flickered together with `view_thicken` (a blade swept
    through edge-on flips its face). A shading-only fold tried instead was
    dropped (`docs/discarded.md`); key 4 toggles the turn. Plan as written:
  - **Where:** `grass_blade()` in `grass_blade.gdshaderinc`, right after
    `b.bend = grass_bend(...)`. `b.facing` is already packed
    (`grass_blade_pack` row0.x / row1.x), so the vertex shader gets it with
    no change to the layout. `side` in `grass.gdshader` follows from `b.facing`, so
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

- [X] **Wind response by blade orientation and uprightness** (G8, Jahrmann).
  Blades edge-on to the wind, or already pushed flat, move less.
  - **Done 2026-10-19** (`docs/perf/2026-10-19-wind-upright`): as planned,
    uprightness only, off by default (`wind_upright` 0), F7 → Wind →
    "Blades" → "less sway when bent flat". Unchanged image and cost at 0;
    at 1 the spawn view changes 3.1 % of its pixels. Flower cards share the
    uniform (`grass_common`) but have no row yet.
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
    to the wind) is done: "Blades turn into the wind" (`docs/done.md`).
- [X] **Stiffness per tuft.** GodotGrass varies the bend and the wind
  amplitude per clump (`clump_noise`). Our tufts share height, facing,
  splay and colour, but every blade gets the same `wind_bend`, so tufts
  don't sway as units.
  - **Done 2026-10-18** (`docs/perf/2026-10-18-tuft-stiffness`):
    `clump_stiffness` (F7 → Blades → Tufts → "stiffness spread"), default
    0.6 since 2026-10-18 (`docs/visual/2026-10-18-soft-bend-defaults`), with
    the soft bend limit (`bend_knee` 0.25); no measurable cost. The
    factor multiplies `wind_bend`, so it is a softness (softer tufts bend
    further and sway slower); the code names it `softness`. Plan as written:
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
    compute pass, so it's nearly free (the flower cards pass 1.0). Bench
    `clump_stiffness` 0 against tuned. `gust`, the sheen and the field
    normal don't change.

### From the plugins (2026-10-17)

- [X] **Postures: some blades upright, some flopped over.** Our lean is
  `blade_lean * (0.4 + r1)`, an even spread, so every blade leans about the
  same.
  - **Done 2026-10-18** (`docs/perf/2026-10-18-lean-spread`): `lean_spread`
    as planned, F7 → Blades → Shape; no cost. Tuned to 0.5. A per-tuft variant
    (`clump_posture`: whole tufts stand up or lie down together) was tried
    and dropped.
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

- [X] **Dry tips.** A random share of blades brown from partway up. Our
  blades run from the root colour to the tip colour only, so a green patch
  has no blade in between.
  - **Done 2026-10-19** (`docs/visual/2026-10-19-dry-tips`): as planned,
    with the start and the blend tunable too (`dry_tip_start`,
    `dry_tip_blend`), off by default, F7 → Colour → "Dry blades". The
    per-blade random shares `custom.a` with `dither_keep` (the pack is
    full). Not drawn in the blade shading views.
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

### From the smaller projects (2026-10-17)

- [X] **The tallest blades paler (gone to seed).** In a real meadow the
  stems that stand above the rest are flowering stalks, paler and
  straw-coloured. Ours get the tip colour of their patch whatever their
  - **Done 2026-10-19** (`docs/visual/2026-10-19-dry-tips`): as planned,
    with the threshold tunable (`tall_dry_from`), off by default, F7 →
    Colour → "Dry blades". It never lowers a dryness above 1.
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

- [X] **Sun shafts (screen-space light rays).** At golden hour, looking
  toward a low sun, the light would stream through gaps in the clouds and
  over hill crests and grass tips. We have glow, but no rays.
  - **Done 2026-10-20** (`docs/visual/2026-10-20-sun-shafts`): `SunShafts.cs`
    (node under the camera) and `SunShaftsEffect.cs`, first in the camera's
    compositor effects, so the motion blur smears the rays too. Three passes:
    emission and gather at half resolution (compute), then an additive
    full-screen composite. The emission is the sky only (depth 0), above a
    luminance threshold and weighted by the angle to the sun (half at 8°):
    without that weight the whole sky emitted and the rays became an even
    haze over the grass. Strength fades with the sun's elevation (full below
    20°, none above 45°) and as the sun leaves the screen. Off by default:
    Esc → Graphics → Sun shafts (saved), F7 → Image → Sun shafts, bench step
    "sun shafts": 0.141 ms at 1080p (default spawn, sun ahead).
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

## Sky

Finished items from `docs/sky-todo.md`.

- [X] **Cloud mode switch** (2026-10-20, `scripts/Clouds.cs`): Photo,
  Volumetric or None, F7 → Sky → Clouds, `--clouds=`. The modes not shown
  cost nothing; the default view is identical pixel for pixel
  (`docs/visual/2026-10-20-cloud-mode`).
- [X] **SunshineClouds2 vendored and wired as the Volumetric mode**
  (2026-10-20): upstream 2.7 unchanged in `addons/SunshineClouds2`, wired
  from `Clouds` (camera compositor, floating origin, split sun, its own
  haze off). Untuned: 2.49 ms over a clear sky, the photo clouds 0.18 ms.
  Findings: `docs/volumetric-clouds.md`.
- [X] **F7 rows for the volumetric clouds** (2026-10-20): shape, sizes,
  light, cost, drift and its own haze on the Sky tab; tunable before the
  clouds exist. Tests guard the rows against upstream renames.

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

## Cleanup 2026-10-17

- [X] **Old comparison paths removed.** The per-chunk blade path
  (`--gpu-grass=off`) and the sine flutter (key 4, `--blade-sway`) are
  gone; the flower cards still draw per chunk. Same image, same cost
  (`docs/perf/2026-10-17-retire-old-paths`).

## Engine and tooling

- [X] **The bench measures nothing on Metal.** Done 2026-10-22: Godot's
  Metal driver has no GPU timestamps (`command_timestamp_write` is empty,
  the results are zeroed, still so on `master`), so `--bench` reads 0.000
  ms there and now says so. `tools/metal_bench.sh` records Instruments'
  Metal System Trace around the bench and reads each step's GPU time from
  it, only on AC power with the thermal state nominal (on battery it was
  far noisier). The frame's cost drifted ~1 ms with game time on the M5
  and biased every feature, so time now stands still during the bench
  (every step renders the same frame). Grass 5.13–5.26 ms on the Apple M5,
  budget 5.7 ms; the RX 6800 budget is to be re-measured (`docs/todo.md`).
  Details: `docs/perf/2026-10-22-metal-gpu-timing`.
- [X] **Re-measure the RX 6800 budget with time frozen.** Done
  2026-10-22: grass 0.553–0.554 ms with time frozen (0.526–0.530 with it
  running, which drifted ~0.024 ms over the bench), budget 0.70 → 0.61 ms.
  The grouped varyings change neither the time nor the image on Vulkan.
  Details: `docs/perf/2026-10-22-rx6800-recheck`.
