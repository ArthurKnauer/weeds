using System;
using Godot;

namespace Meadow.Tests;

// Tests of the teams (scripts/SoccerFormation.cs, scripts/SoccerTeams.cs; docs/soccer.md, task 2): the sides from
// the goalies' table, the home spots (formation, ball shift, push, bands, mirrored), the kick-off spots, the
// chaser and its hysteresis, possession and its grace, the spawn at the kick-off spots, one chaser per team, the
// kick-off after a goal, keeping inside the field, the dead zone and separation, the chaser's aim, and the rig
// playing a sideways step sideways. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    // A real pitch, rotated and shifted: the store holds scene positions, the field world ones.
    private static readonly PlayingField SoccerField = new(new Vector2(120f, -80f), 0.9f, 105f, 68f);
    private static readonly Vector2 SoccerOffset = new(100f, -50f);

    private static bool Near(Vector2 a, Vector2 b, float tolerance = 1e-3f) => a.DistanceTo(b) <= tolerance;

    [Test("Soccer: the skeletons keep goal 0 and attack goal 1, the zombies the other way round, from the goalies' table")]
    private static void SoccerSides()
    {
        int skeletons = SoccerTeams.TeamOf(MobKind.Skeleton), zombies = SoccerTeams.TeamOf(MobKind.Zombie);
        Check(MobGoalie.Keepers[SoccerTeams.Defends(skeletons)] == MobKind.Skeleton && SoccerTeams.Attacks(skeletons) == 1,
            $"skeletons: team {skeletons} attacks goal {SoccerTeams.Attacks(skeletons)}");
        Check(MobGoalie.Keepers[SoccerTeams.Defends(zombies)] == MobKind.Zombie && SoccerTeams.Attacks(zombies) == 0,
            $"zombies: team {zombies} attacks goal {SoccerTeams.Attacks(zombies)}");
        Check(SoccerTeams.TeamOf(MobKind.Mummy) == -1, "the mummies are in a team");
        // The own frame: 1 along is the line of the goal attacked, 0 across the left touchline facing it.
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(SoccerField, 1);
        Check(Near(SoccerFormation.ToWorld(SoccerField, 1, new Vector2(1f, 0.5f)), line), "1 along isn't the goal attacked");
        Vector2 left = SoccerFormation.ToWorld(SoccerField, 1, new Vector2(0.5f, 0f)) - SoccerField.Centre;
        Vector2 facing = -inward;
        float turn = MobBrain.WrapAngle(MobBrain.HeadingTo(left, 0f) - MobBrain.HeadingTo(facing, 0f));
        Check(Mathf.IsEqualApprox(turn, Mathf.Pi / 2f), $"0 across lies {Mathf.RadToDeg(turn):F0}° from facing the goal attacked, expected 90° (left)");
        Check(Near(SoccerFormation.ToTeam(SoccerField, 1, SoccerFormation.ToWorld(SoccerField, 1, new Vector2(0.3f, 0.8f))), new Vector2(0.3f, 0.8f)),
            "the own frame doesn't come back");
    }

    [Test("Soccer: a home spot is the formation spot shifted by a share of the ball's offset, pushed up or back by possession, kept in its band and the field, mirrored for the other team")]
    private static void SoccerHomeSpots()
    {
        var settings = new SoccerSettings();
        PlayingField f = SoccerField;
        Vector2 Team(int attacks, Vector2 world) => SoccerFormation.ToTeam(f, attacks, world);
        Vector2 Ball(int attacks, float along, float across) => SoccerFormation.ToWorld(f, attacks, new Vector2(along, across));
        foreach (int attacks in new[] { 0, 1 })
        {
            // The ball on the centre spot and nobody's: the formation itself.
            for (int r = 0; r < SoccerFormation.Roles; r++)
            {
                Vector2 home = SoccerFormation.Home(f, attacks, (SoccerRole)r, f.Centre, SoccerStance.Loose, settings);
                Check(Near(Team(attacks, home), SoccerFormation.Spots[r]), $"attacking {attacks}, {(SoccerRole)r} stands at {Team(attacks, home)}");
            }
            SoccerRole mid = SoccerRole.LeftCentreMid;
            Vector2 spot = SoccerFormation.Spots[(int)mid];
            // 20 m toward the goal attacked: 0.55 · 20 m along; 10 m to the right: 0.3 · 10 m across, a wide one 0.15 · 10 m.
            Vector2 moved = Team(attacks, SoccerFormation.Home(f, attacks, mid, Ball(attacks, 0.5f + 20f / 105f, 0.5f + 10f / 68f), SoccerStance.Loose, settings));
            Check(Mathf.IsEqualApprox((moved.X - spot.X) * 105f, 11f, 1e-3f) && Mathf.IsEqualApprox((moved.Y - spot.Y) * 68f, 3f, 1e-3f),
                $"attacking {attacks}: the ball 20 m on and 10 m right moved the mid {(moved - spot) * new Vector2(105f, 68f)} m");
            Vector2 wide = Team(attacks, SoccerFormation.Home(f, attacks, SoccerRole.LeftMid, Ball(attacks, 0.5f, 0.5f + 10f / 68f), SoccerStance.Loose, settings));
            Check(Mathf.IsEqualApprox((wide.Y - SoccerFormation.Spots[(int)SoccerRole.LeftMid].Y) * 68f, 1.5f, 1e-3f), $"the wide mid moved {(wide.Y - 0.12f) * 68f} m across");
            // With the ball 10 m up, without it 5 m back.
            float up = Team(attacks, SoccerFormation.Home(f, attacks, mid, f.Centre, SoccerStance.Attacking, settings)).X;
            float back = Team(attacks, SoccerFormation.Home(f, attacks, mid, f.Centre, SoccerStance.Defending, settings)).X;
            Check(Mathf.IsEqualApprox((up - spot.X) * 105f, 10f, 1e-3f) && Mathf.IsEqualApprox((spot.X - back) * 105f, 5f, 1e-3f),
                $"pushed up {(up - spot.X) * 105f} m, dropped back {(spot.X - back) * 105f} m");
            // The bands: a forward never drops below half way, a defender never goes beyond 45 %.
            float forward = Team(attacks, SoccerFormation.Home(f, attacks, SoccerRole.LeftForward, Ball(attacks, 0f, 0.5f), SoccerStance.Defending, settings)).X;
            float defender = Team(attacks, SoccerFormation.Home(f, attacks, SoccerRole.LeftCentreBack, Ball(attacks, 1f, 0.5f), SoccerStance.Attacking, settings)).X;
            Check(Mathf.IsEqualApprox(forward, 0.5f) && Mathf.IsEqualApprox(defender, 0.45f), $"the forward at {forward}, the defender at {defender}");
            // A ball beyond the touchline: the full-back stays 3 m inside.
            Vector2 back3 = SoccerFormation.Home(f, attacks, SoccerRole.LeftBack, Ball(attacks, 0.5f, -0.5f), SoccerStance.Loose, settings);
            Check(f.Contains(back3, 3f - 1e-3f), $"the full-back at {Team(attacks, back3)} is less than 3 m inside");
        }
        // Mirrored: the same situation seen by the other team is the point reflection through the centre.
        Vector2 ball = f.At(0.7f, 0.2f);
        Vector2 a = SoccerFormation.Home(f, 0, SoccerRole.RightMid, ball, SoccerStance.Attacking, settings);
        Vector2 b = SoccerFormation.Home(f, 1, SoccerRole.RightMid, 2f * f.Centre - ball, SoccerStance.Attacking, settings);
        Check(Near(a - f.Centre, f.Centre - b), $"not mirrored: {a - f.Centre} and {b - f.Centre}");
    }

    [Test("Soccer: kick-off spots lie in the own half, out of the centre circle, but for the kicking team's two forwards beside the ball")]
    private static void SoccerKickOffSpots()
    {
        foreach (int team in new[] { 0, 1 })
            foreach (bool kicking in new[] { false, true })
                for (int r = 0; r < SoccerFormation.Roles; r++)
                {
                    Vector2 spot = SoccerTeams.KickOffSpot(SoccerField, team, r, kicking);
                    Vector2 own = SoccerFormation.ToTeam(SoccerField, SoccerTeams.Attacks(team), spot);
                    Check(own.X < 0.5f && SoccerField.Contains(spot, 3f), $"team {team} {(SoccerRole)r}: at {own}, not in its own half well inside the field");
                    float fromCentre = spot.DistanceTo(SoccerField.Centre);
                    bool forward = SoccerFormation.LineOf((SoccerRole)r) == SoccerLine.Attack;
                    if (kicking && forward)
                        Check(fromCentre < 4f, $"team {team}'s kicking {(SoccerRole)r} stands {fromCentre:F1} m from the ball");
                    else
                        Check(fromCentre >= SoccerFormation.CentreCircleRadius + SoccerFormation.KickOffCircleMargin - 1e-3f,
                            $"team {team} {(SoccerRole)r} stands in the centre circle ({fromCentre:F1} m)");
                }
    }

    [Test("Soccer: the chaser is the one sooner at the ball; another takes over only when sooner by 20 % and 2 m")]
    private static void SoccerChaserChoice()
    {
        float inf = float.PositiveInfinity, margin = 2f / 9f;
        Check(SoccerTeams.ChooseChaser([3f, 2f, 5f], -1, 0.2f, margin) == 1, "nobody chasing: not the soonest");
        Check(SoccerTeams.ChooseChaser([inf, inf], -1, 0.2f, margin) == -1, "nobody can go, yet one was picked");
        Check(SoccerTeams.ChooseChaser([3f, 2.7f], 0, 0.2f, margin) == 0, "a chaser 10 % later lost the chase");
        Check(SoccerTeams.ChooseChaser([0.5f, 0.35f], 0, 0.2f, margin) == 0, "a chaser 30 % but only 1.35 m later lost the chase");
        Check(SoccerTeams.ChooseChaser([3f, 2f], 0, 0.2f, margin) == 1, "one 33 % and 9 m sooner didn't take over");
        Check(SoccerTeams.ChooseChaser([inf, 4f], 0, 0.2f, margin) == 1, "a chaser that can't go (stunned) kept the chase");
        // Two runners closing on the ball side by side: the chaser doesn't flicker between them.
        int chaser = -1, changes = 0;
        for (int n = 0; n < 200; n++)
        {
            float wobble = 0.1f * MathF.Sin(n * 0.7f);
            int next = SoccerTeams.ChooseChaser([2f + wobble, 2f - wobble], chaser, 0.2f, margin);
            changes += next != chaser && chaser >= 0 ? 1 : 0;
            chaser = next;
        }
        Check(changes == 0, $"the chaser changed {changes} times between two runners side by side");
    }

    [Test("Soccer: possession goes to the team that touched the ball last once it has stood for the grace; an untouched ball and a new one are nobody's")]
    private static void SoccerPossessionGrace()
    {
        SoccerPossession p = SoccerPossession.None;
        const float dt = 1f / 60f, grace = 0.5f, loose = 4f;
        var ball = new KickablePumpkin(7, Vector2.Zero, PumpkinState.Resting);
        void Run(KickablePumpkin b, int team, float seconds)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += dt)
                p.Update(b, team, dt, grace, loose);
        }
        Run(ball, -1, 1f);
        Check(p.Team == -1, $"a ball nobody touched is team {p.Team}'s");
        var kicked = ball with { State = PumpkinState.Flying, LastHitter = 3 };
        Run(kicked, 0, 0.3f);
        Check(p.Team == -1, "possession flipped within the grace");
        Run(kicked with { State = PumpkinState.Loose }, 0, 0.3f);
        Check(p.Team == 0, $"after the grace it is team {p.Team}'s, expected 0");
        // A quick touch by the other team, answered within the grace, doesn't flip it.
        Run(kicked with { LastHitter = 11 }, 1, 0.2f);
        Run(kicked with { LastHitter = 3 }, 0, 0.6f);
        Check(p.Team == 0, "a touch answered within the grace flipped it");
        // The same player kicking again is a touch too (the ball flies anew).
        Run(kicked with { LastHitter = 11 }, 1, 0.6f);
        Check(p.Team == 1, "the other team's touch didn't take it");
        Run(kicked with { LastHitter = 11, State = PumpkinState.Loose }, 1, 3f);
        Run(kicked with { LastHitter = 11, State = PumpkinState.Flying }, 1, 0.5f);
        Check(p.Team == 1 && p.Since < 1f, $"the same kicker kicking again wasn't a touch ({p.Since:F1} s since)");
        // Untouched for 4 s: nobody's.
        Run(kicked with { LastHitter = 11, State = PumpkinState.Loose }, 1, 4.1f);
        Check(p.Team == -1, $"a ball untouched for 4 s is team {p.Team}'s");
        // The player's hit (no team) makes it nobody's after the grace; a new ball (a goal) at once.
        Run(kicked with { LastHitter = 3 }, 0, 1f);
        Run(kicked with { LastHitter = PumpkinKicks.PlayerHitter }, -1, 0.6f);
        Check(p.Team == -1, "the player's hit left it with a team");
        Run(kicked with { LastHitter = 3 }, 0, 1f);
        p.Update(ball with { Id = 8 }, -1, dt, grace, loose);
        Check(p.Team == -1, "a new ball kept the old possession");
    }

    // A field with both teams lined up for the kick-off (and the mummies round it), and senses with one ball.
    private static MobStore SoccerTeamsStore(int seed = 3)
    {
        var settings = new MobSpawnSettings { Field = SoccerField };
        return MobSpawning.Refill(null, settings, Vector2.Zero, seed, SoccerOffset);
    }

    private static MobSenses SoccerSenses(KickablePumpkin ball) => new()
    {
        Field = SoccerField, WorldOffset = SoccerOffset, Player = new Vector2(1e4f, 1e4f),
        Balls = [ball], BallCount = 1, BallDeceleration = 1.2f, BallGravity = 9.8f,
    };

    // Steps the brain `seconds` long, each mob moved by its whole wanted step (no world to stop it).
    private static void SoccerRun(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float seconds)
    {
        const float dt = 1f / 60f;
        for (float t = 0f; t < seconds - 1e-4f; t += dt)
        {
            MobBrain.Decide(store, kinds, senses, dt);
            for (int i = 0; i < store.Count; i++)
            {
                store.Velocity[i] = store.Desired[i] / dt;
                store.Position[i] += store.Desired[i];
            }
        }
    }

    [Test("Soccer: the field fill puts each team's ten at their kick-off spots, each with its own role, facing the goal it attacks")]
    private static void SoccerSpawnsAtKickOff()
    {
        MobStore store = SoccerTeamsStore();
        Span<int> roles = stackalloc int[SoccerTeams.Count * SoccerFormation.Roles];
        for (int i = 0; i < store.Count; i++)
        {
            int team = SoccerTeams.TeamOf(store.Kind[i]);
            if (team < 0 || store.Goal[i] >= 0)
            {
                Check(store.Role[i] == -1, $"a {store.Kind[i]} (goal {store.Goal[i]}) has role {store.Role[i]}");
                continue;
            }
            int role = store.Role[i];
            Check(role is >= 0 and < SoccerFormation.Roles, $"field player {i} has role {role}");
            roles[team * SoccerFormation.Roles + role]++;
            Vector2 spot = SoccerTeams.KickOffSpot(SoccerField, team, role, team == SoccerMatch.FirstKickOff);
            Check(Near(store.Position[i] + SoccerOffset, spot), $"team {team} {(SoccerRole)role} at {store.Position[i] + SoccerOffset}, its spot {spot}");
            float facing = MobBrain.HeadingTo(-MobGoalie.GoalOf(SoccerField, SoccerTeams.Attacks(team)).Inward, 0f);
            Check(Mathf.IsEqualApprox(store.Heading[i], facing, 1e-4f), $"team {team} {(SoccerRole)role} faces {store.Heading[i]}, not its goal");
        }
        foreach (int count in roles)
            Check(count == 1, "a role is missing or doubled");
    }

    [Test("Soccer: a fresh game's kick-off is the human's team's (either), the human's spot is by the ball, and any later kick-off clears that")]
    private static void SoccerHumanKicksOffTheGame()
    {
        var settings = new MobSpawnSettings { Field = SoccerField };
        foreach (int team in (ReadOnlySpan<int>)[0, 1])
        {
            MobStore store = MobSpawning.Refill(null, settings, Vector2.Zero, 3, SoccerOffset, team);
            SoccerMatch match = store.Soccer;
            Check(match.Phase == SoccerPhase.KickOff && match.KickingTeam == team, $"a game with the human on team {team} must open with its kick-off (kicking {match.KickingTeam})");
            // The kicking team's forwards stand beside the ball, the other team's are out of the circle.
            for (int i = 0; i < store.Count; i++)
                if (store.Role[i] == (int)SoccerRole.LeftCentreMid && SoccerTeams.TeamOf(store.Kind[i]) == team)
                    Check(Near(store.Spot[i], SoccerTeams.KickOffSpot(SoccerField, team, store.Role[i], true)), "the kicking team stands on its kicking spots");
            Vector2 spot = SoccerTeams.HumanKickOffSpot(SoccerField, team);
            Check(Mathf.IsEqualApprox(spot.DistanceTo(SoccerField.Centre), SoccerTeams.HumanKickOffGap, 1e-3f), "the human stands by the ball");
            for (int i = 0; i < store.Count; i++)
                if (store.Role[i] >= 0 && SoccerTeams.TeamOf(store.Kind[i]) == team)
                {
                    float touching = PumpkinKicks.Radius + MobKindSettings.Defaults()[(int)store.Kind[i]].Radius * store.Scale[i];
                    Check(SoccerTeams.HumanKickOffGap > touching + 0.1f, $"the human's {store.Kind[i]} at the kick-off touches the ball ({touching:F2} m)");
                }
            Vector2 own = SoccerFormation.ToTeam(SoccerField, SoccerTeams.Attacks(team), spot);
            Check(own.X < 0.5f, "the human's kick-off spot is on its own side of the centre spot");
            match.HumanStart = true;
            match.Scored(SoccerTeams.Defends(1 - team)); // the other team scored: this team kicks off again, by the usual rule
            Check(!match.HumanStart, "a kick-off after a goal must not place the human by the ball");
        }
        MobStore plain = MobSpawning.Refill(null, settings, Vector2.Zero, 3, SoccerOffset);
        Check(plain.Soccer.KickingTeam == SoccerMatch.FirstKickOff, "with no human the skeletons kick off, as before");
    }

    [Test("Soccer: with a human taking the game's kick-off no NPC takes it, however long the wait; the human's touch starts the play")]
    private static void SoccerHumanOnlyKickOff()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        foreach (int team in (ReadOnlySpan<int>)[0, 1])
        {
            var settings = new MobSpawnSettings { Field = SoccerField };
            MobStore store = MobSpawning.Refill(null, settings, Vector2.Zero, 3, SoccerOffset, team);
            int human = SoccerHuman.Select(store, team);
            Check(human >= 0, "no human slot");
            store.Soccer.HumanStart = true; // as Mobs sets it after Select
            store.Position[human] = SoccerTeams.HumanKickOffSpot(SoccerField, team) - SoccerOffset;
            var ball = new KickablePumpkin(1, SoccerField.Centre - SoccerOffset, PumpkinState.Resting);
            MobSenses senses = SoccerSenses(ball);
            float limit = store.Soccer.Settings.KickOffTimeout * 5f;
            for (float t = 0f; t < limit; t += 0.5f)
            {
                SoccerRun(store, kinds, senses, 0.5f);
                Check(store.Soccer.Phase == SoccerPhase.KickOff, $"team {team}: play started at {t:F1} s without the human's touch");
                for (int i = 0; i < store.Count; i++)
                    // (the human itself reaches for the ball; it is no NPC)
                    Check(i == human || store.Role[i] < 0 || store.Action[i] is not (MobAction.Chase or MobAction.Dribble), $"team {team}: NPC {i} ({store.Kind[i]}, role {store.Role[i]}, {store.Action[i]}) went for the ball at {t:F1} s");
            }
            Check(store.Soccer.KickOffReady, "the kick-off was never ready for the human's kick");
            // Team 0's human kicks; team 1's dribbles off: the ball merely rolls, nobody's hit on it, and play starts too.
            KickablePumpkin moved = team == 0 ? ball with { State = PumpkinState.Flying, LastHitter = store.Id[human] }
                : ball with { State = PumpkinState.Loose, Velocity = new Vector2(2f * SoccerTeams.KickOffMoveSpeed, 0f) };
            SoccerRun(store, kinds, SoccerSenses(moved), 0.1f);
            Check(store.Soccer.Phase == SoccerPhase.Play, team == 0 ? "the human's touch didn't start the play" : "the ball moving didn't start the play");
        }
    }

    // The mobs of `team` chasing (kicking) and playing.
    private static (int Kicking, int Playing) SoccerJobs(MobStore store, int team)
    {
        int kicking = 0, playing = 0;
        for (int i = 0; i < store.Count; i++)
        {
            if (store.Role[i] < 0 || SoccerTeams.TeamOf(store.Kind[i]) != team)
                continue;
            kicking += store.Action[i] is MobAction.Chase or MobAction.Dribble ? 1 : 0;
            playing += store.Action[i] == MobAction.Play ? 1 : 0;
        }
        return (kicking, playing);
    }

    [Test("Soccer: in play exactly one field player per team goes for the ball, the one nearest it; the rest go to their home spots facing the ball")]
    private static void SoccerOneChaserPerTeam()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobStore store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        Vector2 ballAt = SoccerField.At(0.62f, 0.3f) - SoccerOffset;
        MobSenses senses = SoccerSenses(new KickablePumpkin(1, ballAt, PumpkinState.Resting));
        SoccerRun(store, kinds, senses, 0.1f);
        for (int team = 0; team < SoccerTeams.Count; team++)
        {
            (int kicking, int playing) = SoccerJobs(store, team);
            Check(kicking == 1 && playing == SoccerFormation.Roles - 1, $"team {team}: {kicking} go for the ball, {playing} to their spots");
            int nearest = -1;
            for (int i = 0; i < store.Count; i++)
                if (store.Role[i] >= 0 && SoccerTeams.TeamOf(store.Kind[i]) == team
                    && (nearest < 0 || store.Position[i].DistanceTo(ballAt) < store.Position[nearest].DistanceTo(ballAt)))
                    nearest = i;
            Check(store.Action[nearest] == MobAction.Chase, $"team {team}'s chaser isn't the one nearest the ball");
        }
        // A few seconds on, the others stand near their home spots facing the ball (the ball held still). An opponent's feet
        // nearer the still ball than its dribbler's take the dribble (SoccerDribble.Stealer), which turns both teams' shape:
        // at least 8 s after the last steal.
        float run = 0f, quiet = 0f;
        while ((run < 8f || quiet < 8f) && run < 30f)
        {
            int steals = store.Soccer.Steals;
            SoccerRun(store, kinds, senses, 0.1f);
            run += 0.1f;
            quiet = store.Soccer.Steals == steals ? quiet + 0.1f : 0f;
        }
        for (int i = 0; i < store.Count; i++)
        {
            if (store.Action[i] != MobAction.Play)
                continue;
            Vector2 at = store.Position[i] + SoccerOffset;
            Check(at.DistanceTo(store.Spot[i]) < store.Soccer.Settings.StartMeters + 0.5f, $"{store.Kind[i]} {(SoccerRole)store.Role[i]} stands {at.DistanceTo(store.Spot[i]):F1} m off its spot");
            float toBall = MobBrain.HeadingTo(ballAt - store.Position[i], 0f);
            Check(MathF.Abs(MobBrain.WrapAngle(store.Heading[i] - toBall)) < 0.2f, $"{store.Kind[i]} {(SoccerRole)store.Role[i]} doesn't face the ball");
        }
    }

    [Test("Soccer: a goal calls a kick-off: everyone runs back to their kick-off spot, the team that conceded kicks off once all are near or after the timeout, the other stays out of the circle until the ball is touched")]
    private static void SoccerKickOffAfterGoal()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobStore store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        // Play a while round a ball in the skeletons' half, then the skeletons concede into goal 0.
        var ball = new KickablePumpkin(1, SoccerField.At(0.8f, 0.6f) - SoccerOffset, PumpkinState.Resting);
        SoccerRun(store, kinds, SoccerSenses(ball), 2f);
        store.Soccer.BallId = 1;
        store.Soccer.Scored(SoccerTeams.GoalAt(SoccerField, MobGoalie.GoalOf(SoccerField, 0).Line));
        int conceded = SoccerTeams.TeamOf(MobKind.Skeleton);
        Check(store.Soccer.Phase == SoccerPhase.KickOff && store.Soccer.KickingTeam == conceded, $"team {store.Soccer.KickingTeam} kicks off, expected {conceded}");
        // The scored ball glows (flying), then lies anew on the centre spot as a new ball.
        SoccerRun(store, kinds, SoccerSenses(ball with { State = PumpkinState.Flying, LastHitter = 5 }), 0.3f);
        var fresh = new KickablePumpkin(2, SoccerField.Centre - SoccerOffset, PumpkinState.Resting);
        MobSenses senses = SoccerSenses(fresh);
        SoccerRun(store, kinds, senses, 0.5f);
        Check(!store.Soccer.KickOffReady, "the kick-off was taken before the teams lined up");
        for (int team = 0; team < SoccerTeams.Count; team++)
            Check(SoccerJobs(store, team).Kicking == 0, $"team {team} chases the ball before the kick-off");
        float waited = 0f;
        while (!store.Soccer.KickOffReady && waited < 20f)
        {
            SoccerRun(store, kinds, senses, 0.1f);
            waited += 0.1f;
        }
        Check(store.Soccer.KickOffReady && waited < store.Soccer.Settings.KickOffTimeout, $"the kick-off wasn't ready after {waited:F1} s");
        for (int i = 0; i < store.Count; i++)
            if (store.Role[i] >= 0)
            {
                int team = SoccerTeams.TeamOf(store.Kind[i]);
                Check(Near(store.Spot[i], SoccerTeams.KickOffSpot(SoccerField, team, store.Role[i], team == conceded)), "a spot isn't its kick-off spot");
            }
        SoccerRun(store, kinds, senses, 0.5f);
        Check(SoccerJobs(store, conceded).Kicking == 1 && SoccerJobs(store, 1 - conceded).Kicking == 0, "not just the kicking team's chaser went for the ball");
        // Until the ball is touched the other team stays out of the circle.
        for (int i = 0; i < store.Count; i++)
            if (store.Role[i] >= 0 && SoccerTeams.TeamOf(store.Kind[i]) != conceded)
                Check((store.Position[i] + SoccerOffset).DistanceTo(SoccerField.Centre) > SoccerFormation.CentreCircleRadius, "a defender stepped into the circle");
        // The touch starts the play.
        SoccerRun(store, kinds, SoccerSenses(fresh with { State = PumpkinState.Flying, LastHitter = 0 }), 0.1f);
        Check(store.Soccer.Phase == SoccerPhase.Play, "the touch didn't start the play");

        // Nobody in place: the timeout takes it.
        MobStore late = SoccerTeamsStore();
        late.Soccer.Scored(0);
        for (int i = 0; i < late.Count; i++)
            if (late.Role[i] >= 0)
                late.Position[i] = SoccerField.At(0.5f, 0.02f) - SoccerOffset; // all on the touchline, far off
        late.Soccer.Settings.JogSpeed = late.Soccer.Settings.RunSpeed = 0f;
        SoccerRun(late, kinds, senses, 5.5f);
        Check(!late.Soccer.KickOffReady, "ready before the timeout with nobody in place");
        SoccerRun(late, kinds, senses, 1f);
        Check(late.Soccer.KickOffReady, "the timeout didn't take the kick-off");
    }

    [Test("Soccer: no wall at the touchline: field players keep to their spots inside it by themselves, one outside walks back in; a chaser runs out after the ball")]
    private static void SoccerStaysInside()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobStore store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        // The ball beyond the touchline, far from everyone: a full-back's home spot is pressed at the line.
        var ball = new KickablePumpkin(1, SoccerField.At(0.3f, -0.1f) - SoccerOffset, PumpkinState.Resting);
        MobSenses senses = SoccerSenses(ball);
        // Every field player on the touchline, pushed by a team-mate standing just outside of it.
        int back = -1, outside = -1;
        for (int i = 0; i < store.Count && (back < 0 || outside < 0); i++)
        {
            if (store.Kind[i] != MobKind.Zombie || store.Role[i] < 0)
                continue;
            if (back < 0)
                back = i;
            else
                outside = i;
        }
        store.Position[back] = SoccerField.At(0.5f, 0f) + SoccerField.Across * 0.2f - SoccerOffset;
        store.Position[outside] = SoccerField.At(0.5f, 0f) - SoccerField.Across * 6f - SoccerOffset;
        int team = SoccerTeams.TeamOf(MobKind.Zombie);
        for (int n = 0; n < 600; n++)
        {
            SoccerRun(store, kinds, senses, 1f / 60f);
            for (int i = 0; i < store.Count; i++)
            {
                if (store.Role[i] < 0 || i == outside || store.Id[i] == store.Soccer.Chaser[SoccerTeams.TeamOf(store.Kind[i])])
                    continue;
                // No wall at the lines: spots are inside, so players stay near it (a push may carry one a little over a line).
                Check(SoccerField.Contains(store.Position[i] + SoccerOffset, -1.5f), $"{store.Kind[i]} {(SoccerRole)store.Role[i]} strayed from the field: id={store.Id[i]}, action={store.Action[i]}, chaser={store.Soccer.Chaser[SoccerTeams.TeamOf(store.Kind[i])]}");
            }
        }
        Check(SoccerField.Contains(store.Position[outside] + SoccerOffset), "the one outside didn't walk back in");
        // The chaser runs to the ball, out of the field.
        int chaser = -1;
        for (int i = 0; i < store.Count; i++)
            if (store.Id[i] == store.Soccer.Chaser[team])
                chaser = i;
        Check(chaser >= 0 && !SoccerField.Contains(store.Position[chaser] + SoccerOffset), "the chaser didn't leave the field after the ball");
    }

    [Test("Soccer: going to its spot a field player stops within 1 m and stays put until it is 2 m off; team-mates on one spot push apart")]
    private static void SoccerSettlesAndSeparates()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var store = new MobStore(2, 1);
        store.Soccer.Phase = SoccerPhase.Play;
        MobSenses senses = SoccerSenses(new KickablePumpkin(1, SoccerField.Centre - SoccerOffset, PumpkinState.Resting)) with { Balls = null, BallCount = 0 };
        Vector2 spot = SoccerField.At(0.3f, 0.3f);
        store.Add(spot + new Vector2(6f, 0f) - SoccerOffset, 0f, MobKind.Skeleton);
        store.Role[0] = (int)SoccerRole.LeftCentreBack;
        MobBrain.BeginPlay(store, 0);
        store.Soccer.Thinking = 1e9f; // spots by hand
        store.Spot[0] = spot;
        SoccerRun(store, kinds, senses, 4f);
        float off = (store.Position[0] + SoccerOffset).DistanceTo(spot);
        Check(off < 1f && store.Desired[0] == Vector2.Zero, $"it stands {off:F2} m off its spot, stepping {store.Desired[0]}");
        // The spot shifts 1.5 m: it stays; 2.5 m: it goes.
        store.Spot[0] = spot + new Vector2(1.5f - off, 0f).Rotated(1f);
        SoccerRun(store, kinds, senses, 0.5f);
        Check(store.Desired[0] == Vector2.Zero, "it moved for a spot within the dead zone");
        store.Spot[0] = spot + new Vector2(3f, 0f);
        SoccerRun(store, kinds, senses, 0.2f);
        Check(store.Desired[0] != Vector2.Zero, "it didn't go for a spot 3 m off");
        // Two on one spot push apart, then settle.
        var pair = new MobStore(2, 1);
        pair.Soccer.Phase = SoccerPhase.Play;
        pair.Soccer.Thinking = 1e9f;
        for (int n = 0; n < 2; n++)
        {
            pair.Add(spot - SoccerOffset + new Vector2(0.1f * n, 0f), 0f, MobKind.Skeleton);
            pair.Role[n] = n;
            pair.Spot[n] = spot;
            MobBrain.BeginPlay(pair, n);
        }
        SoccerRun(pair, kinds, senses, 4f);
        float apart = pair.Position[0].DistanceTo(pair.Position[1]);
        Check(apart > 1.5f, $"team-mates on one spot stand {apart:F2} m apart");
    }

    [Test("Rig: a sideways step plays sideways and a backward one backwards (the walk in the rig's own frame), facing apart from the velocity")]
    private static void RigStepsSideways()
    {
        MobKindSettings kind = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        float heading = 0.7f;
        // Left of the heading: a positive heading change (toward +X from +Z).
        Vector2 forward = MobBrain.Forward(heading), left = MobBrain.Forward(heading + Mathf.Pi / 2f);
        foreach ((Vector2 velocity, Vector2 expected, string what) in new[]
        {
            (left * 3f, new Vector2(1f, 0f), "sideways"), (-forward * 3f, new Vector2(0f, -1f), "backwards"), (forward * 3f, new Vector2(0f, 1f), "forwards"),
        })
        {
            RigState state = default;
            for (int n = 0; n < 120; n++)
                MobRig.Animate(ref state, new RigDrive(velocity, heading, 0f, 0f), kind, 1f / 60f);
            Vector2 local = state.Local.Normalized();
            Check(local.DistanceTo(expected) < 0.05f && state.Gait > 0.9f, $"{what}: the rig walks {state.Local} in its frame (gait {state.Gait:F2}), expected along {expected}");
        }
    }
}
