# Spooky mobs: skeleton, zombie, mummy and tree

Plan of 2026-11-01. The wandering mobs (`docs/mobs.md`) become four kinds
from `/home/ak/Documents/assets/spooky/spooky.blend`: skeleton, zombie,
mummy and tree. Each kind behaves in its own silly way towards the player
and, in phase 2, towards the other kinds. The new skeleton replaces the
BlendSwap one (`assets/mobs/skeleton.obj`).

The tasks run in order, **one agent per task**, the same way as in
`docs/mobs.md`. Each agent reads this file, `docs/mobs.md` (its *Notes from
earlier tasks* describe the code as it stands), `CLAUDE.md` and the memory
index first. It does its task, ticks the boxes, adds what the next tasks
need to know under *Notes from earlier tasks* at the end, and commits
(don't push). If a task finds that the plan is wrong, it says so in the
notes and stops; it does not redesign later tasks on its own.

Phase 1 (tasks 1–11) is the plan. Phase 2 (tasks 12–17) is sketched and
gets planned in detail once phase 1 has been seen in game.

## The models

Measured in Blender 5.2 on 2026-11-01:

| Object in the .blend | Kind | w × d × h (m) | Triangles after Decimate |
|---|---|---|---|
| `WBA_Skeleton_Body_GEO` | skeleton | 1.32 × 0.60 × 1.43 | 1401 (ratio 0.15) |
| `WBA_Zombie_Body_GEO` | zombie | 1.39 × 0.74 × 1.44 | 1665 (ratio 0.1) |
| `WBA_Mummy_Body_GEO` | mummy | 1.33 × 0.69 × 1.44 | 1384 (ratio 0.1) |
| `WBA_MonsterPlant_Body_GEO` | tree | 4.32 × 2.36 × 3.68 | 1506 (ratio 0.1) |

- **Not rigged:** no armatures, vertex groups or animations, and every
  figure stands in a T-pose. All motion moves the whole body (see
  *Poses*).
- **Textured:** one shared material, `WBA_MAT_Halloween_Atlas`, with one
  packed 1254² gradient atlas, `WBA_GradientAtlas_Halloween_v1.png`, and the
  UV map `WBA_GradientAtlasUV` on every mesh.
- **Decimate is a modifier and not applied:** the mesh data still has
  9–17k triangles, so the export must apply the modifiers.
- **Front is −Y** in Blender (faces, toes), which is +Z in Godot, the mob's
  walking direction. Feet already stand at z = 0.
- **Source and license:** "Stylized Halloween Characters" by WillowBoxArt
  (https://sketchfab.com/willowboxart, the `WBA_` prefix), published
  2026-10-24 at
  https://sketchfab.com/3d-models/stylized-halloween-characters-540bb115e7444148a17f04c3a012d49a,
  licensed CC Attribution 4.0 (http://creativecommons.org/licenses/by/4.0/;
  Sketchfab: "Author must be credited. Commercial use is allowed.").
  `spooky.blend` is the user's copy with Decimate modifiers added.

## Decisions

- **Assets:** one OBJ per kind (modifiers applied, triangulated, normals
  and UVs, no materials) in `assets/mobs/`, plus the atlas once as
  `assets/mobs/halloween_atlas.png`. The four kinds share one
  `StandardMaterial3D` built in code (`MobMesh.Material()`, albedo = the
  atlas, matte), so the material is defined in one place. The models keep
  their native scale: 1.44 m figures (chibi proportions) and a 3.7 m tree.
- **Kinds in the store:** a `MobKind` byte enum (`Skeleton`, `Zombie`,
  `Mummy`, `Tree`) and a `Kind` array in `MobStore`, data-oriented as
  before. Settings per kind: brain weights and lengths, speed, collision
  radius (figures ~0.3 m, the tree's trunk ~0.6 m; its branches overhang),
  height. The loops stay plain loops over arrays; a kind's behaviour is a
  `switch` on `Kind[i]` inside `MobBrain.Decide`, with no virtual call per
  mob.
- **Spawn mix:** a weight per kind, by default skeleton 0.35, zombie 0.3,
  mummy 0.2, tree 0.15. A respawned mob draws its kind from the weights, so
  the mix stays roughly the same as mobs come and go.
- **Rendering:** one MultiMesh per kind (four draws, one material). The
  custom-AABB logic in `Mobs.Draw` runs per kind. A kind with no mobs
  draws nothing.
- **Poses (no rig):** the instance transform already carries a full 3×4
  basis, so hops, tilts, lying down, spins, squashes and wobbles go into
  it, with no shader change. A pure `MobPose` struct (hop height, pitch,
  roll, extra yaw, squash) comes from each mob's action and timer.
  `PackInstance` writes basis × pose instead of only the yaw. The custom
  data `x` stays the animation phase.
- **Senses:** a pure `MobSenses` value, made once per frame by `Mobs` from
  the player and the camera and passed to `MobBrain.Decide`: the player's
  position (scene XZ), the camera's position and horizontal view direction,
  the cosine of the half view angle (horizontal, from `Camera.Fov` and the
  aspect ratio), and the player's crouching, jumped-this-frame and speed.
  `PlayerController` exposes what's missing as read-only properties. The
  brain stays testable without nodes.
- **"Watched"** (the tree) means: within `MaxDistance` of the camera and
  inside the horizontal view cone, widened by the mob's angular radius.
  Terrain and grass occlusion don't count; a hidden tree counts as watched,
  which errs on the safe side (it doesn't move).
- **Tests first** for every behaviour: each is a small state machine on
  the store, driven with hand-made `MobSenses` (as `tests/TestRunner.Mobs.cs`
  drives the brain now).
- **Checks:** unit tests and screenshots. No smoke tests (memory). Motion
  is judged by the user in game, not by movies or frame diffs (memory): each
  behaviour task hands over with the flags to see it (below).
- **Debug flags:** `--mob-kind=<kind>` spawns only that kind, and
  `--mob-near` puts the first fill within 5–30 m, so a screenshot or a look
  in game shows them up close.

## Behaviours (phase 1)

- **Skeleton, the copycat.** Within `MimicRadius` (15 m) of the player it
  copies the player: a jump gives a hop, crouching a squash to ~0.6, and it
  turns to the player's heading. When the moving player runs into it
  (closer than its radius plus the player's), it *collapses*: it squashes
  flat and rattles (a quick roll jitter) for 2 s, then pops back up.
- **Zombie, the brain-seeker who never gets anywhere.** When it sees the
  player (within 25 m and in its ±60° front cone, or within 6 m if the
  player is crouching), it *chases* at 0.8 × the player's walk speed
  (3.4 m/s), so it never catches a walking player. After 5–8 s it gives up
  and stands *confused* (a slow wobbling spin, 1–2 s), and it ignores the
  player for 10 s. Within 1 m it *hugs*: it stops and bumps against the
  player (a small forward pitch, repeating) until the player leaves.
- **Mummy, the sleepy one who walks in straight lines.** Long walks (15–40
  m) and few turns. A boulder that blocks it gives a *bonk*: a short
  backward tilt, then 2–3 s of *dizzy* spinning, then a new heading. It
  takes long *naps* lying flat (pitched 90°, 8–20 s). When the player comes
  within 4 m of a napping mummy, it is *startled*: it jumps up with a hop
  and walks away from the player.
- **Tree, it only moves when you're not looking.** While watched it stands
  perfectly still (no wobble, no turning). While unwatched it *creeps*
  towards the player at 2 m/s, facing the player, and stops 6 m away. Turn
  around and it is closer than before. Far trees (beyond 60 m) wander as
  usual, very slowly.
- **Everyone: startle.** A player jump within 6 m makes every awake,
  non-tree mob hop once. The skeleton's copy jump is the same hop.

## Phase 2 (sketch, not scheduled)

- **Neighbour grid:** a spatial hash of the mobs, rebuilt each frame, for
  neighbour queries within a few metres (deferred in `docs/mobs.md`, needed
  by everything below).
- **Zombie conga lines:** a zombie that sees another walking zombie falls
  in behind it, up to ~6 in a line. A sprint near the line makes the whole
  line turn to follow the player.
- **Skeletons flee zombies** with a frantic wobble. Zombies ignore
  skeletons ("no brain").
- **Dance-off:** a mummy and a skeleton meeting face to face stop and take
  turns (hop, spin, wiggle) for ~4 s, then both walk away.
- **Tree swat:** a mob walking within reach of a tree flies off in a
  spinning arc, lands, and gets up. It breaks up conga lines.
- **Day and night:** activity follows the sun's elevation. By day
  skeletons and mummies lie half sunk in the grass and zombies are slow.
  At dusk everyone wakes, and trees creep only at night.
- **Tree branch sway** in a vertex shader (by height and distance from the
  trunk), if the still tree looks too dead.

## Tasks

### 1. Assets: export the four models
- [ ] Credit the models in `assets/mobs/LICENSE.md` (source, author,
  license and changes as in *The models*), replacing the BlendSwap
  skeleton's entry. The credit must also reach players once the game
  ships (a credits screen or file): add that to `docs/todo.md`.
- [ ] A Blender script (kept in `tools/`, run with `blender -b … -P`)
  exports the four objects with the modifiers applied: triangulated,
  normals and UVs, no materials, forward −Z / up Y (the Blender front −Y
  becomes +Z). Output: `assets/mobs/{skeleton,zombie,mummy,tree}.obj`. It
  also unpacks the atlas to `assets/mobs/halloween_atlas.png`. Check the
  feet at y = 0 and the torso (the tree: the trunk) centred on the Y axis;
  move them in the script if not.
- [ ] Delete the old `assets/mobs/skeleton.obj` (the new one takes its
  name), then reimport (`--headless --editor --import`).
- [ ] Render each exported OBJ with the atlas in Blender to check that the
  UVs survived the decimation (no smeared colours). Show the renders to
  the user.
- [ ] Note the triangle counts and AABBs in the notes.

### 2. Kinds in the store and the spawner (test first)
- [ ] `MobKind` and `MobStore.Kind`, kept through `Add`, `RemoveAt` and
  `Clear`.
- [ ] Per-kind settings: `MobKindSettings` (brain settings, speed, radius,
  height) in an array indexed by kind, with defaults from *Behaviours*.
- [ ] Spawn mix weights in `MobSpawnSettings`; `MobSpawning` draws the
  kind from the mob's random stream (deterministic per seed).
- [ ] `--mob-kind=<kind>` and `--mob-near`.
- [ ] Tests: kinds follow the weights over many spawns, the same seed
  gives the same kinds, `RemoveAt` keeps the kinds, `--mob-kind` spawns
  only that kind.
- [ ] Movement uses each kind's radius for `Slide`.

### 3. Rendering: four MultiMeshes, the atlas material, poses
- [ ] `MobMesh`: one mesh per kind (`CreateMesh(MobKind)`), the shared atlas
  material. Replace `BoneColor`.
- [ ] `Mobs`: one MultiMesh, buffer and custom AABB per kind; mobs of a
  kind packed contiguously into that kind's buffer each frame.
- [ ] `MobPose` (pure) and `PackInstance` with the full basis: yaw × pose
  (hop offset, pitch, roll, extra yaw, squash in y with volume kept in x/z).
  Pose all zero = today's buffer, bit for bit.
- [ ] Tests: the zero pose packs as before; a 90° pitch lies the figure on
  its front; squash keeps the feet on the ground; the existing mesh test
  checks each kind (one surface, feet at 0, front +Z, budget ≤ 2000
  triangles).
- [ ] Screenshots with `--mob-kind=<each> --mob-near` and with the mix.
  Open them for the user.

### 4. Senses and startle (test first)
- [ ] `PlayerController`: read-only `Speed` (horizontal), `JumpedThisFrame`
  and `Heading`, next to the existing `Crouching`.
- [ ] `MobSenses` (pure) and `Mobs` filling it each frame from `Target`
  (now a `PlayerController`) and its camera; `IsWatched(senses, position,
  radius, maxDistance)`.
- [ ] `MobBrain.Decide(store, settings, senses, dt)`; a new action
  `Startled` (one hop, ~0.4 s) after a player jump within 6 m.
- [ ] Tests: watched in front, not behind, at the cone's edge widened by
  the radius; a jump startles mobs within 6 m only; trees and napping mobs
  don't hop.

### 5. Skeleton: copycat and collapse (test first)
- [ ] Actions `Mimic` and `Collapsed`; mimic within 15 m, collapse on a
  bump by the moving player, 2 s, then back to wandering.
- [ ] Tests from hand-made senses: the hop copies a jump, the squash a
  crouch, the heading the player's; a bump collapses it, a standing
  player doesn't.
- [ ] Hand over: `--mob-kind=skeleton --mob-near`.

### 6. Zombie: chase, forget, hug (test first)
- [ ] Actions `Chase`, `Confused`, `Hug`, and a per-mob cooldown in the
  store.
- [ ] Tests: sees the player in its cone only (and within 6 m when the
  player crouches); a walking player outruns it; it gives up after 5–8 s
  and ignores the player for 10 s; it hugs within 1 m.
- [ ] Hand over: `--mob-kind=zombie --mob-near`.

### 7. Mummy: straight lines, bonk, nap (test first)
- [ ] Actions `Dizzy`, `Nap`; a blocked walk leads to `Dizzy` instead of a
  turn; a nap ends early with a startle when the player comes within 4 m,
  heading away from the player.
- [ ] Tests for each of these.
- [ ] Hand over: `--mob-kind=mummy --mob-near`.

### 8. Tree: creeps when not watched (test first)
- [ ] Action `Creep`: unwatched trees within 60 m move towards the player,
  stopping at 6 m; watched trees freeze exactly (position, heading, pose).
- [ ] Tests: frozen while watched (no change across frames), moves while
  behind the camera, never closer than 6 m.
- [ ] Hand over: `--mob-kind=tree --mob-near`.

### 9. Tuning panel
- [ ] F7 → Mobs: the spawn mix, and one section per kind with its
  behaviour's numbers (radii, speeds, times). Same rules as the other tabs
  (memory: right tab, no overflow, check with a screenshot).

### 10. Perf: bench and budget
- [ ] The `mobs` bench step hides all four MultiMeshes. Measure it
  (`--bench-steps=mobs`, plus with/without the grass) before task 3 and
  after this task, with the default count (50) and with
  `--mob-count=1500`, as `CLAUDE.md` says (notes, screenshots). About
  1.5k triangles instead of 416 per mob, in every shadow cascade.
- [ ] If the mobs cost more than ~0.05 ms at 50, do the MultiMesh split
  from `docs/todo.md` (near casters and far non-casters) or add the
  importer's LODs (`generate_lods` is on for OBJ).
- [ ] The grass budget still passes.

### 11. Wrap up phase 1
- [ ] Update `docs/mobs.md` (*Look*), `README.md` flags, `docs/todo.md`
  (phase 2 items) and `docs/done.md`.

### Phase 2 tasks (planned in detail later)
- [ ] 12. Neighbour grid (spatial hash), with tests and a bench at 1500
  mobs.
- [ ] 13. Zombie conga lines.
- [ ] 14. Skeletons flee zombies; dance-off.
- [ ] 15. Tree swat.
- [ ] 16. Day and night activity.
- [ ] 17. Tree branch sway (shader; bench it).

## Notes from earlier tasks
(Each task adds what the next ones need to know.)
