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

    [Test("Soccer dribble: assist is capped by mass and gravity; never pulls an airborne, distant or rear ball")]
    private static void SoccerAssistCap()
    {
        var s = ExactSoccer();
        Vector3 force = SoccerDribble.Assist(new(0f, 0.6f, 2f), new(100f, 0f, 0f), 0f, Vector2.Zero, Vector2.Down, Vector2.Zero, 3f, 9.8f, s);
        Check(MathF.Abs(force.Length() - 3f * 9.8f * s.AssistShare) < 1e-4f && force.Y == 0f, "wrong assist cap");
        foreach (var sample in new[] { (new Vector3(0f, 0.6f, -1f), 0f), (new Vector3(0f, 2f, 1f), 1.4f), (new Vector3(0f, 0.6f, 10f), 0f) })
            Check(SoccerDribble.Assist(sample.Item1, Vector3.Zero, sample.Item2, Vector2.Zero, Vector2.Down, Vector2.Zero, 3f, 9.8f, s) == Vector3.Zero, "invalid assist");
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
