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
  surface and one draw.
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
- **Rendering:** one `MultiMesh` for all the mobs, one LOD. A ~300-triangle
  capsule doesn't need LODs: Godot picks a MultiMesh's LOD for the whole
  set, and 50 low-poly capsules cost little even in every shadow cascade.
  The boulders went the other way (`Boulders.cs` header): they are many,
  detailed and spread over a large range. Task 6 measures whether mobs
  need the same. Set `MultiMesh.CustomAabb` (or the instance's AABB) to
  cover the radius, so culling never drops a visible mob.
- **No trampling** for now. If it's ever wanted: the canopy sim covers only
  a 64 m window (`CanopySim.GridSize` × `CellSize`), so at most the few mobs
  near the player could take part, a bounded cost. That is an optional
  task at the end, to be measured like any perf change.
- **Time:** the mobs step with the scaled frame `delta`, so T (time stop)
  and the bench freeze them. Their seed is fixed, so bench and screenshot
  runs show the same mobs in the same poses (`--fixed-fps 60`).
- **World space:** the mobs keep scene positions and subscribe to
  `WorldOrigin.Shifted`, moving themselves by the shift. Like the boulders
  (`Boulders.cs`), they must not jump when the origin moves.

## Tasks

### 1. Wander brain: pure logic, test first
- [ ] `scripts/MobBrain.cs`: plain C#, no nodes and no Godot types beyond
  maths (`Vector2` is fine).
  - `MobBrainSettings` holds the weights, walk distance range, wait range,
    turn Beta parameters (2, 6) and turn rate.
  - `MobBrain` holds one mob's state: position (XZ), heading, current
    action and what is left of it, plus its own RNG (a seeded
    `System.Random` or a small xorshift, one stream per mob).
  - `Step(float dt, Func<Vector2, Vector2, Vector2> move)` advances the
    action. `move(from, to)` returns where the mob actually ended up (the
    caller does ground and obstacles). If that falls short of `to` by more
    than a small epsilon, the walk ends and the next action is *turn*.
  - The heading is an angle about +Y; heading 0 faces +Z, matching the mesh.
- [ ] Tests (`tests/TestRunner.Mobs.cs`, registered like the other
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
- Run the unit tests. No game run is needed.

### 2. Spawner logic: pure, test first
- [ ] `scripts/MobSpawning.cs`, pure maths: `RingPoint(rng, centre, r0, r1)`
  (uniform per area), `ShouldDespawn(pos, centre, radius)`, and the
  first-fill and respawn rules from *Decisions*.
- [ ] Tests:
  - Ring samples stay within [r0, r1], and their radial histogram matches
    the area law.
  - A spawn at r1 isn't despawned until the mob has walked the 10 m margin.
  - After the first fill and N respawns, the count stays constant.

### 3. Mob mesh
- [ ] `scripts/MobMesh.cs`: build the capsule and the two eye spheres (dark
  sclera or plain black dots; whatever reads best at 30 m) into one
  `ArrayMesh` with vertex colours, plus a `StandardMaterial3D` with
  `VertexColorUseAsAlbedo`. The origin sits at the feet, and the front is +Z.
- [ ] Keep it within ~300–500 triangles.

### 4. `Mobs` node: spawn, step, draw
- [ ] `scripts/Mobs.cs` (`Node3D`), shaped after `Boulders.cs`:
  - Exports: `Target` (the player), `Ground` (the `Boulders` node, which
    is both `IGround` and `IObstacles`), `Count`, the radii, walk speed
    (~1.2 m/s), `Seed`, and the brain settings.
  - `--no-mobs` leaves the mobs out.
  - Validate the refs with `NodeRefs`.
- [ ] Each frame: step every brain. Its `move` calls `IObstacles.Slide`
  with the mob's radius and a step height of about 0.3 m, then snaps Y to
  `IGround.TryGetHeight`. After that, despawn and respawn, then write the
  MultiMesh transforms (yaw from the heading).
- [ ] Hook up `WorldOrigin.Shifted`, the visibility notification (as in
  `Boulders`) and the custom AABB.
- [ ] Add the node to `scenes/main.tscn` after `Boulders`. Then refresh
  the import cache (memory: *Godot binary and test commands*).
- [ ] Wrap the step in `FrameProfiler.Measure("Mobs")`.
- [ ] Verify: build, unit tests, and a screenshot at the default spawn
  (banner, `--windowed`). Mobs must be visible, stand on the ground, not
  float or sink, and face the way they walk. Open the image for the user
  (memory: *Open images for the user*). Motion is the user's to judge
  (memory: *User judges motion*): hand over with how to run it.

### 5. Tuning panel and docs
- [ ] Add a *Mobs* section to `TuningLayout.Tabs`: count, radii, speed,
  weights, wait and walk ranges, turn rate, seed. Changing the count or
  the seed respawns the mobs. Pick the tab where it belongs, without
  overflow, and check it with a screenshot (memory: *Good UI, no
  shortcuts*).
- [ ] Add `--no-mobs` and the tuning section wherever the other flags and
  tabs are documented (README, the `AppCommands` header, if that is where
  flags live).

### 6. Perf: bench step and budget
- [ ] Add a `mobs` step to `GrassBench` (`StepNames`) that hides the
  `Mobs` node, following the pattern of the other steps.
- [ ] Measure it the way `CLAUDE.md` says (only the steps this change
  needs: `--bench-steps=mobs`). Write
  `docs/perf/<date>-mobs/` with the screenshots (`mobs-before.png` without
  the mobs node, `mobs-after.png` with it), the bench table and the notes.
- [ ] If the mobs cost more than ~0.05 ms, look at the shadow cascades
  (per-instance culling) before anything else.
- [ ] Check that the grass budget still passes: the mobs count against the
  frame, not against the grass cost.

### 7. Wrap up
- [ ] Move the item to `docs/done.md` and leave the optional follow-ups
  below in `docs/todo.md`.

## Optional follow-ups (not scheduled)
- An idle animation or a bob while waiting, and a walk bob.
- Mobs near the player trample the grass (the 64 m window bounds the
  cost); bench it.
- Footsteps from `FootstepSynth` for mobs close by.
- A real model with animation (the MultiMesh then needs vertex animation
  or per-instance skeletons, which is a separate design).
- GOAP or another planner in place of the decision table once the mobs
  have goals.

## Notes from earlier tasks
(Each task adds what the next ones need to know.)
