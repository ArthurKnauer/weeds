using System;
using Godot;

namespace Meadow.Tests;

// Tests of Death's procedural animation (DeathRig); marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float DeathDt = 1f / 60f;

    // Chains like death.blend's: the hood's tip back and down from the top of the head, the robe's tail down and back.
    private static DeathRig NewDeath() => new(
        [new Vector3(0f, -0.2f, -0.7f), new Vector3(0f, -0.35f, -0.4f), new Vector3(0f, -0.39f, -0.3f)],
        [new Vector3(0f, -0.93f, -0.46f), new Vector3(0f, -0.84f, -0.7f)]);

    private static void RunDeath(DeathRig rig, DeathDrive drive, float seconds)
    {
        for (float t = 0f; t < seconds; t += DeathDt)
            rig.Step(drive, DeathDt);
    }

    [Test("Death: the gaze is the players' look (MobRig.LookAngles): the point's angles, clamped to the limits, its side kept for a point behind, ahead with no point")]
    private static void DeathGazeTarget()
    {
        (float yaw, float pitch) = DeathGaze.Target(new Vector3(1f, 0f, 1f)); // ahead and to its left
        Check(MathF.Abs(yaw - MathF.PI / 4f) < 1e-4f && MathF.Abs(pitch) < 1e-4f, $"45° left: {yaw}, {pitch}");
        (yaw, pitch) = DeathGaze.Target(new Vector3(0f, 1f, 3f)); // up
        Check(MathF.Abs(yaw) < 1e-4f && MathF.Abs(pitch - MathF.Atan(1f / 3f)) < 1e-4f && pitch > 0f, $"up: {yaw}, {pitch}");
        float yawLimit = Mathf.DegToRad(MobRig.LookYawDegrees), pitchLimit = Mathf.DegToRad(MobRig.LookPitchDegrees);
        Check(MathF.Abs(DeathGaze.Target(new Vector3(-5f, 0f, 0.5f)).Yaw + yawLimit) < 1e-4f, "84° right: clamped to the yaw limit");
        Check(MathF.Abs(DeathGaze.Target(new Vector3(0f, -3f, 1f)).Pitch + pitchLimit) < 1e-4f, "72° down: clamped to the pitch limit");
        Check(DeathGaze.Target(new Vector3(0.1f, 0f, -3f), 0.5f).Yaw == yawLimit, "behind, last looking left: stays left");
        Check(DeathGaze.Target(new Vector3(0.1f, 0f, -3f), -0.5f).Yaw == -yawLimit, "behind, last looking right: stays right");
        Check(DeathGaze.Target(null) == (0f, 0f), "no point: ahead");
        Check(DeathGaze.Target(Vector3.Zero) == (0f, 0f), "the head's own place: ahead");
    }

    [Test("Death: the gaze eases as the players' look, and the head turns to the ball and back")]
    private static void DeathGazeEases()
    {
        float yaw = 0f;
        for (int n = 0; n < 60; n++)
            yaw = DeathGaze.Ease(yaw, 1.2f, DeathDt);
        Check(MathF.Abs(yaw - 1.2f) < 0.01f, $"after 1 s: {yaw}");
        Check(MathF.Abs(DeathGaze.Ease(0f, 1f, MobRig.LookSeconds) - (1f - MathF.Exp(-1f))) < 1e-5f, "one time constant: not the players' easing");
        Check(DeathGaze.Ease(0.3f, 0f, 0f) == 0.3f, "dt 0 changes nothing");
        Check(DeathGaze.Ease(0.1f, 0.1f, DeathDt) == 0.1f, "at the target it stays");

        var rig = NewDeath();
        var standing = new DeathDrive(Vector3.Zero, 0f, false, false);
        RunDeath(rig, standing, 1f);
        Check(MathF.Abs(rig.Head.Y) < 0.01f, $"no ball: head straight ({rig.Head})");
        rig.Step(standing with { LookAt = new Vector3(3f, 0f, 3f) }, DeathDt);
        Check(rig.GazeYaw > 0f && rig.GazeYaw < 0.2f * MathF.PI / 4f, $"first frame: gaze eases, no snap ({rig.GazeYaw})");
        RunDeath(rig, standing with { LookAt = new Vector3(3f, 0f, 3f) }, 2f);
        Check(MathF.Abs(rig.GazeYaw - MathF.PI / 4f) < 0.01f && rig.Head.Y > 0.5f, $"ball to the left: gaze {rig.GazeYaw}, head {rig.Head}");
        RunDeath(rig, standing with { LookAt = new Vector3(-5f, 0f, -1f) }, 2f); // behind to its right: clamped there
        Check(MathF.Abs(rig.GazeYaw + Mathf.DegToRad(MobRig.LookYawDegrees)) < 0.01f, $"ball behind to the right: gaze at the limit ({rig.GazeYaw})");
        RunDeath(rig, standing with { LookAt = new Vector3(0f, 1f, 4f) }, 2f);
        Check(rig.GazePitch > 0.2f && rig.Head.X < -0.15f, $"ball above: pitch {rig.GazePitch}, head {rig.Head}");
        RunDeath(rig, standing, 3f);
        Check(MathF.Abs(rig.GazePitch) < 0.01f && rig.Head.Length() < 0.05f, $"no ball again: straight ({rig.Head})");
    }

    [Test("Death: walking it bobs up off the ground once a stride on a squared sine, never below it, and not at all standing")]
    private static void DeathWalkBob()
    {
        var rig = NewDeath();
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, false), 1f);
        Check(rig.WalkBob == 0f, $"standing it bobs {rig.WalkBob} m");
        var walk = new DeathDrive(new Vector3(0f, 0f, 2f), 0f, false, false); // 2 m/s: past the full-bob speed
        RunDeath(rig, walk, 3f);
        float low = float.PositiveInfinity, high = 0f;
        int bumps = 0;
        float last = rig.WalkBob, rise = 0f;
        for (float t = 0f; t < 2.1f; t += DeathDt)
        {
            rig.Step(walk, DeathDt);
            float bob = rig.WalkBob;
            low = MathF.Min(low, bob);
            high = MathF.Max(high, bob);
            if (bob > last) rise = bob;
            else if (rise > 0f) { bumps++; rise = 0f; } // a peak passed
            last = bob;
        }
        Check(low >= 0f && low < 0.005f, $"the bob's lowest {low} m: not down to the ground at the footfalls, or below it");
        Check(MathF.Abs(high - DeathRig.WalkBobAmplitude) < 0.005f, $"the bob's highest {high} m, not {DeathRig.WalkBobAmplitude}");
        // 2 m/s for 2.1 s over 1.4 m strides: 3 bumps.
        Check(bumps == 3, $"{bumps} bumps in 4.2 m, not one a stride ({DeathRig.WalkStride} m)");
    }

    [Test("Death: leans forward walking ahead, to its right strafing right, and back upright standing")]
    private static void DeathLeans()
    {
        var rig = NewDeath();
        RunDeath(rig, new DeathDrive(new Vector3(0f, 0f, 4.2f), 0f, false, false), 2f);
        Check(rig.Lean.X > 0.15f && MathF.Abs(rig.Lean.Z) < 0.01f, $"walking ahead (+Z, heading 0): lean {rig.Lean}");
        // Heading π/2 faces +X: its right is then +Z.
        var turned = NewDeath();
        RunDeath(turned, new DeathDrive(new Vector3(0f, 0f, 4.2f), MathF.PI / 2f, false, false), 2f);
        Check(turned.Lean.Z > 0.15f && MathF.Abs(turned.Lean.X) < 0.01f, $"moving to its right: roll {turned.Lean}");
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, false), 5f);
        Check(rig.Lean.Length() < 0.01f, $"standing: lean {rig.Lean}");
    }

    [Test("Death: flying it leans 60° forward, hovering or fast ahead, and upright again once it lands")]
    private static void DeathLeansFlying()
    {
        var rig = NewDeath();
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, false, Flying: true), 5f);
        Check(MathF.Abs(rig.Lean.X - DeathRig.FlyLean) < 0.01f && MathF.Abs(rig.Lean.Z) < 0.01f, $"hovering: lean {rig.Lean}, expected 60° forward");
        RunDeath(rig, new DeathDrive(new Vector3(0f, 0f, 20f), 0f, false, false, Flying: true), 5f);
        Check(MathF.Abs(rig.Lean.X - DeathRig.FlyLean) < 0.01f, $"flying fast ahead: lean {rig.Lean}, expected 60° forward");
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, false), 5f);
        Check(rig.Lean.Length() < 0.01f, $"landed, standing: lean {rig.Lean}");
    }

    [Test("Death: squashes crouching, stretches in the air, squashes landing and settles")]
    private static void DeathSquashes()
    {
        var rig = NewDeath();
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, true), 2f);
        Check(MathF.Abs(rig.Squash - DeathRig.CrouchSquash) < 0.02f, $"crouched: squash {rig.Squash:F3}");
        Check(rig.Hover < DeathRig.HoverHeight - 0.1f, $"crouched: hover {rig.Hover:F3}");
        RunDeath(rig, new DeathDrive(new Vector3(0f, 8f, 0f), 0f, true, false), 0.4f);
        Check(rig.Squash < -0.1f, $"rising: squash {rig.Squash:F3}");
        RunDeath(rig, new DeathDrive(new Vector3(0f, -10f, 0f), 0f, true, false), 0.1f);
        float peak = 0f;
        for (int n = 0; n < 30; n++)
        {
            rig.Step(new DeathDrive(Vector3.Zero, 0f, false, false), DeathDt);
            peak = MathF.Max(peak, rig.Squash);
        }
        Check(peak > 0.2f, $"landing: peak squash {peak:F3}");
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, false), 4f);
        Check(MathF.Abs(rig.Squash) < 0.01f, $"settled: squash {rig.Squash:F3}");
    }

    [Test("Death: the hood and robe swing back on a start and wobble on after the body stops, then settle")]
    private static void DeathJiggles()
    {
        var rig = NewDeath();
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, false), 1f);
        float idle = rig.TorsoLinks[0].Length();
        rig.Step(new DeathDrive(new Vector3(0f, 0f, 9f), 0f, false, false), DeathDt);
        RunDeath(rig, new DeathDrive(new Vector3(0f, 0f, 9f), 0f, false, false), 0.2f);
        // Pushed ahead, the tail (pointing down) swings back: its tip toward −Z is a turn about +X.
        Check(rig.TorsoLinks[0].X > 0.1f, $"starting: robe link {rig.TorsoLinks[0]}");
        RunDeath(rig, new DeathDrive(new Vector3(0f, 0f, 9f), 0f, false, false), 3f);
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, false), 0.3f);
        Vector3 head = rig.Head;
        float tip = rig.HeadLinks[2].Length();
        Check(tip > 0.05f, $"just stopped: hood tip {tip:F3} (head {head})");
        RunDeath(rig, new DeathDrive(Vector3.Zero, 0f, false, false), 10f);
        Check(rig.HeadLinks[2].Length() < 0.03f + idle && rig.TorsoLinks[1].Length() < 0.03f + idle,
            $"settled: hood tip {rig.HeadLinks[2]}, robe tip {rig.TorsoLinks[1]}");
    }

    [Test("Death: the scythe sweeps with the slash, left to right first, then back, and goes home")]
    private static void DeathSwings()
    {
        var rig = NewDeath();
        var still = new DeathDrive(Vector3.Zero, 0f, false, false);
        RunDeath(rig, still, 0.5f);
        rig.Swing();
        Check(rig.SwingDirection > 0f, $"first slash direction {rig.SwingDirection}");
        RunDeath(rig, still, DeathRig.WindUpSeconds - DeathDt); // a frame short of the sweep
        Check(MathF.Abs(rig.WeaponYaw - DeathRig.SwingLeft) < 0.4f, $"wound up to its left: yaw {rig.WeaponYaw:F2}");
        RunDeath(rig, still, SlashTiming.SweepSeconds);
        Check(MathF.Abs(rig.WeaponYaw - DeathRig.SwingRight) < 0.3f, $"swept to its right: yaw {rig.WeaponYaw:F2}");
        RunDeath(rig, still, 4f);
        Check(MathF.Abs(rig.WeaponYaw) < 0.02f && rig.WeaponTilt < 0.02f, $"home: yaw {rig.WeaponYaw:F3}, tilt {rig.WeaponTilt:F3}");
        rig.Swing();
        Check(rig.SwingDirection < 0f, $"second slash direction {rig.SwingDirection}");
        RunDeath(rig, still, DeathRig.WindUpSeconds + SlashTiming.SweepSeconds);
        Check(MathF.Abs(rig.WeaponYaw - DeathRig.SwingLeft) < 0.3f, $"swept to its left: yaw {rig.WeaponYaw:F2}");
    }
}
