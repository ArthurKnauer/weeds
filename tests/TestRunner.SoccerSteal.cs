using System;
using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    // The teams' store in play with the human (team 0) dribbling the ball 1.35 m in front of its feet and every other
    // player far off the ball; returns the human's index, the ball and the first opponent field player (also moved away).
    private static int StealSetup(out MobStore store, out KickablePumpkin ball, out int opponent)
    {
        store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        int h = SoccerHuman.Select(store, 0);
        for (int i = 0; i < store.Count; i++)
            if (i != h)
                store.Position[i] = store.Position[h] + new Vector2(200f + 5f * i, 200f);
        store.Heading[h] = 0f;
        Vector2 forward = MobBrain.Forward(0f);
        store.Action[h] = MobAction.Play;
        ball = new KickablePumpkin(7, store.Position[h] + forward * store.Soccer.Settings.DribbleAhead, PumpkinState.Loose);
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[h], "the human did not take the ball at its feet");
        store.Action[h] = MobAction.Dribble;
        opponent = FieldPlayer(store, 1);
        store.Action[opponent] = MobAction.Play;
        return h;
    }

    [Test("Soccer steal: an opponent whose feet are nearer the dribbled ball than the dribbler's takes the dribble, without touching it")]
    private static void SoccerStealByFeet()
    {
        int h = StealSetup(out MobStore store, out KickablePumpkin ball, out int o);
        Vector2 side = new(1f, 0f);
        float own = ball.Position.DistanceTo(store.Position[h]);
        // Beside the ball, its feet a little farther from it than the dribbler's: the dribble stays.
        store.Position[o] = ball.Position + side * (own + 0.1f);
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[h], "an opponent farther from the ball than the dribbler took it");
        // A little nearer than the dribbler's feet: it takes the dribble (no body touched the ball), the dribbler can't take it back at once.
        store.Position[o] = ball.Position + side * (own - 0.1f);
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[o], "an opponent nearer the ball than the dribbler did not take the dribble");
        Check(store.Cooldown[h] > 0f, "the robbed dribbler may take the ball straight back");
        Check(store.Soccer.Steals == 1, $"steals counted {store.Soccer.Steals}, not 1");
        // Beyond its control reach it takes nothing, however far the dribbler's feet are.
        h = StealSetup(out store, out ball, out o);
        store.Position[h] = ball.Position - MobBrain.Forward(0f) * 3.5f; // the ball ran ahead (still within the lose distance)
        store.Position[o] = ball.Position + side * (store.Soccer.Settings.ControlReach * store.Scale[o] + 0.1f);
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[h], "an opponent beyond its control reach took the dribble");
        // A team-mate nearer the ball takes nothing.
        h = StealSetup(out store, out ball, out _);
        int mate = FieldPlayer(store, 0) is int m && m != h ? m : -1;
        for (int i = 0; mate < 0 && i < store.Count; i++)
            if (i != h && store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == 0) mate = i;
        store.Action[mate] = MobAction.Play;
        store.Position[mate] = ball.Position + side * 0.9f;
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[h], "a team-mate nearer the ball took the human's dribble");
    }

    [Test("Soccer steal: a dribbler holding the ball nearer than a body can come counts as that far off: an opponent with its body against the ball takes it")]
    private static void SoccerStealAtContact()
    {
        float body = MobKindSettings.Defaults()[(int)MobKind.Skeleton].Radius;
        Check(MathF.Abs(SoccerDribble.StealContact - (PumpkinKicks.Radius + body + 0.15f)) < 1e-4f,
            $"StealContact {SoccerDribble.StealContact} is not the ball's radius, a skeleton's body ({body}) and 0.15 m");
        int h = StealSetup(out MobStore store, out KickablePumpkin ball, out int o);
        // The dribbler holds the ball 1 m out (DribbleAhead 1.0), nearer than any opponent's feet can come.
        ball = ball with { Position = store.Position[h] + MobBrain.Forward(0f) * 1f };
        Vector2 side = new(1f, 0f);
        store.Position[o] = ball.Position + side * (SoccerDribble.StealContact + 0.1f);
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[h], "an opponent short of touching the ball took the tight dribble");
        store.Position[o] = ball.Position + side * (SoccerDribble.StealContact - 0.05f);
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[o], "an opponent with its body against the ball did not take the tight dribble");
    }

    [Test("Soccer steal: a chaser against a dribble goes for the ball's side from behind (the dribbler is in the way), straight at it from in front, where the ball will be")]
    private static void SoccerStealSpot()
    {
        Vector2 ball = new(0f, 10f), facing = new(0f, 1f);
        const float contact = 1.2f;
        Vector2 behindLeft = SoccerDribble.StealSpot(new Vector2(2f, 0f), 6f, ball, Vector2.Zero, facing, contact);
        Check(behindLeft.DistanceTo(ball + new Vector2(contact, 0f)) < 1e-4f, $"from behind on +X: {behindLeft}, not the ball's +X side");
        Vector2 behindRight = SoccerDribble.StealSpot(new Vector2(-2f, 0f), 6f, ball, Vector2.Zero, facing, contact);
        Check(behindRight.DistanceTo(ball - new Vector2(contact, 0f)) < 1e-4f, $"from behind on −X: {behindRight}, not the ball's −X side");
        Vector2 front = SoccerDribble.StealSpot(new Vector2(0f, 20f), 6f, ball, Vector2.Zero, facing, contact);
        Check(front.DistanceTo(ball + new Vector2(0f, contact)) < 1e-4f, $"from in front: {front}, not straight at the ball");
        // The ball runs on at 3 m/s: 2 s away (12 m at 6 m/s), it goes for where the ball will be, 6 m on.
        Vector2 led = SoccerDribble.StealSpot(new Vector2(contact, -2f), 6f, ball, new Vector2(0f, 3f), facing, contact);
        Check(led.DistanceTo(ball + new Vector2(contact, 6f)) < 0.1f, $"led: {led}");
    }

    [Test("Soccer steal: the opponent attacking the human's tight dribble (the ball 1 m out) from behind comes round the ball and takes it")]
    private static void SoccerStealFromBehind()
    {
        int h = StealSetup(out MobStore store, out KickablePumpkin ball, out int o);
        store.Soccer.Settings.DribbleAhead = 1f;
        ball = ball with { Position = store.Position[h] + MobBrain.Forward(0f) * 1f };
        store.Position[o] = store.Position[h] - MobBrain.Forward(0f) * 6f;
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        // The ball here stays put (no spring pulls it to the thief), so the human's feet, nearer it, would steal it back
        // after its cooldown: the first steal is what counts.
        int thief = PumpkinKicks.NoHitter;
        for (int n = 0; n < 60 * 5 && store.Soccer.Steals == 0; n++)
        {
            SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
            if (store.Soccer.Steals > 0)
                thief = store.Soccer.Dribbler;
            else
                SoccerRun(store, kinds, SoccerSenses(ball), 1f / 60f);
        }
        Check(thief == store.Id[o], $"in 5 s the attacker never took the dribble (steals {store.Soccer.Steals}, by {thief}): it stands {ball.Position.DistanceTo(store.Position[o]):F2} m from the ball, the human {ball.Position.DistanceTo(store.Position[h]):F2} m");
    }

    [Test("Soccer steal: a pass just kicked is not taken by an opponent's feet near it (no dribble to steal); only its touch, or the ball once no longer fresh, gives it the ball")]
    private static void SoccerFreshPassNotTakenByFeet()
    {
        // The human (team 0) has just passed: the ball leaves its feet at 9 m/s toward a team-mate, nobody dribbles it.
        // A pressing opponent (its team's chaser) stands 1.5 m beside the ball, facing it.
        KickablePumpkin Kicked(out MobStore store, out int o, float since)
        {
            int h = StealSetup(out store, out KickablePumpkin ball, out o);
            SoccerSettings s = store.Soccer.Settings;
            int mate = -1;
            for (int i = 0; mate < 0 && i < store.Count; i++)
                if (i != h && store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == 0) mate = i;
            store.Soccer.EndDribble();
            store.Cooldown[h] = s.RegainSeconds;
            store.Action[h] = MobAction.Play;
            Vector2 forward = MobBrain.Forward(0f), side = new(1f, 0f);
            store.Position[o] = ball.Position + side * 1.5f;
            store.Heading[o] = MobBrain.HeadingTo(-side, 0f);
            store.Action[o] = MobAction.Chase;
            store.Soccer.Chaser[1] = store.Id[o];
            Check((forward * 9f).Length() <= s.ControlSpeed, "the test's pass should be slow enough to control");
            return ball with { State = PumpkinState.Flying, Velocity = forward * 9f, LastHitter = store.Id[h], Receiver = store.Id[mate], SinceLaunch = since };
        }
        KickablePumpkin pass = Kicked(out MobStore store, out int o, 0.05f);
        SoccerDribble.Update(store, true, pass, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler != store.Id[o], "an opponent's feet near a pass just kicked took it, without touching it");
        // Its body touching the ball (it got in the way) gives it the ball.
        pass = Kicked(out store, out o, 0.05f);
        SoccerDribble.Update(store, true, pass with { Toucher = store.Id[o], Touches = 1 }, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[o], "an opponent that touched a pass just kicked could not take it");
        // A pass no longer fresh is any controller's, as before.
        pass = Kicked(out store, out o, 1f);
        SoccerDribble.Update(store, true, pass, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[o], "an opponent controlling a pass well after its kick could not take it");
    }

    // The first goalie of `team` in the teams' store.
    private static int GoalieOf(MobStore store, int team)
    {
        for (int i = 0; i < store.Count; i++)
            if (store.Goal[i] >= 0 && SoccerTeams.TeamOf(store.Kind[i]) == team) return i;
        return -1;
    }

    [Test("Soccer steal: a team-mate or own goalie touching, standing at or clearing the dribbled ball never ends the dribble; an opposing goalie's touch still does")]
    private static void SoccerMatesNeverTakeDribble()
    {
        Vector2 side = new(1f, 0f);
        // A team-mate's touch and its feet nearer the ball than the dribbler's (it is not an opponent).
        int h = StealSetup(out MobStore store, out KickablePumpkin ball, out _);
        int mate = -1;
        for (int i = 0; mate < 0 && i < store.Count; i++)
            if (i != h && store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == 0) mate = i;
        store.Action[mate] = MobAction.Play;
        store.Position[mate] = ball.Position + side * 0.5f;
        KickablePumpkin touched = ball with { Toucher = store.Id[mate], Touches = 1 };
        SoccerDribble.Update(store, true, touched, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[h], "a team-mate's touch ended the dribble or took it over");
        Check(store.Cooldown[h] <= 0f, "the dribbler got a regain cooldown from a team-mate's touch");
        // The own goalie's touch.
        h = StealSetup(out store, out ball, out _);
        int own = GoalieOf(store, 0);
        store.Action[own] = MobAction.Guard;
        store.Position[own] = ball.Position + side * 0.5f;
        SoccerDribble.Update(store, true, ball with { Toucher = store.Id[own], Touches = 1 }, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[h], "the own goalie's touch ended the dribble");
        // The opposing goalie's touch still ends it, as before.
        h = StealSetup(out store, out ball, out _);
        int other = GoalieOf(store, 1);
        store.Action[other] = MobAction.Guard;
        store.Position[other] = ball.Position + side * 0.5f;
        SoccerDribble.Update(store, true, ball with { Toucher = store.Id[other], Touches = 1 }, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler != store.Id[h], "the opposing goalie's touch no longer ends the dribble");
        // The own goalie does not go for a ball its own side dribbles in its zone; the opposing goalie does.
        foreach (int team in new[] { 0, 1 })
        {
            h = StealSetup(out store, out ball, out _);
            int g = GoalieOf(store, team);
            store.Action[g] = MobAction.Guard;
            store.Position[g] = MobGoalie.Home(SoccerField, store.Goal[g]) - SoccerOffset; // StealSetup sent everyone far off
            ball = ball with { Position = store.Position[g] };
            store.Position[h] = ball.Position - MobBrain.Forward(0f) * store.Soccer.Settings.DribbleAhead;
            MobSenses senses = SoccerSenses(ball);
            Check(store.Soccer.Dribbler == store.Id[h], "setup lost the dribble");
            MobGoalie.ChooseClearances(store, senses);
            bool clears = store.Action[g] == MobAction.Clear;
            Check(clears == (team == 1), team == 0 ? "the own goalie went for its side's dribbled ball" : "the opposing goalie left the dribbled ball in its zone");
        }
    }

    [Test("Soccer steal: feet count where they really are: a ball lifted with a jumping dribbler's feet is not lost for its height nor to an opponent on the ground beside it; one the jump left on the ground is")]
    private static void SoccerStealAirborneFeet()
    {
        Vector2 side = new(1f, 0f);
        // At the top of the jump (the human's: its feet 1.5 m up) with the ball lifted with them.
        int h = StealSetup(out MobStore store, out KickablePumpkin ball, out int o);
        Check(SoccerHeader.Begin(store, h), "the dribbler could not jump");
        store.Jump[h] = 0.5f * SoccerHeader.Seconds(store, h);
        float lift = SoccerHeader.Lift(store, h);
        Check(lift > store.Soccer.Settings.DribbleHeight + 0.5f, $"the jump lifts the feet only {lift:F2} m");
        KickablePumpkin up = ball with { Height = lift };
        // An opponent beside the ball, its body against it (the steal by contact on the ground), its feet on the ground.
        store.Position[o] = ball.Position + side * (SoccerDribble.StealContact - 0.05f);
        SoccerDribble.Update(store, true, up, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[h], "the ball lifted with the jumping dribbler's feet was lost (its height, or to the opponent below)");
        // The same opponent takes a ball the jump left on the ground: the dribbler's feet are 1.5 m above it.
        SoccerDribble.Update(store, true, ball, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler == store.Id[o], "an opponent against a ball left on the ground under a jumping dribbler did not take it");
        // On the ground the same ball that high is lost (in the air).
        h = StealSetup(out store, out ball, out _);
        SoccerDribble.Update(store, true, ball with { Height = lift }, SoccerField, SoccerOffset);
        Check(store.Soccer.Dribbler != store.Id[h], "a dribbler on the ground kept a ball high in the air");
        // Distances go from the real feet: an opponent on the ground counts the ball's height over its feet.
        h = StealSetup(out store, out ball, out o);
        store.Position[o] = ball.Position + side * 1f;
        Check(MathF.Abs(SoccerDribble.FeetDistanceSquared(store, o, ball with { Height = 1f }) - 2f) < 1e-4f, "the feet's distance to a ball 1 m up is not 3D");
        Check(SoccerHeader.Begin(store, h), "the dribbler could not jump");
        store.Jump[h] = 0.5f * SoccerHeader.Seconds(store, h);
        float own = ball.Position.DistanceSquaredTo(store.Position[h]);
        Check(MathF.Abs(SoccerDribble.FeetDistanceSquared(store, h, ball with { Height = lift }) - own) < 1e-4f,
            "a ball lifted with the feet is not as near them as on the ground");
    }

    [Test("Soccer dribble: in a jump the spring holds a ball lifted with the feet; the lift speed puts it at the feet's height after the physics step")]
    private static void SoccerAirborneLift()
    {
        var s = ExactSoccer();
        Vector2 feet = Vector2.Zero, at = Vector2.Down * SoccerDribble.Ahead(s, true);
        float lift = 1.2f;
        Check(SoccerDribble.Holds(at, lift, feet, lift, s), "a ball lifted with the feet is not held");
        Check(!SoccerDribble.Holds(at, lift, feet, 0f, s), "a ball that high is held by a dribbler on the ground");
        Check(SoccerDribble.Assist(new Vector3(at.X, lift + 0.6f, at.Y), Vector3.Zero, lift, feet + Vector2.Down * 0.3f, Vector2.Down,
            Vector2.Zero, 3f, 9.8f, s, true, lift) != Vector3.Zero, "the spring lets go of a ball lifted with the feet");
        // The step adds gravity to the velocity, then moves the ball by it (semi-implicit Euler, as the physics engines do).
        const float g = 9.8f, dt = 1f / 60f;
        foreach ((float height, float target) in new[] { (0f, 0.09f), (0.5f, 0.6f), (1.4f, 1.3f), (0.2f, 0f) })
        {
            float v = SoccerDribble.LiftSpeed(height, target, g, dt) - g * dt;
            Check(MathF.Abs(height + v * dt - target) < 1e-5f, $"from {height} m the lift lands the ball at {height + v * dt:F4} m, not {target}");
        }
    }

    [Test("Soccer dribble: in a jump the spring holds the ball nearer the feet and tighter, clear of the dribbler's own body")]
    private static void SoccerAirborneSpring()
    {
        var s = ExactSoccer();
        Check(SoccerDribble.Ahead(s, true) < SoccerDribble.Ahead(s, false), "the airborne spot is not nearer the feet");
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        foreach (MobKind kind in new[] { MobKind.Skeleton, MobKind.Zombie })
            Check(SoccerDribble.Ahead(s, true) >= kinds[(int)kind].Radius + PumpkinKicks.Radius,
                $"the airborne spot {SoccerDribble.Ahead(s, true)} m puts the ball into a {kind}'s body");
        // A jump while sprinting at the human's 10.5 m/s: the ball settles on the nearer spot without overshooting into the body.
        const float dt = 1f / 60f, mass = 3f, g = 9.8f, roll = 1.2f;
        float Settle(bool air, out float nearest)
        {
            Vector2 feet = Vector2.Zero, dir = Vector2.Down, ball = dir * s.DribbleAhead, v = dir * 10.5f;
            nearest = float.PositiveInfinity;
            for (int n = 0; n < 60; n++)
            {
                Vector2 feetVelocity = dir * 10.5f;
                feet += feetVelocity * dt;
                Vector3 f = SoccerDribble.Assist(new Vector3(ball.X, 0.6f, ball.Y), new Vector3(v.X, 0f, v.Y), 0f, feet, dir, feetVelocity, mass, g, s, air);
                v += new Vector2(f.X, f.Z) / mass * dt;
                if (v.LengthSquared() > 1e-6f) v -= v.Normalized() * MathF.Min(v.Length(), roll * dt);
                ball += v * dt;
                nearest = MathF.Min(nearest, (ball - feet).Dot(dir));
            }
            return (ball - feet).Dot(dir);
        }
        float ground = Settle(false, out _), air = Settle(true, out float closest);
        // (Both sit the same step's run, 0.175 m, beyond their spot: the force sees the ball where it was a step before.)
        float shorter = s.DribbleAhead - SoccerDribble.Ahead(s, true);
        Check(MathF.Abs(ground - air - shorter) < 0.05f && shorter > 0.15f, $"in the air the ball sits {air:F2} m ahead, on the ground {ground:F2} m");
        Check(closest > SoccerDribble.Ahead(s, true) - 0.05f, $"the ball overshot to {closest:F2} m from the feet");
    }

    [Test("Soccer: a slide under a jumping dribbler misses the ball lifted with its feet, and wins one the jump left on the ground")]
    private static void SoccerSlideUnderJump()
    {
        foreach (bool lifted in new[] { true, false })
        {
            var store = SlidePair(); // 0 slides at 1, the dribbler 3.5 m ahead facing it
            var kinds = MobKindSettings.Defaults();
            SoccerSettings s = store.Soccer.Settings;
            store.Soccer.DribbleBall = 7;
            Check(SoccerHeader.Begin(store, 1) && store.Soccer.Dribbler == store.Id[1], "jumping dropped the dribble");
            // Just after take-off: the feet (and the lifted ball) still lower than the slide's reach.
            store.Jump[1] = 0.05f;
            float lift = SoccerHeader.Lift(store, 1);
            Check(lift > 0.05f && lift < s.SlideHeight, $"the test's lift {lift:F2} m is not under the slide's height");
            SoccerSlide.Begin(store, 0, Vector2.Down);
            store.Left[0] = 0.2f;
            var ball = new KickablePumpkin(7, store.Position[1] + MobBrain.Forward(store.Heading[1]) * s.DribbleAhead, PumpkinState.Loose)
                { Height = lifted ? lift : 0f };
            var senses = new MobSenses { Balls = [ball], BallCount = 1 };
            Vector2[] before = [Vector2.Zero, store.Position[1]];
            store.Position[0] = new(0f, 3.5f);
            var events = new List<MobEvent>();
            SoccerSlide.Hits(store, kinds, senses, before, 0.2f, events);
            Check(store.Action[1] != MobAction.Stunned, "the jumping dribbler was stunned");
            bool won = events.Exists(e => e.What == MobEventKind.TackledBall);
            Check(won != lifted, lifted ? "the slide won the ball lifted with the jumping dribbler" : "the slide missed a ball the jump left on the ground");
        }
    }

    [Test("Soccer: an opponent always goes for the dribbling human, also with nobody in front of it and while the last one is down from a slide")]
    private static void SoccerAlwaysPressHuman()
    {
        MobStore store = SoccerTeamsStore();
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        int h = SoccerHuman.Select(store, 0);
        store.Soccer.Phase = SoccerPhase.Play;
        store.Heading[h] = 0f;
        store.Soccer.HumanInput = new(Vector2.Zero, 0f, 3f, false, false);
        Vector2 forward = MobBrain.Forward(0f);
        var ball = new KickablePumpkin(7, store.Position[h] + forward * 1.35f, PumpkinState.Loose);
        store.Soccer.Dribbler = store.Id[h];
        store.Soccer.DribbleBall = 7;
        store.Action[h] = MobAction.Dribble;
        // Every opponent field player behind the human.
        int first = -1;
        for (int i = 0, k = 0; i < store.Count; i++)
            if (store.Role[i] >= 0 && store.Goal[i] < 0 && SoccerTeams.TeamOf(store.Kind[i]) == 1)
            {
                store.Position[i] = store.Position[h] - forward * (8f + 3f * k) + new Vector2(forward.Y, -forward.X) * (k % 3 - 1) * 4f;
                if (k == 0) first = i;
                k++;
            }
        Check(SoccerTeams.AttackerOf(store, ball.Position, 1) == store.Id[first], "the attacker is not the opponent nearest the ball");
        void Run(float seconds)
        {
            const float dt = 1f / 60f;
            for (float t = 0f; t < seconds; t += dt)
            {
                ball = ball with { Position = store.Position[h] + forward * 1.35f };
                store.Soccer.Dribbler = store.Id[h];
                MobBrain.Decide(store, kinds, SoccerSenses(ball), dt);
                for (int i = 0; i < store.Count; i++)
                    if (i != h && store.Action[i] != MobAction.Slide) { store.Velocity[i] = store.Desired[i] / dt; store.Position[i] += store.Desired[i]; }
            }
        }
        Run(0.5f);
        int chaser = SoccerDribble.IndexOf(store, store.Soccer.Chaser[1]);
        Check(chaser >= 0 && store.Action[chaser] == MobAction.Chase, "no opponent goes for the dribbling human with nobody in front of it");
        // Its attacker down from a slide: another opponent goes for the ball at the next think.
        store.Action[chaser] = MobAction.Slide;
        store.Left[chaser] = 0.7f; // getting up
        store.SlideCooldown[chaser] = 3f;
        Run(0.3f);
        int next = SoccerDribble.IndexOf(store, store.Soccer.Chaser[1]);
        Check(next >= 0 && next != chaser && store.Action[next] == MobAction.Chase, "nobody goes for the human while its attacker gets up");
    }
}
