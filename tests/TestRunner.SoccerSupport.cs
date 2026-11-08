using System;
using Godot;

namespace Meadow.Tests;

// Tests of the support spots (scripts/SoccerSupport.cs, SoccerTeams.Think; docs/soccer-polish.md, task 5) and the pass
// count (scripts/SoccerPassCount.cs). Marked [Test], run by TestRunner.
public partial class TestRunner
{
    // The ball's rolling deceleration (m/s²), as SoccerSenses gives it.
    private const float Roll = 1.2f;

    [Test("Soccer support: attacking runs stay ahead and to the side of an advancing carrier for both teams")]
    private static void SoccerSupportHumanRuns()
    {
        foreach (int attacks in new[] { 0, 1 })
        foreach (float progress in new[] { 0.5f, 0.65f, 0.8f, 0.9f })
        {
            Vector2 ball = SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(progress, 0.5f));
            Vector2 previous = ball;
            foreach (SoccerRole role in new[] { SoccerRole.LeftForward, SoccerRole.RightForward })
            {
                Check(SoccerSupport.ForwardRun(SoccerField, attacks, role, ball, previous, [], [ball],
                    new SoccerSettings(), Roll, out Vector2 spot), "no diagonal attacking run found");
                Vector2 t = SoccerFormation.ToTeam(SoccerField, attacks, spot);
                Check((t.X - progress) * SoccerField.Length > 1f && MathF.Abs(t.Y - 0.5f) * SoccerField.Width >= 6f,
                    "forward waits behind or in the carrier's path");
                Check(InBandAndField(attacks, role, spot, new SoccerSettings()), "attacking run left the pitch or role band");
                float sign = role == SoccerRole.LeftForward ? -1f : 1f;
                Check((t.Y - 0.5f) * sign > 0f, "both forwards chose the same side");
                previous = spot;
            }
        }
        // All candidate spaces occupied: do not promise a safe run through a marker.
        var marked = new System.Collections.Generic.List<Vector2>();
        Vector2 centre = SoccerField.Centre;
        for (int a = 0; a < 3; a++)
        for (int w = 0; w < 3; w++)
            marked.Add(SoccerFormation.ToWorld(SoccerField, 0, new Vector2(0.5f + (8f + a * 4f) / SoccerField.Length,
                0.5f - (8f + w * 4f) / SoccerField.Width)));
        Check(!SoccerSupport.ForwardRun(SoccerField, 0, SoccerRole.LeftForward, centre, centre, marked.ToArray(), [],
            new SoccerSettings(), Roll, out _), "attacker selected a marked run");
    }

    [Test("Soccer support: forwards can overtake the human carrier while defenders retain their normal speed")]
    private static void SoccerSupportHumanPace()
    {
        foreach (int team in new[] { 0, 1 })
        {
            MobStore store = SoccerTeamsStore();
            int h = SoccerHuman.Select(store, team), f = -1, d = -1;
            int attacks = SoccerTeams.Attacks(team);
            for (int i = 0; i < store.Count; i++)
                if (store.Role[i] >= 0 && SoccerTeams.TeamOf(store.Kind[i]) == team)
                {
                    if (store.Role[i] == (int)SoccerRole.LeftForward) f = i;
                    if (store.Role[i] == (int)SoccerRole.LeftBack) d = i;
                }
            Check(f >= 0 && d >= 0, "missing formation players");
            store.Soccer.Phase = SoccerPhase.Play;
            store.Soccer.Restart.Clear();
            store.Soccer.Dribbler = store.Id[h];
            store.Soccer.Ball = SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.65f, 0.5f));
            Vector2 forward = -MobGoalie.GoalOf(SoccerField, attacks).Inward;
            Vector2 side = forward.Rotated(Mathf.Pi * 0.5f);
            store.Position[h] = store.Soccer.Ball - SoccerOffset;
            store.Velocity[h] = forward * (store.Soccer.Settings.RunSpeed * SoccerHuman.Pace(store, h));
            foreach (int i in new[] { f, d })
            {
                store.Position[i] = store.Position[h] - forward * 10f + side * 12f;
                store.Spot[i] = store.Position[i] + SoccerOffset + forward * 25f;
                store.Left[i] = 0f;
            }
            const float dt = 1f / 60f;
            MobSenses senses = SoccerSenses(default);
            SoccerTeams.Move(store, f, senses, dt);
            SoccerTeams.Move(store, d, senses, dt);
            float carrierSpeed = store.Velocity[h].Length();
            Check(store.Desired[f].Length() / dt > carrierSpeed * 1.1f, "supporting forward cannot catch the faster human");
            Check(store.Desired[d].Length() / dt < carrierSpeed, "support boost also sped up defenders");
            store.Soccer.Dribbler = PumpkinKicks.NoHitter;
            SoccerTeams.Move(store, f, senses, dt);
            Check(store.Desired[f].Length() / dt < carrierSpeed, "forward retained the boost without the human's possession");
        }
    }

    [Test("Soccer support: a forward starting behind the human catches up and offers a pass near the enemy goal")]
    private static void SoccerSupportAdvancingHuman()
    {
        foreach (int team in new[] { 0, 1 })
        {
            MobStore store = SoccerTeamsStore();
            MobKindSettings[] kinds = MobKindSettings.Defaults();
            int human = SoccerHuman.Select(store, team), attacks = SoccerTeams.Attacks(team);
            Vector2 forward = -MobGoalie.GoalOf(SoccerField, attacks).Inward;
            store.Soccer.Phase = SoccerPhase.Play;
            store.Soccer.Restart.Clear();
            store.Soccer.HumanStart = false;
            for (int i = 0; i < store.Count; i++)
            {
                if (SoccerTeams.TeamOf(store.Kind[i]) != team)
                    store.Position[i] = SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.2f, 0.05f)) - SoccerOffset;
                else if (store.Role[i] is (int)SoccerRole.LeftForward or (int)SoccerRole.RightForward)
                    store.Position[i] = SoccerFormation.ToWorld(SoccerField, attacks,
                        new Vector2(0.48f, store.Role[i] == (int)SoccerRole.LeftForward ? 0.35f : 0.65f)) - SoccerOffset;
            }
            const float dt = 1f / 60f;
            for (int n = 0; n < 240; n++)
            {
                store.Position[human] = SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.55f + 0.35f * n / 239f, 0.5f)) - SoccerOffset;
                store.Heading[human] = MobBrain.HeadingTo(forward, 0f);
                store.Soccer.HumanInput = new(forward, store.Heading[human], 3f, false, false);
                store.Soccer.Dribbler = store.Id[human];
                store.Soccer.DribbleBall = 7;
                var ball = new KickablePumpkin(7, store.Position[human] + forward * 1.2f, PumpkinState.Resting,
                    LastHitter: store.Id[human]);
                MobBrain.Decide(store, kinds, SoccerSenses(ball), dt);
                for (int i = 0; i < store.Count; i++)
                    if (i != human) { store.Velocity[i] = store.Desired[i] / dt; store.Position[i] += store.Desired[i]; }
            }
            bool offered = false;
            for (int i = 0; i < store.Count; i++)
                if (SoccerTeams.TeamOf(store.Kind[i]) == team && store.Role[i] is (int)SoccerRole.LeftForward or (int)SoccerRole.RightForward)
                {
                    Vector2 at = SoccerFormation.ToTeam(SoccerField, attacks, store.Position[i] + SoccerOffset);
                    offered |= (at.X - 0.9f) * SoccerField.Length >= 1f && MathF.Abs(at.Y - 0.5f) * SoccerField.Width >= 6f;
                }
            Check(offered, $"team {team}: neither forward got ahead to offer a diagonal pass near goal");
        }
    }

    // Whether `spot` (world XZ) of `role`, attacking goal `attacks`, lies in its band and the field's margin.
    private static bool InBandAndField(int attacks, SoccerRole role, Vector2 spot, SoccerSettings s)
    {
        (float from, float to) = s.Band(SoccerFormation.LineOf(role));
        float along = SoccerFormation.ToTeam(SoccerField, attacks, spot).X;
        return along >= from - 1e-3f && along <= to + 1e-3f && SoccerField.Contains(spot, s.FieldMarginMeters - 1e-2f);
    }

    [Test("Soccer support: a midfielder whose home line is blocked moves to a spot 10–30 m from the ball with an open passing line, in its band and the field; a defender keeps its home spot")]
    private static void SoccerSupportOpenLine()
    {
        var s = new SoccerSettings();
        const int attacks = 1;
        Vector2 ball = SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.4f, 0.5f));
        SoccerRole mid = SoccerRole.LeftCentreMid;
        Vector2 home = SoccerFormation.Home(SoccerField, attacks, mid, ball, SoccerStance.Attacking, s);
        Vector2[] opponents = [ball.Lerp(home, 0.5f), SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.7f, 0.5f))];
        Check(SoccerSupport.LaneMargin(ball, home, opponents, s, Roll) < 0f, "the test's opponent doesn't block the home spot's line");
        float last = SoccerSupport.LastDefender(SoccerField, attacks, opponents);
        Vector2 spot = SoccerSupport.Spot(SoccerField, attacks, mid, ball, home, home, opponents, last, [], s, Roll, out bool found);
        Check(found && spot.DistanceTo(home) > 1f, $"the mid stayed on its blocked home spot (found {found})");
        float margin = SoccerSupport.Open(ball, spot, opponents, s, Roll);
        Check(margin >= s.SupportMarginSeconds, $"a pass to its spot beats the opponents by {margin:F2} s");
        float distance = spot.DistanceTo(ball);
        Check(distance >= s.SupportMinMeters - 1e-3f && distance <= s.SupportMaxMeters + 1e-3f, $"its spot is {distance:F1} m from the ball");
        Check(InBandAndField(attacks, mid, spot, s), $"its spot {SoccerFormation.ToTeam(SoccerField, attacks, spot)} left its band or the field");
        Check(spot.DistanceTo(home) <= s.SupportReachMeters + 1e-3f, $"its spot is {spot.DistanceTo(home):F1} m from home");
        // Ahead where it can: the spot isn't behind the ball.
        Check(SoccerFormation.ToTeam(SoccerField, attacks, spot).X > SoccerFormation.ToTeam(SoccerField, attacks, ball).X, "the spot lies behind the ball");

        // A defender holds its shape.
        Vector2 back = SoccerFormation.Home(SoccerField, attacks, SoccerRole.LeftCentreBack, ball, SoccerStance.Attacking, s);
        Vector2 kept = SoccerSupport.Spot(SoccerField, attacks, SoccerRole.LeftCentreBack, ball, back, back, [ball.Lerp(back, 0.5f)], last, [], s, Roll, out found);
        Check(!found && kept == back, "a defender left its home spot");
    }

    [Test("Soccer support: two players looking round the same home spot don't share a spot; a forward runs behind the last defender into the space there")]
    private static void SoccerSupportSpreadAndRun()
    {
        var s = new SoccerSettings();
        const int attacks = 0; // the other team's frame, mirrored
        Vector2 ball = SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.45f, 0.5f));
        SoccerRole mid = SoccerRole.RightCentreMid;
        Vector2 home = SoccerFormation.Home(SoccerField, attacks, mid, ball, SoccerStance.Attacking, s);
        Vector2[] none = [SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.95f, 0.5f))];
        Vector2 first = SoccerSupport.Spot(SoccerField, attacks, mid, ball, home, home, none, 0.95f, [], s, Roll, out bool found1);
        Vector2 second = SoccerSupport.Spot(SoccerField, attacks, mid, ball, home, home, none, 0.95f, [first], s, Roll, out bool found2);
        Check(found1 && found2, $"no spot found ({found1}, {found2})");
        Check(first.DistanceTo(second) >= s.SupportSpacingMeters - 1e-3f, $"the two spots are {first.DistanceTo(second):F1} m apart");

        // Two opponents' defenders at 70 %, wide apart, and the goalie: the forward's spot lies behind them, open, in its band.
        Vector2[] back4 =
        [
            SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.7f, 0.1f)), SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.7f, 0.9f)),
            SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.99f, 0.5f)),
        ];
        float last = SoccerSupport.LastDefender(SoccerField, attacks, back4.AsSpan(0, 2));
        Check(Mathf.IsEqualApprox(last, 0.7f, 1e-3f), $"the last defender stands at {last}");
        Vector2 fwdBall = SoccerFormation.ToWorld(SoccerField, attacks, new Vector2(0.55f, 0.5f));
        SoccerRole forward = SoccerRole.LeftForward;
        Vector2 fwdHome = SoccerFormation.Home(SoccerField, attacks, forward, fwdBall, SoccerStance.Attacking, s);
        Vector2 run = SoccerSupport.Spot(SoccerField, attacks, forward, fwdBall, fwdHome, fwdHome, back4, last, [], s, Roll, out bool found);
        float along = SoccerFormation.ToTeam(SoccerField, attacks, run).X;
        Check(found && along > last, $"the forward's spot is at {along:F2} along, the last defender at {last:F2}");
        Check(SoccerSupport.Open(fwdBall, run, back4, s, Roll) >= s.SupportMarginSeconds && InBandAndField(attacks, forward, run, s),
            "the forward's run is blocked or out of its band");
    }

    // The spots of the team brain one step after it thought, with team 0 having the ball (or nobody when `loose`).
    // The match 1.5 s on and one step after a think; also where everyone stood at that think (world XZ).
    private static (MobStore Store, Vector2 Ball, Vector2[] AtThink) SoccerSupportMatch(bool loose)
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobStore store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        Vector2 ballAt = SoccerFormation.ToWorld(SoccerField, SoccerTeams.Attacks(0), new Vector2(0.45f, 0.35f));
        int hitter = store.Id[FieldPlayer(store, 0)];
        // Nobody's: up in the air (nobody's touch, nobody dribbles it).
        var ball = loose ? new KickablePumpkin(1, ballAt - SoccerOffset, PumpkinState.Flying) { Height = 6f }
            : new KickablePumpkin(1, ballAt - SoccerOffset, PumpkinState.Resting, LastHitter: hitter);
        MobSenses senses = SoccerSenses(ball);
        SoccerRun(store, kinds, senses, 1.5f);
        store.Soccer.Thinking = 0f;
        var atThink = new Vector2[store.Count];
        for (int i = 0; i < store.Count; i++)
            atThink[i] = store.Position[i] + SoccerOffset;
        SoccerRun(store, kinds, senses, 1f / 60f);
        return (store, ballAt, atThink);
    }

    [Test("Soccer support: with the ball, the team's midfielders and forwards take open (else less cut), spread spots in their bands while the defenders and the other team keep their home spots; without the ball nothing changes")]
    private static void SoccerSupportInMatch()
    {
        (MobStore store, Vector2 ball, Vector2[] atThink) = SoccerSupportMatch(false);
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        Check(match.Possession.Team == 0, $"team {match.Possession.Team} has the ball, expected 0");
        // Where they stood when the spots were chosen: a chaser right at the ball cuts every lane, so a step later the
        // margins differ by more than any slack.
        var opponents = new System.Collections.Generic.List<Vector2>();
        for (int i = 0; i < store.Count; i++)
            if (SoccerTeams.TeamOf(store.Kind[i]) == 1 && (store.Role[i] >= 0 || store.Goal[i] >= 0))
                opponents.Add(atThink[i]);
        int moved = 0, open = 0;
        for (int i = 0; i < store.Count; i++)
        {
            int team = store.Role[i] >= 0 ? SoccerTeams.TeamOf(store.Kind[i]) : -1;
            if (team < 0 || store.Id[i] == match.Chaser[team] || store.Id[i] == match.Presser[team] || store.Id[i] == match.Dribbler)
                continue;
            var role = (SoccerRole)store.Role[i];
            SoccerStance stance = team == 0 ? SoccerStance.Attacking : SoccerStance.Defending;
            Vector2 home = SoccerFormation.Home(SoccerField, SoccerTeams.Attacks(team), role, ball, stance, s);
            if (team == 1 || !SoccerSupport.Supports(role))
            {
                Check(Near(store.Spot[i], home), $"team {team} {role} left its home spot by {store.Spot[i].DistanceTo(home):F1} m");
                continue;
            }
            Vector2 spot = store.Spot[i];
            Check(InBandAndField(SoccerTeams.Attacks(0), role, spot, s), $"{role}'s spot {SoccerFormation.ToTeam(SoccerField, SoccerTeams.Attacks(0), spot)} left its band or the field");
            if (Near(spot, home))
                continue;
            moved++;
            float distance = spot.DistanceTo(ball), margin = SoccerSupport.Open(ball, spot, opponents.ToArray(), s, Roll);
            Check(distance >= s.SupportMinMeters - 1e-3f && distance <= s.SupportMaxMeters + 1e-3f, $"{role}'s spot is {distance:F1} m from the ball");
            // Open, or (none open round it) clearly less cut than its home spot, a spot near its last one by StickWeight less
            // (SoccerSupport.Spot: it doesn't flicker between thinks; with the chaser at the ball every lane is cut); a little slack.
            float atHome = SoccerSupport.Open(ball, home, opponents.ToArray(), s, Roll);
            Check(margin >= s.SupportMarginSeconds - 0.05f || margin + SoccerSupport.StickWeight >= atHome + SoccerSupport.FallbackGain - 0.05f,
                $"a pass to {role}'s spot beats the opponents by {margin:F2} s, to its home spot by {atHome:F2} s");
            open += margin >= s.SupportMarginSeconds - 0.05f ? 1 : 0;
            for (int j = 0; j < store.Count; j++)
                if (j != i && store.Role[j] >= 0 && SoccerTeams.TeamOf(store.Kind[j]) == 0 && store.Id[j] != match.Chaser[0])
                    Check(spot.DistanceTo(store.Spot[j]) >= s.SupportSpacingMeters - 1e-3f,
                        $"{role}'s spot is {spot.DistanceTo(store.Spot[j]):F1} m from {(SoccerRole)store.Role[j]}'s");
        }
        Check(moved >= 3 && open >= 1, $"only {moved} support spots differ from the home spots, {open} of them open");

        // Nobody's ball: everyone but the chasers on its home spot.
        (store, ball, _) = SoccerSupportMatch(true);
        match = store.Soccer;
        Check(match.Possession.Team == -1, $"team {match.Possession.Team} has a loose ball");
        for (int i = 0; i < store.Count; i++)
        {
            int team = store.Role[i] >= 0 ? SoccerTeams.TeamOf(store.Kind[i]) : -1;
            if (team < 0 || store.Id[i] == match.Chaser[team] || store.Id[i] == match.Dribbler)
                continue;
            Vector2 home = SoccerFormation.Home(SoccerField, SoccerTeams.Attacks(team), (SoccerRole)store.Role[i], ball, SoccerStance.Loose, s);
            Check(Near(store.Spot[i], home), $"team {team} {(SoccerRole)store.Role[i]} left its home spot without the ball");
        }
    }

    [Test("Soccer pass count: a pass is completed when a team-mate of the passer takes the ball next, lost to an opponent, out of play or the passer's next kick; the passer's own touch decides nothing")]
    private static void SoccerPassCounting()
    {
        var count = new SoccerPassCount();
        var ball = new KickablePumpkin(1, Vector2.Zero, PumpkinState.Loose, LastHitter: 5) { Toucher = 5, Touches = 3 };
        // To a team-mate: its touch completes it.
        count.Kicked(5, 0, 3);
        count.Watch(ball with { Toucher = 5, Touches = 4 }, 0, PumpkinKicks.NoHitter, -1, false); // the passer's own touch
        Check(count.Pending, "the passer's own touch decided the pass");
        count.Watch(ball with { Toucher = 7, Touches = 5 }, 0, PumpkinKicks.NoHitter, -1, false);
        Check(!count.Pending && count.Passes[0] == 1 && count.Completed[0] == 1, "a team-mate's touch didn't complete the pass");
        // Taken by an opponent's dribble: lost.
        count.Kicked(5, 0, 5);
        count.Watch(ball with { Touches = 5 }, 0, 20, 1, false);
        Check(!count.Pending && count.Completed[0] == 1, "an opponent's dribble completed the pass");
        // Out of play: lost; a goalie's catch for the other team (zombies' pass): completed.
        count.Kicked(5, 0, 5);
        count.Watch(ball with { Touches = 5 }, 0, PumpkinKicks.NoHitter, -1, true);
        count.Kicked(30, 1, 5);
        count.Took(31, 1);
        // The passer kicks again before anyone touched it: the first is lost.
        count.Kicked(5, 0, 6);
        count.Kicked(5, 0, 7);
        count.Watch(ball with { Toucher = 9, Touches = 8 }, 1, PumpkinKicks.NoHitter, -1, false);
        Check(count.Passes[0] == 5 && count.Completed[0] == 1 && count.Passes[1] == 1 && count.Completed[1] == 1,
            $"team 0 {count.Completed[0]}/{count.Passes[0]}, team 1 {count.Completed[1]}/{count.Passes[1]}");
        Check(Mathf.IsEqualApprox(count.Share(), 2f / 6f), $"the share is {count.Share()}");
    }
}
