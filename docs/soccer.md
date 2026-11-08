# Soccer: skeletons against zombies

Plan of 2026-11-05. The skeletons and zombies stop being toys round the
player and play soccer: 11 against 11 on the 105 × 68 m pitch, with one
ball. The player plays as one of them (random team at launch, selectable
in Esc → Match); Death, the player until now, walks round the field. Not realistic, but fun: the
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

## How it works now

Written 2026-11-05 from the code, after the eight user revisions and the
polish plan's tasks 1–6 (`docs/soccer-polish.md`). Read this instead of the
history below; where the history says otherwise, this (and the code) wins.
Tunables are named by their `SoccerSettings` property and, where the panel
has them, their F7 section (all under **F7 → Soccer**, saved under
`[Mobs.soccer]`); the rest are constants or settings without a panel row.

### The match

- **Sides.** 11 skeletons (team 0) against 11 zombies (team 1): ten field
  players in a 4-4-2 and a goalie each. Team *t* is the kind keeping goal
  *t* (`MobGoalie.Keepers`): the skeletons keep the goal ahead of the spawn
  and attack the one behind. The 105 × 68 m pitch is level with a 5 m apron
  (`PitchSurface`), its grass 20–30 cm. One ball: the pumpkin, a rigid body
  1.2 m across (`PumpkinKicks.Radius` 0.6), bouncing back 0.75 of its speed,
  rolling against 0.12 g, never faster than 25 m/s (`Pumpkins`; a kick faster than that flies at its own speed until it lands). There is
  no clock, no halves, no offside, no fouls.
- **Kick-off.** At the start everyone stands on its kick-off spot
  (`SoccerFormation.KickOff`: the formation pressed into the own half, out
  of the centre circle; the kicking team's two forwards 3 m either side of
  the ball). The skeletons kick off (`SoccerMatch.FirstKickOff`) unless a human plays: then the human's team does (the game's first kick-off, `MobSpawning.Refill(..., firstKickOff)`), and its figure stands by the ball (`SoccerTeams.HumanKickOffSpot`, `SoccerMatch.HumanStart`; not in bench and screenshot runs) and the match waits for its kick; kick-offs after a goal keep the rule below. Once
  everyone is within `KickOffArrive` (2 m) of its spot, or after
  `KickOffTimeout` (6 s) (*Possession, kick-off and restarts*), only the
  kicking team's chaser (or the human, when it is that team's) goes for the
  ball; the other team stays out of the circle; the first touch starts play.
- **Goals** count only through the front of the mouth (`Goals.TryScore`).
  The ball keeps moving under physics and glows white (`Pumpkins.Score`)
  until the ghost picks it up. Fireworks go off with `goal.wav`; their GPU
  particles, audio players and the ball's glow shader are warmed at startup
  and reused to avoid first-goal stalls. The score card above the goal (a
  black panel per
  goal showing the goals of the team defending it, `Goals.ShowScore`)
  counts up. The ghost then flies the **same ball**, still glowing, to the
  centre spot (a `Centre` restart, `Pumpkins.RetrieveGoal`, `Ghosts`); the
  team that conceded is the kicking team, so everyone runs to its kick-off
  spot meanwhile (nobody is placed). **Play starts the moment the ghost
  sets the ball down** (`SoccerMatch.BallDropped`), whoever gets there
  first: no line-up, no waiting for the kicking team's touch.
- **Out of play** (`SoccerOutWatch`, `SoccerRestart`). A ball wholly over
  a line for `OutSeconds` 0.3 s is out (back in sooner: play on). The line
  it crossed first and the last toucher decide: over a touchline a
  **kick-in** for the other team, at the crossing; over a goal line a
  **corner** (the defenders touched it last, from the corner) or a **goal
  kick** (otherwise, 5.5 m out in front of the goal, taken by that goal's
  goalie). The taker of a kick-in or corner is the restarting team's field
  player nearest the spot. The ball **rolls on**; anyone may still kick,
  slide or head it, which moves it but counts as nobody's touch. Everyone
  takes up its place round the spot as if the ball lay there, the
  restarting team in possession (pushed up, the others dropped back);
  opponents keep `RestartDistance` (9.15 m), the taker's team-mates
  `SoccerRestart.MateDistance` (3 m), and anyone inside that ring hurries
  out first. NPCs don't chase an out ball.
- **The teleport.** After `RestartTeleportSeconds` (2 s, *Possession,
  kick-off and restarts*) out of play, the ball and its taker vanish in a
  puff of smoke (`Puff`, the 4 × 4 sheet `assets/puff/puff.png`, 0.8 s) with
  `poof.wav` and reappear with puffs and the reversed poof: the ball lying
  still on the spot, the taker 1.55 m behind it facing in, the human taker too
  (`Pumpkins.TeleportForRestart`). The taker only poofs when it could not walk back: if it gets behind the spot within `RestartWalkSeconds` (3 s, same page) at its running pace it keeps walking and only the ball poofs (`SoccerRestart.ArrivalOf`/`Arrival`, the one place that decides; the human always poofs, 0 s means always); a walker not there after that plus 1 s is poofed after all, and the kick waits for it as before. A stunned taker is waited for. A poof is three parts (`PoofTrail`, `Pumpkins.TeleportForRestart`/`FlyRestart`): a puff where the ball or taker was, which vanishes (the ball hidden and out of play, the taker undrawn, `SoccerRestart.Hidden`); a trail of small puffs every 0.05 s along an arc to the new place, 0.5 s (a hop) to 1 s (40 m or more); a puff and the thing appears there. The restart (`SoccerRestartState.Flying`) waits for the poof-ins: the ball is only set on its spot and `Delivered` then, and nobody kicks while it flies. A walker poofed after all flies the same way. `--poof-freeze=0.3` stops time that far into a poof for a screenshot. A ball
  knocked off its spot by someone else is teleported back after the delay
  again: a kick, slide or header (`MovedOutOfPlay`), and a body that knocks it more than `SpotSlack` 0.5 m off
  (`SoccerRestart.Knocked`; not for the human taker, who may kick it in from where it lies). Left where it went, the
  NPC taker waited behind the empty spot for good and nobody played on. A walking NPC taker goes round the spot
  (`TakerRing`, 1.1 m) rather than through the ball. Out of play nobody dribbles: a restart forgets the dribble
  (`SoccerMatch.ForgetDribble`) and the team brain drops any that turns up while it lasts. A new match
  (`Mobs.NewMatch`) refills the field and puts the ball on the centre spot at once, before the next physics step,
  so no restart of the old match can carry the ball off again. Only the taker's **inward** kick from the spot restarts play (an
  outward one is an air kick); after it the ball has a grace of
  `RestartGraceSeconds` 2 s in which it can't go out, ended early once it
  is wholly inside. An NPC taker passes (only a pass within 35° of inward)
  or kicks 18 m straight in; the goalie's goal kick is its clearance (a pass
  within 35° of inward, else a lob `ClearanceMeters` straight upfield).
- **The ghost** only returns scored balls now; out-of-play balls are
  teleported. It patrols an ellipse 6 m outside the field, flies its
  fetching arcs at 22 m/s (`GhostFlight.ArcSpeed`) and sets the ball on the
  centre spot. Its song is switched off (commented out in `Ghosts`).
- **Possession** (`SoccerPossession`, every physics step): the team of the
  last touch once it has stood `PossessionGrace` (0.5 s); nobody's after
  `LooseSeconds` (4 s) untouched or with a new ball. The dribbler's team,
  a goalie holding the ball and a restart's team have it at once.

### The team brain (`SoccerTeams`, every `ThinkSeconds` 0.2 s)

- **Home spots** (`SoccerFormation.Home`): each field player keeps its role
  for good (`MobStore.Role`, a `SoccerRole`). Its formation spot moves with
  the ball by `BallShiftAlong` 0.55 along the pitch and `BallShiftAcross`
  0.3 across (`WideShiftAcross` 0.15 for full-backs and wide mids), the
  team `PushUpMeters` 10 m up with the ball and `DropBackMeters` 5 m back
  without (*Home spots: the formation follows the ball*), kept in its
  line's band along the pitch (`DefenceFrom`/`To` 0–0.45, `MidfieldFrom`/`To`
  0.25–0.75, `AttackFrom`/`To` 0.5–1, *Role bands*) and `FieldMarginMeters`
  3 m inside the lines.
- **Moving** (`SoccerTeams.Move`, *Running to the spot*): a jog at
  `JogSpeed` 3.5 m/s facing the ball (stepping sideways and backwards, the
  rig plays the real velocity), a run at `RunSpeed` 7 m/s facing ahead when
  farther than `FarMeters` 8 m (or chasing, pressing, clearing room), slowing
  within `SlowMeters` 3 m, stopping within `StopMeters` 1 m and starting
  again beyond `StartMeters` 2 m; heading turns at `TurnRateDegrees`
  360 °/s; team-mates within `SeparationMeters` 2.5 m push off at
  `SeparationSpeed` 1.5 m/s. Each player's pace stat scales its speeds.
  No wall at the lines (task 13 of 2026-11-06): anyone can step out of the
  field; every spot is inside it, and one outside walks straight back.
- **The chaser**: per team the one that reaches the ball soonest
  (`SoccerPlay.Intercept`: a rolling ball where it can be met, a flying one
  where it lands), changed only for one sooner by both `ChaserShare` 20 %
  and `ChaserMeters` 2 m (*The chaser and the pressure*). A dribbler, a
  swinging kicker or a sliding chaser keeps the job. The human counts too:
  its team-mates leave a ball it is soonest to. None while the team's
  goalie clears the ball in its zone, and before a kick-off may be taken
  only the kicking team has one. The chaser runs to meet the ball
  (`MobAction.Chase`, `SoccerDribble.Chase`) and takes it into its dribble.
- **The presser**: defending in play (`Pressure` on), the next soonest
  within `PressureReach` 20 m closes to `PressureGap` 2 m off the ball on
  its own goal's side.
- **Support spots** (`SoccerSupport`, *Support spots: offering a pass with
  the ball*): while its team has the ball (in play, its goalie holding it,
  or its restart), each midfielder and forward that isn't the chaser,
  dribbler or human takes a spot up to `SupportReachMeters` 12 m from its
  home, `SupportMinMeters`–`SupportMaxMeters` (10–30 m) from the ball,
  `SupportSpacingMeters` 8 m from team-mates' spots, open by the passer's
  own test (a low pass there, or a lob, beats every opponent by
  `SupportMarginSeconds` 0.1 s), weighing `SupportAheadWeight` per 10 m
  ahead of the ball; forwards also look `SupportBehindMeters` 4 m behind
  the opponents' last defender. With none open, the least cut spot if it
  clearly beats home, else home. Defenders hold their shape. `SupportSpots`
  switches it off.
- **Room for the human** (`SoccerTeams.MakeRoom`, *Room for you*): team-mates
  keep `HumanRoomMates` 4 m from it and step out of the lane
  `HumanLaneMeters` 10 m ahead of its run, `HumanLaneHalfWidth` 2.5 m to
  each side; while it dribbles exactly one opponent always attacks it: the
  free one (not stunned, sliding or in the air) whose feet are nearest the
  ball, from any side, the current one keeping the job unless another is
  `ChaserMeters` 2 m nearer (`SoccerTeams.AttackerOf`); one down from a slide
  hands the job on at the next think. It runs at the ball (taking the dribble
  once its feet are nearer, *Losing it*) and may slide; nobody presses, and
  the other opponents keep `HumanRoomOpponents` 6 m.
- **Restart ring**: see *Out of play* above (`SoccerRestart.KeepAway`).

### Dribbling (`SoccerDribble`, *Dribbling*)

- **Taking the ball**: a player controls it when its centre is within
  `ControlReach` 1.9 m (times the size) of the feet, in its front half, its
  bottom at most `DribbleHeight` 0.4 m up and **done bouncing**
  (`SoccerDribble.Settled`: moving up or down slower than `SettleShare` 1 × √(g · 0.4) ≈ 2 m/s),
  no faster against it than `ControlSpeed` 10 m/s. Per team the human, else
  the player the ball came to (its last toucher: a catch or a received
  pass), else the chaser takes it; the nearer if both teams could. One
  dribbler at a time (`SoccerMatch.Dribbler`). A **fresh pass** (kicked to
  a receiver less than `SoccerPlay.PassGuardSeconds` 0.4 s ago) is no
  opponent's by its feet near it, only by its body in the way (its touch):
  a pressing opponent within 1.9 m of the kicker's feet used to take a
  slow pass the step after the kick, wherever it went. The steal by the
  feet (*Taken away by the feet*) only ever applies to a dribbled ball.
- **The spring** (`SoccerDribble.Assist`, applied in `Pumpkins`): pulls the
  ball toward `DribbleAhead` 1.35 m in front of the dribbler's feet along
  its run and damps it to the dribbler's velocity (`AssistStiffness` 80 /s², `AssistDamping` 17.9 /s,
  critically damped), the force capped at `AssistShare` 10 g, only on the
  ground (its bottom at most `DribbleHeight` above the feet) and within
  `AssistReach` 4 m (`SoccerDribble.Holds`); a ball beside or behind is pulled
  round to the front. The human's run is where it faces, so the ball stays
  in front of it, also while it charges. **In a jump** the spring pulls the
  ball to `AirDribbleAhead` 1.1 m (`SoccerDribble.Ahead`) with
  `AirAssistStiffness` 160 /s² (the damping scaled by √2, as damped): about
  0.25 m nearer, and still clear of the dribbler's own body (radius 0.45 m
  plus the ball's 0.6 m), so the ball never meets the body as it lands.
  **The ball jumps with it**: while the dribbler is in the air, `Pumpkins`
  sets the held ball's vertical velocity every physics step so that the
  step ends with its bottom at the feet's height (`SoccerDribble.LiftSpeed`:
  the gap over one step, plus the gravity the step adds). It is not a
  spring, so it holds with any stiffness (the user's `AssistStiffness` 300
  as the default 80) and a bump off a body is undone the next step. When
  the dribbler lands, the ball drops the last few centimetres from rest
  and its bounce is cut (the catch's trap, `TrapSeconds`), so it stays at
  the feet. A ball let go in the air (kicked, stolen, the dribbler
  stunned) flies on as it was.
- **Losing it**: beyond `LoseMeters` 4 m, in the air (its bottom more than
  `DribbleHeight` above the feet: a ball lifted with a jumping dribbler is
  not), someone else's kick,
  tackle or header, the opposing goalie's body touching it (it may catch), or
  the dribbler no longer dribbling (stunned, sliding). Then it can't
  take the ball again for `RegainSeconds` 0.8 s (*Kicks and decisions*). A
  jump keeps the dribble (the spring holds the ball and lifts it).
- **Taken away by the feet** (`SoccerDribble.Stealer`, every step): an
  opposing field player free to take the ball (chasing, playing or
  dribbling; not stunned, sliding, in the air or within its own
  `RegainSeconds`) whose feet are within `ControlReach` 1.9 m (times its
  size) of the ball's centre and nearer to it than the dribbler's feet
  takes the dribble at once; the nearest, if several; a tie keeps it.
  Distances go from the **real feet** (`SoccerDribble.FeetDistanceSquared`):
  across the ground, plus the height of the ball's bottom over the feet
  (a ball lying at the feet of a player on the ground adds none, so on the
  ground nothing changed; `Controls` measures the same way). A jumping
  dribbler's feet are up with the ball it lifts, so an opponent on the
  ground beside it is far from it: 1.5 m up, even one with its body against
  the ball is farther than the dribbler; a ball the jump left on the
  ground (out of the spring's reach) is any nearer opponent's. No
  body has to touch the ball, and an opponent's touch alone no longer takes
  it. A **team-mate never takes the dribble**: neither a field player nor
  the own goalie ends or steals it by touch or by standing nearer the ball
  (`SoccerDribble.Mates`), and the own goalie does not go to clear a ball its
  side dribbles (`MobGoalie.ChooseClearances`). The ball may bump off their
  bodies; the spring keeps pulling. Only a deliberate kick or header
  passes it on. The human steals from an NPC
  dribbler the same way. Counted in `SoccerMatch.Steals` (the match probe's
  `steals=`).
- **The NPC dribbler** runs at `DribbleSpeed` 5.5 m/s (times its pace;
  3 m/s faster per metre the ball lies beyond its spot, slower when it
  lags, never above the run), its run turning at `DribbleTurnDegrees`
  120 °/s toward the heading it chose, and decides every `DecideSeconds`
  0.25 s, the first time `ReactionSeconds` 0.3 s (± a third) after taking
  the ball.
- **Catching and the trap** (`Pumpkins.Catches`): a field player met by the
  ball in its front half, no faster against it than `ControlSpeed`, or met
  while jumping, isn't stunned. A standing catch traps the ball for
  `Pumpkins.TrapSeconds` 1.5 s: its rises off the ground (bottom under
  `TrapHeight` 0.3 m) are cut, so it settles at once and goes into the
  catcher's dribble (within a second of a catch at the chest). Any launch
  ends the trap.

### Kicks (`SoccerKick`, `SoccerPlay`, *Kicks and decisions*)

- **One kick for everyone.** `SoccerKick.Plan` sets kind (low or lob), aim
  and speed, with the kicker's random aim error (normal, σ
  `AimErrorDegrees` 4°, less for accurate players) and strength error
  (±`StrengthError` 10 %) (*Player differences*); none for the human. The
  **charge** winds up for strength × `ChargeSeconds` (0.5 s): the arms rise
  sideways like a snow angel (`MobRig`, a spring, so they overshoot). The
  **swing** (`SwingSeconds` 0.5 s) starts once the wind-up is done and the
  ball is within the control reach, low, and ball and target within
  ±`ConeDegrees` 45° of the facing (`SoccerPlay.MayKick`); the kicker turns
  to the target at 540 °/s and keeps running. A kick whose ball never comes
  right is given up 1.5 s after the wind-up.
- **Contact** at 55 % of the swing (`MobRig.KickContactShare`): a `Kicked`
  event goes to `Pumpkins.Happen`, which checks the ball again: within
  `KickReach` 2.8 m of the feet (more than the planning reach, so a ball a
  dribbler's turn swung out still meets the foot), its bottom at most
  `PumpkinKicks.KickHeight` 1.2 m up, ball and target in the ±45° cone.
- **Launch**: the velocity is set outright, no impulse. Low: straight at
  the aim, `LowKickDegrees` 3° up; lob: the arc that lands on the aim
  (flight `LobBaseSeconds` 0.5 s + `LobSecondsPerMetre` 0.06 s/m), scaled to
  the speed; the human's free kick: the camera's loft. Speeds run from
  `MinKickSpeed` 5 to `MaxKickSpeed` 30 m/s (NPC kicks and the tap's weakest kick). The human's charged kick runs from `QuickKickSpeed` 22 m/s (held just past the tap) to `MaxKickSpeed` at `ChargeSeconds` (`SoccerPlay.ChargedSpeed`, linear, task 12). Measured on the real ball (gravity, linear damp 0.05, unit test "the real ball's flight"): the full charge at its best loft (about 44°) lands 80 m away, about 3/4 of the 105 m field; the quick kick with the camera level (loft 20°) is still 1.75 m up at 25 m, at 20 m/s (a goalie catches nothing over `KeeperCatchMax` 16 m/s), and lands about 31 m out. Kicks above `Pumpkins.MaxSpeed` 25 m/s raise the ball's speed cap to 1.05 times their own until it lands.
- **Misses**: a contact that finds no ball (out of reach, too high, outside
  the cone, a restart kick outward) launches nothing and raises
  `Pumpkins.AirKicked`, a whoosh. The kicking foot (0.9 m ahead, 0.45 m
  round, times the size) stuns opponents it meets at the contact
  (`SoccerKick.Hits`); team-mates are spared.
- **NPC decisions** (`SoccerPlay.Decide`): a **shot** within `ShootRange`
  25 m of the goal attacked (*The chaser and the pressure*) when at least
  `ShootOpenShare` 25 % (less its aggression) of 8 points across the mouth
  have a line no opponent or goalie cuts, a low hard shot (`ShotStrength`
  0.9) at the most open one; else a chip over a goalie more than
  `ChipDepth` 4 m off its line, from 10 m or more. **Late aim**
  (`SoccerSettings.LateAim`, on): an NPC's low shot (not the human's, not a
  pass or a chip) re-picks its corner at the swing's contact
  (`SoccerKick.ContactNext`/`ReAim`, called from `SoccerDribble.Dribble` just
  before the contact step; `SoccerPlay.LateAim`): of 17 points across the
  mouth the one with the largest margin against the opponents and the goalie,
  the goalie taken where it will be after its 0.3 s reaction (position plus
  velocity times 0.3), keeping the first aim when it still beats everyone by
  0.4 s; the aim error of the plan is kept. Else a **pass** to a
  team-mate `PassMinMeters`–`PassMaxMeters` (6–40 m) away, led to where it
  will be (`SoccerPlay.Lead`), not marked within `MarkedMeters` 3 m, within
  110° of the run: low (arriving at `PassArriveSpeed` 4 m/s) when nobody
  can cut the line (`LineMargin`: opponents reach 1.2 m and react 0.35 s
  late) and nobody stands in its lane (`LaneClear`: no opponent in front
  of the ball within 1.2 m of its path while it is fresh, nor within
  `ControlReach` 1.9 m of it beyond, where it rolls no faster than
  `ControlSpeed` and their feet would take it), else a lob landing 2 m
  short if the landing is free; only team-mates are ever weighed; scored by the
  gain forward (`PassForwardWeight` × vision per 30 m), `PassLowBonus` for a
  low one, less `PassDistanceWeight` at the farthest. It passes when that
  beats **dribbling on** (`DribbleScore` 0.35 + aggression, less
  `PressurePenalty` 0.6 with an opponent within `PressureMeters` 3 m in
  front), all jittered by `ScoreJitter` 0.15; dribbling on picks the
  roomiest of 7 headings within ±60° of the goal.
- **The goalie** (`MobGoalie`, *Goalies*): guards a box 1–5 m out and 7 m
  to either side, standing 2 m out where a ball coming at the goal will
  cross (while the shot is more than `SwayFull` 2.5 s away it hesitates: it sways across the true spot by up to `SwayWidth` 1.2 m, a phase, rate and width drawn per shot from its own stream, fading smoothly to none by `SwaySettle` 1 s before the ball and never using more than `SwayShare` 0.4 of the running time it has to spare; `MobGoalie.SwayOffset`), jumping at one too high to block, and always trying, even at one it can't reach (a dive as near as it gets).
  Its jump is as high as puts its hands' top (`MobGoalie.MaxReach`) `ReachBelowBar` 1 m
  under the crossbar (`GoalLayout.Height`), so a precise shot under the bar scores. It **catches** a free
  ball in open play reaching its hands (`HandsReach` 0.8 m round its body
  and above its head) in its zone: always below `KeeperCatchSure` 8 m/s,
  less often up to `KeeperCatchMax` 16 m/s, never faster (one draw per
  approach). It **holds** the ball at its chest for `KeeperHoldSeconds`
  1.5 s, facing upfield, while its team has possession and moves up;
  nobody can kick, tackle, head or dribble a held ball, it can't go out or
  score, and a stunned goalie drops it. Then it always **punts**: a lob
  `ClearanceMeters` 45 m upfield, up to 15 m to either side, inside the
  field, through the normal wind-up and swing. A low ball lying in its zone
  it runs out and **clears** (`MobAction.Clear`): a led pass to a defender
  or midfielder when one is free, else the same long lob; its team's
  chaser holds off meanwhile. It takes **goal kicks** the same way. Goalies
  are 1.125 times a field player (`MobGoalie.Scale`), run at the kind's
  `KickRunSpeed` 9 m/s (F7 → Mobs → Skeleton/Zombie → Goalie), and nothing
  in a match stuns them (only Death's hit in `--spectator`).

### Headers and jumps (`SoccerHeader`, *Jumps and headers*)

- Any field player can jump: a parabola `JumpHeight` 1 m high (times its
  size, 0.9 s), then `JumpCooldownSeconds` 0.4 s; it is a layer on top of
  what it does, so it runs on. The human jumps on Space; an NPC jumps in
  open play when a ball in the air will be within its head's reach at the
  jump's top. A jumping player can't slide or take a job; a jumping
  dribbler keeps its ball, pulled nearer its feet and lifted with them
  (*The spring*), and can't be tackled. **Its ball** goes over a slide
  with it (`SoccerDribble.Hopped`: the dribbled ball of a jumping dribbler,
  its bottom risen at least half as high as the feet; a ball the jump left
  on the ground the slide still wins), and an opponent on the ground must
  get nearer to it than the dribbler's real feet (*Taken away by the
  feet*): low in the jump (just after take-off, just before landing) that
  takes its body against the ball, high in it none can. So a jump timed
  into a slide or a closing opponent keeps the ball, one jumped too late
  (or too early) loses it; the human's jump (1.5 m, 1.1 s, then 0.4 s
  cooldown) covers about two thirds of the time when jumped over and over.
  A kick meets the lifted ball only while it is low enough (unchanged: the
  human's up to `PumpkinKicks.KickHeight` 1.2 m, an NPC dribbler's up to
  `DribbleHeight`), so at the top of the human's jump a kick waits.
- A jumping head meets a ball in the air (its bottom at least 0.5 m up, its
  centre within `HeaderReach` 0.7 m plus its radius of a point 0.2 m below
  the top of the head) once a jump, and the header **cheats**: the ball
  goes on the lob's arc to its aim, whatever the contact. Within
  `HeaderShotMeters` 30 m of the goal attacked a random point across the
  middle 80 % of the mouth; else the freest team-mate (farthest from its
  nearest opponent) `HeaderPassMin`–`HeaderPassMax` (8–30 m) away, its
  receiver; else 20 m upfield; turned by up to ±`HeaderSpreadDegrees` 8°.
- **Receiving instead of heading** (`SoccerHeader.CanReceive`, `ReceiveShare`
  0.5): when an NPC would jump for a ball and that ball also comes down to
  chest height (`ChestShare` 0.75 of its height) within `ReceiveReachMeters`
  2 m of where it will be, no faster against it than `ControlSpeed`, it draws
  once (its own seeded `Rng`) and with `ReceiveShare` stays down instead
  (`ReceiveHoldSeconds` 1 s without a new draw for that ball): the catch
  traps the ball (*Catching and the trap*) and it goes into the dribble. A
  ball that stays above the chest can only be headed. The human decides by
  its own Space.

### Slides and stuns (`SoccerSlide`, *Slide tackles*)

- **A slide** is a straight burst at `SlideSpeed` 12 m/s (the human's
  `PlayerSlideSpeed` 24), slowing to nothing over `SlideSeconds` 0.6 s,
  lying back with one leg out, then `SlideGetUpSeconds` 0.65 s getting up.
  Cooldown `SlideCooldownSeconds` 4 s from the start (the human's
  `PlayerSlideCooldownSeconds` 0: it may slide again once up). The foot
  (0.85 m ahead, 0.4 m round, up to 0.65 m high) is swept against the ball
  and the bodies after the actual movement, so a blocked slide hits
  nothing far: the ball is knocked on along the slide at `SlideBallSpeed`
  12 m/s ±`SlideSpreadDegrees` 15°, once a slide; a body is stunned.
  Slides are not cut at the lines.
- **NPCs slide** once per think, with `SlideChance` 0.35, when they are
  their team's chaser (the human's attacker) or presser, an opposing dribbler is
  `SlideMinMeters`–`SlideMaxMeters` (3–4 m) ahead within
  `SlideConeDegrees` 55° of their facing, the ball reachable, the runner not
  pulling away; never in a kick-off, at a team-mate or on cooldown. The
  human's figure can be its team's chaser or presser but never slides by
  this choice, only on its RMB.
- **Stuns** (`MobBrain.StunFrom`): a slide, an opponent's kicking foot, or
  the ball at `Pumpkins.StunSpeed` 6 m/s or faster that isn't caught (from
  behind or the side, or faster than `ControlSpeed` against it; not the
  kicker's own ball for 0.5 s, not a pass at its receiver). A stunned
  player is knocked back and shakes for `StunSeconds` 2 s (F7 → Mobs →
  Skeleton/Zombie → Stun), drops its kick, and is immune for the stun and
  `SlideImmunitySeconds` 0.9 s after it, so stuns don't chain. Goalies and
  the human are never stunned.

### The human (`SoccerHuman`, `PlayerSoccer`, `SoccerGame`)

- **Its slot**: the left central midfielder (`SoccerRole.LeftCentreMid`) of
  a random team each launch (team 0 in automated runs; `--team=skeleton|zombie`);
  Esc → Match → *Your team* switches. The team counts on it like on any
  NPC. `--spectator` keeps the old free Death camera instead.
- **Controls**: WASD moves (camera-relative), the mouse aims (the figure
  turns to the camera's way at 360 °/s; third person only). **LMB tap**
  (released within `TapPassSeconds` 0.15 s) passes to the team-mate
  `SoccerPlay.ChoosePass` picks within ±`TapPassConeDegrees` 35° of where
  the camera looks, led, low or lob as the NPCs choose, its run added to a
  low pass; with nobody there (or the ball out of reach) it is the weakest
  kick that way (`MinKickSpeed` 5 m/s straight where the camera looks, no
  receiver): with an opponent in front, that ball is its to take. A mate
  whose lane an opponent stands in gets a lob instead, so a mate with a
  clear lane wins (`PassLowBonus`). **LMB held** charges (`ChargeSeconds`), **released** kicks
  where the camera looks at the charge's speed plus the human's run along
  it, lofted at the camera's pitch + `LoftAboveViewDegrees` 20° (F7 → Soccer → Kicks and decisions), clamped to 0–50°
  (`PlayerSoccer.SoccerProcess`): look down for a low drive, up for a lob.
  The swing starts at the release; a ball out of reach is an air kick.
  **RMB** slides (along the move input, else the facing), **Space** jumps
  and heads, **B** the ball debug view, **Esc** the kids' menu (a team head there restarts the game with the human on that team and closes the menu: score 0 : 0, a kick-off, `Mobs.NewMatch`; its cogwheel opens the full menu, where Match → Play for restarts the game the same way, the menu staying open).
- **Its rules**: runs `PlayerSpeedFactor` 1.5 times an NPC of its stats
  (*Running to the spot*); never stunned; no random aim or strength error;
  no wall at the lines (only a kick-off holds it in its half, out of the
  circle, and not while the ghost carries the ball); may kick and slide out
  of play (moving the ball, restarting nothing); its restarts teleport it
  behind the spot like an NPC taker, and it kicks in when it likes; it
  is never driven by the brain. In a kick-off it may kick only once the
  kick-off may be taken and its team takes it.

### Sounds

`PumpkinAudio`: a kick (`ball_kick_01`/`_02` mixed), ground bounces (one
of eight `ball_hit_NN`, by impact speed), a stun by the ball and a post or
bar hit (`hit_by_ball_NN`), a goal (`goal.wav`, with the fireworks' bangs),
an air kick (one of eight `kick_air_NN` whooshes, `AirKickVolumeDb`), the
restart puffs (`poof.wav`, `poof_reversed.wav`). `MobAudio`: footsteps, the
stun's rattle (a zombie growls), a slide tackle's start (`slide.wav`,
`SlideVolumeDb`). The ghost is silent; there are no crowd sounds.

### The ball debug view (B, `--ball-debug`, `PumpkinsDebugView`)

Semi-transparent and unshaded, every frame, as the zone the ball's surface
must touch: the players' physical capsules near the ball (cyan), the ball's
collider (white), the kick's reach sector (orange, `KickReach`, ±45°, up to
the kick height) and the take/catch sector (green, `ControlReach`, the
front half, up to the dribble height) for the human, dribbler, kickers and
chasers, jumping heads (magenta), sliding and kicking feet at contact
(red), the goalies' hands (pale blue), the dribble's spring (a yellow line).
Players within 30 m of the ball, the human always. Every launch shows for
3 s as an arrow, its gravity-only flight, the aim and a label (speed, angle
up); a kick that met nothing a red cross with the reason.

### Where the code lives

| File | What |
| --- | --- |
| `scripts/SoccerFormation.cs` | `SoccerSettings` (every tunable), roles, the 4-4-2 table, home and kick-off spots |
| `scripts/SoccerTeams.cs` | `SoccerMatch` (phase, possession, chasers, dribbler, keeper, score), `SoccerPossession`, the team brain (`Step`, `Think`, `Move`, `MakeRoom`) |
| `scripts/SoccerSupport.cs` | Support spots with the ball |
| `scripts/SoccerDribble.cs` | Taking and losing the ball, the spring, the chaser's and dribbler's steps, `Gather` |
| `scripts/SoccerPlay.cs` | Pure decisions and ball maths: shot, pass, dribble heading, clearance, lead, line margin, intercept; `SoccerStats` |
| `scripts/SoccerKick.cs` | Plan, charge, swing, contact event, the kicking foot's stun, launch velocity |
| `scripts/SoccerHeader.cs`, `SoccerSlide.cs` | Jumps and headers; slide tackles |
| `scripts/SoccerRestart.cs` | Out-of-play watch, restart awards and takers, the restart ring, the NPC taker |
| `scripts/SoccerHuman.cs`, `PlayerSoccer.cs`, `SoccerGame.cs` | The human's slot, input, tap and charged kicks; its camera and input; team choice |
| `scripts/SoccerPassCount.cs` | Completed-pass count (diagnostics) |
| `scripts/MobGoalie.cs` | Guarding, clearances, catch, hold and punt |
| `scripts/Pumpkins.cs`, `PumpkinsSoccer.cs` | The ball's physics, contacts, catches and trap, kick/tackle/header launches, goals, out of play, the teleport, the goalie's hands, the ghost's drop |
| `scripts/PumpkinsDebugView.cs` | The ball debug view |
| `scripts/Ghosts.cs`, `GhostFlight.cs` | The ghost's patrol and the scored ball's return |
| `scripts/Puff.cs`, `PumpkinAudio.cs`, `MobAudio.cs` | Smoke puffs; ball and player sounds |
| `scripts/DeathWalker.cs` | Death walking an ellipse round the pitch (twice the size, no collisions) |
| `scripts/Goals.cs`, `PitchSurface.cs`, `PitchMarkings` | Goals, score cards and fireworks; the level pitch; its lines |
| `scripts/MobBrain.cs`, `MobMotion.cs`, `MobRig.cs` | The per-mob step (stuns, the human, takers, goalies), movement and walls, the rig's charge, kick, slide and jump layers |
| `tests/TestRunner.Soccer*.cs`, `tests/soccer_match.tscn` | Unit and scene tests (`-- --test-filter=Soccer`); the match probe (`--soccer-match=SECONDS`, `--mob-seed`, `--soccer-support=off`, `--soccer-report`) |

## Decisions (agreed with the user, 2026-11-05)

The plan as agreed; several points were revised later (*How it works now*
above is the current state).

- **One ball**, the pumpkin at its old 1.2 m (the user found 0.55 m too
  small, 2026-11-05; 0.5–0.6 m was planned, for dribbling at a 1.4 m
  figure's feet). It stays a rigid body: everything below goes through its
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
  slide meeting the ball takes it. Replaced by a strong spring holding the
  ball in front of the one dribbler, NPC or human (user revision 4 below).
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
- **The player** joins a random team at launch and can change it in
  Esc → Match → Your team (revised by the user, 2026-11-05). It plays that team's left central midfielder's
  spot (the team counts on it there, passes to it, leaves it its zone),
  free to go anywhere. It is a slot in the mob store driven by the input,
  so drawing, rig, collisions and the team's logic treat it like the
  others.
- **Death** is a grounded NPC walking round the outside of the pitch, like
  the ghost's perimeter patrol. It never collides with players or the ball
  (replaces the floating referee plan at the user's request).
- **Restarts** (user revision, 2026-11-05): last touch awards kick-ins instead
  of throw-ins; defending touches over the goal line give corners, attacking
  touches goal kicks. The taker waits behind the ball (outside for kick-ins
  and corners); the ghost places the same ball in front, and only the taker
  can kick it inward. Revised again (2026-11-05, see the notes at the end):
  the ball rolls on out of play and the taker collects it when sooner than
  the ghost. Goals only count through the front. The scored ball
  stays visible while the ghost carries it to centre for a conceding-team
  kick-off. Both teams return to their own halves. No offside, fouls or cards.
- **Pitch**: level field and 5 m apron, blending into the meadow over 8 m;
  grass inside the lines grows 20–30 cm. Ghost singing is commented out.

## Tasks

### 1. Clearing up

- [x] Remove the tree kind (`MobKind.Tree`, its brain, settings, tuning,
  tests, mesh and asset references).
- [x] Remove the skeletons' and zombies' copying (mimic, echo), acts,
  startle, stomp and squash, and the zombie's steal, with their tests,
  settings and tuning entries. Keep the stun (Death's hit and fast balls
  still stun), the goalies, the collisions, the rig and the kick planner
  (task 3 replaces it).
- [x] One ball (`BallCount` 1, at the centre spot), 0.55 m across (back to
  1.2 m in task 2, the user's call).
- [x] Mummies: a few (6) wander outside the pitch and never onto it.
- [x] Build, unit tests, a default-view screenshot.

### 2. Teams and positions (test first)

- [x] A team brain per side (a few times a second): possession (whose
  player last touched the ball, with a short grace), attacking or
  defending, each field player's home spot (4-4-2 formation table in
  pitch fractions, the ball shift, the role bands, the push up and drop
  back), the chaser (the one that reaches the ball first, with
  hysteresis), support spots for the rest when attacking.
- [x] The field players spawn at their formation spots (no more random
  teams of 1–4) and keep their role for good (the store holds it).
- [x] Facing apart from velocity: the players run to their spots
  sideways and backwards, facing the ball; turning at a limited rate.
  Keep clear of team-mates (separation).
- [x] The chaser plays the ball with the existing kick (at the goal it
  attacks, or the nearest team-mate ahead), until task 3.
- [x] Kick-off after a goal and at the start.
- [x] Tuning panel: a *Soccer* section with the formation shift, bands,
  speeds. Tests: home spot and bands, chaser choice and hysteresis,
  possession.

### 3. Dribbling, passing and shooting (test first)

- [x] Dribbling: touches and the capped assist force on the ball
  (`Pumpkins`), possession kept only while the ball is close.
- [x] Decisions (a pure static class): dribble on, pass (cone, lead,
  safe-line test, low or lob), shoot (goal-mouth sampling), with the
  randomness above. The old kick planner (`MobUtility`, `MobAction.Kick`)
  goes.
- [x] The charge: the arms' snow-angel layer in `MobRig`, the strength by
  the charge, the leg swing timed to the strike.
- [x] The goalie's clearance becomes a pass or a long ball upfield.
- [x] Tests: pass choice (low vs lob, cone, lead), shot choice, the
  assist's cap. Screenshot. **The user plays it.**

### 4. Slide tackles (test first)

- [x] `MobAction.Slide`: burst, slow down, pose (rig: lying back, one
  leg out), getting up. Hits on the ball and on bodies (stun).
- [x] The NPCs' choice to slide; cooldown; no stun chains.
- [x] Tests: hit tests, cooldown.

### 5. The player as a field player

- [x] Random team at launch; team selector in the Match menu (user revision).
- [x] The player's slot in the store, driven by the input; third person
  only; the camera behind the figure; no flying (a debug key may keep
  it).
- [x] Controls: LMB held charges and released kicks (camera direction and
  pitch, offset, clamp); RMB slides.
- [x] The team counts on the player at its spot. Spawn on its team's
  side, facing the goal it attacks.

### 6. Death, the referee

- [x] Death walks a ground-following loop outside the field, with its robe
  on the ground, no flight or collisions (user revision).

### 7. Wrap up

- [x] `docs/spooky-mobs.md` and `docs/done.md` brought up to date, and the
  overview *How it works now* at the top of this file (soccer polish task 7,
  2026-11-05).
- [x] The smoke test's steps that no longer apply changed (the user runs
  it, not yet run): soccer polish task 8 (`docs/soccer-polish.md`).

## History: notes from the tasks and the user's revisions

Written as each task or revision was done and left as written: they
describe the code at that time, and later notes often replace earlier ones
(the touches gave way to the spring, the taker's carry and the ghost's
fetch to the teleport, …). For the current state read *How it works now*
at the top; for the polish tasks after revision 8, `docs/soccer-polish.md`.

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
- **The ball:** `PumpkinKicks.Radius` 0.275 m (0.55 m across; back to 0.6 m,
  1.2 m across, in task 2: the user found it too small; the one place it
  is set: `MeshScale` = `Radius` / 0.15, 1.83 (4 again), and the collider, the stand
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
  (the mummy) gives them a rule in the brain (task 13 of 2026-11-06
  replaced the walls that were here: no invisible walls): within
  `MobBrain.PitchAvoid` (2 m) of the field, or on it, a mummy walks away
  (`MobAction.Return`) until 2 m farther out; beyond `PitchRange` (40 m) it
  walks back until 5 m inside that (`MobBrain.KeepOffPitch`). Nothing blocks
  a step, so a mummy can be carried across the line and walks off again.
  Tests: *Mummy: round the pitch it keeps to its band ...*.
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

### Task 2: teams and positions (2026-11-05)

- **Where it lives.** `scripts/SoccerFormation.cs`: `SoccerRole` (the 4-4-2
  slots, index = `MobStore.Role`; the player's slot for task 5 is
  `SoccerRole.LeftCentreMid`, 5), `SoccerLine`, `SoccerStance`,
  `SoccerSettings` (every tunable), `SoccerFormation` (the one formation
  table `Spots` in the team's own frame: x along from 0 own goal line to 1
  the goal attacked, y across from 0 left to 1 right facing it;
  `ToWorld`/`ToTeam` mirror it per team; `Home`, `KickOff`).
  `scripts/SoccerTeams.cs`: `SoccerPossession` (struct, updated every step),
  `SoccerMatch` (phase, kicking team, chasers and pressers by mob id, the
  ball last seen; one per store, `MobStore.Soccer`, reset by `Clear`), and
  `SoccerTeams` (the team brain: `Step`, `ChooseChaser`, `Aim`, `Move`,
  `KickOffSpot`, `TeamOf`/`Defends`/`Attacks`, `GoalAt`).
- **Sides** come from `MobGoalie.Keepers`: team t is the kind keeping goal
  t, defends goal t and attacks the other (`SoccerTeams.TeamOf`, `Attacks`).
  Skeletons are team 0 (attack goal 1), zombies team 1. Nothing else
  stores the sides.
- **The store:** `Role` (−1: none; goalies, mummies), `Spot` (world XZ, so
  the floating origin needn't shift it), `Soccer`. New action
  `MobAction.Play` (going to the spot; `Left` 1 while settled in the dead
  zone). `MobBrain.Decide` runs `Play` via `SoccerTeams.Move`, sends a
  roled player whose action ended back to `Play` (`BeginPlay`), and after
  `MobUtility.Choose` calls `SoccerTeams.Step`. `MobUtility` now skips
  roled players entirely (it still runs the goalies and any mob without a
  role); its `Track` was split into `Aim` and a public `Follow` (lead,
  ready, give-up), which the team brain uses with its own aim.
- **Step order (every step, fixed-step safe):** possession update; kick-off
  ends at the first touch of the new ball (`LastHitter` set, any state;
  the ball that scored is told apart by its id, `ScoredBall`); every
  `ThinkSeconds` (0.2 s) `Think`: spots (kick-off spots in the kick-off,
  home spots in play) and per team the chaser (time to the ball's `Lead`,
  or to where a flying ball lands, at `KickRunSpeed`; hysteresis: a new one
  must be sooner by both 20 % and 2 m; one swinging at the ball keeps it;
  none while its own goalie kicks the ball in its zone) and, defending, the
  presser (the next sooner one within 20 m, to a spot 2 m off the ball on
  the own goal's side); then the kick-off readiness (everyone within 2 m of
  its spot, or 6 s); then each roled player is set to its job: the chaser
  `Kick` on a ball on the ground (`SoccerTeams.Aim`, `MobUtility.Follow`),
  everyone else `Play`; a chaser of a flying ball runs to where it lands.
- **Possession:** the team of the last touch (`KickablePumpkin.LastHitter`,
  or the same hitter sending the ball flying again) once that touch has
  stood 0.5 s; the player's hit (Death) makes it nobody's the same way; no
  touch for 4 s, or a new ball (after a goal): nobody's.
- **Kick-off:** at the start (skeletons, `SoccerMatch.FirstKickOff`) and
  after a goal: `Pumpkins.Score` calls `Mobs.GoalScored`, which tells the
  match the goal (`SoccerTeams.GoalAt`); the team defending it kicks off.
  Kick-off spots: the formation along ×0.72 toward the own goal, pushed out
  to 10.15 m from the centre spot, except the kicking team's forwards, 3 m
  to either side of the ball and 0.5 m behind the halfway line. Nobody
  chases until it is ready; then only the kicking team's chaser (one of its
  forwards); the other team holds its kick-off spots (out of the circle)
  until the touch. Players run back (no teleport).
- **Spawn:** `MobSpawning.FillField` puts each team's field players at their
  kick-off spots for the first kick-off, roles 0–9 in order (an 11th or later
  field player of a kind gets role `n % 10`, 2 m behind the first), facing
  the goal attacked. The random teams of 1–4 (`FieldTeamMin`/`Max`/
  `Spacing`, `MaxFieldTeams`) are gone. So a seed change only moves the
  mummies now (the test checks a mummy).
- **Moving:** jog 3.5 m/s, run 7 m/s beyond 8 m (then it faces where it
  runs; nearer it faces the ball and steps sideways or backwards; heading at
  360 °/s), slowing within 3 m (to no less than a quarter), stopping within
  1 m, starting again beyond 2 m. Team-mates within 2.5 m push off at up to
  1.5 m/s. The rig plays the real velocity in its own frame; a test checks a
  sideways and a backward step come out as such (`RigState.Local`).
- **Inside the field** (the user's addition, its wall removed in task 13 of
  2026-11-06: no invisible walls): nobody's step is cut at the lines any
  more; the spots are inside, and one outside (knocked out by a stun, or a
  chaser that lost the chase) walks straight back to its spot without the
  separation push. Home spots keep 3 m inside, a presser's spot 1 m. `ReturnToField`
  (10 m out) stays as the safety net. A chaser running onto a ball outside
  the field is still a `Kick`, not limited.
- **The kick (until task 3):** `SoccerTeams.Aim`: at the goal attacked within
  30 m of its line's middle (2 m behind the line, so the arc crosses it low),
  else the nearest team-mate at least 2 m nearer that goal and 6–30 m from
  the ball (`KickPassShort` in front of it, `KickAimMob` set, so the ball
  doesn't stun it), else a punt `KickPuntMeters` toward that goal, 2 m
  inside the lines. No randomness. The zombie's `KickPassRandom` now only
  matters for mobs without a role (none in the field).
- **Ball size back to 1.2 m** (the user's call): `PumpkinKicks.Radius` 0.6,
  `MeshScale` 4; the ball test expects 1.2 m. The ghost's `CarryOffset`
  (0.6 m + radius = 1.2 m) is what it was before task 1. The light and
  `KickHeight` were set for this size anyway.
- **Tunables** (F7 → Soccer, saved under `[Mobs.soccer]`; defaults in
  `SoccerSettings`): ball shift along 0.55, across 0.3, wide 0.15; push up
  10 m, drop back 5 m; inside the lines 3 m; bands defence 0–0.45, midfield
  0.25–0.75, attack 0.5–1; jog 3.5, run 7, far 8 m, slow 3 m, stop 1 m,
  start 2 m, turn 360 °/s, separation 2.5 m at 1.5 m/s; chaser hysteresis
  20 % and 2 m; pressure on, within 20 m, 2 m off; shoot within 30 m;
  possession grace 0.5 s, loose after 4 s; kick-off within 2 m or after
  6 s; think every 0.2 s. Not tunable (constants): the formation table, the
  kick-off spots (`KickOffShare` 0.72, circle margin 1 m, forwards 3 m).
- **Debug flags added:** `--fly=HEIGHT` (start flying that high) and
  `--screenshot-delay=SECONDS`. `--fly=75 --pitch=-89` shows the whole pitch
  from above (the bottom goal area just off the bottom edge).
- **Tests** (`tests/TestRunner.Soccer.cs`, 11 new, all pass): sides from the
  keeper table, home spots (formation, shift, push, bands, margin, mirror),
  kick-off spots, chaser choice and hysteresis (no flicker between two
  runners side by side), possession and grace, the spawn at kick-off spots,
  one chaser per team in play (the rest settle facing the ball), the kick-off
  after a goal (line-up, readiness, only the kicking team chases, the other
  stays out of the circle, the touch starts play; the timeout), staying
  inside (non-chasers never step out, one outside walks in, the chaser
  leaves), the dead zone and separation, the aim, the rig's sideways and
  backward steps. Changed: the main scene's seed test (a mummy moves, the
  teams don't), the ball size test. 247 pass, 2 known failures (*Gait
  cadence*, *Grass cut map folded quad*); *Trampled canopy* failed once in
  three runs and passed twice (flaky, untouched code).
- **Screenshots** (`docs/visual/2026-11-05-soccer-teams/`, PNGs local only):
  `default.png` (first person on the centre spot: the 1.2 m ball and a
  skeleton forward right in front, as expected until task 5 moves the
  player), `kickoff-top.png` (1 s in, from 75 m: both teams in their
  kick-off 4-4-2 in their halves, the skeletons' two forwards at the ball),
  `play-top.png` (12 s in: the ball near the zombies' goal, the skeletons
  pushed up, the zombies dropped back), `tuning-soccer.png` (the new page).
- **For task 3:** replace `SoccerTeams.Aim` and the chaser's `Kick` (in
  `Step`'s job loop) with dribbling, passing and shooting; possession can
  then come from the dribbler rather than the last kick. Support spots for
  the non-chasers when attacking are not done (home spots only, as the
  brief allowed): `Think` is where they would go. The goalie's clearance
  is still `MobUtility.Centre`. The ball is 1.2 m again, so the plan's
  dribbling at the feet of a 1.4 m figure needs its distances set for that.
- **Not checked, for the user in game:** the motion (jogging, side and back
  steps, turning to the ball, the chaser handover, pressing, the kick-off
  run back and the restart after a goal), and how a match flows. Not
  smoke-tested; the user could run `-- --only=tuning` (the Mobs tab has a
  new page). No perf bench (no shader or grass change); the team brain is
  a few O(n²) loops over 20 players a step, not measured.


### Task 3: dribbling, passing and shooting (2026-11-05)

- Resumed the interrupted, uncommitted task 3 with the user's approval. Its
  `SoccerPlay`, `SoccerKick`, `SoccerDribble`, settings and store were present
  but not wired up; the checkout did not compile. Integrated those with the
  brain, rig, physical ball and goalies. Removed `MobUtility`, `MobAction.Kick`
  and its obsolete per-kind planner settings; goalie speed remains per kind.
- `SoccerPlay` holds pure pass/shot/dribble decisions, receiver leads,
  interception, line safety and kick strength. `SoccerKick` charges and swings
  on the run. Both ball and target must fit the 90-degree cone at contact.
  `SoccerDribble` owns touches, control/loss and the mass-scaled capped force.
  `Pumpkins` applies the force in physics; contacts carry toucher/count data.
  Field players have physical ball bodies throughout the pitch, including
  those farther than the viewer's near radius. The ball remains 1.2 m across.
- `MobRig` has a damped charge spring: arms rise sideways to 45 degrees above
  horizontal and drop at contact. A stun cancels the planned kick. Goalies
  charge a led pass to a defender/midfielder or a long lob upfield.
- Added F7 Soccer sections for dribbling, kicks/decisions and player
  differences; removed the obsolete kick-planner controls from each kind.
- Verification: build clean; 17 focused soccer tests and 2 mob-tuning tests
  pass. Full suite before the last settings cleanup: 240 pass, 4 fail;
  the two soccer failures were corrected and pass in the focused run.
  Remaining known failures: gait cadence and grass-cut folded quad.
  Headless editor refreshed new script imports but crashed at shutdown after
  reaching editor-ready; subsequent game/tests ran normally.
- Real physics match (`tests/soccer_match.tscn`, `--fixed-fps 60`,
  `-- --soccer-match=75 --windowed --background --no-focus-pause --fly=60
  --pitch=-89`): **75 seconds, 0 goals, 8 passes (all lobs), 44 team-to-team
  possession changes**. Passes count accepted physical kicks with a named
  receiver, not completed receptions. Possession changes omit loose intervals
  and first possession. Play stayed active, but this run did not demonstrate
  scoring or a balanced low/lob mix; the user should judge that in play.
- Screenshots: `docs/visual/2026-11-05-soccer-play/default.png`,
  `match-top.png`, `tuning-soccer.png` (local PNGs). Default still looks from
  Death's centre-spot spawn and can be occluded by the large ball/forward;
  task 5 moves the player. No grass/shader changes, so no perf bench.
  No input smoke test; the user judges motion. The user explicitly requested
  task 4 next, overriding the original pause to play after task 3.
- Match diagnostics are reusable: `--soccer-match=SECONDS` with
  `tests/soccer_match.tscn`; optional `--soccer-match-shot=/absolute/file.png`.
  `--test-filter=TEXT` runs matching test names/files through the unit runner.

### Task 4: slide tackles (2026-11-05)

- `SoccerSlide.Begin` is the shared entry point for a grounded skeleton or
  zombie (task 5 can call it from RMB). The burst keeps its starting direction,
  starts at 12 m/s and slows linearly over 0.6 s (3.6 m total); it then spends
  0.65 s getting up. Formation/chase jobs cannot interrupt either phase.
  Cooldown is 4 s from the start, at least as long as burst plus recovery.
- `MobAction.Slide` keeps elapsed time in `Left`. `SlideCooldown`,
  `SlideImmune` and `SlideBall` have their own store arrays, initialized and
  copied during compaction. Time stop freezes them. `MobRig` lowers the hips,
  leans the torso back 68 degrees, extends the right leg and braces the other
  limbs; gait and step sounds are suppressed. The pose eases upright during
  recovery. Sliding rigs animate even outside the usual rig radius, and their
  collision capsule lowers with the pose.
- `MobMotion` keeps the previous positions and resolves swept contacts after
  actual movement, so a blocked intended burst does not hit distant targets.
  The foot sweeps against the low ball, hips/foot against moving bodies.
  `TackledBall` carries the sweep and a 12 m/s knock with +/-15-degree spread;
  `Pumpkins` validates physical reach and applies the velocity. One hit per
  slide/ball. Body contact calls `MobBrain.StunFrom`, cancels a charged kick
  and knocks the victim back. Mummies, goalies and airborne targets are spared.
- NPCs attempt tackles once per team think, with probability 0.35: a chaser or
  presser facing an opposing dribbler 3–4 m ahead, within 55 degrees, with a
  reachable ball. No tackles during kick-off, at a teammate, or on cooldown.
  A sliding chaser keeps its job through recovery; slide movement is not cut
  at the field boundary (it was, until task 13 of 2026-11-06).
- NPC tackle/ball hits cannot restart an existing stun. Immunity lasts
  throughout it and for 0.9 s after recovery, preventing stun chains. Death's
  explicit attack retains its earlier ability to restart a stun.
- F7 -> Mobs -> Soccer -> Slide tackles exposes speed, durations, cooldown,
  immunity, ball speed/spread, NPC distances, angle and probability.
- Tests written first: the initial seven all failed with stub implementations;
  after implementation they passed. Added coverage for actual blocked travel,
  protected bodies, immunity expiry and touchline behavior (10 tackle tests).
  Final build: clean, no warnings. Full suite: **252 pass, 2 known failures**
  (gait cadence, grass-cut folded quad); all soccer/tackle tests pass.
- Final real physics match, fixed 60 FPS, 75 s, default NPC choices:
  **0 goals, 8 accepted passes (all lobs), 37 possession changes,
  4 slide attempts, 4 physical ball knockaways, 2 body stuns**. The probe
  counts accepted passes with a receiver, not completed receptions. Matches
  stayed active; this run still did not demonstrate scoring or a low/lob
  balance. Earlier 75 s task-4 run: the same counts.
- Headless editor import reached ready and generated the new script UIDs,
  then segfaulted at shutdown as in task 3. Tests/game launches completed.
  A few diagnostic exits printed ObjectDB/resource cleanup warnings; no
  gameplay exception or shader compilation error occurred.
- Local screenshots: `docs/visual/2026-11-05-soccer-slide/slide-pose.png`,
  `tuning-slide.png`, `match-top.png`. The fixture in `tests/soccer_match.tscn`
  accepts `--slide-demo` (starts one field player's slide at 3.8 s) and
  `--slide-tuning` (isolates that tuning section); normal play never uses them.
- No shader/grass change, so no perf bench. No input smoke test or recording;
  the user judges motion in play. **RMB still dashes as Death: wiring the
  player into the field-player store and changing its controls is task 5.**
  This was the state at the task-4 handoff; the user revision below replaces it.
  Existing unrelated moon import, Death texture
  and `.claude/` changes were left alone.


### User revision: pitch, restarts, human team and walking Death (2026-11-05)

- Implemented the user's eight changes: level pitch with a smooth meadow join;
  20–30 cm grass; last-touch kick-ins, corners and goal kicks; front-entry-only
  goals; same scored ball collected visibly and returned by the ghost; song
  rendering and playback commented out; random human team on each launch with
  an Esc → Match selector; ground-following Death NPC outside the field.
- `PitchSurface` supplies shared CPU ground and baked rendering: level pitch
  plus 5 m apron, blended over the next 8 m. Boulders keep off the field.
  Pitch blades and shadow canopy share the short height, and terrain shading
  reads the baked slope. Streaming bounds rebuild after pitch configuration.
- `SoccerRestart` awards the restart from the first crossed edge and last
  physical toucher. A field-player taker walks behind the spot (outside for
  kick-ins/corners) and faces inward. `PumpkinsSoccer` freezes the same ball,
  the ghost sets it down only when the taker is ready, and only that taker's
  inward kick can restart play. Goal kicks use the goal area. NPC restart
  passes fit within 35 degrees of inward, or kick directly inward: otherwise
  a stationary taker could choose a pass it could never strike within reach.
- A goal stops the visible ball for collection; no fade/teleport/replacement.
  The ghost places it at centre and the conceding side kicks off. The two
  goals have opposite outward normals, rejecting all rear-entry crossings.
  The integrated test follows retrieval, set-down, actual NPC restart kick,
  front-entry score, and return of the same body/id to centre.
- `SoccerHuman` drives the existing left central midfielder: team size remains
  11. Shared stats, dribble touches/assist, physical body, charge and leg swing,
  camera-directed low/lob kicks, slide burst/cooldown/recovery and stun apply.
  The human obeys pitch/kick-off boundaries and restart authorization. Before
  a human restart, positioning behind the spot is automatic; after delivery,
  the human aims and kicks. Changing teams preserves the old player's stun or
  slide recovery. `PlayerSoccer` supplies the third-person follow camera.
- `SoccerGame` picks a random real-launch team; `--team=skeleton|zombie`
  overrides it. `--spectator` retains the legacy free camera for diagnostics
  and the old meadow smoke steps. Grass benches select spectator automatically
  to preserve the established camera pose. Automated captures pick team 0
  deterministically unless overridden. Team selection is in the Match tab,
  replacing the originally planned head-click start screen.
- `DeathWalker` walks an ellipse circumscribing the field, following ground,
  using the existing Death rig with the robe at ground level. It has no body
  to block the ball or players. This replaces the floating referee plan.
- A flat resting ball exposed a Godot zero-delta physics failure during bench
  time freeze. `GameTime.Frozen` now stops the solver too, retaining velocities;
  final benches have no invalid-transform or shader compilation errors.
- Verification: final build clean (0 warnings/errors); full fixed-60-FPS
  suite **255 passed, 2 known failures** (grass-cut folded quad, gait cadence).
  All 33 soccer/play/restart/slide tests passed in that full run. After the
  final menu sync correction, all 7 focused rule tests pass, including the
  new test for an already open menu and actual selector-driven team change.
  The reset-allocation regression was fixed; canopy/trample coverage passes.
  Retired three old retrieval tests whose centre toss/multiple-ball/return-
  inside behavior has been replaced by the new authorized-restart lifecycle.
- Real physics match, spectator, 75 s at fixed 60 FPS: **1 goal, 7 accepted
  passes, 9 kicks, 6 lobs, 32 possession changes, 1 slide, 1 body tackle**.
  A goal-kick retrieval at 30 s resumed open play by 45 s; play continued
  through 75 s. Passes count accepted kicks with a named receiver, not
  completed receptions. Possession changes omit loose intervals.
- Final grass benchmarks and image diff: [pitch notes](perf/2026-11-05-soccer-pitch/notes.md).
  Mean with-grass frame 1.147 → 1.158 ms, without-grass 0.955 → 0.947 ms,
  grass cost 0.192 → 0.211 ms (0.55 ms budget). Two runs each, noise at most
  0.002 ms. Default camera/menu and match screenshots are in
  [visual notes](visual/2026-11-05-soccer-rules/notes.md), local PNGs.
- No emulated-input smoke test or motion recording: the user plays next.
  WASD + mouse, hold/release LMB, RMB slide, Esc → Match to change teams.
  Existing unrelated moon import, Death texture and `.claude/` edits remain.

### User revision 2: out of play, the human's freedoms, the charge (2026-11-05)

The user played the revision above and asked for these changes.

- **The ball rolls on out of play** (it froze in mid-air). `Pumpkins.OutOfPlay`
  no longer stops it; the restart ball keeps its physics (roll, speed cap,
  patch) but skips the goal and line checks until it is set down. Only a
  ball lying on its spot stays frozen for the taker.
- **Who collects** (`SoccerRestart.TakerCollects`, decided at the restart by
  `Pumpkins.DecideCollector`): the taker when it has the ball back at its
  waiting spot (run to the ball, then to the spot) no later than the ghost
  would set it down (fly to the ball, 2 × the 20 m climb, fly to the spot, at
  22 m/s, plus 1.5 s), else the ghost as before. The ghost tells the balls
  where it is while free (`Pumpkins.FetcherPosition`). The taker
  (`SoccerRestart.DriveTaker`) runs to the ball, picks it up within its
  control reach plus the ball's radius, carries it 1.1 m up in front
  (`Pumpkins.CollectByTaker`, the ghost's `Carry`/`MoveCarried`) and sets it on
  the spot once it waits behind it (`PlaceForRestart`). A stunned taker drops
  it and the ghost takes over. State: `SoccerRestartState.ByTaker`, `Held`.
  The carrier's arms are not posed (the ball floats in front of the chest).
- **The ping-pong** (a kick-in from outside counted as out again at once):
  `SoccerOutWatch` (one per ball, `Pumpkin.Out`). A ball is out only after
  0.3 s wholly over a line (back in sooner: play on); the step it crossed in
  sets the restart. A restart kick starts a 2 s grace in which it is never
  out, ended early once the ball is wholly inside the field.
- **Out of play anyone may kick or slide into the ball** (`Pumpkins.OnHappened`):
  the contact moves it but restarts nothing and counts as nobody's touch; a
  ball knocked off its spot is collected again (`MovedOutOfPlay` re-decides
  the collector). Dribble touches out of play are ignored. NPCs still don't
  go for an out ball (the team brain and the goalies ignore it as before).
- **The human** (`SoccerHuman`): may charge, kick and slide while the ball is
  out; no wall at the lines (nor within 0.5 m of the restart spot after
  delivery); only the kick-off still keeps it in its half and out of the
  circle. Never stunned (`MobBrain.StunFrom` and the attack hit skip
  `HumanId`). Its slide's burst is `SoccerSettings.PlayerSlideSpeed`, 24 m/s
  (the NPCs' 12; F7 → Soccer → Slide tackles, *your slide burst
  speed*), and isn't cut at the lines (nor are the NPCs').
- **The charge animation**: taking the dribble (`SoccerDribble.Take`)
  cancelled the kick, so the human's charge dropped to 0 whenever it reached
  the ball while holding LMB (a short raise, then nothing). The human's
  charge now survives that. The arms' layer itself was unchanged.
- **Tests** (`tests/TestRunner.SoccerRules.cs`): the out watch and grace, who
  collects, the human's freedoms (no stun, double slide, no wall, charge kept
  on taking the ball), charging/kicking/sliding out of play, and the taker
  carrying a real ball to the spot (scene test). The ghost delivery test now
  checks that a ball 0.05 s over the line is not out yet, and pins the ghost
  as collector. Soccer filter: 39 pass. Full suite: 258 pass, 4 fail: the two
  known (grass-cut folded quad, gait cadence), *Trampled canopy* (flaky,
  untouched), and the ghost test, since fixed (it stepped only 0.05 s out).
- **Match** (`tests/soccer_match.tscn`, 90 s, fixed 60 FPS): a kick-in at 15 s
  fetched by the ghost and restarted by 30 s, 1 goal, 7 passes, 5 slides, no
  errors. No taker collection happened in that run (covered by the scene
  test). Screenshot: `docs/visual/2026-11-05-soccer-out-of-play/tuning-slide.png`
  (local). No shader or grass change, so no bench. Not smoke-tested; the
  user plays it.

### User revision 3: pace, the goal restart, the ghost, kick stuns (2026-11-05)

- **The human runs 1.5× as fast** as an NPC of its stats: `SoccerSettings.PlayerSpeedFactor`
  (F7 → Soccer → Running to the spot, *your speed*). One helper,
  `SoccerHuman.Pace`, replaces every `Stats.PaceFactor` use, so its dribble
  touches, its restart run and the brain's estimates (chaser timing, pass
  safety, who collects an out ball) all count the faster human.
- **After a goal** nobody is placed: everyone runs to its kick-off spot while
  the ghost brings the ball, and play starts the moment the ghost sets it on
  the centre spot (`SoccerMatch.BallDropped`, from `PlaceForRestart`), without
  waiting for the line-up or a kicking team's touch. The match's first
  kick-off is unchanged. **The human's jump**: during a kick-off its next
  position was clamped into its own half, so a human in the opponents' half
  when a goal fell was moved to the halfway line in one step. The clamp now
  only holds a step from where the human may stand (`KickOffAllows`) and is
  off while the ghost carries the ball.
- **The ghost** flies its arcs at 44 m/s (was 22) and speeds up to that at
  16 m/s² (`GhostFlight.ArcSpeed`, `ArcAcceleration`; it sped up at the
  patrol's 6 m/s²). `SoccerRestart.TakerCollects` counts the time lost while
  speeding up from the patrol's 12 m/s, so the taker collects only when
  really sooner.
- **Kicks stun** (`SoccerKick.Hits`, after the slide's hits in `MobMotion`):
  when a swing reaches its contact, every skeleton or zombie within 0.45 m
  (times the kicker's size) plus its body radius of a point 0.9 m ahead is
  stunned through `MobBrain.StunFrom` (so not goalies, the human, the stunned
  or immune), team-mates too, as with slides. Counted in
  `SoccerMatch.KickBodyHits`. Slides already stunned bodies; a test now
  shows the human's slide does too.
- **Tests**: the human's pace and no jump at a kick-off after a goal, the
  drop starting play, a kick's contact stunning the body ahead, the human's
  slide stunning; the ghost scene test now expects play on the drop. Full
  suite 262 pass, 3 fail (the two known ones and the flaky *Trampled
  canopy*). The match probe takes `--soccer-report=SECONDS` and prints the
  collector state and `kick_stuns`.

### User revision 4: restart distance, dribbling on a spring (2026-11-05)

- **Nobody crowds a restart**: at a kick-in, corner or goal kick the
  opponents keep `SoccerSettings.RestartDistance` (9.15 m, the laws'
  distance; F7 → Soccer → Possession, kick-off and restarts) from the
  ball's spot, the taker's team-mates `SoccerRestart.MateDistance` (3 m).
  The team brain pushes their spots out of that ring (`SoccerRestart.KeepAway`)
  and one inside it hurries straight out first (`SoccerTeams.Move`). The
  human is not held back.
- **Who collects, revised**: the decision uses where the rolling ball will
  come to rest (its speed over the roll resistance), and is re-checked every
  physics step until the taker has the ball: once the ghost would be sooner
  (the ball rolled on far, onto the meadow), the ghost takes over. In a
  match before this, a taker chased a ball 40 m out for 9 s.
- **Dribbling is a spring** (replacing the touches, whose settings
  `TouchMinSeconds`, `TouchMaxSeconds`, `TouchExtraSpeed`, `TouchTurnDegrees`,
  `MobEventKind.Touched` and `SoccerDribble.Touch` are gone; old saved keys
  are ignored). `SoccerDribble.Assist` pulls the ball toward `DribbleAhead`
  (1.35 m) in front of the dribbler's feet along `DribbleDir` and damps its
  velocity toward the dribbler's: 80 /s², 17.9 /s (critically damped), the
  force capped at `AssistShare` 10 g (was 0.4 g), within `AssistReach` 4 m,
  beside or behind the feet too (pulled round to the front). One dribbler at
  a time (`SoccerMatch.Dribbler`); a kick's contact, a tackle, a hit or any
  other body touching the ball ends the dribble and the spring with it, as
  before. The NPC dribbler runs on along its run (`DribbleTurnDegrees`
  120 °/s toward the heading it wants) at `DribbleSpeed`, 3 m/s faster per
  metre the ball lies beyond its spot and slower when it lags. **The human
  dribbles the same way**: a low ball within its control reach in front of
  it becomes its dribble, and the spring holds it in front of where the human
  faces, also while it charges a kick. Simulated (test): a sprint from
  standing at the human's 10.5 m/s, a 90° turn in 0.25 s and a stop keep the
  ball within 0.3 m of its spot once settled and under 4 m away throughout
  (about 1.5 m out in the sprinting turn).
- **Tests**: the spring (cap, a ball beside the feet pulled round, the
  sprint/turn/stop simulation), the NPC dribbler's pace, the restart ring
  (function and 8 s of the brain with both teams round a kick-in). Full
  suite 265 pass, 3 fail (the two known ones, the flaky *Trampled canopy*).
  Match (90 s): no errors, the ghost collects far balls, restarts done within
  about 6 s. Not smoke-tested; the dribble's feel is for the user to judge.
- **Tuning**: Dribbling lost the touch rows and gained *dribbler's turn*;
  *spring's pull cap* and *spring reach* renamed from the assist's; the
  renamed section *Possession, kick-off and restarts* has *restart: opponents
  keep*. Screenshots (local): `docs/visual/2026-11-05-soccer-out-of-play/`
  `tuning-dribble-restarts.png`, `tuning-restarts.png`; the probe's
  `--tuning-sections=A;B` opens just those sections.

### User revision 5: sliding on the run, the dribbler's kick, a faster charge (2026-11-05)

- **The slide refused presses**, not while moving as such: the 4 s cooldown
  from a slide's start outlasts the slide and getting up (1.25 s), so for
  2.75 s after standing up a press did nothing (a test confirmed that a
  running or dribbling human starts a slide on the press). The human now has
  its own cooldown, `PlayerSlideCooldownSeconds`, 0: it may slide again as
  soon as it is up (F7 → Soccer → Slide tackles, *your slide
  cooldown*). The NPCs keep 4 s.
- **The dribbler's kick**: a tap left at the weakest 5 m/s while the human
  dribbled at up to 10.5 m/s, so it ran into its own kick; and the contact
  only met a ball within the 1.9 m control reach, which a dribble's turn
  swings the ball past. The human's kick now adds its own speed along the
  kick (`SoccerHuman`), and every kick's contact meets the ball within
  `KickReach`, 2.8 m (`Pumpkins.OnHappened`; kicks are still planned within
  the control reach). The 45° cone is unchanged.
- **The charge** takes 0.5 s (`ChargeSeconds`, was 1 s), NPCs' wind-ups too
  (strength × the charge time).
- **Tests**: a running/dribbling human slides on the press (passed before the
  change too, which pointed at the cooldown), slides again once up, and a
  running tap leaves faster than the run; the charge test follows
  `ChargeSeconds`. Soccer filter 46 pass. Match (90 s): no errors, 1 goal,
  10 passes. Screenshot (local): `docs/visual/2026-11-05-soccer-out-of-play/tuning-kicks-slides.png`.
- **Not changed, maybe worth a look**: the human's kicks still get its
  stats' random aim and strength error (the plan's shared stats), which can
  feel like a miss.

### User revision 6: jumps and headers, catching, Death, score cards, night sky (2026-11-05)

- **Everyone jumps** (`SoccerHeader`): a jump is a layer on top of what a field
  player does (`MobStore.Jump`, `JumpCooldown`, `JumpHeaded`), a parabola
  `JumpHeight` 1 m high (times the size, 0.9 s), then `JumpCooldownSeconds`
  0.4 s. Its lift joins `MobPose.Of`'s hop, so the figure, the rig's in-air
  pose and the collision body rise. A jumping player can't slide, take a job
  or keep a dribble (`Overridable`, `Begin` ends the dribble). The human
  jumps on Space; an NPC jumps when a ball in the air will be within the
  head's reach of where its head is at the jump's top (`WantsJump`, both
  moving on as they do), in open play only.
- **Headers cheat**: a jumping head meeting a ball in the air (its centre
  within `HeaderReach` 0.7 m plus its radius of the point 0.2 m below the
  top of the head) heads it, once a jump (`MobEventKind.Headed`). `Aim`:
  within `HeaderShotMeters` 30 m of the goal attacked, a random point across
  the middle 80 % of its mouth; else the freest team-mate (farthest from
  its nearest opponent) 8–30 m away; else 20 m upfield; turned by up to
  ±`HeaderSpreadDegrees` 8°. `Pumpkins` launches the ball on the arc that
  lands there (the lob's timing), the team-mate as its receiver. F7 → Mobs
  → Soccer → Jumps and headers. Counted in `SoccerMatch.Headers`.
- **Catching**: a field player met by the ball in its front half no faster
  against it than `ControlSpeed` (10 m/s), or jumping, is not stunned
  (`Pumpkins.Catches`); it is the ball's toucher, and `SoccerDribble.Update`
  now lets the toucher take the dribble once it controls the ball (the
  human first, then the toucher, then the chaser), so a caught ball or a
  received pass goes onto the spring, pulled in front without a snap.
  Faster balls, or ones from behind or the side, still stun at 6 m/s.
- **Death** twice the size: `PlayerAvatar.Size` (1 for the player), 2 for
  `DeathWalker`.
- **Score cards**: a black 4 × 3 m panel on a short white post 0.6 m above
  each crossbar, with the goals of the team defending that goal as a white
  number on both faces (`Goals.ShowScore`, from `SoccerMatch.Score`, which
  counts a goal for the team attacking it; `Mobs.ShowScores` updates them
  when the score changes). Unshaded, the panel out of the fog; at golden
  hour the low sun's glare behind the far goal still tints it. Screenshots
  (local): `docs/visual/2026-11-05-soccer-headers/scorecard.png` (golden
  hour), `scorecard-noon.png`.
- **Night sky** 1.5 times as bright: `NightSky.Brightness` on its sRGB
  colours (also the ambient light the night sky gives). Before/after at
  midnight (`--sun=0,6,52 --pitch=10`): `docs/visual/2026-11-05-night-sky/`
  `night-before.png`, `night-after.png`; mean image brightness 0.064 → 0.106,
  4.2 % of the pixels differ (the sky and what it lights; the scene is
  otherwise identical).
- **Tests** (`tests/TestRunner.SoccerHeader.cs`): the human's jump (height,
  landing, no slide in the air), header meeting (once a jump, not standing,
  not a ball on the ground), the NPC jump decision, the header's aim (goal
  mouth, freest mate in range, upfield), a caught ball becoming the
  catcher's dribble, the score. Full suite 273 pass, 3 fail (the two known
  ones, the flaky *Trampled canopy*). Match (90 s): 7 headers, 1 goal, score
  1:0, no errors. Not smoke-tested; the jumps and headers are for the user
  to judge in play.

### User revision 7: goalie goal kicks, room for the human, the ball debug view (2026-11-05)

- **Goal kicks are the goalie's** (`SoccerRestart.Start`: the goalie of the
  goal, team t keeping goal t; other restarts the nearest field player). It
  collects or waits like any taker and kicks its clearance
  (`SoccerPlay.Clearance`), kept within 35° of inward like the field
  takers' passes, else a lob straight upfield: a pass out wide turned the
  ball out of its 45° cone, and it charged for good (seen in a match, now
  tested).
- **A taker's swing plays out** after the restart ends at the contact
  (`MobBrain`: a swinging player in Play or Guard steps its swing). Before,
  the swing stopped mid-way and the taker stayed unable to take any job.
- **Positions while the ball is out**: the team brain places everyone round
  the restart's spot (as if the ball lay there) with the restarting team in
  possession (`SoccerRestart.Start`, `SoccerTeams.Think`), so one side moves
  up and the other drops back while the ghost or taker fetches the ball;
  before, the spots followed where the ball had gone out, with nobody's
  possession, and most stood still.
- **A jump keeps the dribble** (the spring holds the ball) and, in the air,
  neither the dribbler nor its ball can be tackled (`SoccerSlide.Hits`):
  jumping over a slide nullifies it.
- **Room for the human** (F7 → Soccer → Room for you): the human now
  counts as a chaser candidate, so team-mates leave a ball it is soonest to;
  team-mates keep `HumanRoomMates` 4 m and step sideways out of the lane
  `HumanLaneMeters` 10 m ahead of its run, `HumanLaneHalfWidth` 2.5 m to each
  side; while it dribbles, only the opponent nearest in front of it
  attacks it (`SoccerTeams.AttackerOf`, the opponents' chaser; nobody
  presses), and every other opponent keeps `HumanRoomOpponents` 6 m
  (`SoccerTeams.MakeRoom`, in `Move`).
- **Ball debug view** (B, or `--ball-debug`; `PumpkinsDebugView.cs`): every
  frame, semi-transparent and unshaded, as the zone the ball must touch:
  the players' physical capsules near the ball (cyan), the ball's collider
  (white), the kick's reach sector (orange: `KickReach` less the radius,
  ±45°, up to the kick height) and the take/catch sector (green:
  `ControlReach` less the radius, the front half, up to the dribble height)
  for the human, the dribbler, kickers and chasers, a jumping head (magenta),
  a sliding foot and a kicking foot at its contact (red), and the dribble's
  spring (a yellow line from the ball to its target, drawn over everything).
  Players within 30 m of the ball, and the human always. Screenshot (local):
  `docs/visual/2026-11-05-ball-debug/ball-debug.png`.
- **Tests** (`tests/TestRunner.SoccerRoom.cs`): the goalie takes and strikes
  its goal kick inward, the leftover swing ends, a jumping dribbler is not
  tackled, room for the human (no team-mate chasing its ball, only the
  nearest opponent in front attacking, others and the team-mate keeping
  their distance, a team-mate leaving its lane), the corner-taking team
  moving up while the ball is out. Soccer filter 56 pass; full suite 277
  pass, 3 fail (the two known, the flaky *Trampled canopy*). Match (90 s):
  goal kick taken by the goalie in about 3 s, 1 goal, 8 headers, no errors.
  Not smoke-tested.

### User revision 8: smaller goalies, the kick's launch in the debug view (2026-11-05)

- **Goalies** are 1.125 times a field player (`MobGoalie.Scale`, was 1.5),
  which scales their drawing, body, reach and jump.
- **How a kick works**, for reference: a kick is planned (`SoccerKick.Plan`:
  low or lob, the aim with the kicker's random aim error, the speed with its
  strength error), charged (the arms), then swung; at the swing's contact
  (55 %) a `Kicked` event goes to `Pumpkins.OnHappened`, which checks the
  ball against the foot (within `KickReach` of the feet, its bottom at most
  `KickHeight` up, ball and target within the ±45° cone), works out the
  velocity (low: straight at the aim, 3° up; lob: the arc that lands on the
  aim, scaled to the speed; the human's: the camera's loft, 0–50°) and
  sets it on the ball outright (`Launch`, with a spin): no impulse or force.
- **Debug view, launches** (B): every launch (kick, header, tackle, other)
  shows for 3 s as an arrow of its velocity (0.15 s of flight), its flight
  under gravity alone, the aim (a cross and a post) and a label with the
  speed and the angle up; a kick whose contact found no ball shows a red
  cross at the kicker's feet with the reason (`RecordMiss`). Screenshot
  (local): `docs/visual/2026-11-05-ball-debug/kick-launch.png` ("Kick: 9.8
  m/s, 31° up", a lob pass). Lines are 1 px (Godot's lines).
- Full suite 277 pass, 3 fail (the two known, the flaky *Trampled canopy*).

### Sounds: air kicks and slides (2026-11-05)

- A kick whose swing reaches its contact without launching the ball (out of
  reach, too high, outside the cone, a restart kick outward, or no ball at
  all) raises `Pumpkins.AirKicked` at the kicker's feet; `PumpkinAudio`
  plays one of eight whooshes (`assets/sounds/kick_air_01…08.wav`, split
  from the user's `kick_air_8.wav` by `tools/split_sounds.py --floor -48`:
  the recording's hiss rises to about −50 dB, so the default −60 dB floor
  merged six of them), `AirKickVolumeDb` 0 dB.
- A slide tackle's first step raises `MobEventKind.Slid`; `MobAudio` plays
  `slide.wav` (the user's recording, trimmed to 0.76 s by the same tool),
  `SlideVolumeDb` −2 dB, as far as a hit is heard.
- Checked: build, a 40 s match with no errors; not heard (test runs are
  muted), the volumes are guesses for the user to judge.

### Pressure on the dribbler, steals by the feet, jumping to keep the ball (2026-11-07)

User: *if I am dribbling the ball, an opponent should always try to either
slide me or take the dribble away. The closer soccer player to the ball takes
away the dribble, the distance measured to the feet; if I jump while
dribbling the spring pulls the ball closer to my feet, so I should most often
avoid losing the ball from slides or opponent proximity.*

- Before: only the nearest opponent *in front of* the dribbling human
  attacked it (`AttackerOf`), so with everyone behind it nobody did, and a
  slider kept the job through its 0.65 s get-up. The dribble passed only by a
  body touching the ball (the physics contact, no distance), and a jumping
  dribbler's ball could never be tackled.
- Now: one opponent always attacks the dribbling human (*Room for you*);
  an opponent's feet nearer the ball than the dribbler's take the dribble
  (*Taken away by the feet*); in a jump the spring holds the ball at 1.1 m
  instead of 1.35 m and tighter, and a slide wins it only before it is
  pulled in (*Headers and jumps*). New tuning: F7 → Soccer → Dribbling,
  *in a jump: ball ahead of the feet* and *in a jump: spring stiffness*.
- Why 1.1 m and not nearer: the ball (radius 0.6 m) under a figure's body
  (radius 0.45 m) would be pushed down by the landing body (an animatable
  body teleported each step), which can shove it through the ground.
- Tests: `tests/TestRunner.SoccerSteal.cs` (feet decide the steal, beyond
  the reach and team-mates take nothing, an airborne dribbler's feet are the
  ground point, the airborne spring sits nearer without overshooting into the
  body, a slide misses a pulled-in ball and wins one not yet pulled in, an
  opponent always attacks the human, also with nobody in front and while its
  attacker gets up). *Room for you* now expects the opponent nearest the
  ball; *one chaser per team* waits 8 s after the last steal of its still
  ball before checking the spots (a steal turns both teams' shape and the
  support spots). The old *jump over slide* test went into the new one.
- Match probe (90 s, seed default, NPCs only): 57 possession changes (53
  before), 37 steals, passes 6/8 (6/13 before; one run each, noisy).
- Not smoke-tested: the user plays it (dribble at an opponent; jump as a
  slide comes; jump too early or too late).

### Team-mates never take the dribble (2026-11-07)

User: *team players should never take away a dribble.*

- Before: `SoccerDribble.Update` ended the dribble when the ball was touched
  by anyone who was not an opponent field player and could take it, so a
  team-mate's body (or the own goalie's) touching the ball cost the
  dribbler the ball and gave it a 0.8 s regain cooldown. The own goalie also
  went to clear any ball in its zone, its own side's dribbled ball too. The
  chaser was already the dribbler (it keeps the job), the presser only acts
  against the opponent's possession and support spots skip the dribbler, so
  the field team-mates did not run onto the ball.
- Now: a touch by a team-mate or the own goalie decides nothing (the
  opposing goalie's still ends it, a catch); the own goalie leaves the
  dribbled ball alone.
- Tests: `SoccerMatesNeverTakeDribble` in `tests/TestRunner.SoccerSteal.cs`
  (team-mate and own goalie touch, opposing goalie touch still ends it, own
  goalie does not clear the ball, the opposing one does).
- Not smoke-tested.
