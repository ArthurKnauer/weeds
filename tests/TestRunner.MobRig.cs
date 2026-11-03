using System;
using Godot;

namespace Meadow.Tests;

// Tests of the skeleton's echo and rig (docs/spooky-mobs.md, *Rig*): the player's
// recent inputs (PlayerEcho), which a copying skeleton plays its own delay late with
// its own body, strafes mirrored and jumps after a crouch; the procedural rig
// (MobRig: springs, walk cycle, squash and stretch) and the rigged mesh from the
// Blender export (MobMesh.LoadRig). Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float RigDt = 1f / 60f;

    [Test("Player echo: interpolates the strafe, finds jump presses, forgets beyond its span")]
    private static void PlayerEchoRecordsAndReads()
    {
        var echo = new PlayerEcho();
        Check(echo.At(1.0) == default, "an empty echo isn't standing still");
        for (int n = 0; n <= 60; n++)
        {
            double t = n / 60.0;
            echo.Record(t, new EchoSample((float)t, n == 30, n % 2 == 1));
        }
        EchoSample mid = echo.At(10.5 / 60.0);
        Check(Mathf.Abs(mid.Strafe - 10.5f / 60f) < 1e-5f, $"strafe between samples {mid.Strafe}, expected {10.5f / 60f}");
        Check(!mid.Crouching, "between samples 10 and 11 the crouch is the earlier one's (standing)");
        Check(echo.At(-5.0).Strafe == 0f && echo.At(5.0).Strafe == 1f, "before the first and after the last the edge samples hold");

        double press = echo.NextJump(0.2, 0.9);
        Check(Math.Abs(press - 0.5) < 1e-9, $"jump press found at {press}, expected 0.5");
        Check(double.IsPositiveInfinity(echo.NextJump(0.5, 0.9)), "a press at the window's start counts (it is after, not at)");
        Check(double.IsPositiveInfinity(echo.NextJump(0.0, 0.45)), "a press after the window found");

        // Out of order: dropped. Then 3 s more: only about a span's worth stays.
        echo.Record(0.5, new EchoSample(-1f, false, false));
        Check(echo.At(1.0).Strafe == 1f, "an out-of-order sample replaced the last one");
        for (int n = 61; n <= 240; n++)
            echo.Record(n / 60.0, default);
        Check(echo.Count is >= 60 and <= 62, $"after 4 s the echo holds {echo.Count} samples, expected a span's (61 or 62)");
        Check(echo.At(4.0 - PlayerEcho.Span).Strafe == 0f, "the span's start isn't readable");
    }

    /// <summary>
    /// An echo of a player pressing nothing until <paramref name="from"/> s, then holding
    /// <paramref name="strafe"/>; sampled at 60 Hz up to <paramref name="until"/> s, the
    /// time it is read at (as in the game, which records each frame before the mobs read:
    /// recorded further ahead, the echo would forget what lies a span before its last sample).
    /// </summary>
    private static PlayerEcho StrafeEcho(double from, float strafe, double until)
    {
        var echo = new PlayerEcho();
        for (int n = 0; n / 60.0 <= until; n++)
            echo.Record(n / 60.0, new EchoSample(n / 60.0 >= from ? strafe : 0f, false, false));
        return echo;
    }

    [Test("Skeleton echo: a strafe input steps it sideways like a mirror image, after its own delay, at its own speed")]
    private static void SkeletonEchoMirrorsSideways()
    {
        // Skeletons 5 m along +X; across their line to the player is ±Z.
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 5f, 5f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        store.EchoDelay[0] = 0f; // 10 ms late
        store.EchoDelay[1] = 1f; // 200 ms late
        // The player (facing the skeletons, along +X) presses right (its right: +Z) from t = 1 s.
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        DecideFrames(store, kinds, senses with { Echo = StrafeEcho(1.0, 1f, 0.9), Time = 0.9 }, 40); // time to turn to the player
        Check(store.Action[0] == MobAction.Mimic, $"the skeleton does {store.Action[0]}, expected Mimic");
        Check(Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] + Mathf.Pi / 2f)) < 0.01f, $"the skeleton faces {store.Heading[0]}, expected −π/2 (the player)");

        // Played frame by frame: its own body eases toward its walk speed, as the player's does.
        Vector2 early = Vector2.Zero, late = Vector2.Zero;
        for (int n = 1; n <= 18; n++)
        {
            double now = 0.9 + n / 60.0; // to 1.2 s
            MobBrain.Decide(store, kinds, senses with { Echo = StrafeEcho(1.0, 1f, now), Time = now }, RigDt);
            if (n == 12) // 1.1 s: 100 ms after the press
            {
                early = store.Desired[0] / RigDt;
                late = store.Desired[1] / RigDt;
            }
        }
        Check(Mathf.Abs(early.X) < 1e-4f && early.Y > 0.5f && early.Y < skeleton.MimicWalkSpeed,
            $"100 ms after the press the 10 ms skeleton moves at {early}, expected +Z (the same way in the world), still speeding up");
        Check(late == Vector2.Zero, $"100 ms after the press the 200 ms skeleton already moves at {late}");
        Vector2 settled = Vector2.Zero;
        for (int n = 1; n <= 60; n++)
        {
            double now = 1.2 + n / 60.0;
            MobBrain.Decide(store, kinds, senses with { Echo = StrafeEcho(1.0, 1f, now), Time = now }, RigDt);
            settled = store.Desired[1] / RigDt;
        }
        Check(settled.DistanceTo(new Vector2(0f, skeleton.MimicWalkSpeed)) < 0.05f,
            $"a second on the 200 ms skeleton moves at {settled}, expected its walk speed {skeleton.MimicWalkSpeed} m/s along +Z");

        // Facing each other, the player's right is the skeleton's left: the skeleton (facing −X) has its left at +Z.
        Check(store.Desired[0].Normalized().Dot(-MobBrain.Right(store.Heading[0])) > 0.999f,
            "the player pressing right (+Z) doesn't move the skeleton to the skeleton's left");

        // Half a strafe (a diagonal) half the speed; no strafe input, no step, however the player moves.
        (MobStore half, _) = MobsAt(MobKind.Skeleton, 5f, 5f);
        DecideFrames(half, kinds, senses with { Echo = StrafeEcho(0.0, 0.5f, 1.0), Time = 1.0 }, 120);
        Check(Mathf.Abs((half.Desired[0] / RigDt).Length() - skeleton.MimicWalkSpeed / 2f) < 0.05f,
            $"at half a strafe it steps at {(half.Desired[0] / RigDt).Length()} m/s, expected {skeleton.MimicWalkSpeed / 2f}");
        (MobStore still, _) = MobsAt(MobKind.Skeleton, 5f);
        DecideFrames(still, kinds, senses with { Echo = StrafeEcho(0.0, 0f, 1.0), Time = 1.0, Speed = 9f }, 30);
        Check(still.Desired[0] == Vector2.Zero, $"without a strafe input it moves by {still.Desired[0]}");
        Check(skeleton.EchoDelayMinSeconds == 0.01f && skeleton.EchoDelayMaxSeconds == 0.2f, "the delays aren't the asked 10–200 ms");

        // The delays spread over the range: drawn once per mob, from a copy of its stream.
        var spread = new MobStore(2000, 5);
        float low = 1f, high = 0f;
        for (int i = 0; i < spread.Capacity; i++)
        {
            int j = spread.Add(Vector2.Zero, 0f);
            low = Mathf.Min(low, spread.EchoDelay[j]);
            high = Mathf.Max(high, spread.EchoDelay[j]);
        }
        Check(low < 0.01f && high > 0.99f, $"2000 delays span {low}…{high} of the range");
    }

    [Test("Skeleton spacing: a copying skeleton walks toward or away from the player into its own distance range, and stays put in it")]
    private static void SkeletonKeepsItsDistance()
    {
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        Check(skeleton.MimicNearMinMeters == 3f && skeleton.MimicNearMaxMeters == 4f && skeleton.MimicFarMinMeters == 4f && skeleton.MimicFarMaxMeters == 5f,
            "the distance ranges aren't the asked 3–4 m and 4–5 m");
        var store = new MobStore(4, 31);
        foreach (float d in new[] { 1f, 3.5f, 4.5f, 9f })
            store.Add(new Vector2(d, 0f), 0f);
        for (int i = 0; i < store.Count; i++)
            store.MimicSpacing[i] = new Vector2(0.5f, 0.5f); // 3.5 … 4.5 m
        Vector2 Walk(int i) => MobBrain.Approach(store, i, skeleton, Vector2.Zero);
        Check(Walk(0).IsEqualApprox(new Vector2(skeleton.MimicWalkSpeed, 0f)), $"too close (1 m) it walks {Walk(0)}, expected away at its walk speed");
        Check(Walk(1) == Vector2.Zero && Walk(2) == Vector2.Zero, $"at the edges of its range it walks {Walk(1)}, {Walk(2)}");
        Check(Walk(3).IsEqualApprox(new Vector2(-skeleton.MimicWalkSpeed, 0f)), $"too far (9 m) it walks {Walk(3)}, expected toward the player");

        // Each draws its own range once, inside the kind's.
        var many = new MobStore(64, 7);
        for (int n = 0; n < 64; n++)
            many.Add(Vector2.Zero, 0f);
        float lo = 1f, hi = 0f;
        for (int i = 0; i < many.Count; i++)
        {
            Vector2 s = many.MimicSpacing[i];
            Check(s.X >= 0f && s.X < 1f && s.Y >= 0f && s.Y < 1f, $"spacing {s} outside [0, 1)");
            lo = MathF.Min(lo, s.X);
            hi = MathF.Max(hi, s.X);
        }
        Check(hi - lo > 0.5f, $"the skeletons' nearest distances barely differ ({lo}…{hi})");
    }

    [Test("Skeleton echo: a jump press makes it jump on its own, a delay plus the anticipation late, crouching first; no press, no jump")]
    private static void SkeletonEchoJumps()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 5f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        store.EchoDelay[0] = 0.5f;
        float delay = Mathf.Lerp(skeleton.EchoDelayMinSeconds, skeleton.EchoDelayMaxSeconds, 0.5f);

        // The player presses jump at t = 1 s, and again at 1.5 s (in the skeleton's air: no double jump).
        var echo = new PlayerEcho();
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f, Echo = echo };
        float highest = 0f, lastAnticipation = 0f;
        double firstLift = -1, firstCrouch = -1, landed = -1;
        bool rising = true;
        for (int n = 0; n <= 240; n++)
        {
            // Recorded frame by frame, as the game does.
            double now = n / 60.0;
            echo.Record(now, new EchoSample(0f, n is 60 or 90, false));
            MobBrain.Decide(store, kinds, senses with { Time = now }, RigDt);
            float lift = store.Lift[0], antic = store.Anticipation[0];
            Check(MobPose.Of(store, 0, skeleton).Hop == lift, "the pose doesn't lift by its jump");
            highest = Mathf.Max(highest, lift);
            if (lift > 0f && firstLift < 0)
                firstLift = now;
            if (lift == 0f && firstLift >= 0 && landed < 0)
                landed = now;
            if (antic > 0f && firstCrouch < 0)
                firstCrouch = now;
            if (antic > 0f && antic < lastAnticipation)
                rising = false;
            Check(!(lift > 0f && antic > 0f), $"at {now:F3} s it crouches ({antic}) in the air ({lift} m)");
            Check(landed < 0 || lift == 0f, $"at {now:F3} s, landed at {landed:F3} s, it is {lift} m up: jumped twice");
            lastAnticipation = antic;
        }
        float v = skeleton.MimicJumpVelocity, peak = v * v / (2f * MobBrain.Gravity);
        Check(Mathf.Abs(highest - peak) < 0.1f, $"its jump peaked at {highest:F3} m, expected {peak:F3} m from its own take-off speed");
        double expected = 1.0 + delay + skeleton.AnticipationSeconds;
        Check(Math.Abs(firstLift - expected) < 2.5 / 60.0, $"it left the ground at {firstLift:F3} s, expected {expected:F3} s");
        Check(Math.Abs(firstCrouch - (1.0 + delay)) < 2.5 / 60.0, $"the crouch began at {firstCrouch:F3} s, expected {1.0 + delay:F3} s");
        Check(Math.Abs(landed - firstLift - 2.0 * v / MobBrain.Gravity) < 3.0 / 60.0, $"it flew {landed - firstLift:F3} s, expected {2f * v / MobBrain.Gravity:F3} s");
        Check(rising, "the crouch before the take-off didn't only deepen");

        // The player in the air without pressing jump (a bounce off a stomp, a fall): the skeleton stays down.
        (MobStore down, _) = MobsAt(MobKind.Skeleton, 5f);
        var quiet = new PlayerEcho();
        for (int n = 0; n <= 120; n++)
        {
            quiet.Record(n / 60.0, default);
            MobBrain.Decide(down, kinds, senses with { Echo = quiet, Time = n / 60.0, PlayerFeet = 2f, PlayerFall = -0.1f }, RigDt);
            Check(down.Lift[0] == 0f && down.Anticipation[0] == 0f, $"at {n / 60.0:F3} s, no jump pressed, it lifts {down.Lift[0]} m");
        }
    }

    [Test("Rig: rest hangs the arms about the shoulders and leaves the rest; springs settle at any dt")]
    private static void RigRestPose()
    {
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        Vector3[] pivots = MobMesh.LoadRig(MobKind.Skeleton).Pivots;
        Span<Transform3D> bones = stackalloc Transform3D[MobRig.BoneCount];
        MobRig.Pose(default, 0f, skeleton, pivots, bones);
        foreach (RigBone b in new[] { RigBone.Torso, RigBone.Head, RigBone.LegL, RigBone.LegR })
            Check(bones[(int)b].IsEqualApprox(Transform3D.Identity), $"{b} moves at rest: {bones[(int)b]}");
        foreach ((RigBone arm, float side) in new[] { (RigBone.ArmL, 1f), (RigBone.ArmR, -1f) })
        {
            Vector3 shoulder = pivots[(int)arm], hand = shoulder + new Vector3(side * 0.6f, 0f, 0f);
            Check((bones[(int)arm] * shoulder).IsEqualApprox(shoulder), $"{arm} moves its shoulder");
            Vector3 hung = bones[(int)arm] * hand;
            Check(hung.Y < shoulder.Y - 0.5f && side * (hung.X - shoulder.X) > 0f, $"{arm}'s hand at {hung}, expected hanging down on its side of {shoulder}");
        }

        // The spring settles, overshooting with damping below 1, at a frame and at a 0.1 s hitch.
        foreach (float dt in new[] { RigDt, 0.1f })
        {
            float x = 0f, v = 0f, most = 0f;
            for (int n = 0; n < (int)(5f / dt); n++)
            {
                MobRig.Spring(ref x, ref v, 1f, 2f, 0.3f, dt);
                most = Mathf.Max(most, x);
            }
            Check(Mathf.Abs(x - 1f) < 1e-3f && float.IsFinite(v), $"dt {dt}: the spring ended at {x}");
            Check(dt > 0.05f || most > 1.1f, $"dt {dt}: an underdamped spring peaked at {most}, expected an overshoot");
        }
    }

    [Test("Rig: walking strides with the distance, bobs and sways, leans in and overshoots when it stops; a landing squashes")]
    private static void RigWalksAndLands()
    {
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        Vector3[] pivots = MobMesh.LoadRig(MobKind.Skeleton).Pivots;
        Span<Transform3D> bones = stackalloc Transform3D[MobRig.BoneCount];
        var state = default(RigState);
        var walk = new RigDrive(new Vector2(0f, 1.2f), 0f, 0f, 0f); // forward (+Z) at 1.2 m/s
        float sway = 0f, legForward = 0f;
        for (int n = 0; n < 180; n++)
        {
            MobRig.Animate(ref state, walk, skeleton, RigDt);
            MobRig.Pose(state, 0f, skeleton, pivots, bones);
            sway = Mathf.Max(sway, Mathf.Abs(bones[(int)RigBone.Torso].Basis.Y.X));
            Vector3 foot = bones[(int)RigBone.LegL] * (pivots[(int)RigBone.LegL] with { Y = 0f });
            legForward = Mathf.Max(legForward, foot.Z);
        }
        Check(state.Gait > 0.95f, $"after 3 s of walking the gait is {state.Gait}");
        Check(state.Lean.X > 0.05f, $"walking forward it leans {Mathf.RadToDeg(state.Lean.X):F1}°, expected forward");
        Check(sway > 0.05f, $"the torso's top swayed {sway:F3} sideways, expected a roll left and right");
        Check(legForward > 0.2f, $"the left foot reached {legForward:F2} m forward, expected a stride");

        // The phase: one step (π) per stride length.
        var counted = default(RigState) with { Velocity = new Vector2(0f, 1f) };
        MobRig.Animate(ref counted, new RigDrive(new Vector2(0f, 1f), 0f, 0f, 0f), skeleton, 0.1f);
        float expected = 0.1f * 1f / skeleton.StrideLength * Mathf.Pi;
        Check(Mathf.Abs(counted.Phase - expected) < 0.02f, $"0.1 s at 1 m/s advanced the phase by {counted.Phase:F3}, expected {expected:F3}");

        // Stopping: the lean swings back past upright (follow-through).
        float leastLean = state.Lean.X;
        for (int n = 0; n < 120; n++)
        {
            MobRig.Animate(ref state, walk with { Velocity = Vector2.Zero }, skeleton, RigDt);
            leastLean = Mathf.Min(leastLean, state.Lean.X);
        }
        Check(leastLean < -0.005f, $"after stopping the lean only fell to {Mathf.RadToDeg(leastLean):F2}°, expected an overshoot back");

        // A landing at 4 m/s: squashes, then bounces past rest; in the air it stretches.
        var jump = default(RigState);
        float most = 0f, least = 0f, stretched = 1f;
        for (int n = 0; n < 120; n++)
        {
            float t = n * RigDt;
            float lift = Mathf.Max(0f, 4f * t - 0.5f * 16f * t * t); // in the air for 0.5 s
            MobRig.Animate(ref jump, new RigDrive(Vector2.Zero, 0f, lift, 0f), skeleton, RigDt);
            MobRig.Pose(jump, 0f, skeleton, pivots, bones);
            if (lift > 0f)
                stretched = Mathf.Max(stretched, bones[(int)RigBone.Torso].Basis.Y.Y);
            else if (n > 30)
            {
                most = Mathf.Max(most, jump.Squash);
                least = Mathf.Min(least, jump.Squash);
            }
        }
        Check(stretched > 1.05f, $"rising it stretched to {stretched:F3} of its height");
        Check(most > 0.08f && least < -0.01f, $"after landing the squash ran {least:F3}…{most:F3}, expected a squash and a bounce past rest");

        // The crouch before a jump squashes about the feet: they stay on the ground.
        MobRig.Pose(default, 1f, skeleton, pivots, bones);
        Vector3 sole = pivots[(int)RigBone.LegL] with { Y = 0f };
        Check(Mathf.Abs((bones[(int)RigBone.LegL] * sole).Y) < 1e-4f && bones[(int)RigBone.LegL].Basis.Y.Y < 0.85f,
            $"anticipation: the sole at {bones[(int)RigBone.LegL] * sole}, the height scaled by {bones[(int)RigBone.LegL].Basis.Y.Y}");
    }

    [Test("Rig: a foot lands once per stride while walking (the phase past a multiple of π), never standing")]
    private static void RigFootsteps()
    {
        Check(MobRig.Stepped(3.1f, 3.2f, 1f) && MobRig.Stepped(6.25f, 0.05f, 1f), "past π, or wrapping past 2π, isn't a step");
        Check(!MobRig.Stepped(0.1f, 3.1f, 1f) && !MobRig.Stepped(2f, 2f, 1f), "within a half cycle, or not moving, is a step");
        Check(!MobRig.Stepped(3.1f, 3.2f, MobRig.StepGait - 0.01f), "a shuffle below the step gait is a step");

        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        var state = default(RigState);
        var walk = new RigDrive(new Vector2(0f, 1.2f), 0f, 0f, 0f);
        int steps = 0;
        for (int n = 0; n < 600; n++) // 10 s
        {
            float before = state.Phase;
            MobRig.Animate(ref state, walk, skeleton, RigDt);
            if (MobRig.Stepped(before, state.Phase, state.Gait))
                steps++;
        }
        // About 12 m walked (less while it speeds up), a step per stride length.
        float most = 12f / skeleton.StrideLength;
        Check(steps > 0.85f * most && steps <= most + 1f, $"10 s at 1.2 m/s took {steps} steps, expected about {most:F0}");

        int standing = 0;
        var still = default(RigState);
        for (int n = 0; n < 120; n++)
        {
            float before = still.Phase;
            MobRig.Animate(ref still, new RigDrive(Vector2.Zero, 0f, 0f, 0f), skeleton, RigDt);
            if (MobRig.Stepped(before, still.Phase, still.Gait))
                standing++;
        }
        Check(standing == 0, $"standing still it took {standing} steps");
    }

    [Test("Rig: the skeleton's GLB loads with six bones' pivots, two bones per vertex, at 1.5x")]
    private static void RigLoadsFromGlb()
    {
        RigModel model = MobMesh.LoadRig(MobKind.Skeleton);
        float scale = MobMesh.Scale(MobKind.Skeleton);
        Aabb bounds = model.Mesh.GetAabb();
        float height = MobKindSettings.Defaults()[(int)MobKind.Skeleton].Height;
        Check(Mathf.Abs(bounds.Size.Y - height) < 0.01f && Mathf.Abs(bounds.Position.Y) < 0.01f, $"the rigged mesh spans {bounds}, expected 0…{height} m tall");
        // The heads of tools/export_spooky_mobs.py's SKELETON_BONES (Blender y = −Godot z), scaled.
        Vector3[] expected =
        [
            new(0f, 0.50f, -0.02f), new(0f, 0.85f, 0f), new(0.20f, 0.76f, -0.02f), new(-0.20f, 0.76f, -0.02f),
            new(0.09f, 0.48f, -0.01f), new(-0.09f, 0.48f, -0.01f),
        ];
        for (int b = 0; b < MobRig.BoneCount; b++)
            Check(model.Pivots[b].DistanceTo(expected[b] * scale) < 1e-3f, $"{(RigBone)b} pivot at {model.Pivots[b]}, expected {expected[b] * scale}");

        Godot.Collections.Array arrays = model.Mesh.SurfaceGetArrays(0);
        float[] custom = arrays[(int)Mesh.ArrayType.Custom0].AsFloat32Array();
        int vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
        Check(custom.Length == vertices * 4, $"{custom.Length} custom floats for {vertices} vertices");
        var used = new int[MobRig.BoneCount];
        for (int v = 0; v < vertices; v++)
        {
            float a = custom[v * 4], b = custom[v * 4 + 1], w = custom[v * 4 + 2];
            Check(a is >= 0 and < MobRig.BoneCount && b is >= 0 and < MobRig.BoneCount && w is >= 0.5f and <= 1f && a == MathF.Round(a),
                $"vertex {v}: bones {a}, {b}, weight {w}");
            used[(int)a]++;
        }
        for (int b = 0; b < MobRig.BoneCount; b++)
            Check(used[b] > 20, $"{(RigBone)b} leads only {used[b]} vertices");
    }
}
