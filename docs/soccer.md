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

- [ ] Remove the tree kind (`MobKind.Tree`, its brain, settings, tuning,
  tests, mesh and asset references).
- [ ] Remove the skeletons' and zombies' copying (mimic, echo), acts,
  startle, stomp and squash, and the zombie's steal, with their tests,
  settings and tuning entries. Keep the stun (Death's hit and fast balls
  still stun), the goalies, the collisions, the rig and the kick planner
  (task 3 replaces it).
- [ ] One ball (`BallCount` 1, at the centre spot), 0.55 m across.
- [ ] Mummies: a few (6) wander outside the pitch and never onto it.
- [ ] Build, unit tests, a default-view screenshot.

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
