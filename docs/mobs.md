# Mobs: wandering placeholders

Plan of 2026-11-01. About 50 simple mobs wander the meadow around the
player. They spawn in a ring, despawn when they leave the radius, and pick
what to do next from a weighted decision table. They look like capsules with
two eyes, so you can see which way each one faces.

The tasks run in order, **one agent per task**. Each agent reads this file,
`CLAUDE.md` and the memory index first, does its task, ticks the box, adds
anything the next tasks need to know under *Notes from earlier tasks* at
the end, and commits (`CLAUDE.md`: commit between tasks; don't push). If a
task finds that the plan is wrong, it says so in the notes and stops; it
does not redesign later tasks on its own.

## Decisions

- **Look:** a capsule about 1.6 m tall and 0.35 m in radius, with two eyes
  on the front (+Z in mesh space, the walking direction) at about 80 % of
  its height. A single mesh with vertex colours (body plus eyes), so one
  surface and one draw. *Since replaced, first by a low-poly skeleton (see
  "Skeleton model" at the end), then by the four spooky kinds (skeleton,
  zombie, mummy, tree; one MultiMesh each, a shared texture atlas):
  `docs/spooky-mobs.md`, cost in
  `docs/perf/2026-11-01-spooky-mobs/notes.md`.*
- **Spawner:** `Count` = 50 mobs. They spawn at a uniform spot in the ring
  `SpawnMinRadius` = 120 m … `SpawnMaxRadius` = 200 m around the player. A
  mob despawns once it is more than `DespawnRadius` = 210 m away. The
  10 m above the spawn radius keeps a mob that just spawned at the rim from
  despawning at once. A despawned mob respawns in the ring, so the count
  stays at `Count`.
  The **first fill** places the mobs uniformly over the whole disc
  `SpawnNearRadius` = 15 m … 200 m. Otherwise the start would show an empty
  disc with all the mobs in the outer ring.
  "Uniform" means uniform per area: `r = sqrt(lerp(r0², r1², u))`.
  **Teams** (since 2026-11-03): mobs spawn in teams of `TeamSizeMin` …
  `TeamSizeMax` = 1 … 10 (each size as likely), one kind each, spread
  uniformly over a disc of `TeamSpacing` · √size (1.5 m: ten within 4.7 m)
  round a team centre drawn as above, kept that far inside the ring where it
  is wide enough and clamped into it otherwise. The next team's size is
  drawn once (`MobStore.NextTeam`) and respawns wait until it fits, so the
  count sits up to one team short of `Count`; the first fill cuts its last
  team to fit. The members then wander off on their own. 1 … 1 is the old
  spread of single mobs (the uniformity tests use it). In F7 under Mobs >
  All kinds > Teams.
- **Decisions:** a weighted-random decision table with three actions:
  - *walk:* a random distance (e.g. 3–15 m) along the current heading,
  - *turn:* by a random angle (below),
  - *wait:* a random 1–5 s.

  When an action ends, the mob draws the next one from the weights.
  Example weights (tunable): walk 0.5, turn 0.3, wait 0.2. Optionally, a
  row per previous action (after *turn*, mostly *walk*), which makes the
  table a small Markov chain. A walk that a boulder blocks ends early and
  forces a *turn*.

  For the record: F.E.A.R.'s AI (Jeff Orkin) was GOAP, goal-oriented
  action planning over a three-state machine (Goto, Animate, UseObject),
  not a decision table. A planner is overkill for wandering. The table
  keeps the same split, though: a decision layer picks an action, and an
  executor runs it. GOAP could replace the decision layer later without
  touching the movement.
- **Turn angle:** `|θ| = 180° · x` with `x ~ Beta(2, 6)`. That puts the
  mode at 30°, makes 0° and 180° rare (the density is zero at both ends),
  and the mean is 45°. The sign is ±1 with equal odds. A Beta(2, b) sample
  is the ratio of Gammas `g₂ / (g₂ + g_b)`, where `Gamma(k)` for integer k
  is `−ln(u₁·…·u_k)`. That needs no library. The mob turns at a limited
  rate (e.g. 90°/s), not in a single frame.
- **Data layout (scales to fauna later):** the mobs are data-oriented from
  the start. A `MobStore` holds one array per field (positions, headings,
  current actions, the time or distance an action has left, an RNG state
  per mob). Plain functions loop over all of them. There is no object and
  no delegate per mob. Later herds of 100–500 deer and flocks of birds then
  reuse the same loop at thousands of entries, which can move to
  `Parallel.For` or a GPU compute pass (like the grass field) without a
  rewrite. No ECS library for now: a few species, each with tight arrays,
  is what an ECS would give us. Revisit it when many species mix
  components (predators and prey, needs, groups changing at runtime).
  Converting arrays to a library then is mechanical.
- **This plan: individual units only.** Each mob roams on its own. There
  is no herd, flocking or boids logic and no neighbour queries; those are
  follow-ups (below).
- **Rendering:** one `MultiMesh` for all the mobs, one LOD. A ~300-triangle
  capsule doesn't need LODs: Godot picks a MultiMesh's LOD for the whole
  set, and 50 low-poly capsules cost little even in every shadow cascade.
  The boulders went the other way (`Boulders.cs` header): they are many,
  detailed and spread over a large range. Task 6 measures whether mobs
  need the same. Set `MultiMesh.CustomAabb` (or the instance's AABB) to
  cover the radius, so culling never drops a visible mob. Turn on
  per-instance custom data (`UseCustomData`) now and write each mob's
  animation phase into it (0 for now). Vertex animation textures will read
  it later, and the MultiMesh setup stays as it is.
- **No trampling** for now. If it's ever wanted: the canopy sim covers only
  a 64 m window (`CanopySim.GridSize` × `CellSize`), so at most the few mobs
  near the player could take part, a bounded cost. That is an optional
  task at the end, to be measured like any perf change.
- **Near/far movement:** within `NearRadius` (~40 m) a mob moves through
  `IObstacles.Slide` (the boulders) and `IGround.TryGetHeight` every frame.
  Beyond it, it uses the terrain height only (no boulder collision; at that
  distance nobody sees the difference). Far mobs also update every
  `FarUpdateInterval` frames (e.g. 4) in staggered groups (mob i updates
  when `(frame + i) % interval == 0`), each with the time that has built up
  since its last update. The brain still decides for every mob; only the
  ground work is thinned.
- **Time:** the mobs step with the scaled frame `delta`, so T (time stop)
  and the bench freeze them. Their seed is fixed, so bench and screenshot
  runs show the same mobs in the same poses (`--fixed-fps 60`).
- **World space:** the mobs keep scene positions and subscribe to
  `WorldOrigin.Shifted`, moving themselves by the shift. Like the boulders
  (`Boulders.cs`), they must not jump when the origin moves.

## Tasks

### 1. Wander brain: pure logic, test first
- [x] `scripts/MobStore.cs` and `scripts/MobBrain.cs`: plain C#, no nodes
  and no Godot types beyond maths (`Vector2` is fine).
  - `MobBrainSettings` holds the weights, walk distance range, wait range,
    turn Beta parameters (2, 6) and turn rate.
  - `MobStore` is the arrays, sized to a capacity: position (XZ), heading,
    action, what is left of it, target heading, and an RNG state (a
    `uint` per mob for xorshift/PCG, seeded from `Seed` and the index;
    no `System.Random` objects). It has `Add` and `RemoveAt` (swap with the
    last, so the arrays stay dense) and `Count`.
  - `MobBrain.Decide(store, settings, dt)` advances the actions of all the
    mobs and writes each mob's wanted step into a `desired` array (XZ).
    The node then resolves ground and obstacles and writes the result back.
    `MobBrain.Resolve(store, i, actual)` stores where mob i ended up. If
    that falls short of the wanted step by more than a small epsilon, the
    walk ends and the next action is *turn*.
  - No allocation per frame: the arrays are reused.
  - The heading is an angle about +Y; heading 0 faces +Z, matching the mesh.
- [x] Tests (`tests/TestRunner.Mobs.cs`, registered like the other
  `TestRunner.*.cs` partials):
  - The same seed gives the same path over 1000 steps, and two seeds
    differ.
  - Over many draws, the action frequencies match the weights (within a
    tolerance).
  - Turn-angle histogram: the mode lies in 20–40°, below 5° and above
    150° are rare, left and right are each about 50 %.
  - The turning rate never exceeds the limit, and walk lengths stay in
    range.
  - A blocking `move` ends the walk and the next action is *turn*.
  - `dt` = 0 changes nothing (time stop).
  - `RemoveAt` keeps the other mobs' state, the moved one included.
  - Allocation-free step: `GC.GetAllocatedBytesForCurrentThread` doesn't
    change over 100 steps.
- Run the unit tests. No game run is needed.

### 2. Spawner logic: pure, test first
- [x] `scripts/MobSpawning.cs`, pure maths: `RingPoint(rng, centre, r0, r1)`
  (uniform per area), `ShouldDespawn(pos, centre, radius)`, and the
  first-fill and respawn rules from *Decisions*.
- [x] Tests:
  - Ring samples stay within [r0, r1], and their radial histogram matches
    the area law.
  - A spawn at r1 isn't despawned until the mob has walked the 10 m margin.
  - After the first fill and N respawns, the count stays constant.

### 3. Mob mesh
- [x] `scripts/MobMesh.cs`: build the capsule and the two eye spheres (dark
  sclera or plain black dots; whatever reads best at 30 m) into one
  `ArrayMesh` with vertex colours, plus a `StandardMaterial3D` with
  `VertexColorUseAsAlbedo`. The origin sits at the feet, and the front is +Z.
- [x] Keep it within ~300–500 triangles.

### 4. `Mobs` node: spawn, step, draw
- [x] `scripts/Mobs.cs` (`Node3D`), shaped after `Boulders.cs`:
  - Exports: `Target` (the player), `Ground` (the `Boulders` node, which
    is both `IGround` and `IObstacles`), `Count`, the radii, walk speed
    (~1.2 m/s), `Seed`, and the brain settings.
  - `--no-mobs` leaves the mobs out.
  - Validate the refs with `NodeRefs`.
- [x] Each frame:
  - `MobBrain.Decide` over the store.
  - Ground work per *Near/far movement*. Near mobs go through
    `IObstacles.Slide` (the mob's radius, a step height of about 0.3 m)
    and then `IGround.TryGetHeight`. Far mobs use the terrain's height in
    their staggered groups. The terrain is the `Ground` the `Boulders` node
    lies on; take it as its own export.
  - `MobBrain.Resolve`, then despawn and respawn.
  - Write the MultiMesh with `RenderingServer.MultimeshSetBuffer` from one
    reused float array (transform plus custom data). Yaw comes from the
    heading.
- [x] Hook up `WorldOrigin.Shifted`, the visibility notification (as in
  `Boulders`) and the custom AABB.
- [x] Add the node to `scenes/main.tscn` after `Boulders`. Then refresh
  the import cache (memory: *Godot binary and test commands*).
- [x] Wrap the step in `FrameProfiler.Measure("Mobs")`.
- [x] Profile it with 5,000 mobs on the command line (`--mob-count=5000`,
  wide enough for the radius): the `Mobs` time in the perf panel should
  stay well below 1 ms. Note the number. It is the headroom for herds.
- [x] Verify: build, unit tests, and a screenshot at the default spawn
  (banner, `--windowed`). Mobs must be visible, stand on the ground, not
  float or sink, and face the way they walk. Open the image for the user
  (memory: *Open images for the user*). Motion is the user's to judge
  (memory: *User judges motion*): hand over with how to run it.

### 5. Tuning panel and docs
- [x] Add a *Mobs* section to `TuningLayout.Tabs`: count, radii, speed,
  weights, wait and walk ranges, turn rate, seed. Changing the count or
  the seed respawns the mobs. Pick the tab where it belongs, without
  overflow, and check it with a screenshot (memory: *Good UI, no
  shortcuts*).
- [x] Add `--no-mobs` and the tuning section wherever the other flags and
  tabs are documented (README, the `AppCommands` header, if that is where
  flags live).

### 6. Perf: bench step and budget
- [x] Add a `mobs` step to `GrassBench` (`StepNames`) that hides the
  `Mobs` node, following the pattern of the other steps.
- [x] Measure it the way `CLAUDE.md` says (only the steps this change
  needs: `--bench-steps=mobs`). Write
  `docs/perf/<date>-mobs/` with the screenshots (`mobs-before.png` without
  the mobs node, `mobs-after.png` with it), the bench table and the notes.
- [x] If the mobs cost more than ~0.05 ms, look at the shadow cascades
  (per-instance culling) before anything else.
- [x] Check that the grass budget still passes: the mobs count against the
  frame, not against the grass cost.

### 7. Wrap up
- [x] Move the item to `docs/done.md` and leave the optional follow-ups
  below in `docs/todo.md`.

## Optional follow-ups (not scheduled)

Fauna at scale: herds of 100–500 deer, flocks of birds. The data layout
above is meant for this.
- **Herds:** a herd entity of its own (a centre, a heading, a decision
  table). The members flock around it with boids-style rules, and a
  spatial grid (hash) answers neighbour queries. Far herds move only as a
  centre and skip the per-member work, like the grass thinning with
  distance.
- **Vertex animation textures:** the walk cycle baked into a texture, with
  the MultiMesh custom data as each instance's phase. Godot can't afford
  hundreds of skinned skeletons.
- **Bird flocks on the GPU:** compute boids, or flight worked out in the
  vertex shader, like the motes.
- **Parallel or compute step:** `Parallel.For` over the store, or the whole
  store in a GPU buffer, once one thread becomes too slow.
- **An ECS library** (Arch, Friflo) once many species mix components.

Other:
- An idle animation or a bob while waiting, and a walk bob.
- Mobs near the player trample the grass (the 64 m window bounds the
  cost); bench it.
- Footsteps from `FootstepSynth` for mobs close by.
- A real model with animation (through vertex animation textures, above).
- GOAP or another planner in place of the decision table once the mobs
  have goals.

## Notes from earlier tasks
(Each task adds what the next ones need to know.)

**Task 1 (wander brain), 2026-11-01:**
- Files: `scripts/MobStore.cs` (`MobAction`, `MobStore`, `MobRandom`),
  `scripts/MobBrain.cs` (`MobBrainSettings`, `MobBrain`), tests in
  `tests/TestRunner.Mobs.cs` (8 tests, all pass).
- `MobStore(capacity, seed)`: public readonly arrays `Position` (Vector2,
  scene XZ, `.Y` is Z), `Heading`, `Action` (`MobAction` byte enum: `Walk`,
  `Turn`, `Wait`), `Left` (m for a walk, s for a wait, 0 for a turn),
  `TargetHeading`, `Rng` (uint), `Desired` (Vector2). `Count`, `Capacity`,
  `Seed`; `int Add(Vector2 position, float heading)` (throws when full),
  `RemoveAt(i)` (last mob moves into slot i), `Clear(seed)` (for a respawn
  on a count or seed change: empties the store and restarts the streams).
- The RNG of a mob is seeded from `Seed` and its **spawn number** (the
  number of `Add`s since `Clear`), not its slot, so a respawn in a freed
  slot doesn't replay the previous mob. The first fill has spawn number =
  index. `MobRandom` (PCG, one `uint` of state, any value valid):
  `Next(ref uint)`, `Next01`, `Range(ref uint, from, to)`,
  `Seed(seed, stream)`. Task 2's `RingPoint(rng, …)` can take a
  `ref uint` stream from `MobRandom.Seed(seed, someStream)`; pick a stream
  that isn't a spawn number (e.g. negative) so it doesn't share a mob's.
- A new mob starts with a finished wait, so it draws its first action on
  the first `Decide` with dt > 0.
- **Plan deviation:** `MobBrain.Resolve(store, i, actual, settings)` takes
  the settings too: a blocked walk draws a turn angle (Beta parameters).
  Walk speed lives in `MobBrainSettings.WalkSpeed` (1.2 m/s), since the
  brain needs it for the wanted step; the node's speed export should map
  onto it. Turn rate is `TurnRateDegrees`. The optional Markov rows (a
  weight row per previous action) were not done: one row of three weights.
- **`desired` contract:** `MobBrain.Decide(store, settings, dt)` writes
  `store.Desired[i]` for every mob (zero unless walking) and has already
  taken the step off the walk's `Left`. The caller must then call
  `Resolve` **for every mob, every frame `Decide` ran**, with where the mob
  ended up (`Position[i] + Desired[i]` when nothing is in the way, e.g. far
  mobs, which skip boulders); a mob not resolved stays put but has used up
  its walk distance. `Resolve` blocks the walk when progress along the
  wanted step falls short by more than `MobBrain.BlockTolerance` (1 mm):
  at 1.2 m/s and 60 fps (2 cm a frame), a slide along a boulder that bends
  the step by more than ~18° counts as blocked; the threshold depends on
  the step length, so revisit it if that matters.
  For the far mobs' staggered ground work, only the height lookup needs
  thinning: XZ can move every frame.
- Heading h faces `MobBrain.Forward(h)` = (sin h, cos h) in XZ, which is
  `new Basis(Vector3.Up, h)` applied to +Z: use that for the yaw in the
  MultiMesh transform. Positive turns go toward +X (the mob's left).
  `MobBrain.WrapAngle` wraps into (−π, π].
- dt ≤ 0 returns at once with `Desired` zeroed: time stop changes nothing.
  Each step changes at most one action per mob (the next one starts on the
  next step), so a long frame loses at most its own length at an action's
  end.
- `MobBrainSettings` is a class with settable properties (for the tuning
  panel); the brain tolerates bad values (negative weights → 0, reversed
  ranges, Beta parameters < 1 → 1), so no separate validation exists.

**Task 2 (spawner), 2026-11-01:**
- Files: `scripts/MobSpawning.cs` (`MobSpawnSettings`, `MobSpawning`),
  tests in `tests/TestRunner.MobSpawning.cs` (6 tests, all pass; a
  mutation to radius-uniform sampling fails two of them). `MobStore` gained
  the spawner's stream: `public uint SpawnRng`, seeded from stream
  `MobStore.SpawnStream` (−1) and restarted by `Clear`, so a seed change
  can't leave the spawner on the old seed.
- `MobSpawnSettings` (class, settable properties like `MobBrainSettings`):
  `Count` 50, `SpawnNearRadius` 15, `SpawnMinRadius` 120, `SpawnMaxRadius`
  200, `DespawnRadius` 210. Bad values are tolerated: negatives → 0, radii
  sorted (near ≤ min ≤ max), a despawn radius inside the ring counts as
  `SpawnMaxRadius`.
- `MobSpawning.RingPoint(ref uint rng, centre, r0, r1)` (uniform per area,
  r0 = 0 is the disc, two draws), `ShouldDespawn(pos, centre, radius)`
  (strictly more than `radius`).
- **How task 4 calls it:** at start (and in task 5 on a count or seed
  change) `MobSpawning.FirstFill(store, spawnSettings, playerXZ, seed)`: it
  calls `store.Clear(seed)` itself, then places `Count` mobs over
  15–200 m with uniform headings. Each frame, after `Decide` and every
  `Resolve`: `MobSpawning.Respawn(store, spawnSettings, playerXZ)` removes
  mobs beyond 210 m and refills the ring 120–200 m to `Count`; it returns
  how many it added. Both allocate nothing. `playerXZ` is the player's
  scene position (`new Vector2(p.X, p.Z)`), in the same frame of reference
  as the store, so after a `WorldOrigin.Shifted` move the store first.
- Gotchas: the count is capped at `store.Capacity` (silently: size the
  store to `Count`, and allocate a new one when task 5 raises the count
  past it); a store holding more than `Count` keeps the extra mobs until
  the next `FirstFill`. `Respawn` reorders slots (swap-with-last), so
  anything the node keeps per index outside the store (e.g. the far
  mobs' time since their last height update) must live in the store or be
  reset; the far-update stagger `(frame + i) % interval` only needs the
  index, so it is fine. A far teleport despawns everyone, and the mobs
  then come back in the 120–200 m ring only, leaving the inner disc empty
  until they wander in; if that shows, task 4 can call `FirstFill` on a
  teleport (it re-seeds, so the mobs repeat the start's pattern around the
  new spot).

**Task 3 (mob mesh), 2026-11-01:**
- File: `scripts/MobMesh.cs` (static class, like `BoulderMesh`); test
  `Mobs: the mesh stays in budget, …` appended to `tests/TestRunner.Mobs.cs`
  (passes; all 128 unit tests pass).
- API: constants `MobMesh.Height` (1.6), `Radius` (0.35, the body and
  collision radius), `EyeHeight` (1.28), `EyeRadius` (0.08), `EyeSpacing`,
  `PupilDegrees`, `TriangleCount` (416: body 256, each eye 80);
  `FrontReach` (≈ 0.38 m: the eyes stand out ≈ 3 cm beyond `Radius` on the
  front only, so `Radius` is right for `IObstacles.Slide`).
  `MobMesh.Build()` returns the plain `Geometry` (positions, unit normals,
  colours, indices; no Godot resources); `MobMesh.CreateMesh()` makes the
  one-surface `ArrayMesh` (its AABB from the vertices: x ±0.35, y 0..1.6,
  z −0.35..`FrontReach`); `MobMesh.Material()` the `StandardMaterial3D`
  (`VertexColorUseAsAlbedo`, `VertexColorIsSrgb`, roughness 0.75). Shadow
  casting is the instance's `CastShadow`, on by default: leave the
  `MultiMeshInstance3D` (or the RenderingServer instance) at its default.
- Look: a rust-red body darkening towards the feet, white eyeballs with
  near-black pupil caps looking straight along +Z (sharp edge: the pupil has
  vertices of its own). Not seen rendered yet: task 4's screenshot is the
  first look; if the eyes don't read at 30 m, `EyeRadius`, `PupilDegrees`
  and the colours are the knobs (`TriangleCount` follows the segment
  constants and `Build` checks it).
- Origin at the feet, front +Z: the MultiMesh transform is
  `new Transform3D(new Basis(Vector3.Up, heading), new Vector3(x, groundY, z))`,
  no offset needed.
- Reminder for task 4 (also in task 2's notes): `Respawn` reorders slots
  (swap with the last), so any per-mob data the node keeps across frames
  (e.g. the far mobs' last ground height Y, used between their staggered
  height updates) must be an array in `MobStore` that `RemoveAt` and `Add`
  move with the rest, not an array in the node indexed by slot. Task 1/2's
  store has no Y yet: add it there (and to `RemoveAt`, plus the
  `RemoveAt` test).

**Task 4 (`Mobs` node), 2026-11-01:**
- Files: `scripts/Mobs.cs` (`partial class Mobs : Node3D`), node `Mobs` in
  `scenes/main.tscn` right after `Boulders` (ext_resource id `43_mobs`, no
  uid line, like `40_boulders`); `MobStore.GroundHeight` (float per mob,
  scene Y of the feet, moved by `RemoveAt`, 0 on `Add`; the node fills it);
  tests in `tests/TestRunner.Mobs.cs`: the `RemoveAt` test covers
  `GroundHeight`, plus *an instance packs in Godot's MultiMesh layout* and
  *resolving the whole wanted step only stores the position* (130 unit
  tests pass). `CommandLine.cs` header lists `--no-mobs` and `--mob-count`;
  **README not yet** (task 5).
- Exports: `Target` (player), `Ground` (the `Boulders` node, checked for
  `IGround` and `IObstacles`), `Terrain` (the `Terrain` node, `IGround`),
  `Count` 50, `SpawnNearRadius` 15, `SpawnMinRadius` 120, `SpawnMaxRadius`
  200, `DespawnRadius` 210, `NearRadius` 40, `FarUpdateInterval` 4,
  `StepHeight` 0.3, `TeleportDistance` 150, `Seed` 4211, and in the group
  *Brain*: `WalkSpeed` 1.2, the three weights, walk and wait ranges,
  `TurnBetaA/B`, `TurnRateDegrees`. The spawner and brain exports are
  pass-through properties onto the node's private `MobSpawnSettings` and
  `MobBrainSettings`, so the tuning panel can bind them and the next frame
  uses the value. **Changing `Count` or `Seed` does nothing yet** (task 5):
  a respawn must make a new `MobStore` (and MultiMesh allocation, buffer)
  when the count exceeds the capacity, then `MobSpawning.FirstFill`. The
  store is sized to `Count` once in `_Ready`; the buffer
  (`Mobs.InstanceFloats` = 16 floats per instance) and
  `MultimeshAllocateData` use the same capacity, and `InitInstance` writes
  the constant entries of every slot once. `Mobs.Store` exposes the store.
- Flags: `--no-mobs` (the node turns off processing in `_Ready`; frame
  pixel-identical to the build without the node), `--mob-count=N` (read in
  `_Ready`, before the store is sized).
- Frame order (default process priority, after `Boulders` in tree order,
  so after the player and the floating origin): first frame →
  `FirstFill` (the player's `_Ready` runs after ours, so not in `_Ready`);
  a world-space jump of the target by more than `TeleportDistance` →
  `FirstFill` again (re-seeds: the start's pattern around the new spot).
  150 m, not 100 m: G jumps exactly 100 m and turns around to look back,
  and a respawn keeps the mobs it looks at (the ring still covers the
  inner disc but for a sliver). Then, with the scaled `delta` (capped at
  0.1 s; time stop skips the step) `Decide` and the ground loop: near mobs
  (< `NearRadius`) that walk go through `IObstacles.Slide` (radius
  `MobMesh.Radius`, `StepHeight`) and `IGround.TryGetHeight` from a step
  above the feet, then `Resolve`; far mobs move the whole step and look up
  the terrain height when `(frame + i) % FarUpdateInterval == 0`. Mobs that
  can't be blocked (far, or standing still) get their position stored
  directly instead of through `Resolve` (equivalent, guarded by the test
  above). Then `Respawn`, heights for the new mobs, and the buffer:
  `MultimeshSetCustomAabb` (tight around the mobs as they stand, plus the
  mesh's reach at any yaw), `MultimeshSetBuffer`, `MultimeshSetVisibleInstances`.
  Respawn and the buffer write run while time stands still too (cheap).
- Rendering: one RenderingServer instance (`InstanceCreate2`) on a
  MultiMesh with `customDataFormat: true` (custom data x = phase, 0), shadow
  casting at its default (on). `NotificationVisibilityChanged` shows/hides
  the instance, so task 6's bench step can hide the node; the step keeps
  running while hidden. `WorldOrigin.Shifted` moves the XZ positions.
- **Stress (5000 mobs)**, `--mob-count=5000 --no-focus-pause --perf-dump`
  (the perf panel's CPU section, 0.5 s window), Ryzen 9 7950X:
  `Mobs` **0.85 ms** in the normal Debug build (both runs), 0.56–0.57 ms with
  `dotnet build --no-incremental -p:Optimize=true` (closer to an export).
  50 mobs cost about 1 % of that. Allocation: none measurable (the managed
  KB/frame line doesn't move with the step or draw switched off). Debug
  breakdown at 5000 (by switching parts off, before the last tweaks):
  `Decide` ~0.22 ms, far height lookups (`WorldNoise.Height`, ~1250 a
  frame) ~0.33, `Resolve` ~0.19 (now only for walking near mobs), buffer
  write ~0.12, near ground work ~0.09, respawn ~0.03. So it's "below 1 ms"
  but not "well below" in Debug: `FarUpdateInterval` 8 would save ~0.15 ms,
  `Parallel.For` over the far mobs is the step after that.
- Look (`docs/visual/2026-11-01-mobs/`): at the default spawn five or so
  mobs show at 60–200 m, half hidden in the grass; with 1500 mobs the eyes
  read from ~15 m, and with the grass hidden the feet sit on the terrain.
  The eyes look a little bluish in this backlit default light (sky fill on
  the white sclera); fine for placeholders.
- For task 6: the node is `../Mobs` from the root, hide it with
  `Visible = false`. No shadow-cascade work was done; per the plan, check
  there first if it costs more than ~0.05 ms.
- Not exercised in a run: time stop (T), the floating-origin shift and the
  teleport refill (code only). The smoke test was not run (memory).

**Task 5 (tuning panel and docs), 2026-11-01:**
- Files: `scripts/Mobs.cs`, `scripts/MobSpawning.cs`, `scripts/TuningLayout.cs`,
  `scripts/TuningPanel.cs` (export `Mobs`), `scripts/TuningPanel.NodeSettings.cs`,
  `scenes/main.tscn` (TuningPanel's `Mobs` path), `README.md`,
  `scripts/CommandLine.cs` header, `scripts/Boulders.cs` (a comment), tests
  in `tests/TestRunner.MobSpawning.cs` and `tests/TestRunner.Mobs.cs`
  (132 unit tests pass).
- **Count and seed respawn:** the `Count` and `Seed` setters set a refill
  flag when the value changes (equal values, e.g. the panel's resets, do
  nothing). Next frame `MobSpawning.Refill(store, settings, centre, seed)`
  replaces the store when its capacity isn't the count (raised *or*
  lowered, so a drop from 5000 to 50 doesn't keep uploading 5000 slots)
  and calls `FirstFill`; the node then reallocates the MultiMesh and its
  buffer (`Mobs.Allocate`) to the new capacity. The teleport refill goes
  through the same call (same count: same store). Count 0 skips
  `MultimeshSetBuffer` (empty buffer). Tests: *a count or seed change
  refills a store sized to the count* (pure) and *the node respawns on a
  count or seed change* (instantiates `main.tscn`; fails with the flag
  removed, checked by mutation).
- **Tab (superseded, see the Mobs tab note below):** the *Rocks* tab became **World** (`--tune=world`): the eleven
  tabs fill the bar edge to edge, so a twelfth *Mobs* tab would have
  overflowed. Sections: *Mobs (a change here respawns them)* (count,
  seed), *Mobs: spawning* (first-fill disc from, respawn ring from, spawn
  out to, despawn beyond), *Mobs: moving* (walk speed, turn rate, near
  radius, far height interval), *Mobs: what next* (three weights, walk and
  wait ranges, Beta a/b), then *Boulders* and *Boulder size*. Mobs first:
  they're on by default (the boulders are off) and all 19 rows fit
  without scrolling. `StepHeight` and `TeleportDistance` have no row.
  Screenshot: `docs/visual/2026-11-01-mobs/tuning-mobs.png` (crop
  committed as `tuning-mobs-crop.jpg`; notes in `notes.md` there).
- The rows go through the panel's `Tunable` description (section `Mobs`,
  keys = the property names), so save to `user://tuning.cfg`, Copy
  (`; Mobs node (main.tscn)`), per-row reset and presets work like the
  boulders'. Their defaults are the values as loaded, so `--mob-count`
  becomes the count's default. No preset sets mob values.
- For task 6: nothing here changes rendering or the per-frame step
  (the refill check is one bool). The node is still `../Mobs` from the
  root; a count change mid-run works (the node test above).
- Not run: smoke test (memory), benches (not a perf change), import
  refresh (no new files).

**Task 6 (perf: bench step and budget), 2026-11-01:**
- Files: `scripts/GrassBench.cs` (step `mobs`, last in `StepNames`; result
  line `mobs (not part of the grass cost): …`), `scripts/PerfPanel.cs`
  (optional export `Mobs`, passed to `GrassBench.FromCommandLine`),
  `scenes/main.tscn` (PerfPanel's `Mobs` path), `tools/metal_bench.py`
  (the step's line, so the Metal script splits the steps right),
  `CLAUDE.md` (step-name list), `docs/perf/2026-11-01-mobs/` (notes,
  `mobs-after.jpg`; the PNGs are local).
- The step hides the node (`GpuCostFeatures.Hide`) and runs **only via
  `--bench-steps=mobs`**, not in the default `--bench` or the breakdown:
  those split the grass cost (flowers, terrain and the soft-shadow filter
  are there as parts of what the grass frame pays for), and the mobs are a
  separate scene feature; adding them to every post-shader-change bench
  would cost 5 s each time for a ~0 ms line.
- RX 6800: **50 mobs cost 0.001 ms** (two runs; a third read 0.005 ms),
  frame 1.875 → 1.874 ms without them; noise ~0.001–0.002 ms. Below the
  0.05 ms threshold, so no shadow-cascade work. 1500 mobs: 0.18 ms, of
  which 0.14 ms are shadows (the one MultiMesh AABB puts every mob in
  every cascade of both directional lights, also beyond the 120 m shadow
  distance). For herds, split the MultiMesh (near casting / far not, or
  per chunk) before anything else; findings in the perf notes.
- Grass budget passes (0.501 ms ≤ 0.55 ms); `GrassBudgetMs` unchanged.
- Image: 946 pixels differ between `--no-mobs` and the default: about nine
  far mobs on the horizon band and a 1/255 sun-shaft streak behind the mob
  nearest the sun. Nothing else.
- Not run: unit tests (no covered logic changed), smoke test (memory),
  full or breakdown bench (needs the user's OK).

**Task 7 (wrap up), 2026-11-01:**
- The item moved to `docs/done.md` under a new *Gameplay* heading (first,
  as in `docs/todo.md`). The follow-ups are separate unchecked items in
  `docs/todo.md` → *Gameplay*: check in game (time stop, origin shift,
  teleport refill, live count change), split the MultiMesh for shadows
  before scaling, idle/walk bob, trampling, footsteps, a real model via
  vertex animation textures, herds, GPU bird flocks, a parallel or compute
  step, an ECS library. GOAP stays here only (*Optional follow-ups*), not
  in the list.
- Docs only: no build, tests or runs.

### Mobs tab (2026-11-01, after task 7)
*Superseded by spooky mobs task 9 (`docs/spooky-mobs.md`): the tab now has
pages All kinds, Skeleton, Zombie, Mummy and Tree, and the brain keys moved
to `[Mobs.<kind>]`.*
- The mobs moved to their own F7 tab **Mobs** (`--tune=mobs`), after
  **Rocks**, which is back as the boulders' tab. The tab bar doesn't clip:
  `TuningPanel` widens the panel to the left (`ClipTabs = false`), to
  about 710 px at 1600x900. Sections: *Population* (count, seed),
  *Spawning*, *Walking* (speed, turn rate), *What next* (weights),
  *Action lengths*, *Turn angle* (Beta a/b), *Cost (CPU)* (near radius,
  far height interval). Same settings keys as before, so saved values carry over.

### Skeleton model (2026-11-01)
- The capsule is replaced by "Low poly skeleton" by Sandwich
  (https://blendswap.com/blend/15950, CC-BY 4.0; credit in
  `assets/mobs/LICENSE.md`). The `.blend` has no armature, vertex groups,
  animations, UVs or images: not rigged, not textured, one grey Diffuse.
- `assets/mobs/skeleton.obj`: one of its three copies, exported with
  Blender 5.2 (front −Y → +Z), scaled to `MobMesh.Height` 1.6 m, feet at
  the origin, torso on the Y axis; 364 triangles (the capsule had 416),
  one surface. Arms reach ±0.42 m in x, the head 0.32 m to the front;
  `MobMesh.Radius` stays 0.35 m for collision.
- `MobMesh` now loads that OBJ (`CreateMesh` returns a copy) and gives it
  a matte material in the model's grey; the procedural capsule, eyes and
  `Build()` are gone, and the mesh test checks the loaded mesh instead.
- Vertex animation textures still need a rig or hand-made poses first.
- *Since replaced by the spooky mobs' skeleton (same file name,
  `docs/spooky-mobs.md`); its credit left `assets/mobs/LICENSE.md`.*
