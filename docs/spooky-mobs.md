# Spooky mobs: skeleton, zombie, mummy and tree

## Now: the mobs in the soccer game (2026-11-05)

The mobs are a soccer match now; `docs/soccer.md` (*How it works now* at its
top) describes it, and this file is mostly the history of how the mobs got
here. What each kind is today:

- **Skeletons and zombies are field players in two teams**, 11 each on the
  105 × 68 m pitch: ten field players in a 4-4-2 (`MobStore.Role`, a
  `SoccerRole` held for good) and a goalie. The skeletons are team 0, the
  zombies team 1 (`MobGoalie.Keepers`); the zombie is the skeleton's clone
  (the same rig, settings and play, `MobKinds.IsSkeletal`), only growling
  instead of rattling when stunned. The team brain (`SoccerTeams`) gives
  each a home spot, a chaser and a presser per team and support spots with
  the ball; they dribble, pass, shoot, head, slide and stun each other.
  They spawn on their kick-off spots (no more random teams of 1–4), never
  respawn, and are kept on the pitch (only a team's chaser leaves it; one
  more than 10 m out walks back, `MobAction.Return`). Nobody copies the
  player, acts, startles, is stomped or steals any more. The human plays
  one of them: the left central midfielder of a random team (Esc → Match).
- **The goalies** (`MobGoalie`): one skeleton and one zombie, 1.125 times a
  field player's size (it was 1.5), guard the box in front of their goal,
  jump at high balls, catch slow ones, hold them for 1.5 s and punt them
  upfield, clear a low ball in their zone with a pass or a long lob, and
  take goal kicks. Always NPCs; nothing in a match stuns them.
- **Mummies**: six (`Mobs.MummyCount`) wander round the pitch, spawned 5–25 m
  outside it; the field widened by 2 m and by 40 m are walls they bonk at,
  so they never step onto it or drift off. Otherwise as before: long
  straight walks, bonks and dizziness, naps, startled awake.
- **The tree** is gone (the kind and all its code).
- **Death**, the player's body until soccer, walks an ellipse round the
  outside of the pitch at twice the player's size (`DeathWalker`), on the
  ground, colliding with nothing. With `--spectator` the player is Death
  again with the old meadow controls (its LMB hit still stuns field
  players, also the goalies).
- **The ghost** (`Ghosts`) patrols round the field and only carries a
  scored ball back to the centre spot; balls out of play are teleported to
  their restart spot with a puff of smoke instead. Its song is switched
  off.
- **The ball**: one pumpkin, 1.2 m across, on the centre spot at the start;
  the old per-skeleton kick planner (`MobUtility`, `MobAction.Kick`) is gone,
  replaced by the soccer kick (`SoccerKick`) shared by NPCs and the human.

Below, the plan of 2026-11-01 and the task notes are history: descriptions
of removed features are marked as such, the task notes are left as written.

## The plan (2026-11-01)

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

**2026-11-05:** the skeletons and zombies now play soccer (`docs/soccer.md`).
For that the tree went (the kind and all its code), and so did what the
skeletons and zombies did round the player: copying it (mimic, the echo),
the acts, the stomp and squash, and the zombie's steal. The descriptions
below say so where they describe those; the task notes are left as they
were written.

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
- **Spawn mix** (history: with the field placed, the counts are fixed
  instead, 11 skeletons, 11 zombies, 6 mummies, `Mobs.SkeletonCount`,
  `ZombieCount`, `MummyCount`): a weight per kind, by default skeleton 0.35,
  zombie 0.3, mummy 0.2, tree 0.15. A respawned mob draws its kind from the weights, so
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
- **Senses** (2026-11-05: the camera's view, crouching, speed and heading
  went; the attack sphere, the balls and the field came in later tasks): a pure `MobSenses` value, made once per frame by `Mobs` from
  the player and the camera and passed to `MobBrain.Decide`: the player's
  position (scene XZ), the camera's position and horizontal view direction,
  the cosine of the half view angle (horizontal, from `Camera.Fov` and the
  aspect ratio), and the player's crouching, jumped-this-frame and speed.
  `PlayerController` exposes what's missing as read-only properties. The
  brain stays testable without nodes.
- **"Watched"** (history: the tree and the camera's view in `MobSenses`
  went on 2026-11-05) meant: within `MaxDistance` of the camera and
  inside the horizontal view cone, widened by the mob's angular radius.
  Terrain and grass occlusion don't count; a hidden tree counts as watched,
  which errs on the safe side (it doesn't move).
- **Tests first** for every behaviour: each is a small state machine on
  the store, driven with hand-made `MobSenses` (as `tests/TestRunner.Mobs.cs`
  drives the brain now).
- **Checks:** unit tests and screenshots. No smoke tests (memory). Motion
  is judged by the user in game, not by movies or frame diffs (memory): each
  behaviour task hands over with the flags to see it (below).
- **Utility (the skeleton, 2026-11-04; history: soccer task 3 removed
  `MobUtility` and its kick planner, replaced by the team brain,
  `docs/soccer.md`):** what a skeleton went for was
  chosen by a utility system (`scripts/MobUtility.cs`), run at the end of
  each brain step; the brain only plays the chosen action. Each option
  scores in a band by its priority, nearer scoring up to 0.5 more within
  it: a moving ball 3, a still ball 2, wandering 0 (the wander table
  runs); taking a ball from the player (the zombie, 4) and copying the
  player (1) went on 2026-11-05. So skeletons go for a moving ball
  before a still one. A ball takes one
  skeleton: the pairs are settled best score first, and a skeleton only
  moves up the bands (a moving ball doesn't take another's chaser, a
  still one never takes a chaser of a moving one). A chased moving ball
  picks again once a second. Reactions are no options: a stomp, a hit,
  a hop, the air or a kick mid-swing keep a skeleton out of the choice.
  The ranges (a still ball within 10 m, weighed once a second each, a
  moving one within 30 m) decide which options a skeleton has. They play
  all the time, wherever the player is: a kick goes as a pass to the
  nearest other skeleton 6–30 m from the ball (kept as its opponent while
  in range; the ball lands 1.5 m in front of it and doesn't stun it), else
  as a punt 12 m on (until 2026-11-05 it went at the player when the
  player was within 100 m of the ball or hit it last). The mummy keeps its
  rules in `MobBrain.Decide`. (Soccer task 3 replaces this planner.)
- **Debug flags:** `--mob-kind=<kind>` spawns only that kind, and
  `--mob-near` puts the first fill within 5–30 m, so a screenshot or a look
  in game shows them up close.

## Behaviours (phase 1, brought up to date for soccer)

- **Skeleton** (a soccer field player or goalie since 2026-11-05,
  `docs/soccer.md`; the copycat until then: within 15 m of the player it
  copied the player's inputs late, mirrored sideways steps, crouches, a
  jump, and faced it). Since the skeleton tasks (18–22, 2026-11-02):
  - *Solid:* each skeleton is a body, its `Radius` (0.45 m) over its
    `Height` (2.15 m) from its feet, lifted with its hop. Skeletons within
    40 m of the player push each other apart (half each, never into a
    boulder); the player stops at one and slides round it, and one stepping
    into the player is pushed back out. A player above a skull passes over
    it (the height spans don't meet). The zombies collide the same way;
    mummies pass through everything (`MobKindSettings.Collides`).
  - *No collapse:* touching it does nothing more. (Until task 19 the
    moving player running into it made it *collapse*, flat and rattling
    for 2 s.)
  - *Stunned by a hit:* in soccer a slide, an opponent's kicking foot or a
    fast ball it doesn't catch stun it the same way (`MobBrain.StunFrom`,
    the human and the goalies excepted), with 0.9 s of immunity after the
    stun. The player's own hit is `--spectator` only now: the left mouse
    button (`attack`, at most one per
    0.4 s, again every 0.4 s while held) hits a sphere 0.9 m across, 1.1 m
    ahead at chest height. Every skeleton it meets is *stunned* for 2 s (a
    new hit restarts it): it is knocked back from the player in a low hop,
    landing 2–3 m away plus 1 m per m/s the player moves towards it (less
    moving away, never behind where it stood), then stands, plays nothing,
    doesn't turn or wander, and shakes as if hit by electricity, strongest
    at once and dying away (the rig's shock layer, below). Then it plays
    on.
  - Hits never harm it: however often it is hit, it is only stunned.
  - *Squashed by a stomp* and *acts* in front of the player: removed on
    2026-11-05 for the soccer plan (`docs/soccer.md`). (The player landing
    on its skull broke it apart, gone 2 s later and respawned; standing
    still in view while mirroring it played a head bob, a waddle or a head
    spin.)
  - *The ball* (since 2026-11-05 the soccer ball, `docs/soccer.md`): one
    pumpkin (`BallCount` 1; 3 until 2026-11-05, 6 until 2026-11-04), on the
    centre spot once the field is placed (`scripts/Pumpkins.cs`; the mesh is
    `assets/pumpkin/pumpkin.glb` from `tools/export_pumpkin.py`, albedo and
    emissive at 1024², the other maps left out). Its whole skin glows
    faintly in its own colour (`SkinGlow` 0.2, an additive overlay of the
    albedo, off while a scored ball glows) and a yellow omni light without
    shadows sits at its centre (`LightColor`, energy 1.5, 5 m range:
    +0.008 ms on the grass, +0.015 ms on the frame without it, RX 6800).
    It is a rigid body, a sphere 1.2 m across (the 0.3 m mesh drawn 4×
    larger, `PumpkinKicks.Radius`; 0.55 m for a day on 2026-11-05), rolling
    on a 9 × 9 m height-field patch of the ground under it (boulder tops
    included). It bounces like a soccer ball (keeping 0.75 of its speed into
    the ground), rolls with a resistance of 0.12 g, flies at most 25 m/s,
    and bounces off the field players near it (capsules); one it flies into
    at 6 m/s or more is stunned unless it catches the ball (front half,
    slow enough) or the ball was its own kick or a pass to it. How the
    players kick, dribble, head and tackle it is `docs/soccer.md`.
    (History: until soccer task 3 a free skeleton ran round a resting
    pumpkin within 10 m, kicked it in a 0.8 s swing as a pass to the
    nearest skeleton 6–30 m away or a 12 m punt, and the nearest skeleton
    within 30 m chased a moving one, chosen by `MobUtility`.) With
    `--spectator` the player's attack meeting the ball sends it the way the
    camera looks at 17.25 m/s, 34.5 m/s in the air. Balls freeze beyond
    60 m once they lie still.
  - *Goals* (`scripts/Goals.cs`, `GoalLayout.cs`): two goals, one field:
    the player's spawn point is the field's middle, its long side along
    the way the player first faces, the goals 105 m apart (`FieldLength`),
    one ahead and one behind, placed on the second frame; the field is
    68 m wide (`FieldWidth`, `scripts/PlayingField.cs`): a real pitch
    (2026-11-04, before 100 × 64 m), level since 2026-11-05
    (`PitchSurface`). Its usual markings show as white grass and ground
    0.5 m wide (`PitchMarkings`, `shaders/pitch.gdshaderinc`): touch and
    goal lines, halfway line, centre circle and spot, goal and penalty
    areas, penalty spots and arcs, corner arcs, at their real sizes (the
    goal areas and penalty areas measured from a real 7.32 m goal, though
    the goals stand 12 m wide). The mobs live in it: two soccer teams of
    11 skeletons and 11 zombies (`Mobs.SkeletonCount`, `ZombieCount`), one
    of each a goalie, the field players spawned on their kick-off spots
    (until 2026-11-05 in random teams of 1–4); six mummies round it. None
    despawn for distance, the player's teleport doesn't move them, nobody
    respawns. Each goal is two white posts 12 m apart and a crossbar 6 m
    up, cylinders 0.2 m thick that the ball bounces off (no net), with a
    score card above it. A ball whose centre crosses the mouth **from the
    front** scores (either way until 2026-11-05): it keeps its momentum and
    collisions and glows bright white until the ghost has carried it to the centre spot (until
    2026-11-05 it faded out and lay anew on the centre spot). A firework
    goes off (`scripts/Firework.cs`), timed to the three bangs of
    `fireworks.wav`, which plays from the ball: a small burst (60 sparks,
    3.5–5.5 m/s, emission 1.5) at the goal's top left corner at once,
    another at its top right at 210 ms, and a big one right at the ball at
    670 ms (340 sparks, 11–16 m/s, emission 4); soft sparks whose colour is
    their emission, bright enough for the bloom. Two reusable celebrations
    and the ball's glow shader are invisibly warmed in the camera's view
    at startup, including silent firework playback, to avoid first-goal
    allocations and shader stalls. Players walk through the
    posts.
    *Sounds* (`scripts/PumpkinAudio.cs`): a kick (or the player's hit) plays `ball_kick_01` and
    `_02` together, mixed by a random share (equal power); a bounce off
    the ground plays one of the eight `ball_hit_NN` (split from
    `ball_hit_grass.wav` with `tools/split_sounds.py`), at +8 dB for an
    impact of 10 m/s or more and quieter with the speed in amplitude
    (−20 dB at a tenth); bounces under 1 m/s are silent. A pumpkin
    stunning a skeleton adds one of three `hit_by_ball_NN` (split from
    `hit_by_ball.wav`) to the stun's rattle; a ball bouncing off a goal's
    post or crossbar (1 m/s or faster) plays the same, and a goal plays
    `goal.wav` from the ball as it starts to glow (+6 dB, as the
    fireworks). Soccer added an air kick's whoosh, the slide and the
    restart's poofs (`docs/soccer.md`, *Sounds*).
  - *Goalies* (`scripts/MobGoalie.cs`, `MobAction.Guard`; 2026-11-04): the
    skeletons' keeps the goal ahead, the zombies' the one behind, 1.125×
    a field player's size (1.5× until 2026-11-05; drawn and as a body:
    `MobStore.Scale`) and running at the kind's `KickRunSpeed` (9 m/s). It
    keeps a box in front of its goal, 1–5 m out from the line and 7 m to
    either side of its middle. It stands 2 m out where the ball coming at
    the goal will cross (a ball closing faster than 1 m/s whose line passes
    within 3 m of the mouth, the soonest), else between the goal's middle
    and the ball within 30 m, else in the middle. A ball that will reach it
    within 0.4 s, at most 3 m to the side and above its middle but within
    its jump's reach, makes it jump (8 m/s up), diving sideways toward
    where the ball crosses. Since soccer it catches, holds and punts, and
    clears a low ball in its zone with a pass or a long lob
    (`docs/soccer.md`); until then it kicked such a ball toward the field
    centre. Shots it doesn't catch bounce off it; only the player's hit in
    `--spectator` stuns it.
- **Ghost, the field's keeper** (`scripts/Ghosts.cs`, `GhostFlight.cs`;
  the mesh `assets/ghost/ghost.glb` from `tools/export_ghost.py`, turned
  so its face is its front, and `assets/ghost/ghost.png`, grayscale, with
  its alpha). One ghost, for good (2026-11-04; before, one appeared at
  every goal and flew off): it appears on the field's placing, fading in,
  and never leaves. Its flight is smooth throughout: the speed and the
  turn rates never jump, each easing towards its target with limited
  acceleration (`GhostFlight.SpeedJerk`, `TurnAcceleration`). It circles
  the field at 6 m/s (`GhostFlight.Patrol`), steering for a point a
  little ahead on an ellipse 6 m outside the field's edges (`PatrolLoop`),
  that point weaving 6 m in and out (a 7 s swing) and 3 m up and down
  (4.3 s) about 6 m over the ground. A **scored** ball it fetches: a
  sweeping arc (at 22 m/s since 2026-11-07) up and down to the ball in the
  goal, a 20 m climb with it, an arc to the centre spot, where it sets the
  ball down for play to go on; then back onto its loop. (Until
  2026-11-05 it fetched every ball outside the field and dropped it near
  the centre; for a few hours of soccer it also delivered the restart
  balls, which are teleported to their spot now.) Its top
  points along its flight and it turns about that to face the player; it
  bobs gently. Drawn at half the mesh's size (1.5 m), unshaded and
  additive: a pale glow of its grayscale texture, the alpha cutting the
  holes (the dark eyes add nothing, so the face shows only faintly),
  brightened 2.5× into HDR (`Ghosts.Glow`) so the bloom catches it.
  (History: its song is switched off for soccer, commented out in
  `Ghosts`.) It sang the refrain of *Schni Schna Schnappi* on a loop as legato
  "woo"s (`GhostSynth.Schnappi`, from the sheet: 4/4 at 105 BPM, the first
  ending, each bar ending on a quarter rest; `GhostVoice`); the pitch bends with the Doppler shift of the camera
  distance's rate.
- **Zombie, the skeleton's clone** (2026-11-05; the old chasing, hugging
  zombie is gone). `zoomie.blend` carries the skeleton's rig (six bones
  where the skeleton's are); `tools/export_spooky_mobs.py` writes it as
  `assets/mobs/zombie.glb`, its feet lowered to the ground, and it is drawn
  as tall as the skeleton. It starts as the skeleton (`MobKinds.IsSkeletal`:
  the same settings, rig animation, sounds, stun, collisions and ball
  play; until 2026-11-05 also the copying, acts and stomp), with its own
  ways:
  - Since soccer it is team 1 and plays exactly as the skeletons do
    (`docs/soccer.md`). (Until then it passed only to zombies, a random one
    6–30 m from the ball, `KickPassRandom`, gone with the old planner.)
  - Its steal (within 12 m of the player, taking a ball within 4 m of the
    player before anything else) went on 2026-11-05.
  - Hit (stunned by the player or a ball), it growls instead of the
    skeleton's rattle: one of four `zombie_growl_NN.wav`, split from
    `growl.wav` (`tools/split_sounds.py --gap 0.1 --floor -50`: the
    growls are only 0.1–0.3 s apart, their tails near the default floor).
- **Mummy, the sleepy one who walks in straight lines.** Long walks (15–40
  m) and few turns. A boulder that blocks it gives a *bonk*: a short
  backward tilt, then 2–3 s of *dizzy* spinning, then a new heading. It
  takes long *naps* lying flat (pitched 90°, 8–20 s). When the player comes
  within 4 m of a napping mummy, it is *startled*: it jumps up with a hop
  and walks away from the player. Since 2026-11-05 six of them wander
  round the pitch (`Mobs.MummyCount`), spawned in the band 5–25 m outside
  its edges (`MobSpawnSettings.FieldOutsideFrom`/`To`), and keep off it by a
  rule, not a wall: within 2 m of the field a mummy walks away
  (`MobBrain.KeepOffPitch`, `MobAction.Return`), and beyond 40 m it walks back.
- **Tree:** removed on 2026-11-05 for the soccer plan (`docs/soccer.md`).
  (It crept towards the player while nobody watched it.)
- **Startle.** A player jump within 6 m makes a mummy hop once; the
  skeleton and the zombie never startle (they jump for headers in soccer,
  `SoccerHeader`).

## Rig and echo (2026-11-02; the echo went on 2026-11-05)

Written for the skeleton alone; since 2026-11-05 the zombie has the same
rig (`MobMesh.IsRigged` is `MobKinds.IsSkeletal`), both 1.5× their model
(the zombie scaled to the skeleton's height); the mummy is not rigged.
Soccer added layers on top of the springs: the kick's charge (the arms
rising sideways like a snow angel, `SoccerKick.Level`), the slide's pose
(hips down, torso back 68°, one leg out) and the header's jump
(`SoccerHeader.Lift` through `MobPose`).

- **Rig.** `tools/export_spooky_mobs.py` rigs the skeleton in Blender and
  writes `assets/mobs/skeleton.glb` beside the OBJ: six bones (torso, head,
  arm.L/R, leg.L/R, all children of the torso, heads at the measured hips,
  shoulders and neck). The skull is its own mesh island and follows the
  head alone; the body blends the ribs into the arms (7 cm ramp at the
  shoulders) and the pelvis into the legs (8 cm at the hips), at most two
  bones per vertex. `MobMesh.LoadRig` reads the skin into `CUSTOM0` (two
  bones and a share) and the bone heads as pivots.
- **Drawing.** Still one MultiMesh draw: `shaders/mob_rig.gdshader` skins
  each vertex from a float texture of every instance's six 3×4 bone
  transforms (64 mobs per row, read by `INSTANCE_ID`), uploaded once per
  frame. No Skeleton3D per mob. The culling box grows by
  `MobRig.ReachFactor`.
- **Animation** (`MobRig`, CPU, per mob within `Mobs.RigRadius` = 60 m;
  farther ones stand in the rest pose). Springs with the slow in and out
  (velocity, gait), a walk cycle by distance (a step per `StrideLength`)
  with a bob, a roll left and right, legs swinging along the walk (sideways
  too), arms swinging against them and a twist of the shoulders; the torso
  leans into the motion and overshoots when it stops; the head lags on an
  underdamped spring (secondary action). A jump: anticipation (a squash,
  a forward lean, arms swung back), a stretch while rising, arms flung up
  and legs tucked in the air, and a squash on landing that bounces past
  rest. The amounts are on F7 → Mobs → Skeleton → Animation.
- **Layers on top** (2026-11-02): the springs never see them, and with
  none active the pose is the calm one bit for bit. The *shock* of a stun
  (task 20): every bone jitters a few degrees at its own rates around
  25 Hz, the body flickers between small squashes and stretches, the arms
  jerk out; all × (time left / 2 s)². The *kick* (`MobRig.KickSwing`, the
  brain's `MobStore.SwingLeft`): the right leg back, through and down, the
  arms out, a lean back, blended in and out over 0.25 s. (The *acts*, head
  bob, waddle and head spin, and the stomp's shatter went on 2026-11-05.)
  Amounts on F7 → Mobs → Skeleton → *Stun*.
- **Collisions** (task 18): the near skeletons' bodies go into a uniform
  grid (`MobGrid`, cells of 2 × the radius) each frame, and overlapping
  pairs are pushed apart through the boulders' `Slide` (`MobCollision`,
  in `MobMotion.Step`). The player slides round them through `IBodies`.
- **Echo** (removed on 2026-11-05 with the copying, `docs/soccer.md`).
  `PlayerEcho` kept the player's last second of inputs on the
  mobs' clock (strafe input, jump pressed this frame, crouch held; nothing
  while flying), recorded each frame by `Mobs`. A copying skeleton reads it
  at now − its delay (`MobStore.EchoDelay`, drawn once per mob, 10–200 ms)
  and drives its own body with it (`MobBrain.Echo`), as the player's inputs
  drive the player: the strafe, negated (its right is the player's left when
  they face each other: a mirror image), eases its velocity
  (`MobStore.MimicVelocity`) toward `MimicWalkSpeed` (4.2 m/s; 2 crouching)
  at `MimicAcceleration` (10/s, 2 in the air). A jump press is played
  `AnticipationSeconds` (0.12 s) later still, after a crouch that long, and
  takes it off at `MimicJumpVelocity` (10 m/s, 3.33 m under 15 m/s²) if it
  stands; it flies (`MobStore.Flight`) until it lands. Forward and back input
  isn't copied (as before only sideways steps were). The defaults were the
  player's until the player's jump turned platformer-like (2026-11-03,
  `PlayerJump`: 3.33 m in 0.42 s, a faster fall, cut short on release,
  stronger air control): the skeleton still jumps as high, on the old even
  arc, and doesn't copy a cut jump's height.

## Phase 2 (sketch, not scheduled; superseded by soccer)

Never done; soccer (`docs/soccer.md`) took the mobs another way, and the
tree is gone. Kept as the old sketch.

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
- [x] Credit the models in `assets/mobs/LICENSE.md` (source, author,
  license and changes as in *The models*), replacing the BlendSwap
  skeleton's entry. The credit must also reach players once the game
  ships (a credits screen or file): add that to `docs/todo.md`.
- [x] A Blender script (kept in `tools/`, run with `blender -b … -P`)
  exports the four objects with the modifiers applied: triangulated,
  normals and UVs, no materials, forward −Z / up Y (the Blender front −Y
  becomes +Z). Output: `assets/mobs/{skeleton,zombie,mummy,tree}.obj`. It
  also unpacks the atlas to `assets/mobs/halloween_atlas.png`. Check the
  feet at y = 0 and the torso (the tree: the trunk) centred on the Y axis;
  move them in the script if not.
- [x] Delete the old `assets/mobs/skeleton.obj` (the new one takes its
  name), then reimport (`--headless --editor --import`).
- [x] Render each exported OBJ with the atlas in Blender to check that the
  UVs survived the decimation (no smeared colours). Show the renders to
  the user.
- [x] Note the triangle counts and AABBs in the notes.

### 2. Kinds in the store and the spawner (test first)
- [x] `MobKind` and `MobStore.Kind`, kept through `Add`, `RemoveAt` and
  `Clear`.
- [x] Per-kind settings: `MobKindSettings` (brain settings, speed, radius,
  height) in an array indexed by kind, with defaults from *Behaviours*.
- [x] Spawn mix weights in `MobSpawnSettings`; `MobSpawning` draws the
  kind from the mob's random stream (deterministic per seed).
- [x] `--mob-kind=<kind>` and `--mob-near`.
- [x] Tests: kinds follow the weights over many spawns, the same seed
  gives the same kinds, `RemoveAt` keeps the kinds, `--mob-kind` spawns
  only that kind.
- [x] Movement uses each kind's radius for `Slide`.

### 3. Rendering: four MultiMeshes, the atlas material, poses
- [x] `MobMesh`: one mesh per kind (`CreateMesh(MobKind)`), the shared atlas
  material. Replace `BoneColor`.
- [x] `Mobs`: one MultiMesh, buffer and custom AABB per kind; mobs of a
  kind packed contiguously into that kind's buffer each frame.
- [x] `MobPose` (pure) and `PackInstance` with the full basis: yaw × pose
  (hop offset, pitch, roll, extra yaw, squash in y with volume kept in x/z).
  Pose all zero = today's buffer, bit for bit.
- [x] Tests: the zero pose packs as before; a 90° pitch lies the figure on
  its front; squash keeps the feet on the ground; the existing mesh test
  checks each kind (one surface, feet at 0, front +Z, budget ≤ 2000
  triangles).
- [x] Screenshots with `--mob-kind=<each> --mob-near` and with the mix.
  Open them for the user.

### 4. Senses and startle (test first)
- [x] `PlayerController`: read-only `Speed` (horizontal), `JumpedThisFrame`
  and `Heading`, next to the existing `Crouching`.
- [x] `MobSenses` (pure) and `Mobs` filling it each frame from `Target`
  (now a `PlayerController`) and its camera; `IsWatched(senses, position,
  radius, maxDistance)`.
- [x] `MobBrain.Decide(store, settings, senses, dt)`; a new action
  `Startled` (one hop, ~0.4 s) after a player jump within 6 m.
- [x] Tests: watched in front, not behind, at the cone's edge widened by
  the radius; a jump startles mobs within 6 m only; trees and napping mobs
  don't hop.

### 5. Skeleton: copycat and collapse (test first)
- [x] Actions `Mimic` and `Collapsed`; mimic within 15 m, collapse on a
  bump by the moving player, 2 s, then back to wandering.
- [x] Tests from hand-made senses: the hop copies a jump, the squash a
  crouch, the heading the player's; a bump collapses it, a standing
  player doesn't.
- [x] Hand over: `--mob-kind=skeleton --mob-near`.

### 6. Zombie: chase, forget, hug (test first)
- [x] Actions `Chase`, `Confused`, `Hug`, and a per-mob cooldown in the
  store.
- [x] Tests: sees the player in its cone only (and within 6 m when the
  player crouches); a walking player outruns it; it gives up after 5–8 s
  and ignores the player for 10 s; it hugs within 1 m.
- [x] Hand over: `--mob-kind=zombie --mob-near`.

### 7. Mummy: straight lines, bonk, nap (test first)
- [x] Actions `Dizzy`, `Nap`; a blocked walk leads to `Dizzy` instead of a
  turn; a nap ends early with a startle when the player comes within 4 m,
  heading away from the player.
- [x] Tests for each of these.
- [x] Hand over: `--mob-kind=mummy --mob-near`.

### 8. Tree: creeps when not watched (test first)
- [x] Action `Creep`: unwatched trees within 60 m move towards the player,
  stopping at 6 m; watched trees freeze exactly (position, heading, pose).
- [x] Tests: frozen while watched (no change across frames), moves while
  behind the camera, never closer than 6 m.
- [x] Hand over: `--mob-kind=tree --mob-near`.

### 9. Tuning panel
- [x] F7 → Mobs: the spawn mix, and one section per kind with its
  behaviour's numbers (radii, speeds, times). Same rules as the other tabs
  (memory: right tab, no overflow, check with a screenshot).

### 10. Perf: bench and budget
- [x] The `mobs` bench step hides all four MultiMeshes. Measure it
  (`--bench-steps=mobs`, plus with/without the grass) before task 3 and
  after this task, with the default count (50) and with
  `--mob-count=1500`, as `CLAUDE.md` says (notes, screenshots). About
  1.5k triangles instead of 416 per mob, in every shadow cascade.
- [x] If the mobs cost more than ~0.05 ms at 50, do the MultiMesh split
  from `docs/todo.md` (near casters and far non-casters) or add the
  importer's LODs (`generate_lods` is on for OBJ). Not needed: 0.020 ms.
- [x] The grass budget still passes.

### 11. Wrap up phase 1
- [x] Update `docs/mobs.md` (*Look*), `README.md` flags, `docs/todo.md`
  (phase 2 items) and `docs/done.md`.

### Phase 2 tasks (planned in detail later)
- [ ] 12. Neighbour grid (spatial hash), with tests and a bench at 1500
  mobs.
- [ ] 13. Zombie conga lines.
- [ ] 14. Skeletons flee zombies; dance-off.
- [ ] 15. Tree swat.
- [ ] 16. Day and night activity.
- [ ] 17. Tree branch sway (shader; bench it).

### Skeleton tasks: collisions, attack, stomp, acts (planned 2026-11-02)
The skeleton is the only kind spawned for now, so these are for the
skeleton; the code takes each kind's radius and height, so the others can
join later. Defaults in *italics* are proposals: the user may change them.

#### 18. Capsule collisions: skeletons and the player (test first)
- [x] A capsule per body: a skeleton's is its `Radius` (0.45 m) and
  `Height` (2.15 m) over its feet, lifted with its hop; the player's is
  `BodyRadius` (0.3 m) up to its eye height. Two capsules collide where
  their circles (XZ) overlap and their height spans overlap, so a player
  jumping above a skull passes over it (task 21 needs that).
- [x] Skeleton against skeleton: after the moves in `Mobs.Step`, push
  overlapping pairs apart along the line between them, half each, through
  the boulders' `Slide` (a push never puts one inside a boulder). Pairs
  from a uniform grid of the near mobs (cells of 2 × the largest radius),
  rebuilt each frame: the start of task 12's neighbour grid, not O(n²).
- [x] Player against skeletons: the player can't walk into one.
  `PlayerController` slides against the boulders through `IObstacles`; the
  mobs join as a second obstacle source (circles), queried by the player.
  A skeleton stepping into the player (mirroring sideways) is pushed out
  instead, so neither ends up inside the other.
- [x] Tests: two skeletons walking into each other end at least the two
  radii apart; a crowd of 20 started on one spot spreads out with no
  overlap left; the player stops at the two radii; the player above a
  skull isn't blocked; pushes don't enter boulders.
- [x] Bench the CPU at 1500 and 5000 mobs (as task 10) and the `mobs`
  step.
- [x] Hand over: `--mob-near`, walk into them and strafe beside them.

#### 19. Remove the collapse (test first)
- [x] The touch-to-squash goes: `MobAction.Collapsed`, the bump test in
  `MobBrain.Decide`, `CollapseMinSpeed`, `CollapseSeconds`,
  `CollapseSquash` and their tuning rows and saved keys (an old
  `tuning.cfg` with them must still load), its tests and the docs. Keep the
  rattle (`RattleDegrees`, `RattleHz`, `MobPose.CollapsedAt`'s jitter) for
  task 20's shock, renamed there.
- [x] Tests: a moving player touching a skeleton leaves it mirroring.

#### 20. Attack: LMB stuns skeletons for 2 s (test first)
- [x] An `attack` input action on the left mouse button
  (`InputActions`, project input map, the key hints bar: "LMB attack").
  It must not fire on the click that captures the mouse or closes a menu.
  *A 0.4 s cooldown.*
- [x] `PlayerController.AttackedThisFrame` and `MobSenses.Attack`: a
  sphere in front of the player, *radius 0.9 m, centred 1.1 m ahead at
  chest height (1.2 m)*, from the camera's level heading.
- [x] Every skeleton whose capsule meets the sphere is `Stunned` for 2 s
  (*a new hit restarts the 2 s*): it stands where it is, doesn't turn,
  doesn't copy moves or jumps (no echo, no lift; a stun in mid-jump drops
  it to the ground), doesn't wander. Afterwards it mirrors again if the
  player is near, else wanders.
- [x] The look: shaking as if hit by electricity: every bone jitters fast
  (*~25 Hz, a few degrees, out of phase per bone*), the body flickers
  between small squashes and stretches, the arms jerk out from the sides;
  strongest at the hit, easing out over the 2 s. In `MobRig` as a shock
  layer driven by the stun's time left, so the springs carry on under it.
  *Feedback for the player (a sound, a flash) is left for later.*
- [x] Tests: capsule–sphere overlap (in front, behind, above, at the
  edge); a hit skeleton has no wanted step and no lift for 2 s, then acts
  again; one out of the sphere or behind the player is untouched; a second
  hit restarts the time; no allocation.
- [x] Hand over: `--mob-near`, click at one in front.

#### 21. Stomp: landing on a skeleton squashes it, gone after 2 s (test first)
- [x] The player lands on one after a jump: falling (airborne, moving
  down), its feet crossing the top of the skeleton's capsule within the
  two radii (XZ). That skeleton is `Squashed`: flat at once (squash to
  `MobPose.MaxSquash`, wide, a short wobble), no collisions from then on
  (the player drops through to the ground), no moves. After 2 s it
  despawns (`MobStore.RemoveAt`); the spawner keeps the count and a new
  one appears out of sight, as for any despawn.
- [x] *The player bounces off with a small hop (half a jump), as a stomp
  usually does.* Several skeletons under the feet are all squashed.
- [x] Tests: a landing on a skull squashes, a landing beside it doesn't,
  walking into it doesn't (that is task 18's block), a rising player
  passing its head doesn't; despawn after 2 s and the count refills; a
  stunned skeleton can be stomped too.
- [x] Hand over: `--mob-near`, jump onto one.

#### 22. Acts while mirroring in front of the player (test first)
- [x] A mirroring skeleton standing in front of the player (inside the
  camera's horizontal view, see `MobSenses.IsWatched`) and standing still
  plays short procedural acts, one at a time, after random gaps (*1–4 s*),
  each skeleton drawing from its own stream:
  - head bob: nods to a beat for 1–2 s;
  - waddle: rolls left and right stepping on the spot, legs alternating,
    without moving;
  - head spin: the skull turns 360° about its neck, eased in and out, the
    body still;
  - *more later the same way (an arm wave, a jaw drop).*
- [x] The brain picks the act and its length (`MobStore`: the act and the
  time left, from the mob's stream); `MobRig` plays it as a layer that
  blends in and out, so a copied move (a step, a crouch, a jump) cuts it
  off smoothly and the gap starts again. Not while stunned or squashed.
- [x] Tuning: the gap range and each act's weight (F7 → Mobs → Skeleton).
- [x] Tests: acts only in front and standing (none behind the player,
  none while copying a step); gaps within the range; the same seed plays
  the same acts; the head spin ends where it started (a full turn).
- [x] Hand over: `--mob-near`, stand still facing a group.

#### 23. Wrap up
- [x] Bench the `mobs` step and the CPU at 1500 mobs; grass budget.
- [x] Docs: *Behaviours* and *Rig and echo* here, README controls (LMB),
  `docs/todo.md`, `docs/done.md`.

## Notes from earlier tasks
(Each task adds what the next ones need to know.)

### Task 1: assets (2026-11-01)
- **Export:** `tools/export_spooky_mobs.py`, run from the project root:
  `blender -b /home/ak/Documents/assets/spooky/spooky.blend -P tools/export_spooky_mobs.py`
  (optional `-- <out_dir>`, default `assets/mobs`; the .blend is not
  saved). It takes each object's evaluated mesh (Decimate applied), keeps
  the custom normals and the UV map, moves it (feet at 0, the XY box centre
  of the 10–30 % height band, i.e. hips / trunk, on the axis), exports
  triangulated OBJ without materials (forward −Z, up Y) and writes the
  packed atlas bytes unchanged. It prints counts, offsets and AABBs.
- **Files** in `assets/mobs/`: `skeleton.obj` (replaces the BlendSwap one,
  same name and `.import` uid), `zombie.obj`, `mummy.obj`, `tree.obj`,
  `halloween_atlas.png` (1254², imported with Godot's defaults: lossless,
  no mipmaps, `detect_3d` on; task 3 may want mipmaps on to avoid
  shimmer on far mobs).
- **Measured** (Godot axes: x right, y up, front +Z; m):

  | OBJ | triangles | AABB x | y | z | offset applied (x, y, z) |
  |---|---|---|---|---|---|
  | `skeleton.obj` | 1394 | −0.649…0.670 | 0…1.432 | −0.327…0.273 | (0.004, −0.001, −0.033) |
  | `zombie.obj` | 1665 | −0.694…0.693 | 0…1.439 | −0.431…0.310 | (0.000, −0.004, −0.059) |
  | `mummy.obj` | 1384 | −0.667…0.662 | 0…1.435 | −0.358…0.335 | (−0.001, −0.001, 0.048) |
  | `tree.obj` | 1506 | −2.155…2.166 | 0…3.680 | −1.142…1.218 | (0.005, 0.004, 0.040) |

  The skeleton's OBJ has 1394 triangles where Blender counts 1401 (cause
  not checked; the others match). The T-posed arms make every figure
  ~1.35 m wide: the AABB is no guide for the collision radius. +Z does not
  always reach farther than −Z (the skull and the zombie's hair stick out
  at the back), so the mesh test now checks the front by the feet: the
  lowest 5 % of the vertices lie on +Z on average.
- **Inward faces:** Decimate folds a few slivers against the model's
  custom normals: 3 (skeleton), 36 (zombie), 10 (mummy), 1 (tree)
  triangles, about 0.5–1.3 % of the area. In Blender renders with back-face
  culling on, at most ~40 of 640k pixels change, so they are hidden. The
  mesh test's winding check is now by area (< 2 % inward) instead of
  per triangle; task 3's per-kind test can keep that rule.
- **`MobMesh`** still loads only `skeleton.obj`, with the grey material:
  `Height` is now 1.432 (native), `Radius` stays 0.35 (task 2 sets the
  per-kind radii), the docs point to the new model. The mesh test
  (`MobMeshShape`): budget 300–2000 triangles, front by the feet, centred
  within 0.05 m in x and 0.1 m in z, winding by area.
- **Renders:** `tools/render_spooky_mobs.py` (`blender -b --factory-startup
  -P tools/render_spooky_mobs.py -- <out_dir>`) renders each OBJ with the
  atlas (Workbench, texture colours) from the front and three-quarter
  back. The UVs survived: no smeared colours (shown to the user
  2026-11-01).

### Task 2: kinds in the store and the spawner (2026-11-01)
- **Files:** `scripts/MobKinds.cs` (new: `MobKind`, `MobKinds`,
  `MobKindSettings`), `MobStore.cs`, `MobSpawning.cs`, `MobBrain.cs`,
  `Mobs.cs`, `MobMesh.cs` (`Radius` removed), `CommandLine.cs` (header),
  `TuningPanel.NodeSettings.cs` (tooltips); tests in
  `tests/TestRunner.MobKinds.cs` (6 tests) and `MobsMatch` in
  `TestRunner.Mobs.cs` now compares the kind too (138 unit tests pass).
- **`MobKind`** (byte enum `Skeleton`, `Zombie`, `Mummy`, `Tree`, dense
  from 0: it indexes arrays). `MobKinds.Count` (4), `MobKinds.Name(kind)`
  (lower case), `MobKinds.TryParse(name, out kind)` (ignores case).
- **Store:** `MobStore.Kind[]`; `Add(position, heading, kind = Skeleton)`;
  `RemoveAt` moves it, `Clear` needs nothing. Task 3 packs per kind from it.
- **Per-kind settings:** `MobKindSettings` (class: `Kind`, `Brain`
  (a `MobBrainSettings`; its `WalkSpeed` *is* the kind's speed, no second
  speed field), `Radius`, `Height`). `MobKindSettings.Defaults()` returns
  a new array indexed by kind, so the per-kind defaults live in that one
  function. Radii 0.3 (figures) / 0.6 (tree); heights from the task 1
  OBJs (skeleton = `MobMesh.Height`, zombie 1.439, mummy 1.435, tree
  3.68; nothing reads `Height` yet, task 3 may check it against each mesh
  or drop it for the mesh AABB). The wander brains differ a little
  already (data only, no new behaviour): zombie 0.9 m/s, mummy 0.8 m/s
  with walks 15–40 m and weights 0.7/0.1/0.2, tree 0.3 m/s, turning
  20°/s, waits 5–20 s. Tasks 4–8 add their numbers (mimic radius, chase
  speed, nap times, …) to `MobKindSettings` (or a per-kind sub-object)
  and their defaults to `Defaults()`.
- **Brain:** `MobBrain.Decide(store, MobKindSettings[] kinds, dt)` runs
  each mob by `kinds[(int)Kind[i]].Brain` (throws if fewer than 4). The
  old `Decide(store, MobBrainSettings, dt)` stays (one brain for all,
  used by the existing tests); both go through one private loop.
  `Resolve` is unchanged: pass the mob's kind's brain. Task 4 changes the
  signature to take `MobSenses`; keep both overloads or move the tests to
  the per-kind one.
- **Spawning:** `MobSpawnSettings.KindWeights` (float[4], default
  0.35/0.3/0.2/0.15; negatives → 0, missing entries 0, all zero →
  skeletons), `OnlyKind` (`MobKind?`, overrides the weights; kept apart
  from them so a tuned or saved mix can't undo `--mob-kind`),
  `FirstFillMaxRadius` (default ∞ = `SpawnMaxRadius`). Every new mob draws
  its kind with `MobSpawning.PickKind(ref store.Rng[i], settings)` right
  after `Add`, from **the mob's own stream** (one number, also with
  `OnlyKind`), so positions (the spawner's stream) don't depend on the mix
  and `--mob-kind` doesn't shift anything but the kind. This consumes one
  number of each mob's stream before its first action: brain draws differ
  from before task 2 (deterministic per seed as before).
- **Flags:** `MobSpawning.ApplyFlags(settings, userArgs)`, called in
  `Mobs._Ready` after `--mob-count`: `--mob-kind=NAME` sets `OnlyKind`
  (unknown names: `GD.PushError`, ignored; the unit test logs one such
  error on purpose), `--mob-near` sets `SpawnNearRadius` 5 and
  `FirstFillMaxRadius` 30 (`MobSpawning.NearFillFrom/To`). Only the first
  fill (and a teleport refill) is near; respawns come in the ring. Checked
  in game: `--mob-kind=tree --mob-near` shows a dozen mobs at 5–30 m (all
  drawn as the skeleton). In a normal (not automated) run a saved
  `SpawnNearRadius` in `user://tuning.cfg` would override `--mob-near`'s 5 m.
  README not updated yet (task 11).
- **Node:** `Mobs._kinds` (from `Defaults()`); `Step` uses
  `_kinds[kind].Radius` for `Slide` and `.Brain` for `Resolve`. The old
  brain exports (`WalkSpeed`, weights, lengths, Beta, turn rate) and so
  the Mobs tab rows and their saved keys now bind **the skeleton's** brain
  only (tooltips say so); task 9 adds the per-kind sections and the mix
  (`KindWeights[k]`), and should decide what the old keys become.
- Not run: smoke test (memory), benches (no rendering change).

### Task 3: rendering, four MultiMeshes, poses (2026-11-01)
- **Perf baseline for task 10** (task 2 code, before any rendering change):
  `docs/perf/2026-11-01-spooky-mobs/notes.md` (setup, table), with
  `default-before.png` and `mobs1500-before.png` beside it (local,
  gitignored). RX 6800, `--bench=5 --bench-steps=mobs`, two runs each:
  **50 mobs 0.017 / 0.019 ms**, **1500 mobs 0.715 / 0.707 ms**, grass
  0.50–0.51 ms, frame without mobs 1.865 ms. Already ~4x the original
  mobs bench (0.001 / 0.18 ms): the task 1 skeleton has 1394 triangles
  instead of 364. Task 10 fills the *After* section there.
- **Files:** `scripts/MobPose.cs` (new), `scripts/MobMesh.cs`,
  `scripts/Mobs.cs`, `scripts/MobKinds.cs` (skeleton height 1.432 now a
  literal: `MobMesh.Height` is gone, every kind's height lives in
  `MobKindSettings.Defaults()` and the mesh test checks each OBJ against
  it), `assets/mobs/halloween_atlas.png.import` (mipmaps on, reimported),
  tests in `tests/TestRunner.Mobs.cs` (140 unit tests pass).
- **`MobMesh`:** `Path(MobKind)` (`res://assets/mobs/<name>.obj`),
  `CreateMesh(MobKind)` (a copy), `AtlasPath`, `Material()` (albedo =
  the atlas, roughness 0.85; `Mobs` makes one and sets it on all four
  meshes). `BoneColor` is gone.
- **Kinds → MultiMeshes:** `Mobs` holds a private `KindDraw` per kind
  (indexed by `MobKind`): its mesh, MultiMesh, RenderingServer instance
  (shadow casting at the default, on), buffer and the mesh's bounds.
  `Draw` counts the mobs per kind, packs each kind's mobs contiguously
  (store order) into its buffer, and uploads per kind: custom AABB, buffer,
  visible count. A kind with no mobs uploads nothing and shows 0
  instances. Buffers grow on demand to count + max(16, count/4) (so the
  upload stays near the mob count, not 4 × the store's capacity) and are
  reset to 0 on a refill (count/seed change, teleport), so a lower count
  shrinks them. The bench's `mobs` step hides the node, and the
  visibility notification hides all four instances, so task 10 needs no
  bench change for the step itself.
- **`MobPose`** (`readonly record struct`, pure): `Hop` (m, lifts the
  feet), `Pitch` (rad about the figure's +X: +π/2 lies it on its front,
  head along the heading, face down), `Roll` (rad about its +Z: positive
  tips the head to −X, the figure's right), `Yaw` (rad on top of the
  heading, a spin that leaves `Heading` alone), `Squash` (fraction of the
  height lost: 0.4 → 0.6 tall, x and z × 1/√0.6, volume kept; negative
  stretches; clamped to `MaxSquash` 0.9). `default` = upright. `IsZero`,
  `Scale()` → (up, across). **`MobPose.Of(store, i)`** is where the
  behaviour tasks map action + timer (`Left`) to a pose: a `switch` on
  `store.Action[i]` that returns `default` for everything now. `Draw`
  calls it per mob.
- **`Mobs.PackInstance(buffer, offset, x, y, z, heading, in MobPose pose, phase)`**:
  basis = `Basis(Up, heading + Yaw) · Basis(Right, Pitch) · Basis(Back, Roll) · scale(across, up, across)`,
  about the feet, origin y + `Hop`; writes all 12 transform floats and the
  phase (custom x). The upright pose takes a fast path that writes the old
  yaw-only floats bit for bit (the general product leaves −0 in zero
  entries: a mutation check showed the bit test catches that).
  `InitInstance` now only zeroes custom y/z/w (a new buffer already is).
  Rotations pivot about the feet: a mummy pitched 90° lies half in the
  ground (its body spans y −0.34…0.36 m); add a `Hop` of about its
  half-depth (~0.35 m) in the nap pose. The custom AABB of a posed mob is
  the mesh's bounding sphere about the feet (× the larger squash scale),
  lifted by the hop, so tilts and hops never get culled; upright mobs keep
  the tight yaw bounds.
- **Tests:** upright pack = yaw-only bit for bit (also after a posed pack
  in the same slot) and = Godot's `Basis`; posed pack = Godot's
  `Basis` product for single and mixed poses, a tiny pose ≈ upright; 90°
  pitch lies the head along the heading at ground height, face down;
  squash keeps the feet at the ground, the head at `h(1 − s)`, determinant
  1; the mesh test runs per kind: one surface, UVs, 300–2000 triangles,
  height = `MobKindSettings.Height` (1 mm), front by the feet (> 0.05 m,
  passes for all four, the tree too), hips band (10–30 % of the height)
  centred within 0.05 m (the zombie's AABB is 0.12 m off in z because of
  its hair, so the AABB centring check was dropped), < 2 % of the area
  inward.
- **Screenshots** (`--mob-kind=<kind> --mob-near`, and `--mob-near` for
  the mix; shown to the user, in the session scratchpad only): all four
  kinds in their atlas colours (white skeletons, zombies with blue hair,
  green faces and orange shirts, white-wrapped mummies with the blue eye
  band, brown trees with green leaves and yellow eyes), all standing; the
  grass hides the feet (no flag hides the grass). The mix shows all four.
  Mipmaps on: no shimmer check in motion (the user judges motion).
- Grass budget (`--bench-quick`): 0.501 ms ≤ 0.55 ms, OK.
- One unit test run (the first after the reimport) logged an unrelated
  `Handle is not initialized` exception from `HzbEffect.Initialize`
  (grass); 140 passed anyway, and the two later runs were clean.
- Not run: smoke test (memory), the full or breakdown bench.

### Task 4: senses and startle (2026-11-01)
- **Files:** `scripts/MobSenses.cs` (new), `MobBrain.cs`, `MobStore.cs`
  (`MobAction.Startled`), `MobKinds.cs` (startle settings), `MobPose.cs`,
  `Mobs.cs`, `PlayerController.cs`; tests in `tests/TestRunner.MobSenses.cs`
  (5 tests: cone, half view angle, startle radius and hop, trees and
  hoppers, no allocation), `TestRunner.MobKinds.cs` passes `default`
  senses. 145 unit tests pass; the four behaviour tests failed on stubs
  first.
- **`PlayerController`:** `Speed` (horizontal, m/s, the velocity after
  boulders zeroed a blocked axis), `JumpedThisFrame` (reset at the start
  of its `_Process`, set when a jump leaves the ground; flying never
  jumps), `Heading` (the body's level facing **in the mobs' convention**:
  0 faces +Z, h faces `MobBrain.Forward(h)`; the body looks along its −Z,
  so this is *not* `Rotation.Y`). `Crouching` was there. The player
  processes before `Mobs` (`ProcessOrder.Player`), so the mobs read this
  frame's values. The player moves on unscaled time, the mobs on scaled
  time: a jump while time stands still is never seen (`Decide` isn't
  called).
- **`MobSenses`** (`readonly record struct`, init properties, build with
  `new MobSenses { … }` / `with`): `Player` (feet, scene XZ), `Camera`
  (scene XZ), `View` (unit level XZ direction, zero = no view),
  `CosHalfView`, `Crouching`, `Jumped`, `Speed`, `Heading`. `default`
  senses nothing (no jump, no view, player at the origin).
  `MobSenses.IsWatched(in senses, position, radius, maxDistance)`: within
  `maxDistance` of the camera and the angle off `View` ≤ half view +
  asin(radius / distance); a camera inside the radius always watches; no
  view watches nothing; pitch ignored; no occlusion. Uses `Acos`/`Asin`
  per call (fine for the trees only; precompute if it ever runs for
  thousands). `MobSenses.HorizontalHalfView(fovDegrees, aspect,
  fovIsHorizontal)`: 72° vertical at 16:9 is ±52.25°.
- **How `Mobs` fills it:** `Mobs.Sense(centre)` each frame the step runs:
  the player values from `Target` (now typed `PlayerController`), the
  camera from `GetViewport().GetCamera3D()` (the one that draws the frame,
  not `Target.Camera`): origin XZ, −Z basis projected level and normalised
  (straight down falls back to `Forward(Heading)`), aspect from
  `GetVisibleRect()`, `KeepAspect == Width` means `Fov` is horizontal. No
  camera → no view. `maxDistance` is the caller's (task 8: the plan says
  `MaxDistance`; pick the value there).
- **New signature:** `MobBrain.Decide(store, MobKindSettings[] kinds, in MobSenses senses, float dt)`.
  The single-brain `Decide(store, MobBrainSettings, dt)` stays for the
  wander tests: it has **no senses and no kind settings**, so no startle
  (nor any later behaviour) runs through it.
- **Startle:** `MobKindSettings.StartleRadius` (6 m; the tree 0 = never),
  `HopSeconds` 0.4, `HopHeight` 0.35 m (property initialisers, so every
  kind has them; `Defaults()` sets only the tree's 0). In `Decide`, before
  the action switch: a jump with the mob strictly closer than its radius
  and `MobBrain.CanStartle(store, i)` → `Action = Startled`,
  `Left = HopSeconds`, `TargetHeading = Heading`, `Desired` zero, and the
  mob skips the rest of that step (the hop advances from the next step,
  like any new action). `Startled` counts down in the switch's `default`
  branch with `Wait` (standing, on a timer); when it ends the mob draws
  its next action from the table (a walk it was on is dropped). A second
  jump mid-hop doesn't restart it.
- **`CanStartle`** is the hook for "awake": a `switch` on the action,
  false only for `Startled` now. **Task 7** adds `MobAction.Nap => false`
  (the nap wakes on the player coming within 4 m instead, its own rule).
  **Task 5** (the skeleton's copy jump is "the same hop"): set the action
  the same way (consider pulling the four assignments into a
  `Startle(store, i, kind)` helper then) or reuse `MobPose.HopAt`.
- **Action → pose:** `MobPose.Of(store, i, MobKindSettings kind)` (the
  kind's settings are a new parameter, `Mobs.Draw` passes `_kinds[k]`):
  `Startled => new MobPose(Hop: HopAt(Left, kind.HopSeconds, kind.HopHeight))`,
  where `MobPose.HopAt(left, seconds, height)` = 4h·t(1−t), t = 1 −
  left/seconds clamped (0 at both ends, h in the middle). Tasks 5–8 add
  a case per action there, from `Left` (and, if an action needs to know its
  full length, from the kind's settings, as the hop does).
- **How a behaviour task adds its actions:** add the value to `MobAction`
  (after `Startled`; byte enum, nothing indexes by it), its settings to
  `MobKindSettings` with defaults in `Defaults()`, its trigger in
  `Decide`'s loop (`kindSettings` is the mob's kind's settings; put a
  `switch (kind[i])` there for kind-specific rules, as the plan says, rather
  than more data flags), its running in the action `switch` (anything
  that isn't `Walk`/`Turn` falls into the timer `default`: give it its own
  `case` if it moves, writes `Desired` or turns), and its look in
  `MobPose.Of`. `Resolve` blocks only walks with a non-zero `Desired`: an
  action that moves (chase, creep) and must react to boulders needs its
  own handling there (now `Resolve` always begins a `Turn`). Keep
  `CanStartle` in mind for actions a jump should not interrupt.
- **Allocation:** `Decide` with senses, `MobPose.Of` and `IsWatched`
  allocate nothing (tested).
- **See it in game:** `--mob-kind=zombie --mob-near` (or any kind but the
  tree), walk up to a mob and press Space within 6 m: it hops once on the
  spot. `--mob-kind=tree --mob-near`: trees don't. Not judged in motion
  here (memory: the user judges motion); no screenshots or bench (no
  rendering change beyond the pose of a hopping mob).
- Not run: smoke test (memory), benches.

### Task 5: skeleton, copycat and collapse (2026-11-01)
- **Files:** `MobStore.cs` (`MobAction.Mimic`, `Collapsed`), `MobBrain.cs`,
  `MobKinds.cs` (mimic and collapse settings), `MobPose.cs`,
  `MobSenses.cs` (`PlayerRadius`), `Mobs.cs` (fills it from
  `PlayerController.BodyRadius`); tests in `tests/TestRunner.MobSkeleton.cs`
  (6 tests). 151 unit tests pass; the five behaviour tests failed on the
  stubs first (the time-stop one passed from the start, as a guard).
- **Two older tests changed** because skeletons near a player at the origin
  now copy it: the task 4 startle test (`MobStartleWithinRadius`) uses
  zombies (a skeleton hops from 15 m), and the kinds' walk test passes
  senses with the player 1000 m away instead of `default`. **`default`
  senses put the player at the origin**, so a skeleton within 15 m of it
  mimics: tests of other behaviours should put the player far away.
- **Settings** (`MobKindSettings`, property initialisers, read only for
  skeletons; task 9 puts them in the skeleton's section): `MimicRadius` 15 m,
  `MimicSquash` 0.4 (0.6 tall), `MimicSquashRate` 4/s, `MimicTurnRateDegrees`
  240, `CollapseMinSpeed` 0.5 m/s, `CollapseSeconds` 2, `CollapseSquash` 0.75,
  `RattleDegrees` 8, `RattleHz` 9. Constants: `MobBrain.MimicLetGo` 1 m (it
  lets go beyond 16 m, so the rim doesn't flicker), `MobPose.CollapseDropSeconds`
  0.08 and `CollapsePopSeconds` 0.15.
- **In `Decide`**, per mob, with senses only (the single-brain overload has
  none of this): first the kind `switch` (skeleton: a bump, the player
  closer than `Radius + senses.PlayerRadius` and `senses.Speed >
  CollapseMinSpeed`, starts `Collapsed` unless it already is, and goes before
  everything; the hop radius becomes max(`StartleRadius`, `MimicRadius`)),
  then the startle, then the skeleton's mimic entry (any action but `Mimic`,
  `Collapsed`, `Startled` within `MimicRadius`). The distance to the player
  (`toPlayer`, squared) is worked out once per mob for these. A new private
  `Begin(store, i, action, left)` starts an action the senses set off
  (standing on its heading); the startle uses it now too. Kind-specific
  triggers for tasks 6–8 go into the same `switch (kind[i])` at the top.
- **`Mimic` running:** `Left` holds the current squash (not a time),
  eased towards `MimicSquash` while `senses.Crouching`, to 0 otherwise;
  `TargetHeading` = towards the player (the player's heading until
  2026-11-02), turned to with the new
  `MobBrain.TurnToward(heading, target, maxTurn)` (the `Turn` case uses it
  too, same result). Beyond `MimicRadius + MimicLetGo` it ends and draws a
  wander action. While mimicking it stands (`Desired` zero). A copied jump
  is the startle hop (`Startled`); after the hop it draws a wander action
  and re-enters `Mimic` on the next step if still near (the squash restarts
  from 0, a short ease).
- **`Collapsed`** is a timer in the `default` case; afterwards it draws a
  wander action (and mimics again if the player is still near; a still-moving
  player touching it collapses it again). `CanStartle` is false for it: no
  hop while collapsed. Pose: `MobPose.CollapsedAt(left, kind)`, squash and a
  sine roll, both faded in over the drop and out over the pop.
- **Rule order to keep in mind (tasks 6–7):** zombies and mummies never
  enter `Mimic`/`Collapsed` (only `kind == Skeleton` does), but an action
  begun by the senses overrides whatever the mob was doing, so a new kind
  rule should decide its own priority against the startle.
- **Allocation:** the skeleton paths allocate nothing (tested, the test
  checks it went through mimic, the hop and the collapse).
- **Seen in game:** only a startup check (`--mob-kind=skeleton --mob-near
  --screenshot`, no errors). The motion is the user's to judge.
- Not run: smoke test (memory), benches (task 10).

### Task 6: zombie, chase, forget, hug (2026-11-01)
- **Files:** `MobStore.cs` (`MobAction.Chase`, `Confused`, `Hug`; the
  `Cooldown` array), `MobBrain.cs`, `MobKinds.cs` (zombie settings),
  `MobPose.cs`; tests in `tests/TestRunner.MobZombie.cs` (9 tests), and
  `MobsMatch` (`TestRunner.Mobs.cs`) compares the cooldown too. 160 unit
  tests pass; the nine failed on stubs first. `Mobs.cs` is unchanged: a
  chase writes `Desired` and goes through the near/far movement like a walk.
- **Sight:** `MobBrain.SeesPlayer(senses, position, heading, kind)`: closer
  than `SightRadius` (25 m), or `CrouchSightRadius` (6 m) while the player
  crouches, *and* within `SightHalfAngleDegrees` (60°) of the mob's front in
  both cases (the task's reading of the plan's "or within 6 m if
  crouching": crouching shortens the sight, it doesn't add a 360° circle).
  Level, no occlusion. Public and per kind, so task 13 (conga lines) can
  reuse it for zombies seeing zombies. Also new: `MobBrain.HeadingTo(to,
  fallback)` (atan2 in the mobs' heading convention).
- **Store:** `MobStore.Cooldown` (s the mob still ignores the player): 0 on
  `Add`, moved by `RemoveAt`. The brain counts it down for every mob in
  every step with dt > 0 (both `Decide` overloads), before the rules. Only
  zombies read it now; it's generic, so another kind's "ignore for a while"
  can use it.
- **Settings** (`MobKindSettings`, property initialisers, read only for
  zombies; task 9 puts them in the zombie's section): `SightRadius` 25,
  `SightHalfAngleDegrees` 60, `CrouchSightRadius` 6, `ChaseSpeed` 3.4 m/s
  (0.8 × `PlayerController.WalkSpeed` 4.2; a literal, not read from the
  player), `ChaseTurnRateDegrees` 180, `ChaseMin/MaxSeconds` 5/8,
  `ConfusedMin/MaxSeconds` 1/2, `IgnoreSeconds` 10, `ConfusedSpinDegrees`
  90, `WobbleDegrees` 8, `WobbleHz` 1.5, `HugRadius` 1 m (feet to feet),
  `HugPitchDegrees` 12, `HugBumpHz` 1.5. Constants: `MobBrain.HugLetGo`
  0.5 m (the hug ends beyond 1.5 m), `MobPose.WobbleFadeSeconds` 0.15.
- **Rules in `Decide`** (after the startle, like the skeleton's mimic
  entry; a private `ZombieNotices`): not while it hugs, is confused or hops;
  a zombie that sees the player with no cooldown left, or one already
  chasing, *hugs* when closer than `HugRadius`; one that sees the player
  farther off starts a *chase* (`Left` = a drawn 5–8 s, one number from its
  stream). So the startle goes first: a jump makes a chasing, hugging or
  confused zombie hop.
- **Running:** `Chase` counts `Left` down, turns toward the player at
  `ChaseTurnRateDegrees` (`TargetHeading` = the heading to the player) and
  wants `Forward(heading) · min(ChaseSpeed · dt, distance − both radii)`;
  when `Left` runs out it begins `Confused` (`Left` = a drawn 1–2 s) and
  sets `Cooldown = IgnoreSeconds`, so the 10 s count from the give-up and
  include the confusion. `Confused` turns the heading itself at
  `ConfusedSpinDegrees` (no snap at the end) and counts down; then a wander
  action. `Hug` stands, turns to the player and keeps in `Left` the time
  into the current bump (wrapped at the bump period); it ends when the
  player is beyond `HugRadius + HugLetGo` and draws a wander action; the
  next step starts a new chase if the zombie sees the player. A hug never
  gives up: a player who stands still is hugged until they leave.
- **`Resolve`** now blocks only `Walk`: a blocked chase keeps chasing, the
  boulder slides it along (tested). Tasks 7–8: a mummy's blocked *walk*
  still comes through here (task 7's bonk replaces the `Begin(Turn)` for
  mummies); the tree's `Creep` won't be blocked by `Resolve` unless task 8
  adds it there.
- **Poses** (`MobPose.Of`): `Chase` upright; `Confused` →
  `ConfusedAt(IgnoreSeconds − Cooldown, Left, kind)`, a roll wobble faded in
  and out (elapsed time comes from the cooldown, which starts at
  `IgnoreSeconds` at the give-up, so no extra array; a tuned
  `IgnoreSeconds` mid-confusion only shifts the wobble's phase); `Hug` →
  `HugAt(Left, kind)`, pitch = 12° · (1 − cos 2π f t) / 2 (forward only).
- **Known limits:** a jump during a chase ends it (the hop draws a wander
  action) and the zombie may start a fresh 5–8 s chase after, so a player
  who jumps every few seconds keeps a zombie chasing; with no cooldown set
  it isn't a give-up. Chasing zombies push into each other (no mob-to-mob
  collision; phase 2's neighbour grid). A chase isn't cut short when the
  player gets beyond sight: it runs its 5–8 s.
- **Allocation:** the chase, hug, confusion and cooldown paths allocate
  nothing (tested, the test checks it went through all four actions).
- **Seen in game:** only a startup check (`--mob-kind=zombie --mob-near
  --screenshot`, no errors). The motion is the user's to judge.
- Not run: smoke test (memory), benches (task 10).

### Task 7: mummy, straight lines, bonk, nap (2026-11-01)
- **Files:** `MobStore.cs` (`MobAction.Dizzy`, `Nap`, `Woken`), `MobBrain.cs`,
  `MobKinds.cs` (mummy settings), `MobPose.cs`, `Mobs.cs` (calls the new
  `Resolve` overload); tests in `tests/TestRunner.MobMummy.cs` (7 tests),
  and `MobKindsUseTheirBrain` (`TestRunner.MobKinds.cs`) zeroes the new nap
  weight too. 167 unit tests pass; the seven failed on stubs first.
- **Plan deviation (small):** a third action, `Woken`, is the startle out
  of a nap: the plain `Startled` hop stands upright at once and draws a
  wander action after, but the woken mummy has to get up from lying flat
  and then *walk away*, so `Woken` (`WakeSeconds` 0.6) stands it up over
  the first half while it hops `HopHeight` over the whole, turns it away
  from the player at `WakeTurnRateDegrees` (540°/s, so any turn finishes),
  and then begins a walk (the table's length, 15–40 m) on that heading. The
  bonk is the start of `Dizzy` (no action of its own).
- **Straight lines:** the task 2 wander brain already did it (walks 15–40 m,
  weights walk 0.7 / turn 0.1 / wait 0.2): the test measures ~ > 60 m per
  turn for the mummy and < 30 m for the skeleton over half an hour.
- **Naps come from the table:** `MobKindSettings.NapWeight` (0 for every
  kind, the mummy 0.2) is a fourth weight beside the brain's walk, turn and
  wait: `MobBrain.NextAction(ref rng, brain, napWeight = 0)`. With 0 it
  draws exactly what it did before (same number, same thresholds), so the
  other kinds' draws didn't change. The single-brain `Decide` overload
  never naps. Task 9: the nap weight sits beside the mummy's brain weights.
- **Bonk:** `MobBrain.Resolve(store, i, actual, MobKindSettings kind)` (new
  overload; `Mobs.Step` uses it, the `MobBrainSettings` one stays for the
  wander tests): a mummy's blocked walk begins `Dizzy` instead of a `Turn`,
  for `BonkSeconds` (0.35) + a drawn `DizzyMin/MaxSeconds` (2–3 s). During
  the bonk it stands tilted back (`BonkPitchDegrees` 20, half a sine), then
  spins its heading at `DizzySpinDegrees` (180°/s) and wobbles (the kind's
  `WobbleDegrees`/`WobbleHz`, now the zombie's *and* the mummy's: mummy 10°,
  2 Hz); then it begins a `Turn` to a drawn heading in the half-plane away
  from the one it bonked on (bonk heading + 180° ± 90°, one number), then
  the table. Far mobs (beyond `NearRadius`) skip boulders, so never bonk.
- **Nap:** lies still `NapMin/MaxSeconds` (8–20 s), lying down and getting
  up over `NapTipSeconds` (0.6 s, smoothstep) to `NapPitchDegrees` (−90:
  **on its back, face up**, head behind the feet; the plan said only "90°";
  face up shows the eye band and reads as sleeping). Then the table.
- **`Left` and `Cooldown` as a clock:** `Dizzy` and `Nap` need both the time
  gone (to fade the pose in) and the time to go (to end and fade out), so
  `Left` counts **up** from 0 and `MobStore.Cooldown` counts down to the
  end (the brain already counts it down for every mob; the action ends when
  it reaches 0). No new store array. Nothing else reads a mummy's cooldown;
  a later "ignore the player" for mummies would have to share it with these
  two actions. `Woken` counts `Left` down as usual.
- **On the ground:** the poses pivot about the feet, so a backward tilt
  sinks the back. `MobPose.BackTilt(pitch, kind)` lifts by
  `MobKindSettings.BackDepth` · |sin pitch| (`BackDepth` 0.36 m: the
  mummy's OBJ reaches 0.358 m behind its feet), used by the nap, the wake-up
  and the bonk. Tested against the mesh: the lowest vertex of the posed
  mummy stays above −3 cm throughout (lying flat it is 2 mm above the
  ground). Rolls (the dizzy wobble, like the zombie's confused one and the
  skeleton's rattle) still pivot on the feet' centre, so a sole's edge dips
  ~3 cm, hidden in the grass. Bounds: a posed mob already gets the mesh's
  bounding sphere about the feet, lifted by the hop (task 3), so lying and
  hopping mummies are never culled. On a slope a lying mummy's head end may
  dip into or float above the terrain (the pose doesn't follow the slope).
  Lying, it reaches 1.4 m behind its feet, possibly into a boulder there.
- **Wake rule (decided):** in `Decide`'s kind `switch`, before the startle: a
  napping mummy with the player closer than `WakeRadius` (4 m) begins
  `Woken`, jumping or not. `CanStartle` is false for `Nap` and `Woken`, so
  a jump between 4 and 6 m doesn't stir a napping mummy (no hop), and a jump
  inside 4 m gives the wake-up jump, not the plain hop. A dizzy mummy is
  awake: a jump hops it (and ends the dizziness).
- **Poses** (`MobPose.Of`): `DizzyAt(elapsed, left, kind)`, `NapAt(elapsed,
  left, kind)`, `WokenAt(left, kind)`, `BackTilt`.
- **Allocation:** the bonk, dizziness, nap and wake-up allocate nothing
  (tested; the test checks it went through all of them).
- **Screenshot:** napping mummies with a temporary nap weight (reverted),
  `--mob-kind=mummy --mob-near`: they lie face up in the grass, arms out,
  half hidden by it, none floating (session scratchpad only, shown to the
  user).
- **See it in game:** `--mob-kind=mummy --mob-near`. Mummies walk long
  straight lines at 0.8 m/s; lead one into a boulder for the bonk and the
  dizzy spin. Naps come about one action in six: walk up to a lying mummy
  (within 4 m) and it jumps up and walks off away from you; jump from 5 m
  and it sleeps on. The motion is the user's to judge.
- Not run: smoke test (memory), benches (task 10).

### Task 8: tree, creeps when not watched (2026-11-01)
- **Files:** `MobStore.cs` (`MobAction.Creep`), `MobBrain.cs` (`Watched`, the
  tree's rule, the `Creep` case, `CreepLetGo`), `MobKinds.cs` (tree settings),
  `MobSenses.cs` (3D view: `Eye`, `Look`, `CosHalfDiagonal`, `DiagonalHalfView`,
  an `IsWatched(senses, Vector3 centre, …)` overload), `Mobs.cs` (`Sense`
  fills the 3D view); tests in `tests/TestRunner.MobTree.cs` (7 tests). Two
  older tests changed because an unwatched tree near a player now creeps:
  `MobStartleSkipsTreesAndHoppers` checks "no hop, upright" instead of
  "still waiting", and the skeleton's "other kinds don't copy" lets the
  tree turn (to face the player). 174 unit tests pass; the five behaviour
  tests failed on stubs first (the mesh-radius one is a data guard and
  passed from the start).
- **Settings** (`MobKindSettings`, read only for trees; task 9 puts them in
  the tree's section): `WatchRadius` (0 for other kinds; the tree 2.35 m),
  `WatchDistance` 250 m, `CreepRadius` 60, `CreepSpeed` 2 m/s,
  `CreepStopDistance` 6 m (feet to feet), `CreepTurnRateDegrees` 360.
  Constant `MobBrain.CreepLetGo` 1 m (a creeping tree goes back to
  wandering beyond 61 m).
- **Watched by the visual size:** `MobBrain.Watched(store, i, kind, senses)`
  tests a sphere of `WatchRadius` about the middle of the tree's height
  (`GroundHeight + Height / 2`). From `tree.obj`: every vertex lies within
  2.286 m of (0, 1.84, 0) (horizontally within 2.194 m of the trunk axis;
  the trunk below 1 m within 1.36 m), so 2.35 m holds the whole mesh with a
  few cm to spare; a test checks this against the mesh, so a new model that
  outgrows it fails. The collision `Radius` (0.6 m) stays the trunk's.
- **Pitch and flying (plan extension, not a redesign):** the plan's level
  test (`IsWatched` on XZ, pitch ignored) misses the ground below a camera
  high up looking down when it lies "behind" the level view (flying 80 m up,
  the ground within ~70 m all round is on screen). The 3D overload is the
  union of that level test and a round cone about the camera's 3D view
  direction through the screen's corners (±55.99° at 72° vertical, 16:9),
  widened by asin(r / d), within `WatchDistance` of the eye. Both err on the
  safe side (frozen): the round cone by ~4° beyond the sides of a 16:9
  screen; the level test freezes trees in front of a camera looking at the
  sky. The level `IsWatched` is unchanged (task 4's tests hold).
- **Rule order:** the tree's case in `Decide`'s kind `switch` runs first:
  watched → `continue` (nothing changes, `Desired` stays zero, at any
  distance within `WatchDistance`, a wander walk, turn or wait too, so its
  `Left` holds). Then, unwatched within `CreepRadius` and not creeping →
  `Begin(Creep)` (it moves from the next step; a walk it was on is
  dropped). The tree's `StartleRadius` is 0, so no hop ever. **Decision:**
  a watched tree beyond 60 m freezes too (the plan's "far trees wander as
  usual" reads as "when nobody looks"): a tree seen walking anywhere would
  break the joke. `WatchDistance` is above the despawn radius (210 m) so
  every drawn tree counts.
- **`Creep` running:** turns to face the player at `CreepTurnRateDegrees`
  and moves **straight along the line to the player** (not along its
  heading, so the distance never drops below `CreepStopDistance`, even
  mid-turn) by min(`CreepSpeed` · dt, distance − stop). At the stop it
  stands facing the player (still `Creep`); a player who walks closer is not
  backed away from. Ends beyond `CreepRadius + CreepLetGo` and draws a wander
  action. Pose: upright (`MobPose.Of` default). `Resolve` doesn't block it
  (only `Walk`): near the player a boulder slides it along, as for the chase.
- **Known limits:** creeping trees have no mob-to-mob collision: trees from
  the same side end up on the same 6 m spot, overlapping (phase 2's
  neighbour grid). The watch test ignores occlusion (a tree behind a hill
  counts as watched and stays put). Only the camera that draws the frame
  watches: a second view (none now) would see trees move.
- **Allocation:** watching, creeping and wandering allocate nothing
  (tested; the test checks a tree crept, wandered and was watched).
- **Seen in game:** only a startup check (`--mob-kind=tree --mob-near
  --screenshot`, no errors; trees in view standing). The motion is the
  user's to judge.
- Not run: smoke test (memory), benches (task 10).

### Task 9: tuning panel (2026-11-01)
- **Files:** `scripts/TuningLayout.cs` (`TuningTab.Pages`, `MobKindRow`, the Mobs
  tab), `TuningPanel.cs` (pages, `--tune` by page title, migration call),
  `TuningPanel.NodeSettings.cs` (`MobKindProperties`, `MobKindTunables`,
  `SetMobKindValue`, `MigrateOldMobKeys`), `MobKinds.cs`
  (`MobKindSettings.Validate()`), `Mobs.cs`; tests in
  `tests/TestRunner.MobTuning.cs` (2 tests). 176 unit tests pass (one run had
  the known-flaky GPU grass blade-count test fail; the rerun was clean).
- **Layout:** the top tab bar was full (12 tabs, panel ~710 px wide), so the
  **Mobs** tab now has a second tab bar of pages (`TuningTab.Pages`, a new
  panel feature: a `TabContainer` inside the tab, the page shown is kept
  across rebuilds): **All kinds** (population, spawn mix, spawning, cost),
  **Skeleton**, **Zombie**, **Mummy**, **Tree**. Each kind's page: its
  behaviour sections first, then *Body and startle hop* (radius, startle
  radius, hop time and height; the mummy adds `BackDepth`; the tree only its
  radius, it never hops), then its wander brain (*Wandering*, *What next*
  (the mummy adds the nap weight), *Action lengths*, *Turn angle*).
  `Height` has no row (the model's). The kind pages scroll (zombie and
  mummy 31 rows); nothing clips at 1600x900.
- **`--tune=<title>`** takes a page title too: `--tune=mobs` (All kinds),
  `--tune=skeleton|zombie|mummy|tree`.
- **Settings keys:** row keys `TuningLayout.MobKindRow(kind, property)` =
  `mob_<kind>_<Property>`. Saved in `user://tuning.cfg` per kind, section
  `[Mobs.<kind>]` (`TuningPanel.MobKindSection`), key = the property name
  (`MobKindSettings` or `MobBrainSettings`, names don't clash), plus
  `SpawnWeight` for the mix. Count, seed, spawning and cost stay in `[Mobs]`
  with their old keys. Each property is described once
  (`MobKindProperties`: slider range, tooltip) and becomes a tunable for
  every kind; a value without a row can't change, so it is never saved.
  Copy writes `skeleton.Brain.WalkSpeed = 1.2` lines under a
  `MobKindSettings.Defaults()` heading, the mix under `MobSpawnSettings.KindWeights`.
- **Migration decision:** the old keys `[Mobs] WalkSpeed`, `TurnRateDegrees`,
  `WalkWeight`, `TurnWeight`, `WaitWeight`, `WalkMin/Max`, `WaitMin/Max`,
  `TurnBetaA/B` move to `[Mobs.skeleton]` on load
  (`MigrateOldMobKeys`, called by `ApplyValues`; a new key already there
  wins), since they bound only the skeleton since task 2. The next save
  writes only the new keys. The `Mobs` node's brain exports are gone:
  `Mobs.KindSettings(kind)` returns the live per-kind settings the brain
  reads, `Mobs.KindWeight(kind)` / `SetKindWeight(kind, w)` the mix.
- **Live:** kind settings act on the next step (the brain reads the same
  objects). **A mix change refills the disc next frame**, like count and
  seed (the plan only said respawns draw from it; refilling shows the new mix
  at once). `--mob-kind` still overrides the mix.
- **Validation:** `MobKindSettings.Validate()` (list of messages, like
  `GrassField.ValidateSettings`): non-negative and finite distances, speeds,
  times, rates, weights; brain turn rate > 0 (0 would never end a turn);
  squashes in [0, `MobPose.MaxSquash`]; view half-angle in [0, 180]; Beta ≥ 1;
  min above max is fine (the brain sorts). `Mobs._Ready` pushes errors for
  the defaults; the panel keeps a typed or saved value only if it adds no
  problem (else keeps the old value, warns, rebuilds the rows). Slider
  ranges lie inside the valid ranges; a negative weight in the mix is stored
  as 0.
- **Screenshots** (session scratchpad, shown to the user):
  `tuning-mobs-{mobs,skeleton,zombie,mummy,tree}.png`, and `ends.png`, the
  four kind pages scrolled to the end (by a temporary scroll line, not
  committed). No clipping or overflow; labels fit the label column.
- **For task 10:** nothing here touches rendering or the per-frame cost.
  **For task 11:** README should list `--tune=skeleton|zombie|mummy|tree`;
  `docs/mobs.md`'s *Mobs tab* note is superseded by this one.
- Not run: smoke test (memory), benches (no rendering change).

### Task 10: perf, bench and budget (2026-11-01)
- **Result** (`docs/perf/2026-11-01-spooky-mobs/notes.md`, *After*; RX 6800,
  `--bench=5 --bench-steps=mobs`, two runs each): **50 mobs 0.019 / 0.021 ms**
  (before 0.017 / 0.019), **1500 mobs 0.748 / 0.745 ms** (before
  0.715 / 0.707; +5 %, the mix's ~1490 triangles a mob against 1394).
  Grass 0.503–0.505 ms, budget OK (also `--bench-quick`: 0.503 ms). No
  shader errors.
- **No optimisation:** 50 mobs stay well under the 0.05 ms threshold, so no
  MultiMesh split and no LODs. The todo item "split the MultiMesh" stays
  open and is still the first step before raising the count (shadows are
  most of the 1500-mob cost).
- **CPU** (`Mobs` line, `--mob-count=5000 --perf-dump`, Debug): **1.48 /
  1.51 ms** now against **0.94 / 0.91 ms** for the task 2 code measured in
  the same session (a temporary worktree): the behaviours and poses add
  ~0.11 µs a mob (+60 %). 50 mobs: 0.03 ms. The 3.6 KB/frame managed
  allocation is the same with `--no-mobs`, so not the mobs'.
- **Image diff:** only the mobs on the horizon band and, at 1500, 1/255
  sun-shaft streaks from the taller trees near the sun; the grass matches
  pixel for pixel. `mobs1500-band.jpg` (horizon band, before above after)
  is committed; the PNGs stay local.
- **For task 11:** `docs/todo.md`'s "split the MultiMesh" item can now quote
  the new numbers (1500 mobs 0.75 ms, ~4x the 0.18 ms it cites), and the
  "parallel or compute step" item the new CPU cost (5000 mobs 1.5 ms in
  Debug, was 0.85 ms). `docs/mobs.md` may link the spooky perf notes.
- Not run: unit tests (no code change), smoke test (memory), the full or
  breakdown bench.

### Task 11: wrap up phase 1 (2026-11-01)
- **Docs only:** `docs/mobs.md` (*Look* and the *Mobs tab* and *Skeleton
  model* notes point here and to the spooky perf notes), `README.md`
  (`--mob-kind`, `--mob-near`, `--tune=skeleton|zombie|mummy|tree`, the Mobs
  tab's pages, the mob models among the external assets; the stale
  "F7 → World → Mobs" is now "F7 → Mobs"), `docs/todo.md` (phase 2 tasks
  12–17 as items, the known limits from tasks 6–8 as follow-ups, the
  MultiMesh split and parallel step with task 10's numbers, "a real model"
  now "a walk cycle": the models are real but unrigged), `docs/done.md`
  (phase 1 under *Gameplay*).
- **Phase 1 is done.** Phase 2 starts from `docs/todo.md` → *Gameplay*
  once the user has seen phase 1 in game; plan it in detail here first.
- Not run: build, tests, game (no code change).

### Task 18: capsule collisions, skeletons and the player (2026-11-02)
- **Files:** `scripts/MobGrid.cs` (new: the uniform grid), `scripts/MobCollision.cs`
  (new: `MobBody`, `MobCollision`), `scripts/MobMotion.cs` (new:
  `MobMotion`, `MobMotionSettings`; the per-frame movement that was
  `Mobs.Step`), `scripts/IBodies.cs` (new), `Mobs.cs`, `PlayerController.cs`
  (export `Bodies`), `MobSenses.cs`, `MobKinds.cs` (`Collides`),
  `MobBrain.cs` (the bump's slop), `TuningLayout.cs` /
  `TuningPanel.NodeSettings.cs` (the near radius row is now "collide within
  (m)"), `scenes/main.tscn` (Player → `Bodies = ../Mobs`); tests in
  `tests/TestRunner.MobCollision.cs` (10 tests; the nine behaviour tests
  failed on stubs first, the allocation one is a guard). 192 unit tests pass.
  A mutation (pushes not through `Slide`) fails the boulder test.
- **Bodies:** `MobBody(Centre, Radius, Bottom, Top)` (scene XZ circle over a
  Y span), `Overlaps` (circles closer than the two radii *and* spans
  overlapping; touching isn't), `SpansOverlap`. A mob's,
  `MobBody.Of(store, i, kind, position)`: its kind's `Radius`, from
  `GroundHeight + MobPose.Of(...).Hop` up its `Height` (skeleton 0.45 m,
  2.148 m). The player's: `MobSenses.PlayerBody` from the new senses
  `PlayerFeet` (scene Y of the feet) and `PlayerHeight` (`CurrentEyeHeight`,
  lower while crouching); `default` senses have height 0, which touches
  nothing. **Task 21** can test "feet crossing the top" with `PlayerFeet`
  and the skull's `Top`.
- **Who collides:** `MobKindSettings.Collides` (bool, no tuning row), true
  only for the skeleton. Zombies, mummies and trees pass through everyone
  as before (a mummy pushed would bonk: `Resolve` turns a blocked walk into
  `Dizzy`; a watched tree pushed would break its freeze). Only mobs within
  `NearRadius` (40 m) of the player collide, like the boulders.
- **`MobMotion.Step(store, kinds, senses, dt)`** (no nodes; the world as
  `IGround`/`IObstacles`, settings in `MobMotionSettings`: `NearRadius`,
  `FarUpdateInterval`, `StepHeight`, which `Mobs`' exports pass through to):
  `Decide`; near mobs slide along the boulders into a scratch position and
  the colliding ones are `Add`ed to `MobCollision`; `Separate`; pushed ones
  look up their ground again; then `Resolve` with where each ended up (so
  **a walk another skeleton stops ends in a turn**, as at a boulder; a
  sideways push doesn't block it), and far mobs move. `Velocity` includes
  the pushes, so the rig steps when shoved (a big first push, e.g. a crowd
  spawned on one spot, gives a one-frame spike).
- **`MobCollision.Separate(playerBody, obstacles, stepHeight)`:** grid cells
  of 2 × the largest member radius + `Margin` (0.1 m; a small extension of
  the plan's 2 × radius, so pairs pushed into contact during the passes are
  caught the same frame), candidate pairs filtered by span and distance,
  then up to `Passes` (4) passes: each overlapping pair moves apart along
  the line between them, half each (a moves half; b the rest, so if a
  boulder stops a, b takes it), every move through `IObstacles.Slide`; then
  every member inside the player is pushed all the way out (the player
  doesn't move). On one spot the direction comes from a hash of the two mob
  indices. Overlaps below `Tolerance` (10 µm) are left. Allocation-free
  after the scratch arrays have grown (tested).
- **`MobGrid`** (task 12 starts from it): `Build(points, cellSize)` (a
  counting sort into a hash table of ≥ 2 × count buckets, any extent),
  `CandidatePairs(ref int[] pairs)` (every pair in the same or neighbouring
  cells once, a < b, as a, b, a, b, …). Points closer than a cell are always
  among them (tested against brute force with 400 points). No per-point
  query yet: task 12 may add one (the bucket lookup is `Bucket(cell)` plus
  the `_cell` check against hash sharing).
- **Player:** `PlayerController.Bodies` (optional `Node`, an `IBodies`, wired
  to `../Mobs`); each frame it slides round the bodies first, then along the
  boulders. `Mobs` implements `IBodies.Slide` with
  `MobCollision.SlideAround(bodies, from, to, radius, height)`: `to` pushed
  out of every body whose span meets the player's (from `to.Y` up the eye
  height); one already inside at `from` may move out, not deeper. The bodies
  are the near colliding mobs as they stand at the end of `Mobs`' frame
  (`KeepBodies`, after the respawn; values, so the respawn's reordering
  doesn't matter; moved by origin shifts). **The player's velocity isn't
  clipped by a body** (a boulder zeroes the blocked axis): pressing into a
  skeleton keeps `Speed` up and slides round it once the player steps aside.
- **The collapse (task 19 removes it):** the collisions hold player and
  skeleton exactly at the two radii, so "closer than the radii" would flip
  with rounding. The bump test now adds `MobCollision.ContactSlop` (1 cm):
  walking (or strafing at contact) into a skeleton should still collapse it,
  as before (by reasoning; not seen in game). The collapsed skeleton keeps its full-height body (the player
  can't walk over it). Task 19: drop the slop with the bump test if nothing
  else uses it (it's documented as the bump's).
- **Not covered / limits:** a skeleton pinned between a boulder and the
  player (or others) may keep overlapping (the boulders win; the player
  can't get deeper). A crowd spawned on one spot spreads to about 3 m in a
  few frames (tests: 20 skeletons, no overlap after 2 s). Mobs beyond 40 m
  pass through each other. Flying, the player collides too (spans).
- **Bench** (`docs/perf/2026-11-02-mob-collisions/notes.md`): CPU `Mobs`
  line, Debug, `--perf-dump`: **5000 mobs 3.85 → 3.91 ms** (medians of
  five, spread ~0.15 ms), **1500 mobs 1.28 / 1.25 → 1.33 / 1.17 ms**: no
  measurable cost (only ~170 near mobs at 5000). GPU `mobs` step (50 mobs):
  0.021 / 0.024 → 0.024 / 0.029 ms, noise; grass 0.50 ms, budget OK. The
  default and `--mob-near` screenshots match before/after pixel for pixel.
  (The `Mobs` line is 3.9 ms at 5000 now, against 1.5 ms in task 10: the
  rig and echo since then, not this task.)
- **Hand over (the user's, not done here; the box above means it is listed):** `--mob-near`, walk into the
  skeletons (you stop at their body; a moving bump still collapses one
  until task 19), strafe beside them (you slide round; a mirroring one
  stepping into you is pushed back), jump over a skull (you pass over),
  and watch two walking into each other turn away.
- Not run: smoke test (memory), the full or breakdown bench. Not judged in
  motion (the user's).

### Task 19: remove the collapse (2026-11-02)
- **Files:** `MobStore.cs` (`MobAction.Collapsed` gone: the actions after
  it moved up one; nothing stores or indexes them by number), `MobBrain.cs`
  (the bump test, `CanStartle`, the mimic entry, docs), `MobKinds.cs`
  (`CollapseMinSpeed`, `CollapseSeconds`, `CollapseSquash` and their
  validation gone), `MobPose.cs` (no `Collapsed` pose), `MobCollision.cs`
  (`ContactSlop` gone: only the bump used it), `MobSenses.cs` (docs),
  `TuningLayout.cs` / `TuningPanel.NodeSettings.cs` (the skeleton page's
  *Collapse* section and the three properties gone), `docs/done.md` (the
  phase 1 entry says the collapse went). README and `docs/mobs.md` never
  mentioned it.
- **Tests** (`tests/TestRunner.MobSkeleton.cs`, `TestRunner.MobTuning.cs`):
  `SkeletonCollapses` is replaced by *Skeleton touch*: skeletons inside,
  at and just beyond the two radii of a walking, sprinting or crouch-walking
  player keep mimicking for 3 s each, upright (no roll, no squash beyond the
  copied crouch). The tuning test loads an old file with the three
  `[Mobs.skeleton] Collapse*` keys beside `MimicRadius`: the others still
  apply and the removed keys aren't saved again (ignored like any unknown
  key; no migration needed). The time-stop and allocation tests lost their
  collapse parts. Both new checks failed before the removal (the skeleton
  collapsed; `CollapseMinSpeed` was saved again); 193 unit tests pass after.
- **The rattle is kept for task 20**, unused: `RattleDegrees` (8°) and
  `RattleHz` (9 Hz) in `MobKindSettings` (validated, still in
  `MobKindProperties` with tooltips, so a saved value still loads) **but
  with no tuning row** (a slider that does nothing would mislead; task 20
  adds rows under the stun, renamed). `MobPose.CollapsedAt(elapsed, left,
  kind)` is now the jitter alone: a roll of ±`RattleDegrees` at `RattleHz`,
  faded in over `CollapseDropSeconds` (0.08 s) and out over
  `CollapsePopSeconds` (0.15 s), no squash (it needed `CollapseSeconds` and
  `CollapseSquash` before). A new test, *Skeleton rattle*, guards it (within
  the amplitude, both ways, upright at both ends, roll only). **Task 20:**
  rename it and the constants for the shock (e.g. `ShockAt`), give the
  settings rows, and change the test with them; nothing else calls it.
- **`MobSenses.Speed`** is filled each frame but no brain reads it now
  (the bump was its only reader); kept, as task 22's "standing still" may
  want it.
- **Seen:** the `--tune=skeleton` page in a screenshot (Copycat, Animation,
  then Body; nothing clipped). Not opened for the user: nothing to judge.
- **Hand over (the user's):** `--mob-near`, walk and sprint into a skeleton:
  you stop at its body and it keeps facing and copying you, no collapse.
- Not run: smoke test (memory), benches (no rendering or per-frame cost
  change: one branch less per skeleton).

### Task 20: attack, LMB stuns skeletons for 2 s (2026-11-02)
- **Files:** `scripts/PlayerAttack.cs` (new: `AttackSphere`, `PlayerAttack`),
  `InputActions.cs` (`attack` on the left mouse button), `PlayerController.cs`,
  `MobSenses.cs` (`Attack`), `MobStore.cs` (`MobAction.Stunned`), `MobBrain.cs`,
  `MobKinds.cs` (stun and shock settings; the rattle's renamed), `MobPose.cs`,
  `MobRig.cs` (the shock layer), `Mobs.cs`, `TuningLayout.cs` /
  `TuningPanel.NodeSettings.cs` (the skeleton's *Stun* section),
  `scenes/main.tscn` (the key hints: "LMB attack" after "Ctrl crouch"); tests in
  `tests/TestRunner.MobStun.cs` (6 tests), `TestRunner.MobSkeleton.cs` (the rattle
  test moved there as the shake test), `TestRunner.MobTuning.cs`. 199 unit tests
  pass. On stubs first the five stun and shock tests failed; the sphere test passed
  from the start (`AttackSphere` was written just before it), the click test failed
  on a bound in the test itself (its last click landed at 0.40 s, when the cooldown
  is over), fixed in the test.
- **The click:** the input map is `InputActions` (project.godot has no `[input]`).
  `PlayerController._UnhandledInput` passes every left click to `PlayerAttack.Press(captured)`:
  only one made while the mouse is captured counts, so the click that captures the
  mouse (the same handler recaptures it, after) and clicks on the pause menu or the
  tuning panel (the GUI takes them, and the cursor is free while they are open) don't
  attack. `PlayerAttack.Step(dt, AttackCooldown)` in `_Process` sets
  **`PlayerController.AttackedThisFrame`**: at most one attack per 0.4 s (unscaled
  time), a click during the cooldown is dropped, not kept. Not covered: a click that
  refocuses the window while the OS kept the capture (normally the pause menu opens
  on focus loss, so that click lands on the menu). As with a jump, an attack while time
  stands still (T) is lost: the mobs don't decide then.
- **The sphere:** `AttackSphere(Centre, Radius)` (scene space; `default`, radius 0,
  hits nothing), `AttackSphere.InFront(feet, heading, reach, height, radius)`,
  `Hits(in MobBody)`: the body's nearest point to the centre (the circle over the
  height span, the task 18 body the plan calls a capsule) closer than the radius,
  so the corner is round (tested: 0.6 m out and above hits, 0.7 / 0.7 doesn't).
  `PlayerController.AttackSphere` from its exports `AttackRadius` 0.9, `AttackReach`
  1.1, `AttackHeight` 1.2 (scaled by the eyes while crouching: 0.7 m crouched, a
  small extension of the plan) along `Heading` (the camera's level yaw) and
  `AttackCooldown` 0.4. These are the player's, so they have **no tuning row**
  (inspector only); the skeleton's side has rows (below).
- **Senses and brain:** `MobSenses.Attack` (`Mobs.Sense`: the player's sphere when
  `AttackedThisFrame`, else `default`). In `Decide`, before anything else (the kind
  switch, the startle, the mimic): a mob of a kind with `StunSeconds` > 0 whose body
  (`MobBody.Of`, as it stood: lifted by a copied jump, checked before the step resets
  the lift) the sphere meets begins `Stunned` for `StunSeconds` (2 s), whatever it
  did; a new hit begins it again (full 2 s). `MobKindSettings.StunSeconds` is a data
  flag like `StartleRadius`: 0 for every kind but the skeleton (only its page has
  the row). `Stunned` runs in the timer `default` case: no step, turn, lift,
  anticipation or crouch copy; then a wander action from the table, and the mimic
  entry the next step if the player is within `MimicRadius`. `CanStartle`, the mimic
  entry and `ZombieNotices` leave a stunned mob alone. A stunned skeleton keeps its
  full body for the collisions, so the others and the player still push it.
- **Look:** `MobPose.ShockStrength(left, kind)` = (left / `StunSeconds`)²: 1 at the
  hit, easing out to 0; `MobPose.ShockOf(store, i, kind)` (0 unless stunned).
  `MobPose.ShockAt(left, kind)` is the old rattle: a roll of ±`ShockRollDegrees` (3°)
  at `ShockHz` (25 Hz) × the strength, 0 at the hit's moment and at the end (`Of`
  returns it for `Stunned`; no hop, so a stun in mid-jump drops it at once).
  `RattleDegrees`, `RattleHz`, `CollapsedAt` and `CollapseDrop/PopSeconds` are gone;
  old saved `Rattle*` keys are ignored like other removed keys (tested). **Rig:**
  `RigDrive` got `Shock` (the strength) and `ShockSeed` (`Mobs` passes the mob's
  `EchoDelay`, any fixed number per mob, so skeletons hit together don't shake in
  step); `RigState.Shock` and `ShockTime` (a clock that runs while shocked, starting
  at the seed). `MobRig.Pose` lays the shock on top when `Shock` > 0: each bone turns
  about its own right and front axes by up to `ShockDegrees` (5°) at its own share of
  `ShockHz` (`ShockRates`, two rates per bone, golden-angle phases), the root squash
  flickers ±`ShockSquash` (0.08) at 0.71 × `ShockHz`, the arms jerk out by
  `ShockArmDegrees` (35°) × (0.75 + 0.25 sin), all × the strength. The springs never
  see it (tested: gait, lean, head and squash stay those of a calm rig); with no shock
  the pose is the calm one bit for bit (tested). The arms out stay below the in-air
  arms, so within `MobRig.ReachFactor`.
- **Tuning:** F7 → Mobs → Skeleton → *Stun (the player's left click hits it)*, between
  *Copycat* and *Animation*: stunned for, bones jitter, rate, squash flicker, arms jerk
  out, body shakes (keys `StunSeconds`, `ShockDegrees`, `ShockHz`, `ShockSquash`,
  `ShockArmDegrees`, `ShockRollDegrees`). Validation: times and the rate ≥ 0, the
  squash in [0, `MobKindSettings.MaxShockSquash` 0.5], the degrees finite. Checked in
  a `--tune=skeleton` screenshot (nothing clipped), and the hint line in a default one
  (it stays narrower than the second line).
- **For task 21 (stomp):** the hit check in `Decide` runs for any action and
  `continue`s, so an attack on a `Squashed` skeleton would stun it again: exclude
  `Squashed` there (or give it no body). A stunned skeleton is upright with its full
  body (`MobBody.Of`, `Hop` 0), so a landing on its skull finds it as on any other;
  the stomp must override `Stunned`. **For task 22 (acts):** "not while stunned" is
  `Action == Stunned`; the shock is a rig layer the same way the acts will be (see
  `Pose`'s `shocked` branches). **For task 23:** README controls (LMB attack) and
  *Behaviours* here still say nothing of the stun.
- **Bench:** not run. No shader change; per frame it adds a branch per mob in
  `Decide` (one sphere test per skeleton only in an attack frame), one per rigged mob
  in `Draw` and in `Pose`; the shock's sines run only for stunned mobs.
- **Hand over (the user's):** `--mob-near`, face a skeleton within ~2 m and left-click:
  it freezes where it is and shakes (bones jittering, the body flickering, arms
  jerked out), strongest at once and dying away over 2 s, then copies you again; a
  click during the stun starts it again; clicks within 0.4 s of a hit do nothing; the
  click that returns to mouse look, or one on the Esc menu or F7 panel, doesn't hit.
  The shock's amounts are on F7 → Mobs → Skeleton → *Stun*.
- Not run: smoke test (memory), benches. Not judged in motion (the user's).

### Task 21: stomp, landing on a skeleton squashes it, gone after 2 s (2026-11-02)
- **Files:** `MobStore.cs` (`MobAction.Squashed`, last in the enum), `MobBrain.cs` (`Stomped`,
  `Gone`; `Decide` now returns how many it squashed), `MobCollision.cs` (`MobBody.Has`),
  `MobMotion.cs` (`Step` returns the count; bodies only for mobs that `Has` one), `MobPose.cs`
  (`SquashedAt`), `MobSpawning.cs` (`Respawn` also removes the `Gone`), `MobKinds.cs` (the
  `Squashed*` settings), `MobSenses.cs` (`PlayerFall`), `PlayerController.cs` (`Fall`, `Bounce`,
  export `StompBounce`), `Mobs.cs`, `TuningLayout.cs` / `TuningPanel.NodeSettings.cs` (the
  skeleton's *Stomp* section); tests in `tests/TestRunner.MobStomp.cs` (7 tests) and two
  validation cases in `TestRunner.MobTuning.cs`. 206 unit tests pass. On stubs first all seven
  stomp tests failed.
- **Detection:** `PlayerController.Fall` is how far the feet came down in this frame's move while
  in the air on foot (a jump's frame and the landing frame included; negative rising; 0 on the
  ground and flying; a change, so origin shifts don't touch it). `Mobs.Sense` passes it as
  `MobSenses.PlayerFall`. `MobBrain.Stomped(body, senses)`: `PlayerFall` > 0, the feet now below
  the body's `Top` and before (`PlayerFeet + PlayerFall`) at or above it, and the player's centre
  closer than the two radii (XZ). The body is `MobBody.Of` as it stood (a skeleton up in a copied
  jump is stomped at its lifted skull), built only for skeletons already within the two radii, so
  a jump costs nothing per far mob. The player's frame runs first: in the landing frame its feet
  sink up to one frame's fall into the skull (task 18's `SlideAround` doesn't push vertically and
  lets a walker inside a body move out, not deeper), then the mobs see the crossing.
- **Brain:** in `Decide`, before the attack and everything else: a `Squashed` mob only counts its
  `Left` down to 0 and `continue`s (no step, turn, lift, copy, startle, stun; it never draws
  another action); a stomped one (any action, `Stunned` too) begins `Squashed` for
  `SquashedSeconds` (2 s); a stomp and an attack in one frame: the stomp wins. `SquashedSeconds`
  is a data flag like `StunSeconds`: 0 for every kind but the skeleton (only its page has the
  rows). `MobBrain.Gone(store, i)` = squashed with `Left` ≤ 0; `MobSpawning.Respawn` removes those
  with the ones beyond the despawn radius and refills the count in the ring, as for any despawn
  (tested: removed 2 s after the stomp, the count kept, the new one 120–200 m away). Time stopped
  (T): `Decide` doesn't run, so a landing then is lost (as a jump or an attack) and the time left
  doesn't run.
- **No collisions:** `MobBody.Has(store, i, kind)` = the kind `Collides` and it isn't squashed.
  `MobMotion` adds only those to `MobCollision` and `Mobs.KeepBodies` keeps only those for the
  player, so a squashed skeleton neither pushes nor is pushed and the player falls through it to
  the ground. The squash happens inside the step's `Decide`, before the bodies are added, so it
  loses its body the same frame.
- **Look:** `MobPose.SquashedAt(elapsed, kind)`: `Squash` = `MobPose.MaxSquash` (0.9: a tenth of
  its height, 3.16 × as wide, volume kept, feet on the ground) at once, minus a jelly wobble
  `SquashedWobble` (0.3 of the height) × (1 − t / `SquashedWobbleSeconds` 0.5 s)² × sin²(π ·
  `SquashedWobbleHz` 5 · t), so it springs up and back a few times and lies flat and still after
  0.5 s. No hop, tilt or roll. The rig isn't told (no new layer): it stands at rest under the
  squash (its shock stops at once, as `ShockOf` is only for `Stunned`; one stomped in a copied
  jump gets the rig's landing squash on top). The culling box already grows with the squash's
  width (`Draw`).
- **Bounce:** `Mobs._Process` calls `Target.Bounce()` when `MobMotion.Step` returns more than 0:
  `_velocity.Y` = `JumpVelocity` × √`StompBounce` (0.5: half a jump's height, 0.42 m; the plan's
  "half a jump" read as half the height), from where the feet are, on the player's next frame;
  nothing while flying. Several squashed at once give one bounce. `StompBounce` is the player's
  export (inspector only, no tuning row, like the attack's).
- **Tuning:** F7 → Mobs → Skeleton → *Stomp (the player lands on its skull)*, between *Stun* and
  *Animation*: squashed, gone after; wobble springs up, rate, dies away over (keys
  `SquashedSeconds`, `SquashedWobble`, `SquashedWobbleHz`, `SquashedWobbleSeconds`).
  Validation: times and the rate ≥ 0, the wobble in [0, `MaxSquash`]. Checked in a
  `--tune=skeleton` screenshot (nothing clipped; not opened for the user, nothing to judge).
- **Reaching a skull (open question for the user):** the player's jump lifts the feet 0.83 m
  (`JumpVelocity` 5, `Gravity` 15) and a skeleton's skull is 2.15 m up (1.43 m × 1.5), 1.29 m
  even while it copies a crouch: **from level ground the player can't land on one.** It works
  from above: dropping out of flight (F over one, F again), off a boulder or down a slope. Task
  18's "jump over a skull" is just as out of reach. Not changed here (the jump, the skeleton's
  scale and its body height are the user's to choose).
- **For task 22 (acts):** "not while squashed" is `Action == Squashed`; the acts must not start
  for it (it never reaches the mimic code: `Decide` `continue`s early). **For task 23:** README
  and *Behaviours* here say nothing of the stomp yet; the bench may want a step that lands on
  skeletons (none measures it now).
- **Bench:** not run. No shader or rendering change; per frame `Decide` adds a branch per mob and,
  while the player is in the air, one XZ distance test per skeleton; `Respawn` one more test per
  mob.
- **Hand over (the user's):** `--mob-near`; fly (F) over a skeleton, look down, F again to drop
  onto its skull (or jump down onto one from a boulder): it goes flat at once with a short jelly
  wobble, you fall through it to the ground after a small bounce (half a jump), and 2 s later it
  is gone (a new one appears 120 m+ away). Land between two or three to squash them all; click
  one first (stunned) and land on it; landing beside one, walking into one or jumping beside one
  does nothing. The wobble's numbers are on F7 → Mobs → Skeleton → *Stomp*.
- Not run: smoke test (memory), benches. Not judged in motion (the user's).

### Task 22: acts while mirroring in front of the player (2026-11-02)
- **Files:** `scripts/MobActs.cs` (new: `MobAct`, `MobActs`), `MobStore.cs` (`Act`, `ActLeft`,
  `ActLength`), `MobBrain.cs` (`Decide` calls `MobActs.Step` at the end), `MobKinds.cs` (gap and
  weights), `MobRig.cs` (the act layer), `Mobs.cs` (passes the act to the rig), `TuningLayout.cs` /
  `TuningPanel.NodeSettings.cs` (the skeleton's *Acts* section); tests in `tests/TestRunner.MobActs.cs`
  (7 tests), two validation cases in `TestRunner.MobTuning.cs`, `MobsMatch` (`TestRunner.Mobs.cs`)
  compares the act arrays. 213 unit tests pass. On stubs first all seven act tests failed; one then
  failed on the test itself (a stun ends in a wander action and mirrors again only the next step, as
  task 20 says), fixed in the test.
- **When it acts** (`MobActs.CanAct`, checked after the step's decisions, so every `continue` in
  `Decide` is covered): `Action == Mimic` (so never while stunned, squashed or hopping), standing (no
  copied step above `MobActs.StillSpeed` 0.05 m/s, no `Lift`, no `Anticipation`, no copied crouch's
  squash: `Left == 0`), and inside the camera's horizontal view (`MobSenses.IsWatched`, level, widened
  by the kind's `Radius`, no distance limit beyond the mimic radius). The player walking straight at it
  copies no step, so it may act then. `IsWatched`'s `Acos`/`Asin` run only for mirroring skeletons.
- **Store and stream:** `Act` (`MobAct`: `None`, `HeadBob`, `Waddle`, `HeadSpin`), `ActLeft` (the act's
  time left, or without an act the gap's; `MobActs.NoGap` −1 while it may not act), `ActLength` (the
  act's whole length; the rig plays from `MobActs.TimeIn` = length − left). `Add` starts them at
  `None` / `NoGap` / 0, `RemoveAt` moves them. `MobActs.Step`: a mob that may not act drops act and
  gap (cut; **the gap starts again**, a whole one, once it may act); one that may draws a gap (one
  number, uniform in [`ActGapMinSeconds`, `ActGapMaxSeconds`], 1–4 s), counts it down from the next
  step, then picks the act by the weights (one number, `MobActs.Pick`) and its length (one number,
  `MobActs.Length`: head bob 1–2 s as planned, waddle 1.5–2.5 s, head spin 1.2–1.6 s, proposals),
  counts that down, then draws the next gap. All from the mob's own stream (`Rng`), so acting
  skeletons' later wander draws differ from before this task (deterministic per seed, tested). The
  single-brain `Decide` overload has no senses, so no acts.
- **Settings:** `ActGapMinSeconds` 1, `ActGapMaxSeconds` 4 (every kind), `HeadBobWeight`,
  `WaddleWeight`, `HeadSpinWeight` 1 each for the skeleton and 0 for the others (a data flag like
  `StunSeconds`: all weights 0 = no acts). Validated ≥ 0 and finite. The acts' lengths and shapes are
  constants (`MobActs.Length`, `MobRig`'s `HeadBob*`, `Waddle*`, `ActEdgeSeconds`): the plan tunes only
  the gaps and the weights.
- **Rig layer** (`RigDrive.Act`, `ActTime`, `ActLength`; `RigState.Act`, `ActBlend`, `ActTime`,
  `ActLength`): `Animate` blends the act in over `MobRig.ActBlendSeconds` (0.25 s) while the brain
  plays it and out over the same once it ends or is cut; a different act waits until the fade is over.
  During a fade the bob and the waddle play on; the spin holds where it was cut and is shown as its
  nearest angle (wrapped to ±180°) × the blend, so a cut spin finishes the short way to a full turn and
  never jumps. Each act also eases in and out over its first and last 0.2 s, so a natural end is
  already at rest. `Pose`: **head bob** nods the head 18° at 2 beats/s (120 bpm) with a knee dip of 3 %
  of the height; **waddle** rolls the root ±9° at 1.25 Hz, lifts the leg off the ground 16° forward in
  turn (rolled to its right it stands on the right leg and lifts the left), arms 12° out; **head spin**
  turns the skull one full turn about its neck's up (smoothstep over its length), nothing else moves.
  The springs never see the layer (tested); with no act the pose is the calm one bit for bit (tested
  after each act's fade). The waddle's roll and the spinning skull stay within `MobRig.ReachFactor`.
- **Tuning:** F7 → Mobs → Skeleton → *Acts (standing still in front of the player)*, between *Copycat*
  and *Stun*: gap between acts from / to (s), head bob, waddle, head spin (weights). Checked in a
  `--tune=skeleton` screenshot (nothing clipped; session scratchpad, not opened for the user: nothing
  to judge).
- **For task 23:** *Behaviours* and *Rig and echo* here and the README say nothing of the acts yet.
  The bench has no step for them (the `mobs` step hides all mobs, acts included); the per-frame cost is
  one more pass over the mobs in `Decide` (a few compares each, `IsWatched` only for standing mirroring
  skeletons) and a few branches per rigged mob in `Pose`, so the CPU bench at 1500 mobs should not move.
- **Bench:** not run (no shader or rendering change; the added cost above is a few µs at 1500 mobs by
  estimate, not measured).
- **Hand over (the user's):** `--mob-near`, stand still facing a group of skeletons: every 1–4 s each one
  in view plays a head bob, a waddle or a head spin; step sideways, crouch or jump and they stop at once
  (fading out) to copy you, and start again a gap later; turn away and the ones behind you stop. The gap
  and the weights are on F7 → Mobs → Skeleton → *Acts*.
- Not run: smoke test (memory), benches. Not judged in motion (the user's).

### Task 23: wrap up the skeleton tasks (2026-11-02)
- **Bench** (`docs/perf/2026-11-02-skeleton-wrap-up/notes.md`, RX 6800,
  Debug, the same commands as task 18): GPU `mobs` step at 50 mobs **0.021 /
  0.022 ms** (task 18: 0.024 / 0.029), grass 0.501 / 0.498 ms, **budget OK**
  (≤ 0.55 ms), baselines within 0.001 ms between runs, no shader errors.
  CPU `Mobs` line at 1500 mobs (`--perf-dump`) **1.31 / 1.30 ms** (task 18:
  1.33 / 1.17): no measurable change. Neither run has anyone acting,
  stunned or squashed (time stands still in the GPU bench; nobody within
  the mimic radius at the default spawn), so their own cost is unmeasured
  (`docs/todo.md`).
- **Screenshot:** `--mob-near` starts and looks right (skeletons at 5–30 m,
  "LMB attack" in the hint bar). Against task 18's it differs only in the
  hint line and the four nearest skeletons, which have begun acts by 4 s.
- **Docs:** *Behaviours* (the skeleton: solid, no collapse, stunned,
  squashed, acts) and *Rig and echo* (the shock and act layers, the
  collisions) here; `README.md` controls (LMB attack, landing on a skull;
  the skeleton's F7 page); `docs/todo.md` (the skeleton's open follow-ups,
  the grid for task 12, only skeletons collide, the walk cycle now for the
  other kinds, the step's CPU numbers); `docs/done.md` (the rig and tasks
  18–23 as one entry under *Gameplay*). No new flags.
- **Open for the user:** a skull is out of reach from level ground (jump
  0.83 m, skull 2.15 m), so the stomp and jumping over one work only from
  above: a higher jump, smaller skeletons or a lower stomp body are the
  options (`docs/todo.md`).
- Not run: unit tests (no code change), smoke test (memory), the full or
  breakdown bench. Not judged in motion (the user's; the hand-overs of tasks
  18–22 stand).
