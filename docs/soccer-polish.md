# Soccer polish

Plan of 2026-11-05, from a review of the soccer game after its eight user
revisions (`docs/soccer.md`). One agent per task, in order. Each agent reads
this file, `CLAUDE.md`, the memory index and `docs/soccer.md` (at least
*Decisions* and the notes of user revisions 1–8 at its end) first, does its
task, ticks its boxes, adds what the next tasks need under *Notes from
earlier tasks*, and commits only its own files (never
`assets/moon/moon.png.import`, `assets/player/death_death.png` or
`.claude/`, which are unrelated local changes). Don't push. If a task finds
the plan wrong, it says so in its notes and stops; it does not redesign later
tasks.

**Every task**, unless it says otherwise: test first where the behaviour is
clear; `dotnet build` clean (0 warnings); the soccer tests
(`-- --test-filter=Soccer`) and then the full suite pass, apart from the
known failures listed in the notes; a real match run
(`tests/soccer_match.tscn --fixed-fps 60 -- --soccer-match=90 --windowed
--background --no-focus-pause --fly=60 --pitch=-89`, add `--spectator` to
watch from above) with no script errors, its numbers in the notes; new
tunables in F7 → Mobs → Soccer in the right section, checked in a screenshot
(`--tune=soccer --tuning-sections=A;B` with the match fixture). No shader or
grass change is planned, so no perf bench. Launch rules (banner,
`--windowed --background`) as in `CLAUDE.md`. Agents don't run the smoke
test.

## Decisions (agreed with the user, 2026-11-05)

- **Dropped:** a charge bar on the HUD, a match clock, halves and an end
  screen, Death refereeing, crowd sounds, stricter rules, optimising the team
  brain's loops.
- **Kick stuns only opponents** (a kick's foot, `SoccerKick.Hits`); slides
  as they are.
- **The human's kicks have no random error** (its aim and strength errors
  from its stats are off; its pace stays).
- **Tap LMB passes**: a tap shorter than a threshold (about 0.15 s, tunable)
  passes to the best team-mate in the camera's direction, led to where it
  runs, low or lob by the line as the NPCs choose; holding charges the kick
  as now. A tap with no team-mate in that direction is the weakest kick.
- **The human's restarts**: the ghost always fetches the ball for the human
  taker (never the taker); the human is not driven anywhere: it walks to the
  spot itself, the ghost sets the ball down when it arrives (no waiting for
  the human), and the human kicks it inward when it likes. NPC takers as now.
  **Superseded after task 4** (the user, 2026-11-05): every kick-in, corner
  and goal kick now teleports the ball and its taker (the human too) to the
  spot after 2 s with a puff of smoke; the ghost only returns the scored ball
  (see the note "Restart teleport" below).
- **The goalie holds the ball, then always punts**: it catches a ball coming
  at it (in its zone, within its reach, slow enough: sure below a speed,
  less likely up to a faster one, so hard shots still beat it), holds it
  (carried, like the restart taker's carry) for 1–2 s while its team moves
  up, nobody can take it meanwhile, then punts it long upfield.
- **Attacking support** and a **pass-completion count** for tuning it.
- **Physics-side tests** for catching, the header's launch and the like.
- **The two old failing tests are fixed in the code**, not the tests: the
  player's stride grows with its doubled walk speed so the cadence stays
  natural; the grass cut map's degenerate (folded) quad cuts only the cells
  within the margin of its line. *Trampled canopy* failed in every full run
  this session: find out whether it is flaky or broken.
- **Docs**: a short "how it works now" overview at the top of
  `docs/soccer.md`; `docs/spooky-mobs.md` and `docs/done.md` brought up to
  date (the open task 7 of the soccer plan).
- **Smoke test**: brought to the soccer game, last; the user runs it.

## Tasks

### 1. Old test failures

- [x] *Gait lands a footfall per whole phase at a natural cadence*
  (`tests/TestRunner.Player.cs`): walking cadence 3.94 steps/s since the
  walk speed doubled (e231f8b, intended). Make `PlayerController.StrideLength`
  scale so walking and sprinting cadences are natural again; the test stays.
  Check the footstep sound timing still matches the steps (Death's avatar
  walks in `--spectator`).
- [x] *Grass cut map ... folded quad*: the line along x = 2.125 with margin
  0.1 cuts 6 cells, the test expects the 4 on it. Fix `GrassCutMap`
  (`CutQuad`/`DistanceToQuad` for a degenerate quad).
- [x] *Trampled canopy*: run it alone several times and in the full suite;
  flaky or broken? Fix the cause if it's in the code or the test's timing.
- [x] The full suite passes with no failures; note the new baseline.

### 2. The human's kicks and restarts, opponent-only kick stuns

- [x] No random aim or strength error on the human's kicks (it shares
  `SoccerKick.Plan` with the NPCs: skip the error for `HumanId`).
- [x] `SoccerKick.Hits` stuns only the kicker's opponents.
- [x] The human taker: the ghost always collects (`ByTaker` false for the
  human), `SoccerHuman` no longer calls `DriveTaker` for it, the ghost places
  the ball without waiting for the human to be ready, and the human's inward
  kick restarts play as now. Tests: the human taker is never driven, the
  ball is placed without it, its kick restarts play; NPC takers unchanged.

### 3. Tap to pass

- [x] A tap of LMB (`SoccerSettings.TapPassSeconds`, about 0.15 s) passes:
  the team-mate chosen by `SoccerPlay.ChoosePass` with the situation's facing
  the camera's direction (a cone of about ±35°, tunable), led, low or lob;
  no one there: the weakest kick. Hold beyond the tap charges as now. The
  pass goes through the same swing and contact as every kick (reach, cone).
- [x] Tests: a tap passes to the team-mate in front, not one behind; a tap
  with nobody in the cone kicks weakly; a hold still charges.
- [x] README controls and the HUD hint mention the tap.

### 4. The goalie holds and punts

- [x] A goalie (`MobGoalie`) catches a ball reaching its hands in its zone
  when slow enough (sure below `KeeperCatchSure`, chance falling to 0 at
  `KeeperCatchMax`, drawn from its stream), carries it (`Pumpkins.Carry`,
  held in front at chest height), holds it `KeeperHoldSeconds` (1–2 s) with
  its team in possession, then punts upfield (a lob `ClearanceMeters` on,
  within the field). Nobody can kick, tackle, head or dribble a held ball;
  it can't go out or score while held; a stunned goalie drops it.
- [x] Tests (scene tests where physics matters): a slow ball is caught and
  punted upfield after the hold; a fast shot is not caught; the held ball
  can't be taken.
- [x] Note the match numbers: goals must not drop to none over a few runs
  (if they do, the catch speeds are too generous: tune them down).

### 5. Attacking support and pass completion

- [x] Measure first: the match probe counts **completed passes** (the
  receiver or a team-mate of the passer takes the ball next, before an
  opponent or an out) and their share, per team. Baseline: three 90 s runs
  with different seeds (`--mob-seed` or the fixture's seed option, whatever
  exists; add one if needed), goals, passes, completed share.
- [x] Support spots when a team has the ball (`SoccerTeams.Think`): the
  non-chasing midfielders and forwards move to spots that offer an open
  passing line from the ball (no opponent near the line), 10–30 m away,
  ahead of the ball where possible, spread out (not two in one spot), inside
  the field, within their role's band; forwards run into space behind the
  opponents' last defender (no offside). Defenders hold their shape.
  Tunables in a new F7 section.
- [x] Tests: support spots have open lines and stay in their bands; two
  players don't share a spot.
- [x] Measure again the same way; report the before/after table. More
  completed passes and goals are the aim; if they don't improve, say so.

### 6. Physics-side tests

- [x] Scene tests (like `SoccerTakerCarries` in
  `tests/TestRunner.SoccerRules.cs`) for: a ball rolled gently into a field
  player's front is caught (no stun) and becomes its dribble; the same ball
  fast, or from the side, stuns; a jumping NPC meeting a lob heads it and
  the ball leaves toward the header's aim; a slide's foot knocks a real ball;
  a kick's contact out of reach records nothing (the ball stays).
- [x] Any bug these find is fixed (say so in the notes).

### 7. Docs

- [x] `docs/soccer.md`: a "How it works now" overview at the top (a page or
  two: the match flow, the team brain, dribbling, kicks, passes, headers,
  slides, restarts, the human's controls and rules, the debug view, where
  the code lives), so a reader needn't go through the revision notes; the
  notes stay below as history. Task 7 of its plan ticked.
- [x] `docs/spooky-mobs.md` and `docs/done.md` brought up to date with soccer.

### 8. Smoke test

- [x] `tests/smoke_test.tscn` and its steps: the meadow steps that assume the
  old game (Death as the player) run in `--spectator` (or are changed to
  the soccer figure where that's what they mean to check); new soccer steps:
  the human's run, tap pass, charged kick, slide, jump, team switch in the
  Match menu. Update the step table in `CLAUDE.md`. Don't run it: hand the
  command to the user (`-- --only=<new steps>` first).

## Notes from earlier tasks

(Each task adds its notes here.)

- **Known failures before task 1**: *Grass cut map ... folded quad*, *Gait
  ... natural cadence*, *Trampled canopy* (failed in every full run on
  2026-11-05). Full suite then: 277 pass, 3 fail.
- **Task 1 (old test failures)**:
  - *Gait ... natural cadence*: `PlayerController.StrideLength` was tuned
    for 4.2–9 m/s (0.9 + 0.2 × speed); at 16.8 m/s it gave 3.94 steps/s.
    Now 0.9 + 0.32 × speed: walking 2.68 steps/s, sprinting 2.70, crouching
    1.30. Footsteps and the first-person head bob both come from the same
    gait phase, so they still match; Death (`--spectator`) hovers with its
    own bob and has no feet to match. The soccer human doesn't run the
    player's gait at all (`SoccerProcess`), so this only touches the
    spectator/legacy walk.
  - *Grass cut map ... folded quad*: a quad folded to a line has every point
    of the line's extension "on" all four edges, so the inside test counted
    the cells beyond the line's ends (6 instead of 4). `DistanceToQuad` now
    treats a quad with (almost) no area (`FoldedArea`, a thousandth of a
    cell) as having no inside and measures to its edges.
  - *Trampled canopy*: broken, not flaky. Since the soccer human (3daee14)
    the player follows its soccer figure every frame (`FollowSoccer`), so the
    test's walk never moved it (bend (0, 0) every run). The test now lets go
    of the figure (`player.SoccerMobs = null` once `SoccerActive`). That
    showed a real flake behind it: the along-path tolerance (10 % of the
    side bend) was what one 1/60 s frame at 1.5 m/s gives at 0.125 m, so a
    slightly long frame failed it (1 in 4 runs); it is now bounded by half
    the longest step walked (6/6 runs pass alone).
  - **Full suite after task 1**: 279 pass, 1 fail, twice. The one failure,
    *Slide motion: only actual travel hits the ball* (`blocked=False: 2
    contacts`), is not from task 1: it comes from uncommitted work of
    another session in the tree (a new `MobEventKind.Slid` event added in
    `MobBrain`'s slide step, for slide/kick sounds), which the test counts
    as a contact. That work must update the test (count only `TackledBall`
    events) when it is committed. Without it the suite should be 280 pass,
    0 fail (not run: that session's files were left alone). The `--mob-kind=ghost: not a mob kind` error in the log is a
    test's expected error, there before task 1 too.
- **Task 2 (the human's kicks and restarts, opponent-only kick stuns)**:
  - `SoccerKick.Plan` draws no aim or strength error for `HumanId` (it
    draws nothing from the human's stream then); the human's pace and its
    run added to the kick's speed stay. NPCs unchanged.
  - `SoccerKick.Hits` skips bodies of the kicker's team
    (`SoccerTeams.TeamOf`); slides (`SoccerSlide.Hits`) still stun anyone.
  - The human taker: new `SoccerRestart.HumanTakes` and `TakerMayCollect`.
    `Pumpkins.DecideCollector` sets `ByTaker` only when the taker may
    collect, so the ghost always fetches for the human (also when the ball
    is knocked off its spot and the collector is re-decided);
    `SoccerRestart.Ready` is true for the human taker, so the ghost sets the
    ball down on arrival (`Ghosts` asks `Pumpkins.RestartTakerReady`);
    `SoccerHuman.Step` no longer calls `DriveTaker` (it moves under input,
    also as the centre restart's nearest player after a goal). The inward
    kick still restarts play through `Pumpkins.OnHappened` (`MayPlay`).
    `DriveTaker` keeps its early return for the human, now unused.
  - Tests added (`tests/TestRunner.SoccerRules.cs`, last block): the
    human's planned kick has no error while an NPC's has; a kick's contact
    stuns an opponent but not a team-mate; the human taker is never driven
    (idle: no step; walking: the input's way), the ghost needn't wait for it,
    while an NPC taker may collect, is waited for and is driven (unit); a
    scene test: an out ball beside the human taker is left to the ghost,
    set down with the human 15 m away and not moved, then its inward kick
    restarts play. All four failed on the old code. No existing test
    needed changing (the kick-stun test's team-mate case was not covered;
    *the human slides again ... running kick*'s `1 − StrengthError`
    tolerance still holds, now loosely).
  - Soccer filter 60 pass; full suite **284 pass, 0 fail** (the new
    baseline; the `--mob-kind=ghost` error in the log is a test's expected
    one). Build 0 warnings.
  - Match (90 s, fixed 60 FPS): goals 2, passes 3, kicks 7, lobs 2,
    possession changes 30, slides 3, ball tackles 3, body tackles 0, kick
    stuns 1, headers 7, score 1:1; a corner and two centre restarts done;
    no script errors (Godot's "resources still in use at exit" line is
    there on the old code too). The human (team 0 in automated runs) was not
    a taker in this run: its restarts are covered by the scene test. No new
    tunables, so no tuning screenshot. Not smoke-tested.
  - README's soccer paragraph says the human's kicks have no error, the
    ghost always brings the human's restart ball, and kicks stun only
    opponents. The HUD still says "ghost returning the ball" / "ready to
    kick" for the human's restarts, which fits.
- **Task 3 (tap to pass)**:
  - `SoccerHuman.Step`: `SoccerMatch.HumanHeld` counts how long LMB has been
    held for the charge (reset on release, at a kick-off hold and on
    `Select`); a release within `SoccerSettings.TapPassSeconds` (0.15 s) is a
    tap. A separate timer, not `Charge`, because the charge is capped at
    `ChargeSeconds`, which may be tuned below the tap.
  - A tap calls `SoccerHuman.PlanPass`: with the ball within the kick's
    reach (`max(ControlReach, KickReach)` × size) it gathers the situation
    (`SoccerDribble.Gather`, facing the camera's way) and takes
    `SoccerPlay.ChoosePass` with a new optional `turnDegrees` (default
    `PassTurnDegrees` 110°, so the NPCs are unchanged) set to
    `TapPassConeDegrees` (35°). Vision 1 (the human's stats don't steer its
    choice); the score jitter is drawn from the human's stream as for NPCs.
    The plan goes through `SoccerKick.Plan` with the mate's id as receiver
    (`KickAimMob` → `Pumpkin.Receiver`, so the ball doesn't stun it), loft
    −1 (the plan's low or lob, not the camera's loft); a low pass gets the
    human's run along it on top (as its other kicks; a lob doesn't, it
    would overshoot its landing). The swing starts at once as for a release,
    and the contact is the same (`Pumpkins.OnHappened`: reach, height, ±45°
    cone; `SoccerKick.Step` turns the human to the mate, so a mate at 35°
    is within the cone at the contact, tested).
  - No ball in reach, no field, or nobody in the cone (marked mates,
    under 6 m or over 40 m away are left out by `ChoosePass` as for NPCs):
    the weakest kick (`MinKickSpeed` plus the run) where the camera looks,
    at the camera's loft. A hold kicks by its charge as before.
  - Tests (`tests/TestRunner.SoccerRules.cs`, last block): *a tap passes to
    the team-mate in front, not the one behind, led and low, its receiver
    set* (aim, speed `LowSpeed`, cone at the contact, a running mate led);
    *with nobody in the cone a tap is the weakest kick ...; a hold charges
    and kicks by the charge* (a mate at 50° and one behind; a 0.3 s hold
    with a mate in front kicks by the charge, not a pass). Both failed on
    the old code. Changed: *the human slides again ... running kick*'s tap
    is now a low pass in its kick-off layout; it checks the tap leaves at
    least the weakest kick plus the run (no error any more).
  - Tunables in F7 → Mobs → Soccer → Kicks and decisions, under *full charge
    time*: *your tap passes when shorter than (s)*, *your tap's pass cone
    (± degrees)*. Screenshot (local):
    `docs/visual/2026-11-05-soccer-tap-pass/tuning-kicks.png`. The probe run
    with `--tune` prints 18 `RenderingServer::get_singleton() is null` / RID
    leak errors at exit, also without the screenshot: the tuning panel's
    teardown, not this task (the match run without `--tune` has none).
  - README's controls and the HUD hint mention the tap.
  - Soccer filter 62 pass; full suite **286 pass, 0 fail** (the new
    baseline; the `--mob-kind=ghost` error is a test's expected one). Build
    0 warnings.
  - Match (90 s, fixed 60 FPS): goals 2, passes 3, kicks 7, lobs 2,
    possession changes 30, slides 3, ball tackles 3, body tackles 0, kick
    stuns 1, headers 7, score 1:1, no script errors: the same as after task
    2, as the NPCs are unchanged and the human gets no input in the probe.
    The tap's feel (0.15 s, 35°) is for the user to judge in play. Not
    smoke-tested.
- **Task 4 (the goalie holds and punts)**:
  - The catch (`Pumpkins.KeeperCatch`, `PumpkinsSoccer.cs`, every physics step): a free ball in open play
    (Play phase, no restart, nobody holding one) touching a goalie's hands' zone (`MobGoalie.Hands`/`Reaches`: an
    upright capsule `HandsReach` 0.8 m × size wider than its body and reaching that far above its head) inside its
    zone (`InZone`) is caught with `MobGoalie.CatchChance` (1 up to `KeeperCatchSure` 8 m/s, linear to 0 at
    `KeeperCatchMax` 16 m/s, on the ball's speed), drawn once per approach from the goalie's stream
    (`Pumpkin.KeeperTried` until the ball leaves its hands). Not a goalie that is stunned or swinging, nor its own
    punt/clearance within `KickCooldownSeconds`. A caught ball is `Carry`'d (no body), its last hitter the goalie;
    `SoccerMatch.Hold` sets `Keeper`/`KeeperBall`/`KeeperHeld`, ends any dribble and clears chasers and pressers.
  - The hold: `MobBrain` hands a holding goalie (`MobGoalie.Holds`) to `MobGoalie.Hold`: it lands a jump it caught
    in, stands, turns upfield; after `KeeperHoldSeconds` (1.5 s) it plans `MobGoalie.Punt` (a lob `ClearanceMeters`
    upfield ± `SoccerPlay.ClearanceSpread`, `FieldInset` inside the field; no pass, the user's "always punts") through
    `SoccerKick.Plan`/`Step` (its aim and strength error, wind-up, swing). The ball sits at `HoldPoint` (as the restart
    taker's carry: `Pumpkins.HoldAhead` in front) at `HoldHeight` (`Pumpkins.HoldHeight` × size, the chest), lowered
    onto the foot as the swing nears its contact. At the contact `Pumpkins.Happen` lets the ball go on the foot
    (`ReleaseForPunt`) and the normal kick path launches it (reach, cone, `SoccerKicked`, sounds, the debug view's
    launch arrow).
  - While held: the ball is carried, so it is not in the players' senses (nobody chases, kicks, slides, heads or
    dribbles it), `Happen` ignores every event on it but its goalie's kick, and the physics step skips it (no out, no
    goal). `SoccerTeams.Step` also treats `KeeperBall` as no ball (the senses can be a frame old at the catch: the
    human took it into its dribble once), gives the goalie's team possession and sets `match.Ball` to the hands, so
    its team pushes up. A stunned goalie (only Death's hit in `--spectator` can stun one), a match reset, or a hold
    `PuntGiveUpSeconds` (4 s) past the hold drops the ball (`Drop`). `Pumpkins.Uncarry` is shared by `Drop` and the
    release.
  - Debug view (B): pale blue capsules, the goalies' hands (`MobGoalie.Hands`); not checked in a screenshot.
  - Tunables in a new F7 → Mobs → Soccer → **Goalies** section: catch sure / none-from speeds, hold time, and
    `ClearanceMeters` (now tunable: the punt, clearances and goal kicks). Screenshot (local):
    `docs/visual/2026-11-05-soccer-goalie/tuning-goalies.png`.
  - Tests (`tests/TestRunner.SoccerKeeper.cs`, filter `Soccer goalie`): the catch chance; scene tests on the real
    match scene (the ball moved by hand, the brain and `Pumpkins` stepped): a ball rolled at 5 m/s is caught, held at
    the chest in front for the hold with no wind-up, then punted as the goalie's lob upfield landing 27–60 m out
    inside the field; a 20 m/s shot is not caught; the held ball isn't taken by the human kicking and sliding at it,
    nobody dribbles or chases it, its team has possession, and held over the goal line it neither scores nor goes
    out; a stunned goalie drops it. Changed: *the ghost delivers ... returns the same scored ball* forced a goal by
    teleporting a still ball through the mouth 2 m from the line, which the goalie now caught: the ball is given a
    25 m/s shot's speed.
  - The match probe takes `--mob-seed=N` (the mobs' seed, for different matches; task 5 can use it) and prints
    `keeper_catches`.
  - Goals, 90 s at fixed 60 FPS, old code (90d35bf) / new: default (team 0) 2 / 0, `--team=zombie` 0 / 0,
    `--mob-seed` 1–5: 1/0/0/0/0 before, 0/1/0/0/0 after: **3 goals in 7 runs before, 1 in 7 after**, catches 0–3 a
    run. Seed 4 had no catch and played exactly as before (same numbers). The default run's lost goal: a 16.4 m/s shot
    rebounded off the goalie (not caught) and it then caught the 5.3 m/s rebound, which before was scrambled in.
    Most catches are loose balls at 4.5–9 m/s; shots reach it at 16–22 m/s and are never caught. Goals did not drop to
    none, so the speeds stay; the sample is small (goals were rare before too), worth a look after task 5. Other
    numbers of the default run after: passes 6, kicks 8, lobs 7, possession changes 42, slides 3, headers 18. No
    script errors (only Godot's "resources still in use at exit", there before too).
  - Soccer filter 67 pass; full suite **291 pass, 0 fail** (the new baseline; the `--mob-kind=ghost` error is a
    test's expected one). Build 0 warnings. Not smoke-tested; the catch's feel is for the user to judge (B shows the
    hands).

- **Restart teleport (inline, after task 4, 2026-11-05)**: out of play the
  ball rolls on and everyone takes up its place; after
  `RestartTeleportSeconds` (2 s, F7 → Possession, kick-off and restarts) the
  ball and the taker vanish in a puff of smoke (`Puff.cs`, the user's 4 × 4
  sheet in `assets/puff/puff.png`, 0.8 s) with `poof.wav` and appear, the
  ball on the spot and the taker behind it facing in (the human too), with
  the poof reversed (`poof_reversed.wav`; `Pumpkins.Poofed`, `PumpkinAudio`).
  A stunned taker is waited for; a ball knocked off its spot is teleported
  back after the delay again. Gone: the taker's carry, the taker-or-ghost
  choice (`TakerCollects`, `ByTaker`, `Held`, `FetcherPosition`) and their two
  tests; the ghost fetches only the scored ball. Tests rewritten: the ghost
  restart scene test (now: the teleport after about 2 s, four puffs, the
  ghost stays on patrol, the NPC kicks in, the scored ball returns) and the
  human taker tests (not driven before its teleport, put behind the spot,
  its kick restarts play). Full suite 289 pass, 0 fail.

- **Task 5 (attacking support and pass completion)**:
  - **Pass count** (`scripts/SoccerPassCount.cs`, `SoccerMatch.Passes`, reset with the match): `Pumpkins.Happen` reports
    every accepted kick with a receiver (`Target >= 0`, as the probe's `passes`) as a pass of the kicker's team;
    `SoccerTeams.Step` watches it every step: the next one to take the ball other than the passer decides it (a new
    `KickablePumpkin.Touches` with its `Toucher`: kicks, headers, tackles, catches and body contacts all set it; a new
    dribbler; the goalie holding it, which hides the ball): completed when of the passer's team, lost when an
    opponent's or the player's hit; out of play or a goal (`Restart.Active`) loses it, and so does the passer's next
    kick before anyone else touched it. The probe prints `completed=` in its lines and a `MATCH PASSES` line (per
    team and overall, completed/passes and the share), and takes `--soccer-support=off` (the before, for A/B runs).
  - **Support spots** (`scripts/SoccerSupport.cs`, called from `SoccerTeams.Think` → `Support` after the chasers):
    while a team has the ball (`Possession.Team`; in play, its goalie holding it, or its restart; not in a kick-off),
    its midfielders and forwards other than the chaser, the dribbler and the human pick a spot (forwards first, then
    midfielders, each spaced from the spots taken before it: the defenders' home spots, the human where it stands).
    Candidates: the home spot, 3 rings of 8 points up to `SupportReachMeters` round it, the last spot, and for a forward
    three points `SupportBehindMeters` behind the opponents' last field player (`LastDefender`, up to twice the reach);
    each kept in the role's band and the field margin (`Keep`). A candidate must lie `SupportMinMeters`–`SupportMaxMeters`
    from the ball, `SupportSpacingMeters` from the spots taken, not marked (`MarkedMeters`), and be **open by the
    passer's own test** (`SoccerSupport.Open`): a low pass there beats every opponent (goalie too, at the run speed)
    by `SupportMarginSeconds` (`SoccerPlay.LineMargin`), else a lob landing there does by that plus `LobPenalty` 0.5 s.
    Score: `SupportAheadWeight` per 10 m ahead of the ball, −0.5 per 10 m from home, up to +1 for an open margin,
    +1 for a forward behind the last defender, +0.3 near the last spot (no flicker). **None open**: the least cut
    candidate when it beats the home spot's margin by `FallbackGain` 0.25 s, else the home spot. Defenders, the other
    team and a team without the ball keep their home spots; room for the human, the restart rings and the kick-off
    spots still apply on top (they act on `Spot` later, in `Step`/`Move`).
  - Why the fallback and the lob: a first version used a plain 3 m lane round the line; with the pass model (a low
    pass slows to arrive at 4 m/s, so 20 m take about 3 s, and opponents run 7 m/s after 0.35 s) nearly every line is
    cut by someone standing still in a compact shape, so almost no spot was found (seen in the scene test). The spot
    now uses the same margin as `ChoosePass`, so what it offers is what the passer will take.
  - **Bug fixed on the way**: `SoccerPlay.Lead`, `SoccerPlay.Clearance` and `MobGoalie.Punt` kept their aim with
    `field.Nearest(at, FieldInset)`, which is the field *widened* by 2 m: a lead or clearance near a line could be
    aimed 2 m outside. Now `-FieldInset` (inside, as the comments said). It did not change any of the measured matches.
  - Tunables: F7 → Mobs → Soccer → **Support spots: offering a pass with the ball** (on/off, from the ball 10–30 m,
    from home 12 m, margin 0.1 s, spacing 8 m, ahead weight 1, forwards past the last defender 4 m). Screenshot
    (local): `docs/visual/2026-11-05-soccer-support/tuning-support.png`.
  - Tests (`tests/TestRunner.SoccerSupport.cs`): a midfielder whose home line is blocked takes an open spot 10–30 m
    from the ball, ahead of it, in its band and the field, within its reach; a defender keeps its home spot; two
    players round one home spot are 8 m apart; a forward's spot lies behind the last defender, open; in the team brain
    (one step after a think) the team with the ball moves at least three supporters, at least one to an open spot,
    the others less cut than at home, all in their bands, 10–30 m from the ball and spaced, while its defenders and
    the other team stay on their home spots, and with nobody's ball everyone (but the chasers) stays home; the pass
    count's rules. The brain test failed with the support off (0 spots moved). Soccer filter 69 pass; full suite
    **293 pass, 0 fail** (the new baseline). Build 0 warnings.
  - **Matches** (90 s, fixed 60 FPS, `--spectator`, `--mob-seed=1/2/3`, the rest as in the plan's command). Before =
    the old code; `--soccer-support=off` on the new code reproduced it exactly (deterministic, the count changes
    nothing):

    | seed | before: goals, completed/passes | after: goals, completed/passes |
    |------|---------------------------------|--------------------------------|
    | 1    | 0, 1/1                          | 0, 0/3                         |
    | 2    | 0, 3/6                          | 0, 8/8                         |
    | 3    | 0, 1/3                          | 0, 6/7                         |
    | all  | **0, 5/10 (50 %)**              | **0, 14/18 (78 %)**            |

    Also 300 s with seeds 4 and 5 (off / on, both with the inset fix): passes 14+17 = 31 / 23+30 = 53, completed
    10+11 = 21 / 12+15 = 27 (68 % / 51 %), goals 1+0 = 1 / 1+1 = 2. So: clearly more passes and more completed
    passes; the share went up in the 90 s runs and down in the long ones (many more passes tried, more of them lobs to
    spots only a lob reaches); **goals did not measurably improve** (0 → 0 in the 90 s runs, 1 → 2 in 600 s, too few
    to tell). Adjustments tried: (a) the inset fix: no change in any run; (b) `SupportAheadWeight` 2: 13/22 completed
    (59 %), no goals, worse than 1, so 1 stays. No script errors in any run.
  - For the next tasks: goals stay rare (a few per 10 minutes); what limits them looks like the shooting and the
    dribbling against a compact defence rather than the support. Low passes are slow (`PassArriveSpeed` 4 m/s), so
    most lines count as cut, which keeps passes few; `PassArriveSpeed`, `LobPenalty` or a low-only support test are the
    next knobs if the user wants more passing. Not smoke-tested; how the support runs look is for the user to judge
    in play (F7 → Soccer → Support spots toggles them).

- **Task 6 (physics-side tests)**:
  - New `tests/TestRunner.SoccerPhysics.cs` (filter `Soccer physics`), scene tests on the real match scene with the **physics
    engine stepping**, unlike the goalie tests (which move the ball by hand): catching and the ball's stun come from the
    engine's contact (`Pumpkins.OnContact` on a player's capsule), and where a header or slide sends the ball only shows
    once it flies on under the engine. `PhysicsScene` keeps the `Pumpkins` node (the ball, its ground patch and the players'
    capsules are its children) in the physics space (`ProcessMode.Always`, its own processing off) while the rest of the
    scene is disabled, and steps everything from the tree's `physics_frame` signal, once per physics tick before the engine
    steps: `Pumpkins._Process`, `Mobs._Process`, `Pumpkins._PhysicsProcess`. Between runs `PhysicsServer3D.SetActive(false)`,
    so the ball never moves unstepped; deterministic in ticks (awaiting process frames would not be: the ticks per frame
    vary with the load). A failed check inside a tick fails the test through the run's task (a signal handler would
    swallow it and hang the run). `Send` lets a tick pass with the ball lying where it is put before sending it off:
    otherwise a capsule left where the scene's last frame had it can overlap the teleported ball and throw it at 25 m/s
    (seen in a first version: a "side" ball stunned a player 3 m away). The human is on team 0, every field player starts
    40 m and more from the centre spot, where the tests play.
  - Tests: *a ball coming gently (8 m/s, over the 6 m/s stun speed) at a field player's front, rolling or at its chest, is
    caught without a stun and becomes its dribble* (rolling: the chaser takes it within its control reach before it meets
    the body; at the chest it meets the body first, `Pumpkins.Catches`, checked through the ball's touches, and is taken
    once settled at the feet; then half a second of dribbling, the ball in front within reach); *the same ball fast (16 m/s)
    at its front, or gentle (8 m/s) at its back, stuns it* (one `SkeletonHit`, no dribble, the ball still behind at the
    contact); *a jumping NPC meets a lob with its head and the ball flies off to the header's aim* (the NPC's own jump
    decision; launched within 1° of the event's aim, still within 3° and 80 % of its speed a tenth of a second on, so not
    knocked off by its own capsule, and lands within 1 m + 10 % of the aim); *a slide's foot knocks the real ball on along
    the slide* (one `TackledBall`, `SlideBallHits` 1, the ball over 2 m on within the spread in half a second, the slider
    not stunned); *a kick whose contact finds the ball out of reach leaves it where it lies and raises one air kick* (the
    human's charged kick at a ball 1.5 m beyond `KickReach`: one swing, one `AirKicked`, no `Kicked`, the ball not moved by
    1 mm); and a unit test of the fix below.
  - **Not tested: a gentle ball from the side.** A player turns to the ball at 360°/s and takes a gentle one into its
    dribble once it is in its front half within its control reach, so a ball from the side is a race between the turn and
    the ball (at 110°, 1.6 m, 9 m/s it became a dribble). The test uses a ball from behind, which meets the body well before a
    quarter turn, and checks the ball was still behind at the contact.
  - **Bug found and fixed**: a ball caught at the chest dropped past the dribble height falling at 4–5 m/s; the player took
    it into its dribble then, its next bounce carried it over `DribbleHeight` again, the dribble was lost and the catcher
    couldn't take the ball back for `RegainSeconds` (0.8 s); in the test this repeated twice while the ball bounced in front
    of it. Cause: `SoccerDribble.Controls` only looked at the ball's height, not at its bounce. Now it also needs
    `SoccerDribble.Settled`: the ball moves up or down slower than √(g · `DribbleHeight`) (2 m/s), so even a bounce keeping all
    its speed lifts it to half the dribble height. The chest-caught ball is now taken after about 3 s of bouncing (the ball
    keeps 75 % of its speed a bounce; one bounce in front of the player kept about all of it, an engine artefact of the height-field
    contact, not the player's capsule: the ball wasn't touching it). Both the scene test and the unit test failed on the old
    code. Rolling balls and passes (3° up) are unaffected.
  - Each new test ran 5 times in a row (filter `Soccer physics`, 6 tests, about 15 s): 6 pass every time. Soccer filter
    **75 pass**; full suite **299 pass, 0 fail** (the new baseline; the `--mob-kind=ghost` error is a test's expected one).
    Build 0 warnings.
  - Match (90 s, fixed 60 FPS, the plan's command, no `--spectator`): goals 0, passes 6 (5 completed, 83 %), kicks 10, lobs 7,
    possession changes 28, slides 2, ball tackles 2, body tackles 1, kick stuns 2, headers 18, keeper catches 1, score 0:0,
    no script errors. The same run on the old code: passes 4 (3 completed), kicks 8, possession changes 39, body tackles 2,
    keeper catches 2, headers 17, goals 0. No new tunables. Not smoke-tested.
  - For the next tasks: task 7's overview can say a ball is taken into a dribble only once low **and done bouncing**
    (`SoccerDribble.Settled`). `PhysicsScene` (in the new test file) is the harness for any later test that needs the real
    ball against the players' bodies.

- **Catch trap (inline, after task 6, 2026-11-05)**: task 6's fix (a ball is
  taken into a dribble only once it is done bouncing, `SoccerDribble.Settled`)
  left a ball caught at the chest bouncing for about 2.7 s before it became
  the catcher's dribble, against the user's wish that a caught ball goes into
  the dribble. A catch (`Pumpkins.Catches`: a field player, not jumping, the
  ball in its front half, no faster against it than `ControlSpeed`) now traps
  the ball for `Pumpkins.TrapSeconds` (1.5 s): rises off the ground (its
  bottom under `TrapHeight` 0.3 m) are cut, so it settles at once; any launch
  ends the trap. The chest-catch scene test now also requires the dribble
  within 1 s of the catch (2.68 s without the trap: fails; with it: passes).
  Full suite 299 pass, 0 fail.

- **Task 7 (docs)**:
  - `docs/soccer.md`: *How it works now* at the top (after the intro, before *Decisions*): the match (sides, kick-off,
    goals and the ghost's return, out of play, the teleport, possession), the team brain, dribbling (the spring,
    taking and losing, `Settled`, the catch's trap), kicks (plan, charge, swing, contact, launch, misses, NPC
    decisions, the goalie), headers, slides and stuns, the human (controls and rules), sounds, the debug view and a
    table of where the code lives; every tunable by its `SoccerSettings` name and F7 section, the ones without a
    panel row said to be so. *Decisions* says it is the plan as agreed; the task and revision notes sit under
    *History: notes from the tasks and the user's revisions*, left as written. Its task 7 box is ticked for the docs;
    the smoke-test half is a separate open box pointing at task 8 here.
  - `docs/spooky-mobs.md`: a *Now* section at the top (field players in two teams, goalies, mummies round the pitch,
    the tree gone, Death walking round the field, the ghost returning only scored balls, the old planner gone);
    the stale *Behaviours* bullets rewritten (the ball, the goals, the goalies, the ghost's fetch and song, the
    zombie's passing, the stun's sources), *Decisions* bullets on the utility planner, "watched", the senses and the
    spawn mix marked as history, the rig section updated (both skeletal kinds rigged, the charge, slide and jump
    layers), *Phase 2* marked as superseded. Task notes untouched.
  - `docs/done.md`: the soccer blurb that sat above the file's intro moved into *Gameplay* as a `[X]` item in the
    file's style.
  - `README.md`: fixed against the code: the human is never stunned (the catch sentence now speaks of players),
    play goes on the moment the ghost sets the scored ball down (not a kick-off by the conceding team), the Mobs tab
    has no skeleton "ball play" any more (a Soccer page instead), and the match probe's output and flags
    (`--mob-seed`, `--soccer-report`).
  - **Found in the code, not changed** (for the user; task 8 may take the first):
    - The pause menu's Match tab text (`SettingsMenu.cs`, the label under *Your team*) is out of date: "hold/release
      LMB to kick" (no tap, Space or B) and "Wait for the ghost to place restart balls." (restart balls are
      teleported now; the ghost only brings scored balls).
    - Stale code comments: `SoccerTeams`' class summary ("dribbling uses touches and a weak assist"); `MobUtility`
      (gone) named in `SoccerTeams.GoalieHas`, `Pumpkins._Process`, `MobSenses` and `MobGoalie`'s class summary, which
      also says the goalie kicks toward the field centre; `Ghosts`' summary says it sings; `SoccerMatch.Ball`'s note
      says a scored ball "lies anew as a new ball" (the ghost returns the same ball); `SoccerPossession`'s summary has
      "Death, in no team until task 5"; `SoccerHuman.Step`'s comment says the ghost brings the restart ball.
    - Dead code: in `SoccerTeams.Step`'s job loop the branch `if (chaser && hasBall) store.Spot[i] = Landing(...)`
      can't run (the same condition `continue`s just above; `MobAction.Chase` handles a flying ball through
      `SoccerPlay.Intercept`); `Pumpkins.Throw` has no caller.
    - `SoccerRestart.Plan` gives a kick-in to team 0 when the last touch was nobody's team (only Death's hit in
      `--spectator` can do that).
  - Checked: `dotnet build` (docs only, no code touched); no launches, no tests run (nothing to break).
- **Task 8 (smoke test)**:
  - `tests/SmokeTest.cs`: every step is tagged soccer or spectator. The meadow steps that need Death as the player
    (`movement`, `origin`, `teleports`, `boulders`, `time`) run only with `--spectator`; the others run in the match.
    A plain run skips the spectator steps (and says so), `--spectator` skips the soccer ones; a step of the other
    mode in `--only` is reported before anything runs. New soccer steps: `run` (WASD at 1.5 times an NPC's pace, the
    view on the figure), `jump`, `slide`, `pass` (a tap of LMB passes to the team-mate in front), `kick` (half and
    full charge kick at their speeds), `team` (Esc, Match, Play for: the team switches and back). The step table
    in `CLAUDE.md` lists the mode of each step.
  - Checked: `dotnet build` (no warnings). **Not run** (agents don't run the smoke test); the new steps are unverified.
  - For the user, in this order (`<godot>` is the Godot binary):
    - `<godot> --path . res://tests/smoke_test.tscn -- --windowed --only=run,jump,slide,pass,kick,team`
    - `<godot> --path . res://tests/smoke_test.tscn -- --windowed` (soccer steps)
    - `<godot> --path . res://tests/smoke_test.tscn -- --windowed --spectator` (meadow steps)
