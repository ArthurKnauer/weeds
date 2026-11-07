using System;
using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    private static SoccerSettings ExactSoccer() => new() { AimErrorDegrees = 0f, StrengthError = 0f, ScoreJitter = 0f, AggressionSpread = 0f };

    [Test("Soccer kick: both ball and target must fit the 90 degree cone, and the ball must be in reach")]
    private static void SoccerKickCone()
    {
        Check(SoccerPlay.MayKick(Vector2.Zero, 0f, new(0f, 1f), new(3f, 10f), 2f, 45f), "front kick rejected");
        Check(!SoccerPlay.MayKick(Vector2.Zero, 0f, new(1f, 0.1f), new(0f, 10f), 2f, 45f), "side ball accepted");
        Check(!SoccerPlay.MayKick(Vector2.Zero, 0f, new(0f, 1f), new(10f, 0f), 2f, 45f), "side target accepted");
        Check(!SoccerPlay.MayKick(Vector2.Zero, 0f, new(0f, 3f), new(0f, 10f), 2f, 45f), "distant ball accepted");
    }

    [Test("Soccer dribble: the spring is capped by mass and gravity; never pulls an airborne or distant ball")]
    private static void SoccerAssistCap()
    {
        var s = ExactSoccer();
        Vector3 force = SoccerDribble.Assist(new(0f, 0.6f, 2f), new(100f, 0f, 0f), 0f, Vector2.Zero, Vector2.Down, Vector2.Zero, 3f, 9.8f, s);
        Check(MathF.Abs(force.Length() - 3f * 9.8f * s.AssistShare) < 1e-4f && force.Y == 0f, "wrong assist cap");
        foreach (var sample in new[] { (new Vector3(0f, 2f, 1f), 1.4f), (new Vector3(0f, 0.6f, 10f), 0f) })
            Check(SoccerDribble.Assist(sample.Item1, Vector3.Zero, sample.Item2, Vector2.Zero, Vector2.Down, Vector2.Zero, 3f, 9.8f, s) == Vector3.Zero, "invalid assist");
        Check(SoccerDribble.Assist(new(0f, 0.6f, -1f), Vector3.Zero, 0f, Vector2.Zero, Vector2.Down, Vector2.Zero, 3f, 9.8f, s) != Vector3.Zero,
            "a ball beside or behind the feet is not pulled round to the front");
    }

    [Test("Soccer dribble: the spring keeps the ball in front of the feet through a sprint from standing, a turn and a stop")]
    private static void SoccerDribbleSpring()
    {
        var s = ExactSoccer();
        const float dt = 1f / 60f, mass = 3f, g = 9.8f, roll = 1.2f;
        Vector2 feet = Vector2.Zero, dir = Vector2.Down;
        Vector2 ball = feet + dir * s.DribbleAhead, v = Vector2.Zero;
        float worst = 0f;
        // 2 s sprinting at the human's 10.5 m/s along dir, then a 90° turn at 360°/s, then 1 s standing.
        for (int n = 0; n < 240; n++)
        {
            float t = n * dt;
            if (t >= 2f && t < 2.25f) dir = dir.Rotated(Mathf.DegToRad(360f) * dt);
            Vector2 feetVelocity = t < 3f ? dir * 10.5f : Vector2.Zero;
            feet += feetVelocity * dt;
            Vector3 f = SoccerDribble.Assist(new Vector3(ball.X, 0.6f, ball.Y), new Vector3(v.X, 0f, v.Y), 0f, feet, dir, feetVelocity, mass, g, s);
            v += new Vector2(f.X, f.Z) / mass * dt;
            if (v.LengthSquared() > 1e-6f) v -= v.Normalized() * MathF.Min(v.Length(), roll * dt);
            ball += v * dt;
            float off = ball.DistanceTo(feet + dir * s.DribbleAhead);
            Check(ball.DistanceTo(feet) < s.LoseMeters, $"the ball got {ball.DistanceTo(feet)} m from the feet at {t} s");
            if ((t > 0.6f && t < 2f) || (t > 2.8f && t < 3f) || t > 3.6f) worst = MathF.Max(worst, off); // settled after the start, the turn and the stop
        }
        Check(worst < 0.3f, $"the ball strayed {worst} m from its spot in front of the feet once settled");
    }

    [Test("Soccer dribble: an NPC dribbler runs on with the ball in front, speeding up when it is ahead and waiting when it lags")]
    private static void SoccerDribblerPace()
    {
        MobStore store = SoccerTeamsStore();
        store.Soccer.Phase = SoccerPhase.Play;
        int i = 0;
        while (store.Role[i] < 0 || store.Goal[i] >= 0) i++;
        store.Heading[i] = 0f;
        Vector2 forward = MobBrain.Forward(0f);
        store.Soccer.Dribbler = store.Id[i];
        store.Soccer.DribbleDir = store.Soccer.DribbleHeading = forward;
        store.Soccer.DecideClock = 10f;
        store.Action[i] = MobAction.Dribble;
        SoccerSettings s = store.Soccer.Settings;
        float Step(float ahead)
        {
            var ball = new KickablePumpkin(7, store.Position[i] + forward * ahead, PumpkinState.Loose);
            Check(SoccerDribble.Dribble(store, i, SoccerSenses(ball), 0.1f, null), "dribble ended");
            return store.Desired[i].Dot(forward) / 0.1f;
        }
        float atSpot = Step(s.DribbleAhead), ahead = Step(s.DribbleAhead + 0.5f), lagging = Step(s.DribbleAhead - 0.5f);
        float top = s.DribbleSpeed * SoccerHuman.Pace(store, i);
        Check(MathF.Abs(atSpot - top) < 0.05f, $"ran {atSpot} m/s with the ball on its spot, expected {top}");
        Check(ahead > atSpot && lagging < atSpot && lagging >= 0f, $"no catch-up: {lagging} / {atSpot} / {ahead} m/s");
    }

    [Test("Soccer pass: leads a moving receiver, stays low on a clear line and lobs a blocked line")]
    private static void SoccerPassLowAndLob()
    {
        var s = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0f, 105f, 68f);
        Vector2 forward = -MobGoalie.GoalOf(field, 0).Inward;
        Vector2 side = new(-forward.Y, forward.X);
        SoccerPlayer mate = new(forward * 25f, side * 2f, 7f, 1f);
        Vector2 lead = SoccerPlay.Lead(Vector2.Zero, mate, SoccerKickKind.Low, s, 1.2f, 9.8f, field, out _, out _);
        Check((lead - mate.At).Dot(side) > 1f, "receiver not led");
        uint rng = 5;
        var clear = new SoccerSituation { Field = field, Attacks = 0, Ball = Vector2.Zero, Facing = forward, Mates = new[] { mate }, RollDeceleration = 1.2f, Gravity = 9.8f };
        Check(float.IsFinite(SoccerPlay.ChoosePass(clear, s, 1f, ref rng, out var low)) && low.Kind == SoccerKickKind.Low && low.Receiver == 0, "clear pass not low");
        var block = clear with { Opponents = new[] { new SoccerPlayer(lead * 0.4f, Vector2.Zero, 0.1f, 1.2f) } };
        Check(float.IsFinite(SoccerPlay.ChoosePass(block, s, 1f, ref rng, out var lob)) && lob.Kind == SoccerKickKind.Lob, "blocked pass not lobbed");
        var behind = clear with { Facing = -forward };
        Check(float.IsNegativeInfinity(SoccerPlay.ChoosePass(behind, s, 1f, ref rng, out _)), "backward pass chosen");
    }

    [Test("Soccer pass: a low pass never rolls past an opponent's feet within its control reach (it would take the ball); it lobs, or picks a mate with a clear lane")]
    private static void SoccerPassLaneControlReach()
    {
        var s = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0f, 105f, 68f);
        Vector2 forward = -MobGoalie.GoalOf(field, 0).Inward;
        Vector2 side = new(-forward.Y, forward.X);
        SoccerPlayer mate = new(forward * 25f, Vector2.Zero, 7f, 1f);
        // An opponent standing (too slow to run at the line, so LineMargin lets it be) 1.6 m beside the line, 12 m along:
        // its feet are within the 1.9 m control reach of the rolling ball, which it takes without a touch.
        Check(1.6f < s.ControlReach, "the test's opponent should stand within the control reach of the line");
        var standing = new SoccerPlayer(forward * 12f + side * 1.6f, Vector2.Zero, 0.1f, SoccerPlay.OpponentReach);
        uint rng = 5;
        var situation = new SoccerSituation { Field = field, Attacks = 0, Ball = Vector2.Zero, Facing = forward, Mates = new[] { mate },
            Opponents = new[] { standing }, RollDeceleration = 1.2f, Gravity = 9.8f };
        Check(float.IsFinite(SoccerPlay.ChoosePass(situation, s, 1f, ref rng, out var pass)) && pass.Kind != SoccerKickKind.Low,
            $"a low pass ({pass.Kind}) rolls within {1.6f} m of an opponent's feet, inside its control reach");
        // Beyond the control reach the low pass stays.
        var farther = situation with { Opponents = new[] { standing with { At = forward * 12f + side * (s.ControlReach + 0.5f) } } };
        Check(float.IsFinite(SoccerPlay.ChoosePass(farther, s, 1f, ref rng, out pass)) && pass.Kind == SoccerKickKind.Low,
            $"a pass with the opponent beyond the control reach went {pass.Kind}, not low");
        // Of two mates, the one with the clear lane is chosen over the one a little farther forward whose lane is blocked.
        SoccerPlayer blocked = new(forward * 25f, Vector2.Zero, 7f, 1f), open = new(forward * 22f + side * 8f, Vector2.Zero, 7f, 1f);
        var two = situation with { Mates = new[] { blocked, open } };
        Check(float.IsFinite(SoccerPlay.ChoosePass(two, s, 1f, ref rng, out pass)) && pass.Receiver == 1 && pass.Kind == SoccerKickKind.Low,
            $"chose mate {pass.Receiver} ({pass.Kind}), not the one with the clear lane (1, low)");
    }

    [Test("Soccer shot: samples the mouth and aims away from a stationary keeper; no shot from outside range")]
    private static void SoccerShotOpenSide()
    {
        var s = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0f, 105f, 68f);
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(field, 0);
        Vector2 side = new(-inward.Y, inward.X);
        var situation = new SoccerSituation { Field = field, Attacks = 0, Ball = line + inward * 12f, Facing = -inward,
            HasKeeper = true, Keeper = new SoccerPlayer(line + side * 2.8f, Vector2.Zero, 0f, 1.5f), RollDeceleration = 1.2f, Gravity = 9.8f };
        uint rng = 7;
        Check(SoccerPlay.ChooseShot(situation, s, 0f, ref rng, out var shot) && shot.Shot && (shot.Aim - line).Dot(side) < 0f, "did not shoot at the open side");
        Check(!SoccerPlay.ChooseShot(situation with { Ball = line + inward * 40f }, s, 0f, ref rng, out _), "shot from beyond range");
    }

    [Test("Soccer late aim: a goalie that moved to one side gets the shot on the other; a clear aim stays; the human's shot is not touched")]
    private static void SoccerLateAim()
    {
        var s = ExactSoccer();
        var field = new PlayingField(Vector2.Zero, 0f, 105f, 68f);
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(field, 0);
        Vector2 side = new(-inward.Y, inward.X);
        float half = 0.5f * GoalLayout.Width - SoccerPlay.MouthInset;
        float speed = SoccerPlay.KickSpeed(s.ShotStrength, s);
        SoccerSituation At(Vector2 keeperAt, Vector2 velocity) => new() { Field = field, Attacks = 0, Ball = line + inward * 14f, Facing = -inward,
            HasKeeper = true, Keeper = new SoccerPlayer(keeperAt, velocity, 6f, SoccerPlay.KeeperReach), RollDeceleration = 1.2f, Gravity = 9.8f };
        // Aimed at the +side corner while the goalie stood on the -side; it has since crossed to +side, still going that way.
        Vector2 stale = line + side * half;
        Vector2 late = SoccerPlay.LateAim(At(line + side * 2.5f, side * 4f), stale, speed);
        Check((late - line).Dot(side) < -1f, $"the late aim stayed on the goalie's side ({(late - line).Dot(side):F2} m)");
        Check(MathF.Abs((late - line).Dot(side)) <= half + 1e-3f && MathF.Abs((late - line).Dot(inward)) < 1e-3f, "the late aim left the mouth");
        // The mirror image.
        late = SoccerPlay.LateAim(At(line - side * 2.5f, -side * 4f), line - side * half, speed);
        Check((late - line).Dot(side) > 1f, "the mirrored late aim stayed on the goalie's side");
        // Heading matters: a goalie still left of the middle but running right makes the left corner the open one.
        late = SoccerPlay.LateAim(At(line - side * 0.5f, side * 6f), line + side * half, speed);
        Check((late - line).Dot(side) < 0f, "a goalie running to a corner didn't push the aim to the other");
        // An aim the goalie can't reach stays.
        Vector2 clear = line + side * half;
        Check(SoccerPlay.LateAim(At(line - side * 3.4f, Vector2.Zero), clear, speed) == clear, "a clear aim was changed");
        // No goalie: unchanged.
        Check(SoccerPlay.LateAim(At(line, Vector2.Zero) with { HasKeeper = false }, stale, speed) == stale, "an aim with no goalie was changed");

        // On the kick: an NPC's shot is re-aimed (its aim error kept), the human's and a pass are not.
        var store = new MobStore(2, 2);
        store.Add(Vector2.Zero, 0f);
        store.Add(Vector2.Zero, 0f);
        store.Soccer.HumanId = store.Id[1];
        var plan = new SoccerKickPlan(SoccerKickKind.Low, stale, speed, -1, true);
        Vector2 ball = line + inward * 14f;
        SoccerSituation moved = At(line + side * 2.5f, side * 4f);
        SoccerKick.Plan(store, 0, plan, -1, ball, Vector2.Zero, s);
        SoccerKick.Plan(store, 1, plan, -1, ball, Vector2.Zero, s);
        SoccerKick.ReAim(store, 0, moved, ball, Vector2.Zero);
        SoccerKick.ReAim(store, 1, moved, ball, Vector2.Zero);
        Check((store.KickAim[0] - line).Dot(side) < -1f, "the NPC's shot was not re-aimed");
        Check(store.KickAim[1] == stale, "the human's shot was re-aimed");
        SoccerKick.Plan(store, 0, plan with { Shot = false }, 0, ball, Vector2.Zero, s);
        SoccerKick.ReAim(store, 0, moved, ball, Vector2.Zero);
        Check(store.KickAim[0] == stale, "a pass was re-aimed");
    }

    [Test("Soccer kick: winds up, strikes once at the leg contact, keeps running, and a stun cancels charge")]
    private static void SoccerKickChargeContact()
    {
        var store = new MobStore(1, 2);
        store.Add(Vector2.Zero, 0f);
        store.Action[0] = MobAction.Dribble;
        SoccerSettings s = ExactSoccer();
        var plan = new SoccerKickPlan(SoccerKickKind.Low, new(0f, 20f), SoccerPlay.KickSpeed(0.8f, s));
        SoccerKick.Plan(store, 0, plan, -1, new(0f, 1f), Vector2.Zero, s);
        var events = new List<MobEvent>();
        for (int n = 0; n < 100; n++)
            SoccerKick.Step(store, 0, 7, new(0f, 1f), true, 2f, s, 1f / 60f, events);
        Check(events.Count == 1 && events[0].Kick == SoccerKickKind.Low && events[0].Pumpkin == 7, "strike missing or duplicated");
        SoccerKick.Plan(store, 0, plan, -1, new(0f, 1f), Vector2.Zero, s);
        MobBrain.StunFrom(store, 0, MobKindSettings.Defaults()[0], new(0f, -1f), Vector2.Down);
        Check(store.KickKind[0] == SoccerKickKind.None && SoccerKick.Level(store, 0, s) == 0f, "stun left the kick charged");
    }

    [Test("Soccer charge rig: arms reach 45 degrees above horizontal and spring down after release")]
    private static void SoccerChargeArms()
    {
        RigState rig = default;
        var kind = MobKindSettings.Defaults()[0];
        for (int n = 0; n < 120; n++)
            MobRig.Animate(ref rig, new RigDrive(Vector2.Zero, 0f, 0f, 0f, Charge: 1f), kind, 1f / 60f);
        Span<Transform3D> bones = stackalloc Transform3D[6];
        MobRig.Pose(rig, 0f, kind, new Vector3[6], bones);
        Check((bones[(int)RigBone.ArmL].Basis * Vector3.Right).Y > 0.65f, "left arm not above horizontal");
        Check((bones[(int)RigBone.ArmR].Basis * Vector3.Left).Y > 0.65f, "right arm not above horizontal");
        for (int n = 0; n < 120; n++)
            MobRig.Animate(ref rig, new RigDrive(Vector2.Zero, 0f, 0f, 0f), kind, 1f / 60f);
        Check(MathF.Abs(rig.Charge) < 0.001f, "charge did not settle");
    }
}
