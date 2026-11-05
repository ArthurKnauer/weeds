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

- [ ] A goalie (`MobGoalie`) catches a ball reaching its hands in its zone
  when slow enough (sure below `KeeperCatchSure`, chance falling to 0 at
  `KeeperCatchMax`, drawn from its stream), carries it (`Pumpkins.Carry`,
  held in front at chest height), holds it `KeeperHoldSeconds` (1–2 s) with
  its team in possession, then punts upfield (a lob `ClearanceMeters` on,
  within the field). Nobody can kick, tackle, head or dribble a held ball;
  it can't go out or score while held; a stunned goalie drops it.
- [ ] Tests (scene tests where physics matters): a slow ball is caught and
  punted upfield after the hold; a fast shot is not caught; the held ball
  can't be taken.
- [ ] Note the match numbers: goals must not drop to none over a few runs
  (if they do, the catch speeds are too generous: tune them down).

### 5. Attacking support and pass completion

- [ ] Measure first: the match probe counts **completed passes** (the
  receiver or a team-mate of the passer takes the ball next, before an
  opponent or an out) and their share, per team. Baseline: three 90 s runs
  with different seeds (`--mob-seed` or the fixture's seed option, whatever
  exists; add one if needed), goals, passes, completed share.
- [ ] Support spots when a team has the ball (`SoccerTeams.Think`): the
  non-chasing midfielders and forwards move to spots that offer an open
  passing line from the ball (no opponent near the line), 10–30 m away,
  ahead of the ball where possible, spread out (not two in one spot), inside
  the field, within their role's band; forwards run into space behind the
  opponents' last defender (no offside). Defenders hold their shape.
  Tunables in a new F7 section.
- [ ] Tests: support spots have open lines and stay in their bands; two
  players don't share a spot.
- [ ] Measure again the same way; report the before/after table. More
  completed passes and goals are the aim; if they don't improve, say so.

### 6. Physics-side tests

- [ ] Scene tests (like `SoccerTakerCarries` in
  `tests/TestRunner.SoccerRules.cs`) for: a ball rolled gently into a field
  player's front is caught (no stun) and becomes its dribble; the same ball
  fast, or from the side, stuns; a jumping NPC meeting a lob heads it and
  the ball leaves toward the header's aim; a slide's foot knocks a real ball;
  a kick's contact out of reach records nothing (the ball stays).
- [ ] Any bug these find is fixed (say so in the notes).

### 7. Docs

- [ ] `docs/soccer.md`: a "How it works now" overview at the top (a page or
  two: the match flow, the team brain, dribbling, kicks, passes, headers,
  slides, restarts, the human's controls and rules, the debug view, where
  the code lives), so a reader needn't go through the revision notes; the
  notes stay below as history. Task 7 of its plan ticked.
- [ ] `docs/spooky-mobs.md` and `docs/done.md` brought up to date with soccer.

### 8. Smoke test

- [ ] `tests/smoke_test.tscn` and its steps: the meadow steps that assume the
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
