# To do / to check

Documented ideas not yet done, from `docs/grass-rendering-research.md`
(G1–G12), the 2026-10-14 review and our own measurements. Costs are grass
GPU time on the RX 6800 (`--bench=5`). Each performance change follows the
perf rule in `CLAUDE.md`. Finished items move to `docs/done.md`, under the
same heading. Sky, sun, clouds and time of day have their own list:
`docs/sky-todo.md`.

## Gameplay

Follow-ups to the wandering mobs, the spooky mobs' phase 1 (both done
2026-11-01) and the skeleton tasks 18–23 (done 2026-11-02; all in
`docs/done.md`); the background is in `docs/mobs.md` and
`docs/spooky-mobs.md`.

Spooky mobs, phase 2 (sketched in `docs/spooky-mobs.md`, *Phase 2*; planned
in detail once phase 1 has been seen in game):
- [ ] **12. Neighbour grid:** a spatial hash of the mobs, rebuilt each
  frame, with tests and a bench at 1500 mobs; everything below needs it.
  Start from `MobGrid` (task 18: a uniform grid of the near mobs, candidate
  pairs only, no per-point query yet).
- [ ] **13. Zombie conga lines:** a zombie that sees a walking zombie falls
  in behind it (up to ~6); a sprint nearby turns the line after the player.
- [ ] **14. Skeletons flee zombies; dance-off** of a mummy and a skeleton
  meeting face to face.
- [ ] **15. Tree swat:** a mob within a tree's reach flies off in a spinning
  arc, lands and gets up.
- [ ] **16. Day and night activity** from the sun's elevation.
- [ ] **17. Tree branch sway** in a vertex shader, if the still tree looks
  too dead; bench it.

Known limits of phase 1 worth fixing (details in the task notes of
`docs/spooky-mobs.md`):
- [ ] **Mobs overlap:** only skeletons collide (task 18,
  `MobKindSettings.Collides`), and only within 40 m of the player: chasing
  zombies push into each other and creeping trees from one side end on the
  same spot 6 m from the player. A mummy pushed would bonk and a watched
  tree pushed would break its freeze, so they need more than the flag.
- [ ] **Zombie: a jump resets the give-up.** The startle hop ends a chase
  and the zombie may start a fresh 5–8 s one with no cooldown, so a player
  who jumps every few seconds keeps it chasing. A chase also isn't cut
  short when the player gets out of sight.
- [ ] **Tree: the watch test ignores the terrain.** A tree behind a hill
  counts as watched and stays put (errs on the safe side).
- [ ] **Mummy: lying doesn't follow the slope.** The nap pose pivots on
  the feet, so on a slope the head end dips into or floats above the
  terrain; lying, it can also reach into a boulder behind its feet.
Open after the skeleton tasks (18–22; details in their notes in
`docs/spooky-mobs.md`):
- [ ] **Skeleton: the player can't reach a skull from level ground**
  (awaiting the user's decision). A jump lifts the feet 0.83 m
  (`JumpVelocity` 5, `Gravity` 15); a skull is 2.15 m up (1.43 m × 1.5),
  1.29 m even while it copies a crouch. So the stomp and jumping over a
  skull only work from above (out of flight, off a boulder, down a slope).
  Options: a higher jump, smaller skeletons, a lower body for the stomp.
- [ ] **Skeleton: check in game** what the tasks handed over (the user's;
  motion isn't judged in runs): walking and strafing into skeletons, two
  turning away from each other; the stun's shake and its cooldown; the
  stomp's squash, wobble, bounce and respawn; the acts in front of the
  player and how a copied move cuts them.
- [ ] **Attack and stomp numbers are inspector-only:** the attack sphere
  (`AttackRadius` 0.9, `AttackReach` 1.1, `AttackHeight` 1.2), its
  `AttackCooldown` (0.4 s) and the stomp's `StompBounce` (0.5) are
  `PlayerController` exports with no F7 row (the skeleton's side has
  rows). A *Player* section in F7 if they need tuning.
- [ ] **Attack feedback:** a sound or a flash on a hit (left for later in
  task 20); also squash and stomp sounds.
- [ ] **Skeleton pinned between a boulder and the player** can stay
  overlapping one of them: the boulders win the push and the player can't
  move deeper, so nothing separates them until one moves.
- [ ] **No bench step for the acts, stun or stomp:** the `mobs` step hides
  the mobs, and time stands still during the bench, so neither the GPU
  bench nor the 1500-mob CPU dump (nobody acting, stunned or squashed at
  the default spawn) measures them. Their cost is by estimate a few µs per
  frame; a CPU step that stuns, stomps and makes a crowd act would show it.
- [ ] **More acts** the same way (an arm wave, a jaw drop; task 22).

- [ ] **Credits for players:** the game must credit third-party assets once
  it ships (a credits screen or a credits file beside the build). Among them:
  the mob models, "Stylized Halloween Characters" by WillowBoxArt, CC BY
  4.0 (`assets/mobs/LICENSE.md`).

- [ ] **Mobs: check in game** what no run has exercised yet: T freezes
  them, the floating-origin shift doesn't make them jump, a far teleport
  refills the disc around the new spot, a live count change (F7 → Mobs)
  redraws them.
- [ ] **Mobs: split the MultiMeshes before scaling the count.** Each
  kind's MultiMesh AABB puts all its mobs into every shadow cascade of both
  directional lights, also beyond the 120 m shadow distance. With the
  spooky models (~1.5k triangles a mob) 1500 mobs cost 0.75 ms
  (`docs/perf/2026-11-01-spooky-mobs/notes.md`), ~4x the capsules' 0.18 ms,
  of which 0.14 were shadows (`docs/perf/2026-11-01-mobs/notes.md`); 50 mobs
  cost 0.02 ms. A near shadow-casting set and a far non-casting one, or one
  per chunk; or the importer's LODs (`generate_lods` is on for OBJ).
- [ ] **Mobs: idle and walk bob** (a bob while waiting, one while walking).
- [ ] **Mobs trample the grass** near the player. The canopy sim covers a
  64 m window, which bounds the cost; bench it.
- [ ] **Mob footsteps** from `FootstepSynth` for mobs close by.
- [ ] **Mobs: a walk cycle for the other kinds.** The skeleton is rigged
  since 2026-11-02 (`MobRig`, procedural on the CPU, skinned in
  `shaders/mob_rig.gdshader`; `docs/spooky-mobs.md`, *Rig and echo*). The
  zombie, mummy and tree are still unrigged (T-pose), so their motion
  moves the whole body (`MobPose`); they need a rig the same way.
- [ ] **Herds** of 100–500 deer: a herd entity (centre, heading, decision
  table), members flocking around it with boids rules, a spatial hash for
  neighbour queries, far herds moved only as their centre.
- [ ] **Bird flocks on the GPU**: compute boids, or flight worked out in
  the vertex shader like the motes.
- [ ] **Mobs: parallel or compute step** (`Parallel.For` over the store,
  or the store in a GPU buffer) once one thread is too slow: 5000 mobs
  take 3.9 ms in Debug with the skeleton's rig and collisions
  (`docs/perf/2026-11-02-mob-collisions/notes.md`; 1.5 ms with the phase 1
  behaviours, 0.85 ms when they only wandered), 1500 mobs 1.3 ms
  (`docs/perf/2026-11-02-skeleton-wrap-up/notes.md`).
- [ ] **An ECS library** (Arch, Friflo) once many species mix components.

## Performance

- [ ] **Blade lighting: keep the look, cut the cost** (2026-10-22, M5:
  the lighting is ~4.9 of the grass's ~5.2 ms; anisotropy ~1.2, fuzz and
  rim ~1.0, transmission ~0.9). Plan in `docs/grass-shading-cost.md`.
  Done: E0 (`docs/perf/2026-10-22-shading-redundancy`): 4x MSAA runs the
  lighting ~3x per grass pixel (grass 1.8–2.0 ms without MSAA, 5.0–5.1
  with), soft shadow filter ~0.5 ms a frame; E1 sky colours in linear once
  (`docs/perf/2026-10-22-fuzz-linear-sky`, image identical, gain within the
  noise); E2 anisotropy without `ANISOTROPY`
  (`docs/perf/2026-10-22-anisotropy-from-normal`, frame from the flat
  normal, two interpolants and the bent-normal IBL gone, image the same
  but for the faint sky reflection, gain not measurable on the M5; RX 6800
  grass 0.541 → 0.526 ms); E3 the sun's strand shine and forward scatter per vertex
  (`docs/perf/2026-10-22-strand-shine-per-vertex`, the shine near the sun
  a little broader; RX 6800 grass 0.526 → 0.498 ms, budget 0.55). E4 screen-space fuzz could
  save ~0.6 ms at most before its own cost: low priority. MSAA is the
  player's choice, not a lever; full screen-space (deferred) lighting
  would only win by lighting edges once with averaged normals, a look
  change, and Godot has no G-buffer or readable shadow map for it
  (`docs/grass-shading-cost.md` section 7).
- [ ] **Metal bench: steady baseline** (2026-10-22). On the M5 a run's
  with-grass frame starts at 10.4–10.7 or ~11.6 ms and ends at ~12.0 ms
  (E1), or falls from ~11.5 to ~9.7 ms in short `--bench-steps` runs (E2)
  (likely the GPU clock state, also in nominal thermal state), and every
  step is measured against the mean of the two. Measure the baseline
  between the steps (or warm the GPU up before the first), so a 0.2 ms
  change can be resolved.
- [ ] **Meadow palette in linear once.** `meadow.gdshaderinc` converts its
  four sRGB palette globals per use (`meadow_srgb_to_linear`);
  `grass.gdshader`'s fragment converts `MEADOW_DRY` per pixel. Same fix as
  the sky colours (`ShaderGlobals.LinearCopies`).
- [ ] **GPU-drive the flower cards too.** `grass_cards.gdshader` still
  draws per chunk with its setup per vertex. The compute side would need a
  card variant of `grass_blade` and its own pack layout.
- [ ] **Grass submit CPU** (0.14 ms a frame, perf panel): reading ~90
  material and global values into the compute's uniform block each frame.
  Could read only what changed, if the tuning panel and presets reported it.
- [ ] **Terrain: skip the near or far half of its pixel shader** (2026-10-22,
  not measured). `terrain.gdshader`'s `fragment()` does both halves on
  every pixel. The near detail (two `ground_detail` taps, two
  `detail_normal`s, the mask noise) still runs at `far == 1`. The far
  relief (six anisotropic taps plus two for its shadow, two value noises,
  the filtered wind envelope) still runs at `far == 0`. Branch on `far`.
  The mipmapped samples need their derivatives, so take them before the
  branch and sample with `textureGrad` inside it (the shader's comment on
  uniform conditions says why). The grass bench doesn't time the terrain:
  add a terrain toggle to it first. Likely modest, since the depth
  prepass already hides most of the ground under the grass.
- [ ] **Blades: per-blade view work into the compute pass** (2026-10-22,
  not measured). `grass.gdshader`'s `vertex()` repeats per-blade work on
  every vertex (up to ~33 on a near blade): the view thickening
  (`view_thicken`), the width strip's pixel size (`width_strips`) and the
  glint (`glint_blade`). `grass_blade` in the compute pass could do it once
  per blade. Shadow passes skip the thickening, so the pack would carry the
  side axis both ways (or the shadow pass keeps its own). Likely small: the
  vertex stage hasn't been where the grass cost is.

Measured, not applied (revisit if the trade-off changes):

- [ ] **No streak highlights** (`ANISOTROPY`): −0.085 ms. Removes the glossy
  streaks toward the sun, so it's an artistic choice.
- [ ] **Cull edge-on blades** (G1): −0.047 ms. Thins the far field by 29 %.
- [ ] **No HSV colour round trips**: −0.025 ms if removed entirely.
- [ ] **Terrain reads dryness and clump from the baked world data**: −0.002 ms.
- [ ] **Terrain reads its slope from the baked field** (R6): +0.016 ms, slower
  than evaluating it (cache misses in the 2.9 MB field texture).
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

### Culling: what to try next (2026-10-19)

How shipped grass culls (Ghost of Tsushima, Horizon, UE foliage, AMD's
mesh-shader grass): on the GPU, coarse units first and blades second,
distance thinning, the frustum, and occlusion against a depth pyramid
(Hi-Z / HZB). We have the thinning, the frustum and per-blade tests
(`docs/grass-culling.md`). Missing are occlusion and a tile level. The
terrain-only ceiling is measured (`docs/grass-culling.md`, "Terrain only:
a horizon test": 0 at the spawn, ~0.015 ms at the median pose, 0.155 ms at a crest),
so each item first needs occluders worth culling against.

- [x] **Boulders as occluders** (2026-10-19, `Boulders.cs`): 30 per
  hectare, 0.3–2 m (normal distribution), out to 300 m; 0.007 ms of frame
  at the spawn, `--no-boulders` leaves them out. They give the culling
  something besides the terrain to hide grass behind. They collide: tops
  are ground, anything over a step (0.45 m) is a wall to slide along
  (`BoulderCollision`). Open: blades still grow inside them (the compute
  could skip blades within a boulder's footprint).

**HZB occlusion culling** is on by default (2026-10-19, `docs/done.md`,
`docs/grass-culling.md`); no holes showed in motion.

- [ ] **Two-pass HZB, the hole-free version (spike first).** Only if the
  single-pass version shows holes in motion after all (none so far). It
  needs mid-frame depth, so under MSAA the extra resolves after the prepass
  that the end-of-frame pyramid avoids
  (`docs/perf/2026-10-19-hzb-post-transparent`). Engines draw last frame's
  visible set, build the pyramid from it, then test the rest and draw what
  passes. Godot draws the grass inside its own depth prepass and opaque
  pass, so the split would be: four more indirect MultiMeshes for phase 2,
  whose counts a compute fills in a `PreOpaque` callback (after the depth
  prepass) from the pyramid of that prepass. Unknowns to check before
  building: whether an indirect count written after the prepass is honoured
  by the opaque pass, and what phase-2 blades lose by missing the prepass
  (SSAO and the normal-roughness buffer).

Other culling:

- [ ] **Occlusion culling for the flower cards.** Later, once there are many
  more flowers and more kinds of them. The cards still draw per chunk from
  the CPU, which can't see the depth pyramid, so the HZB culls none of
  them. Doing "GPU-drive the flower cards too" (above) would bring them
  under the same test in pass 1.
- [ ] **Exact occluder depth for this frame.** Our occluders are known
  analytically: the terrain is a height field and the boulders are seeded.
  A pass 0 could rasterise them into a small depth image (e.g. 256 × 128,
  boulders as inscribed spheres or ellipsoids, the terrain as the horizon
  test in `docs/grass-culling.md`) and pass 1 tests against it: no last frame, no holes, no MSAA
  resolve, but no grass hiding grass. The alternative to the HZB if it
  shows holes in motion.
- [ ] **A tile level.** A 12 m chunk is tested as a whole on the CPU, then
  every blade in it on the GPU. Engines test a few-metre tile in between.
  Our layout is sorted by rank, not by place, so the cheapest test is a
  smaller `ChunkSize` (6 m, 4 m): fewer blades tested in pass 1 at the edge
  of the view, more chunks submitted on the CPU (watch "Grass submit CPU").
- [ ] **Plant-shaped box instead of the sphere** in the view test: rejects
  the band just outside the screen edges, estimated ~0.01 ms with the old
  4 m sphere (`docs/grass-culling.md` → "Costs and why the test is per
  blade"). Less with the tight root-centred sphere; re-estimate first.

Not available: mesh / amplification shaders (cull and emit blades in one
stage, no instance buffer), as Godot 4.7 does not expose them.

## Look

- [ ] **Fit the wind response to a blade model** (`wind_upright`,
  `bend_knee`). G8 added `wind_upright` (`docs/done.md`, off by default):
  the sway scales by `mix(1, upright, wind_upright)`,
  `upright = 1 - smoothstep(0, 1.25, length(lean + push + trampled))`.
  Seen in game: at 1, fewer blades bend fully down as a gust passes.
  But 1 is stronger than Jahrmann's term, which scales the wind by
  the tip height / length (about cos of the tilt), so it is still 0.5 at
  our largest bend (1.25, tip ~60° over). Sway kept, assuming the tilt
  grows linearly with the bend (rough):

  | blade | Jahrmann | slider 1 | slider 0.5 |
  |---|---|---|---|
  | ordinary lean (0.35) | 96 % | 81 % | 90 % |
  | pushed (0.84) | 77 % | 25 % | 63 % |
  | fully bent (1.25) | 50 % | 0 % | 50 % |

  The smoothstep drops too early; 0.5 matches only at the ends. The soft
  limit (`bend_knee`) already removes part of the sway along the bend
  (not across it), so the two stack. Any value above 0 also lowers the
  field's overall sway (the lean counts), which may want a higher
  `wind_bend`.
  - **Plan:** `tools/fit_wind_response.py` (numpy, scipy): the blade as an
    inextensible elastic strip clamped at the root (large-deflection
    cantilever; Luhar & Nepf 2011, de Langre 2008), loaded by drag on the
    wind's normal component (∝ (u·n)²), its stiffness relative to its rest
    shape (curved for the lean, flatter when trampled), its weight, and
    the canopy wind profile (wind falls off roughly exponentially below
    the canopy top, so a flattened blade sits in slower air, which
    Jahrmann ignores and may matter more).
    1. *Knee:* steady shapes over a range of wind loads give tip
       displacement against load; it saturates as the blade
       reconfigures. Fit `bend_knee` (the tanh roll-off) to it.
    2. *Uprightness:* from each starting bend (lean, push, trample, the
       gust itself), add a small gust and measure the extra tip motion.
       That ratio is the realistic upright curve: fit `wind_upright`, or
       change the curve (e.g. to the cosine above, so 1 means "as the
       model").
    Compare through our drawn shape (`grass_bent_point`,
    `grass_bent_length_inv` mirrored in Python), not an idealised one.
  - **Limits:** the wind / stiffness ratio (`wind_bend`) stays free, so
    fit over the range our gusts reach. The push is a leg holding the
    blade (a contact, not a load): model it crudely as a held point and
    say so. GRASS_BEND_MAX is partly a drawing limit (beyond it the top
    hooks into the ground), so the fit only moves the knee below it.
  - **Output:** a write-up in `docs/` with the fitted values and the fit
    error (plots if matplotlib gets installed, otherwise tables), then
    the values or curve in the shader, with the perf rule's bench and
    screenshot diff.
- [ ] **Tufts mixed with single blades** (G7, Jahrmann). Some blades belong to
  no tuft; currently every blade belongs to one.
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

- [ ] **Tip lags behind the middle (whip).** Decide on a design first: not
  ready to implement. GodotGrass samples the wind a second time at
  `TIME + height_factor² × 0.25`, so the tip follows the middle with a
  delay. Our curve (`grass_bent_point`) takes one bend vector per blade.
  A tip lag needs a second bend (2 floats) per blade. The GPU-driven pack is full,
  though: 5 × vec4, Godot's MultiMesh transform + COLOR + CUSTOM, plain
  floats only (no bit packing, see `grass_blade_pack`), and the vertex
  shader can't recompute anything without the seed. Options:
  - (a) Recompute `field_normal` in the vertex shader. That needs the
    ground slope, one world-data fetch per vertex instead of per blade, and
    it frees only 1 float, so (a) alone is not enough.
  - (b) Skip it. Damped sway (R2) and the canopy simulation already give
    lag and overshoot between blades.

  Recommendation: (b) unless the motion still looks stiff after "blades
  turn into the wind" and "stiffness per tuft" (both done, `docs/done.md`).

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
  - **2026-10-18:** the sheen now saturates (`1 − exp(−bend / saturation)`)
    and is centred on the field's mean at the current strength
    (`wind_sheen_term`, `docs/visual/2026-10-18-mean-neutral-sheen`): gusts
    lighten and lulls darken, the wind no longer changes the average
    brightness, and the contrast peaks at a middle strength. Whether gusts
    should be the light or the dark part is still open.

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

- [ ] **Dry tips and tallest blades dry follow the dry patches.** Low
  priority. Both (done 2026-10-19, `docs/done.md`) apply evenly over the
  whole meadow, which isn't sensible: a lush patch shouldn't brown at the
  tips as much as a dry one. Scale `dry_tip_share` (or the strength) and
  `tall_dry` by the patch dryness (`meadow_dryness_of`), with a floor so
  lush patches keep a few. `tall_dry` runs in the compute pass, which has
  the dryness. The dry tips are in the pixel shader, which doesn't: the
  dryness is folded into `tip_color` and the pack is full. Options: roll
  which blades get dry tips in the compute pass and carry the result in the
  `roll` (`custom.a`), or derive the share from the tip colour. Check the
  far ground's mean colour where the blades end.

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
    compute pass, per vertex in the flower cards). The canopy springs:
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
    blade, cheap; in the flower cards once per vertex). `CanopySim.cs` collects the
    movers from a node group (e.g. `"grass_movers"`) each step.

### From the smaller projects (2026-10-17)

From the "Smaller items" in `docs/reference-projects.md`. All four are
simpler than our field, so only two ideas are new: one for the sky and one
for the blade colour. Source links are pinned to the commits read:
[FD] = godot-forest-demo `623212f`
(`https://github.com/GamesNotDeveloped/godot-forest-demo/blob/623212ffeb4efbf4c95323a4a6a57e726be4f6e9/`),
[KY] = kyecedar/godot4.1-grass `e72e70e`
(`https://github.com/kyecedar/godot4.1-grass/blob/e72e70ea04aa47ea8340c20fec51f7b45c417439/`).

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
One idea was new: occlusion culling, now done as HZB culling (`docs/done.md`;
the terrain-only horizon test it first recommended is superseded, see
`docs/grass-culling.md` → "Terrain only: a horizon test"). The rest adds to items above:
G4 "Length-preserving blade curve" (measured: bent blades are up to 25 %
too long; a fix), G8 "Wind response by blade orientation", "Spring-back
after the push" (a cheap option) and "Forward-scattering glow" (a second
source).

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

## Engine and tooling

- [ ] **Godot crashes on quit on macOS (2026-10-22).** Godot 4.7.2 .NET on
  an Apple M5: some runs abort while quitting, after their work is done
  (exit code 134, `libc++abi: … mutex lock failed: Invalid argument`, a
  macOS crash dialog). Seen after a smoke test (`--only=menu`, passed) and
  a short `--write-movie` recording; benches and screenshot runs quit
  cleanly. The crash report shows `NSApplication terminate:` posting its
  "will terminate" notification and Godot's observer locking a mutex that
  shutdown had already destroyed: no project code in the stack. To do:
  look for it in Godot's issues, see whether a newer build fixes it, and
  find which runs trigger it (it may be the C# side's shutdown).
