using System;
using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    [Test("Soccer rules: the goalie takes its goal kick, and a restart taker's swing plays out after the kick")]
    private static void SoccerGoalieGoalKick()
    {
        MobStore store = SoccerTeamsStore();
        var r = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(1.2f, 0.8f), 1, 7); // the zombies' shot over the line
        Check(r.Kind == SoccerRestartKind.GoalKick && r.Team == 0, "not the skeletons' goal kick");
        SoccerRestart.Start(store, r, SoccerOffset);
        int taker = SoccerDribble.IndexOf(store, r.Taker);
        Check(taker >= 0 && store.Goal[taker] == 0, "a field player, not the goalie, took the goal kick");
        // Behind the placed ball it strikes it inward within a few seconds (not charging for good).
        store.Position[taker] = r.Waiting - SoccerOffset;
        store.Heading[taker] = MobBrain.HeadingTo(r.Inward, 0f);
        SoccerRestart.Delivered(store);
        var placed = new KickablePumpkin(7, r.Spot - SoccerOffset, PumpkinState.Resting);
        var kicks = new List<MobEvent>();
        for (int n = 0; n < 240 && kicks.Count == 0; n++)
            SoccerRestart.DriveTaker(store, taker, SoccerSenses(placed), 1f / 60f, kicks);
        Check(kicks.Count == 1 && kicks[0].What == MobEventKind.Kicked && (kicks[0].Aim + SoccerOffset - r.Spot).Dot(r.Inward) > 0f,
            "the goalie never struck its goal kick inward");

        // A field player left mid-swing in Play (its restart ended at the contact) finishes the swing.
        store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        store.Soccer.Phase = SoccerPhase.Play;
        int i = FieldPlayer(store, 0);
        store.Action[i] = MobAction.Play;
        store.SwingLength[i] = store.SwingLeft[i] = 0.5f;
        store.KickKind[i] = SoccerKickKind.Low;
        SoccerRun(store, kinds, SoccerSenses(default), 1f);
        Check(!MobBrain.Swinging(store, i) && MobBrain.Overridable(store, i), "the leftover swing never ended");
    }

    [Test("Soccer: a dribbler's jump keeps the ball, and in the air neither it nor its ball can be tackled")]
    private static void SoccerJumpOverSlide()
    {
        var store = SlidePair(); // 0 slides at 1, the dribbler 3.5 m ahead
        var kinds = MobKindSettings.Defaults();
        store.Soccer.DribbleBall = 7;
        Check(SoccerHeader.Begin(store, 1) && store.Soccer.Dribbler == store.Id[1], "jumping dropped the dribble");
        store.Jump[1] = 0.3f; // in the air
        SoccerSlide.Begin(store, 0, Vector2.Down);
        store.Left[0] = 0.2f;
        var ball = new KickablePumpkin(7, new Vector2(0f, 2.2f), PumpkinState.Loose);
        var senses = new MobSenses { Balls = [ball], BallCount = 1 };
        Vector2[] before = [Vector2.Zero, store.Position[1]];
        store.Position[0] = new(0f, 3.5f);
        var events = new List<MobEvent>();
        SoccerSlide.Hits(store, kinds, senses, before, 0.2f, events);
        Check(store.Action[1] != MobAction.Stunned && events.Count == 0, $"the jumping dribbler was tackled ({events.Count} events)");
    }

    [Test("Soccer: around the human, team-mates leave the ball to it and clear its run; only the nearest opponent in front attacks it")]
    private static void SoccerRoomForHuman()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        int h = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        store.Heading[h] = 0f;
        store.Soccer.HumanInput = new(Vector2.Zero, 0f, 3f, false, false); // it keeps facing heading 0
        Vector2 forward = MobBrain.Forward(0f), side = new(-forward.Y, forward.X);
        // The ball at the human's feet, the human the soonest: no team-mate chases it.
        var ball = new KickablePumpkin(7, store.Position[h] + forward * 1.35f, PumpkinState.Loose);
        SoccerRun(store, kinds, SoccerSenses(ball), 0.5f);
        Check(store.Soccer.Chaser[0] == store.Id[h] || store.Soccer.Dribbler == store.Id[h], "a team-mate chases the ball at the human's feet");

        // Dribbling, with three opponents and a team-mate round it.
        store.Soccer.Dribbler = store.Id[h];
        store.Soccer.DribbleBall = 7;
        store.Action[h] = MobAction.Dribble;
        int[] opp = new int[3];
        int found = 0;
        for (int i = 0; i < store.Count && found < 3; i++)
            if (store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == 1)
                opp[found++] = i;
        store.Position[opp[0]] = store.Position[h] + forward * 5f;   // in front, nearest
        store.Position[opp[1]] = store.Position[h] + forward * 7f + side * 2f;
        store.Position[opp[2]] = store.Position[h] - forward * 3f;   // behind, nearer than the first
        int mate = -1;
        for (int i = 0; i < store.Count && mate < 0; i++)
            if (i != h && store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == 0)
                mate = i;
        store.Position[mate] = store.Position[h] + side * 2f;
        Check(SoccerTeams.AttackerOf(store, h, 1) == store.Id[opp[0]], "the attacker is not the nearest opponent in front");
        var senses = SoccerSenses(ball);
        const float dt = 1f / 60f;
        for (int n = 0; n < 180; n++)
        {
            ball = ball with { Position = store.Position[h] + forward * 1.35f };
            senses = SoccerSenses(ball);
            store.Soccer.Dribbler = store.Id[h]; // the brain alone: keep the dribble
            MobBrain.Decide(store, kinds, senses, dt);
            for (int i = 0; i < store.Count; i++)
                if (i != h) { store.Velocity[i] = store.Desired[i] / dt; store.Position[i] += store.Desired[i]; }
        }
        SoccerSettings s = store.Soccer.Settings;
        Check(store.Soccer.Chaser[1] == store.Id[opp[0]] && store.Soccer.Presser[1] == PumpkinKicks.NoHitter, "another opponent attacks or presses");
        for (int k = 1; k < 3; k++)
        {
            float d = store.Position[opp[k]].DistanceTo(store.Position[h]);
            Check(d >= s.HumanRoomOpponents - 1f, $"opponent {k} stays {d:F1} m from the human");
        }
        Check(store.Position[mate].DistanceTo(store.Position[h]) >= s.HumanRoomMates - 1f, "the team-mate crowds the human");

        // A team-mate in the lane ahead of the human's run steps sideways out of it.
        store.Velocity[h] = forward * 8f;
        Vector2 at = store.Position[mate] = store.Position[h] + forward * 6f + side * 0.5f;
        Vector2 to = SoccerTeams.MakeRoom(store, mate, h, at + SoccerOffset, at + forward * 20f + SoccerOffset, SoccerOffset, out bool moved);
        Check(moved && MathF.Abs((to - SoccerOffset - store.Position[h]).Dot(side)) > s.HumanLaneHalfWidth, "the team-mate stays in the human's lane");
    }

    [Test("Soccer rules: while the ball is out, both teams take up their places round the restart instead of standing")]
    private static void SoccerRestartPositions()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        store.Soccer.Phase = SoccerPhase.Play;
        store.Soccer.Ball = SoccerField.At(0.1f, 0.5f);
        store.Soccer.BallId = 7;
        // A skeleton's touch over its own goal line: the zombies' corner there, the ball last seen at the other end.
        var r = SoccerRestart.Plan(SoccerField, SoccerField.Centre, SoccerField.At(1.1f, 0.9f), 0, 7);
        Check(r.Kind == SoccerRestartKind.Corner && r.Team == 1, "not the zombies' corner");
        int attacks = SoccerTeams.Attacks(r.Team);
        float Mean(int team)
        {
            float sum = 0f; int n = 0;
            for (int i = 0; i < store.Count; i++)
                if (store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == team && store.Id[i] != r.Taker)
                { sum += SoccerFormation.ToTeam(SoccerField, attacks, store.Position[i] + SoccerOffset).X; n++; }
            return sum / n;
        }
        SoccerRestart.Start(store, r, SoccerOffset);
        float before = Mean(r.Team);
        SoccerRun(store, kinds, SoccerSenses(default), 6f);
        float after = Mean(r.Team);
        Check((after - before) * SoccerField.Length > 8f, $"the corner-taking team moved up only {(after - before) * SoccerField.Length:F1} m");
    }
}
