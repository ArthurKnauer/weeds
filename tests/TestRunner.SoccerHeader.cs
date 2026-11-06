using System;
using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    // A field player (not the goalie) of `team` in the teams' store, at its kick-off spot.
    private static int FieldPlayer(MobStore store, int team)
    {
        for (int i = 0; i < store.Count; i++)
            if (store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == team)
                return i;
        return -1;
    }

    [Test("Soccer header: the human jumps on the key, rises to the jump height and lands; no slide in the air")]
    private static void SoccerHumanJump()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        int i = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        var far = new KickablePumpkin(7, store.Position[i] + new Vector2(40f, 40f), PumpkinState.Resting);
        store.Soccer.HumanInput = new(Vector2.Zero, 0f, 3f, false, false, true);
        SoccerRun(store, kinds, SoccerSenses(far), 1f / 60f);
        Check(SoccerHeader.Jumping(store, i), "the jump key did not jump");
        SoccerSettings s = store.Soccer.Settings;
        float top = 0f, seconds = SoccerHeader.Seconds(s, store.Scale[i]);
        store.Soccer.HumanInput = new(Vector2.Zero, 0f, 3f, false, true, false);
        for (float t = 0f; t < seconds + 0.1f; t += 1f / 60f)
        {
            top = MathF.Max(top, SoccerHeader.Lift(store, i));
            SoccerHeader.Step(store, kinds, SoccerSenses(far), 1f / 60f, null);
            if (t < 0.2f)
                Check(!SoccerSlide.Begin(store, i, Vector2.Up), "slid in the air");
        }
        Check(MathF.Abs(top - s.JumpHeight * store.Scale[i]) < 0.05f, $"jumped {top} m, expected {s.JumpHeight * store.Scale[i]}");
        Check(!SoccerHeader.Jumping(store, i) && MobPose.Of(store, i, kinds[(int)store.Kind[i]]).Hop == 0f, "never landed");
    }

    [Test("Soccer header: a jumping head meets a ball in the air and heads it once; a standing player or a ball on the ground not")]
    private static void SoccerHeaderMeets()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        store.Soccer.Phase = SoccerPhase.Play;
        int i = FieldPlayer(store, 0);
        MobKindSettings kind = kinds[(int)store.Kind[i]];
        float top = MobBody.Of(store, i, kind, store.Position[i]).Top - store.GroundHeight[i];
        // A ball hanging just above the standing head: too high to head standing, met at the jump's top.
        float bottom = top + store.Soccer.Settings.JumpHeight * store.Scale[i] - SoccerHeader.HeadBelowTop - PumpkinKicks.Radius;
        var ball = new KickablePumpkin(7, store.Position[i] + new Vector2(0.2f, 0f), PumpkinState.Flying, LastHitter: PumpkinKicks.NoHitter) { Height = bottom };
        var events = new List<MobEvent>();
        store.Soccer.Restart = new() { Kind = SoccerRestartKind.KickIn }; // no NPC jumps, only the one begun here
        SoccerHeader.Step(store, kinds, SoccerSenses(ball), 1f / 60f, events);
        Check(events.Count == 0, "headed standing");
        Check(SoccerHeader.Begin(store, i), "no jump");
        for (int n = 0; n < 60; n++) SoccerHeader.Step(store, kinds, SoccerSenses(ball), 1f / 60f, events);
        Check(events.Count == 1 && events[0].What == MobEventKind.Headed && events[0].Mob == store.Id[i], $"{events.Count} headers in one jump");
        store.Jump[i] = 0f; store.JumpCooldown[i] = 0f; events.Clear();
        SoccerHeader.Begin(store, i);
        var low = ball with { Height = 0f };
        for (int n = 0; n < 60; n++) SoccerHeader.Step(store, kinds, SoccerSenses(low), 1f / 60f, events);
        Check(events.Count == 0, "headed a ball on the ground");
    }

    [Test("Soccer header: an NPC jumps for a ball coming at its head height, not for one at its feet or far off")]
    private static void SoccerHeaderNpcJumps()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        int i = FieldPlayer(store, 1);
        MobKindSettings kind = kinds[(int)store.Kind[i]];
        SoccerSettings s = store.Soccer.Settings;
        float t = SoccerHeader.Speed(s, store.Scale[i]) / SoccerHeader.Gravity;
        float head = MobBody.Of(store, i, kind, store.Position[i]).Top - store.GroundHeight[i] - SoccerHeader.HeadBelowTop * store.Scale[i] + s.JumpHeight * store.Scale[i];
        // Flying level (no rise, gravity aside) toward the head, to be there at the jump's top.
        float bottom = head - PumpkinKicks.Radius + 0.5f * SoccerHeader.Gravity * t * t;
        var coming = new KickablePumpkin(7, store.Position[i] + new Vector2(-8f * t, 0f), PumpkinState.Flying, new Vector2(8f, 0f)) { Height = bottom };
        Check(SoccerHeader.WantsJump(store, i, kind, coming), "no jump for a ball coming at head height");
        Check(!SoccerHeader.WantsJump(store, i, kind, coming with { Height = 0f, State = PumpkinState.Loose }), "jumped for a ball on the ground");
        Check(!SoccerHeader.WantsJump(store, i, kind, coming with { Position = coming.Position + new Vector2(0f, 10f) }), "jumped for a ball passing 10 m off");
    }

    [Test("Soccer header: a ball falling to an NPC's chest is received (no jump) at ReceiveShare 1, headed at 0; a ball staying above the chest is always headed; about half at 0.5")]
    private static void SoccerHeaderReceiveShare()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        store.Soccer.Phase = SoccerPhase.Play;
        int i = FieldPlayer(store, 1);
        MobKindSettings kind = kinds[(int)store.Kind[i]];
        SoccerSettings s = store.Soccer.Settings;
        float t = SoccerHeader.Speed(s, store.Scale[i]) / SoccerHeader.Gravity;
        float head = MobBody.Of(store, i, kind, store.Position[i]).Top - store.GroundHeight[i] - SoccerHeader.HeadBelowTop * store.Scale[i] + s.JumpHeight * store.Scale[i];
        // Hanging over the player at the jump's top height, falling on to its chest.
        float bottom = head - PumpkinKicks.Radius + 0.5f * SoccerHeader.Gravity * t * t;
        var falling = new KickablePumpkin(7, store.Position[i], PumpkinState.Flying, Vector2.Zero, LastHitter: PumpkinKicks.NoHitter) { Height = bottom };
        Check(SoccerHeader.WantsJump(store, i, kind, falling) && SoccerHeader.CanReceive(store, i, kind, falling), "set-up: the ball should be headable and receivable");
        // The same ball flying on level far past the player: still headed at the jump's top but never down at the chest near it.
        var over = new KickablePumpkin(7, store.Position[i] + new Vector2(-8f * t, 0f), PumpkinState.Flying, new Vector2(8f, 0f), LastHitter: PumpkinKicks.NoHitter)
        {
            Height = bottom, RiseSpeed = 0f,
        };
        int Jumps(KickablePumpkin ball, float share, int balls)
        {
            s.ReceiveShare = share;
            int n = 0;
            for (int b = 0; b < balls; b++)
            {
                store.Jump[i] = 0f; store.JumpCooldown[i] = 0f;
                SoccerHeader.Step(store, kinds, SoccerSenses(ball), 1f / 60f, null);
                if (SoccerHeader.Jumping(store, i))
                    n++;
            }
            return n;
        }
        Check(Jumps(falling, 1f, 20) == 0, "jumped for a ball it meant to receive");
        Check(Jumps(falling, 0f, 20) == 20, "did not head at share 0");
        Check(Jumps(falling, 0.5f, 200) is > 70 and < 130, "share 0.5 did not split the balls about evenly");
        if (SoccerHeader.WantsJump(store, i, kind, over))
        {
            Check(!SoccerHeader.CanReceive(store, i, kind, over), "a ball staying high counts as receivable");
            Check(Jumps(over, 1f, 20) == 20, "did not head a ball too high to receive");
        }
        // Deterministic: the same seed gives the same choices.
        store.Rng[i] = 77; int a = Jumps(falling, 0.5f, 50);
        store.Rng[i] = 77; int b2 = Jumps(falling, 0.5f, 50);
        Check(a == b2, "the draws differ for the same seed");
    }

    [Test("Soccer header: near the goal it aims across the mouth, else at the freest team-mate 8–30 m away, else upfield")]
    private static void SoccerHeaderAim()
    {
        var s = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0f, 105f, 68f);
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(field, 0);
        Vector2 across = new(-inward.Y, inward.X);
        uint rng = 3;
        var near = new SoccerSituation { Field = field, Attacks = 0, Ball = line + inward * 15f, Facing = -inward, RollDeceleration = 1.2f, Gravity = 9.8f };
        for (int n = 0; n < 20; n++)
        {
            Vector2 aim = SoccerHeader.Aim(near, s, ref rng, out int none);
            // Along the line from the ball, where it crosses the goal line.
            Vector2 dir = (aim - near.Ball).Normalized();
            float along = (line - near.Ball).Dot(-inward) / dir.Dot(-inward);
            float side = (near.Ball + dir * along - line).Dot(across);
            Check(none == -1 && MathF.Abs(side) < 0.5f * GoalLayout.Width + 3f, $"a header near the goal went {side} m wide");
        }
        Vector2 ball = line + inward * 60f;
        SoccerPlayer Mate(Vector2 at) => new(at, Vector2.Zero, 7f, 1f);
        var mates = new[] { Mate(ball + across * 4f), Mate(ball + inward * 12f), Mate(ball - inward * 20f), Mate(ball + across * 45f) };
        var opponents = new[] { new SoccerPlayer(ball + inward * 13f, Vector2.Zero, 7f, 1f) };
        var far = near with { Ball = ball, Mates = mates, Opponents = opponents };
        s.HeaderSpreadDegrees = 0f;
        SoccerHeader.Aim(far, s, ref rng, out int mate);
        Check(mate == 2, $"headed to team-mate {mate}, not the freest in range (2)");
        Vector2 upfield = SoccerHeader.Aim(far with { Mates = [mates[0], mates[3]] }, s, ref rng, out int nobody);
        Check(nobody == -1 && (upfield - ball).Dot(-inward) > 15f, "with nobody in range it did not head upfield");
    }

    [Test("Soccer: a ball that came to a field player and lies at its feet in front becomes its dribble, chaser or not")]
    private static void SoccerCaughtBallDribbles()
    {
        MobStore store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        int i = FieldPlayer(store, 1);
        store.Soccer.Chaser[1] = PumpkinKicks.NoHitter;
        store.Action[i] = MobAction.Play;
        Vector2 forward = MobBrain.Forward(store.Heading[i]);
        var ball = new KickablePumpkin(7, store.Position[i] + forward * 1.2f, PumpkinState.Loose, forward * -2f, LastHitter: 999)
        {
            Toucher = store.Id[i], Touches = 1,
        };
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[i], "the player the ball came to did not take it");
    }

    [Test("Soccer: a goal counts for the team attacking that goal")]
    private static void SoccerScoreCounts()
    {
        var match = new SoccerMatch();
        match.Scored(1);
        match.Scored(1);
        match.Scored(0);
        Check(match.Score[0] == 2 && match.Score[1] == 1, $"score {match.Score[0]} : {match.Score[1]}");
        match.Reset();
        Check(match.Score[0] == 0 && match.Score[1] == 0, "a new match kept the score");
    }
}
