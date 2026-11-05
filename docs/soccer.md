# Soccer: skeletons against zombies

Plan of 2026-11-05. The skeletons and zombies stop being toys round the
player and play soccer: 11 against 11 on the 105 × 68 m pitch, with one
ball. The player plays as one of them (picked in a start menu); Death,
the player until now, becomes the referee. Not realistic, but fun: the
players keep their positions, dribble, pass on the run, shoot, and slide
into each other, all through the ball's physics, with randomness so
nobody plays perfectly.

The tasks run in order. Each task (inline or one agent each, decided per
task) reads this file, `docs/spooky-mobs.md` (*Notes from earlier tasks*
describe the mob code), `CLAUDE.md` and the memory index first. It does
its task, ticks the boxes, adds what the next tasks need to know under
*Notes from earlier tasks* at the end, and commits (don't push). If a task
finds that the plan is wrong, it says so in the notes and stops; it does
not redesign later tasks on its own. **After task 3 the user plays it**
before the rest goes on.

## Decisions (agreed with the user, 2026-11-05)

- **One ball**, 0.5–0.6 m across (the pumpkin, 1.2 m now, is too big to
  dribble at a 1.4 m figure's feet; a real ball, 0.22 m, would vanish in
  the grass). It stays a rigid body: everything below goes through its
  physics, so anyone running or sliding into it takes it.
- **11 a side**: 10 field players and a goalie each, a **4-4-2**. The
  goalies stay as they are (`MobGoalie`) and are always NPCs. The
  skeletons' goalie keeps the goal ahead of the spawn, so the skeletons
  attack the goal behind it, the zombies the one ahead.
- **Dropped:** the trees (the kind and all its code), and everything the
  skeletons and zombies did round the player: copying (mimic, echo), the
  acts, the startle hop, the stomp and squash, the zombie's steal, and
  the old kick planner once task 3 replaces it.
- **Mummies** stay: they wander round the pitch but never onto it (the
  field's edge is a wall for them).
- **Positions** (Kick Off / Sensible Soccer, Buckland's *Simple Soccer*):
  each field player's home spot is its formation spot shifted by a share
  of the ball's offset from the centre (strong along the pitch, weaker
  across it), clamped to its role's band along the pitch (defence about
  0–45 %, midfield 25–75 %, attack 50–100 % of the way to the goal it
  attacks). The team moves up about 10 m with the ball and drops back
  without it. **One player per team chases the ball** (two at most when
  defending); the others go to their home spot or, with the ball, to a
  support spot. Every player can run forwards, sideways and backwards:
  its facing (heading, turned at a limited rate) and its velocity are
  separate (the rig's `RigState.Local` already plays sideways steps).
- **Dribbling:** touches plus a weak assist. Every 0.4–0.6 s the dribbler
  pushes the ball a little ahead and runs onto it; between touches a
  capped force pulls it toward a point in front of the feet, only while
  it is on the ground, close and in front. The cap is low, so a body or a
  slide meeting the ball takes it.
- **Kicks without stopping:** a pass or shot needs the ball within reach
  and within a 90° cone in front (±45°). Low kicks fast along or just
  over the ground (speed from the distance and the rolling resistance),
  lobs on a high arc (`PumpkinKicks.Launch`). A pass leads the receiver
  (where it will be). A lob when an opponent can reach the pass line
  before the ball, low otherwise.
- **Shooting:** within about 25 m of the goal, sample about 8 points
  across the mouth and test the line to each against opponents and the
  goalie; shoot at the most open one if enough is open, pass otherwise.
- **Randomness:** aim error (a random angle), ±10 % on the strength,
  jitter on the decisions' scores, a short reaction delay, and a few
  stats per player (accuracy, pace, aggression), so the teams differ.
- **The kick, the same for NPCs and the player:** holding the kick button
  charges it linearly from the weakest to the strongest kick in 1 s
  (tunable; held longer it stays strongest); releasing kicks. The arms
  show the charge, rising sideways like a snow angel, from hanging at the
  hips (weakest) to 45° above horizontal (strongest), on the rig's
  springs, so they overshoot a little at the release; then the leg swing
  plays (the foot meets the ball at the strike) and the arms drop. The
  player keeps running while charging; a release with the ball out of
  reach swings at nothing. NPCs charge too: a hard shot or a long ball
  gets a visible wind-up, a short pass almost none, so a strong shot can
  be seen coming and slid into.
- **The player's kick direction is the camera's** (option c): the launch
  angle is the camera's pitch plus an offset, clamped to about 0°–50°
  (both tunable: the third-person camera looks down at the player's back,
  so the offset makes looking level a low drive). Looking down kicks
  low, looking up lobs. Third person only.
- **Slide tackle, for NPCs and the player** (the player on the right mouse
  button, where the dash is): a burst along the ground, slowing over
  about 0.6 s, lying back with one leg out straight; then a getting-up
  time, so a missed slide costs. Hitting the ball knocks it away along
  the slide with a random spread; hitting a skeleton or zombie stuns it
  as Death's hit does (`MobAction.Stunned`). NPCs slide at an opposing
  dribbler 3–4 m ahead at a fitting angle, with some probability and a
  cooldown. Guard against stun chains.
- **The player** picks the team in a start menu, by clicking a skeleton's
  or a zombie's head. It plays that team's left central midfielder's
  spot (the team counts on it there, passes to it, leaves it its zone),
  free to go anywhere. It is a slot in the mob store driven by the input,
  so drawing, rig, collisions and the team's logic treat it like the
  others.
- **Death, the referee:** an NPC now, floating with the play, 15–25 m
  from the ball and out of the passing lines, facing the ball, swerving
  away from a ball flying at it. It never touches the ball or a player.
- **No** offside, fouls, cards, throw-ins or corners: the ghost fetches
  balls that leave the field (as now), and a goal means a kick-off
  (both teams back to their own halves, the ball on the centre spot, the
  team that conceded kicks off). Headers and volleys are left out; high
  balls bounce off bodies, as now.

## Tasks

### 1. Clearing up

- [x] Remove the tree kind (`MobKind.Tree`, its brain, settings, tuning,
  tests, mesh and asset references).
- [x] Remove the skeletons' and zombies' copying (mimic, echo), acts,
  startle, stomp and squash, and the zombie's steal, with their tests,
  settings and tuning entries. Keep the stun (Death's hit and fast balls
  still stun), the goalies, the collisions, the rig and the kick planner
  (task 3 replaces it).
- [x] One ball (`BallCount` 1, at the centre spot), 0.55 m across.
- [x] Mummies: a few (6) wander outside the pitch and never onto it.
- [x] Build, unit tests, a default-view screenshot.

### 2. Teams and positions (test first)

- [ ] A team brain per side (a few times a second): possession (whose
  player last touched the ball, with a short grace), attacking or
  defending, each field player's home spot (4-4-2 formation table in
  pitch fractions, the ball shift, the role bands, the push up and drop
  back), the chaser (the one that reaches the ball first, with
  hysteresis), support spots for the rest when attacking.
- [ ] The field players spawn at their formation spots (no more random
  teams of 1–4) and keep their role for good (the store holds it).
- [ ] Facing apart from velocity: the players run to their spots
  sideways and backwards, facing the ball; turning at a limited rate.
  Keep clear of team-mates (separation).
- [ ] The chaser plays the ball with the existing kick (at the goal it
  attacks, or the nearest team-mate ahead), until task 3.
- [ ] Kick-off after a goal and at the start.
- [ ] Tuning panel: a *Soccer* section with the formation shift, bands,
  speeds. Tests: home spot and bands, chaser choice and hysteresis,
  possession.

### 3. Dribbling, passing and shooting (test first)

- [ ] Dribbling: touches and the capped assist force on the ball
  (`Pumpkins`), possession kept only while the ball is close.
- [ ] Decisions (a pure static class): dribble on, pass (cone, lead,
  safe-line test, low or lob), shoot (goal-mouth sampling), with the
  randomness above. The old kick planner (`MobUtility`, `MobAction.Kick`)
  goes.
- [ ] The charge: the arms' snow-angel layer in `MobRig`, the strength by
  the charge, the leg swing timed to the strike.
- [ ] The goalie's clearance becomes a pass or a long ball upfield.
- [ ] Tests: pass choice (low vs lob, cone, lead), shot choice, the
  assist's cap. Screenshot. **The user plays it.**

### 4. Slide tackles (test first)

- [ ] `MobAction.Slide`: burst, slow down, pose (rig: lying back, one
  leg out), getting up. Hits on the ball and on bodies (stun).
- [ ] The NPCs' choice to slide; cooldown; no stun chains.
- [ ] Tests: hit tests, cooldown.

### 5. The player as a field player

- [ ] Start menu: a skeleton's and a zombie's head to click.
- [ ] The player's slot in the store, driven by the input; third person
  only; the camera behind the figure; no flying (a debug key may keep
  it).
- [ ] Controls: LMB held charges and released kicks (camera direction and
  pitch, offset, clamp); RMB slides.
- [ ] The team counts on the player at its spot. Spawn on its team's
  side, facing the goal it attacks.

### 6. Death, the referee

- [ ] Death's avatar driven by an NPC brain: follows the play at its
  distance, out of the lines, faces the ball, swerves from flying balls.

### 7. Wrap up

- [ ] `docs/spooky-mobs.md` and `docs/done.md` brought up to date; the
  smoke test's steps that no longer apply changed (the user runs it).

## Notes from earlier tasks

### Task 1: clearing up (2026-11-05)

- **Removed** (code gone, not parked; git has it): the tree (`MobKind.Tree`,
  `MobAction.Creep`, `MobBrain.Watched`, the `Watch*`/`Creep*` settings, its
  F7 page, `tests/TestRunner.MobTree.cs`, `assets/mobs/tree.obj` + `.import`,
  its entry in `tools/export_spooky_mobs.py`, `--mob-kind=tree`);
  `MobKinds.Count` is 3, every per-kind array has three entries
  (`FieldCounts` [11, 11, 6], `KindWeights` [1, 0, 0], `PlanWeights`
  [0.35, 0.3, 0.2], which now sum to 0.85). Copying the player
  (`MobAction.Mimic`, `scripts/PlayerEcho.cs`, `MobBrain.Echo`/`Approach`/
  `BeginMimic`, `MimicVelocity`, `MimicSpacing`, `EchoDelay`, the store's
  `Anticipation`, every `Mimic*`/`Echo*`/`AnticipationSeconds` setting,
  `PlayerController.MoveInput`). The acts (`scripts/MobActs.cs`, `MobAct`,
  the act weights and gaps, the rig's head bob, waddle and spin,
  `tests/TestRunner.MobActs.cs`). The stomp (`MobAction.Squashed`,
  `MobBrain.Stomped`/`Gone`, `SquashedSeconds`, `Shatter*`, `StompBounce`,
  `MobRig.Shatter`, `MobBody.Has`, `MobEventKind.Squashed`, the oof sound and
  `assets/sounds/skeleton_oof.wav`, `PlayerController.Fall`/`Bounce`,
  `PlayerJump.Launched`, `MobSenses.PlayerFall`, `MobSpawning.RespawnField`,
  `tests/TestRunner.MobStomp.cs`). The zombie's steal (`StealRadius`,
  `StealBallRadius`, `MobUtility.StealScore`/`Steals`). The kick at the
  player (`KickAtPlayer`, `KickPlayerPrecedence`, `Pumpkins.ChestHeight`).
  `MobSenses` lost the camera's view (`Camera`, `View`, `Eye`, `Look`, the
  half-view angles, `IsWatched`) and `Crouching`, `Speed`, `Heading`, `Echo`,
  `Time`: no brain read them any more (task 6 may want the view back).
- **What's left of the brain** (`MobBrain.Decide`): the player's hit stuns a
  skeleton or zombie (`Stunned`, knocked back; `StunFrom` for fast balls);
  then per kind: the goalies guard (`MobGoalie`), field players that strayed
  10 m out walk back (`ReturnToField`, `Return`), skeletons and zombies never
  hop; the mummy naps, wakes, hops at a jump within 6 m, bonks. Actions:
  `Walk`, `Turn`, `Wait`, `Startled`, `Dizzy`, `Nap`, `Woken`, `Stunned`,
  `Kick`, `Return`, `Guard`. At the end `MobUtility.Choose`: the goalies take
  the balls in their zone first, then the bands are a moving ball (3), a
  still ball within 10 m (2) and wandering (0, the wander table). Nobody
  copies or acts, so a field player with no ball wanders.
- **The kick planner** (for task 3 to replace): `MobUtility.Choose` (who goes
  for which ball, `Track`, `Aim`: the nearest team-mate 6–30 m from the ball,
  the zombie a random one, `KickPassRandom`, kept; else a punt 12 m on; a
  goalie toward the field centre), `MobBrain.BeginKick`/`Kick`/`KickStand`/
  `KickWaypoint`, `PumpkinKicks.Lead`/`LowAt`/`Launch`, and
  `Pumpkins.OnHappened` (the throw on `MobEventKind.Kicked`, now always to
  the ground at `MobEvent.Aim`). **The swing** is no act any more:
  `MobStore.SwingLeft`/`SwingLength` (`MobBrain.Swinging`, `SwingTime`; any
  `Begin` ends a swing), drawn by the rig's kick layer (`RigState.KickBlend`/
  `KickTime`/`KickLength`, `RigDrive.KickTime`/`KickLength`, `MobRig.KickSwing`,
  `MobRig.KickContactShare` 0.55). Task 3's snow-angel arms can be a layer the
  same way (`Pose` lays the shock and the kick on top of the springs).
  `RigDrive.Anticipation` (the rig's crouch before a jump) is kept but always
  0 from `Mobs`. `MobStore.ShockSeed` replaces `EchoDelay` (the same draw,
  so the shock looks as before).
- **The ball:** `PumpkinKicks.Radius` 0.275 m (0.55 m across; the one place it
  is set: `MeshScale` = `Radius` / 0.15, 1.83, and the collider, the stand
  gap, the foot's reach round it, the hit's reach and the bounce sound all
  follow it). `Pumpkins.BallCount` 1 (no override in `scenes/main.tscn`); the
  first ball lies on the field's centre (`OnFieldPlaced`), any more are
  scattered as before; a scored ball lies anew on the centre spot
  (`FreeSpot`, unless another ball lies within 15 m of it). Adapted: the
  ghost carries it `GhostFlight.CarryOffset` = 0.6 m + `Radius` in front (its
  near side where the big ball's was). Kept and noted: `KickHeight` 1.2 m
  (the foot's reach, not the ball's), the goalie's jump test (by the ball's
  bottom), the light (5 m, 1.5), the 9 × 9 m ground patch, `MobBodyReach`.
- **The ball lies at the player's feet at the start.** The player spawns on
  the field's middle, which is the centre spot, so the ball starts inside the
  player's capsule and the player's body shoves it (not seen in game; the
  user should look). Its light under the camera also costs **0.056 ms of
  grass** in the bench view: grass 0.550 ms, at the 0.55 ms budget, so
  `--bench` exits 1 most runs (0.494 ms with the ball moved off the spawn;
  `docs/perf/2026-11-05-mob-rig-shatter-gone/notes.md`). Task 5 moves the
  player to its team's side, which ends both; until then a smaller light for
  the smaller ball would help (the user's call; not changed here).
- **Mummies round the pitch:** `Mobs.MummyCount` 6 (an export like
  `SkeletonCount`). `MobSpawning.FillField` places them after the teams, so
  the teams' draws are unchanged, one by one in the band 5–25 m outside the
  field's edges (`MobSpawnSettings.FieldOutsideFrom`/`To`,
  `PlayingField.RandomPointAround`, uniform per area). `MobKinds.KeepsOffPitch`
  (the mummy) gives them walls in `MobMotion.Step`, near the player or far:
  the field widened by `MobMotion.PitchWall` (2 m), which they never step
  into, and, my addition so they stay round the pitch instead of drifting
  off over the minutes, the field widened by `PitchOuterWall` (40 m), which
  they never step out of (`MobMotion.WallCrossed`; a mob on the wrong side of
  a wall moves freely). A blocked step stays put and `MobBrain.HitWall` turns
  it away: a mummy bonks and gets dizzy as at a boulder (the funny one), then
  turns into the half-plane away from the wall, which never leads back into
  it (the widened field is convex). `ReturnToField` stays the skeletal kinds'.
  Tested first: *Mummy: round the pitch it never steps onto the field ...*
  (40 mummies, 15 minutes, near and far) and *... walking straight at the
  pitch it stops at its wall, bonks ...* failed before the walls, pass now.
- **Nobody respawns in the field** (`Respawn` returns 0 there): the counts
  change only by a refill (an F7 count or seed change).
- **Shader:** `shaders/mob_rig.gdshader` no longer reads `INSTANCE_CUSTOM`
  (the shatter's rigid pieces); the MultiMesh still has its custom data, left
  at 0 (`PackInstance` lost its `custom` argument). Bench (`--bench-steps=mobs`,
  twice before and after): mobs 0.102 / 0.101 → 0.101 / 0.102 ms, the default
  screenshot identical before and after.
- **F7:** the skeleton's and zombie's pages lost *Copycat*, *Acts*, *Stomp* and
  the zombie's steal; their body section is the radius only (*it never hops*;
  the startle rows did nothing for them); the mummy's bonk says it is also the
  pitch's wall; the Tree page is gone. Old saved keys of removed settings
  (and a `[Mobs.tree]` section) are ignored (tested). Seen in `--tune=skeleton`
  and `--tune=mummy` screenshots.
- **Tests:** 235 pass, 2 fail outside this task: *Gait ... natural cadence*
  (the walk speed doubled in e231f8b) and *Grass cut map ... folded quad*
  (untouched code). Removed with their features: the act, stomp, tree, echo,
  copycat, steal and view-cone tests. Changed for good reason: the field fill
  (now with the mummies' band, nobody respawns), the goalie fill (no
  replacement), the stun tests (waiting, not mirroring, before and after a
  hit), the utility bands (no copying band) and aim (a pass even when the
  player hit the ball last), the kick from behind (it faces a team-mate),
  the kind tests (three kinds, weights over their sum), the main-scene count
  (6 mummies), the ghost's two-ball fetch (sets `BallCount` 2). New: the band
  round the field, the walls, the ball on the centre spot at 0.55 m.
- **Smoke test:** no step touches the mobs; nothing changed there. The user
  may run `-- --only=movement,tuning` (the player's movement code lost the
  stomp's fall and bounce; the Mobs pages changed).
- **Docs:** `docs/spooky-mobs.md` (*Decisions*, *Behaviours*, *Rig and echo*;
  task notes left as written), `README.md` (controls, flags), `docs/todo.md`
  (tree and stomp items), `assets/mobs/LICENSE.md`. `docs/done.md` is task 7's.
- **For the next tasks:** the field players still spawn in random teams of
  1–4 (`FieldTeamMin`/`Max`), task 2 replaces that. The ball at the player's
  feet (above) holds until task 5. `MobUtility.Band` and `Overridable` are
  where a team brain would plug in or replace the choice.
