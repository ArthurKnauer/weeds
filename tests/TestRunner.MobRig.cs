using System;
using Godot;

namespace Meadow.Tests;

// Tests of the skeleton's echo and rig (docs/spooky-mobs.md, *Rig*): the player's
// recent moves (PlayerEcho), which a copying skeleton plays its own delay late,
// sideways steps mirrored and jumps as high after a crouch; the procedural rig
// (MobRig: springs, walk cycle, squash and stretch) and the rigged mesh from the
// Blender export (MobMesh.LoadRig). Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float RigDt = 1f / 60f;

    [Test("Player echo: interpolates between samples, finds take-offs, forgets beyond its span")]
    private static void PlayerEchoRecordsAndReads()
    {
        var echo = new PlayerEcho();
        Check(echo.At(1.0) == default, "an empty echo isn't standing still");
        for (int n = 0; n <= 60; n++)
        {
            double t = n / 60.0;
            echo.Record(t, new EchoSample(new Vector2((float)t, 0f), n >= 30 ? 0.2f : 0f, n >= 30, n % 2 == 1));
        }
        EchoSample mid = echo.At(10.5 / 60.0);
        Check(Mathf.Abs(mid.Velocity.X - 10.5f / 60f) < 1e-5f, $"velocity between samples {mid.Velocity.X}, expected {10.5f / 60f}");
        Check(!mid.Crouching, "between samples 10 and 11 the crouch is the earlier one's (standing)");
        Check(echo.At(-5.0).Velocity.X == 0f && echo.At(5.0).Velocity.X == 1f, "before the first and after the last the edge samples hold");

        double takeoff = echo.NextTakeoff(0.2, 0.9);
        Check(Math.Abs(takeoff - 0.5) < 1e-9, $"take-off found at {takeoff}, expected 0.5");
        Check(double.IsPositiveInfinity(echo.NextTakeoff(0.5, 0.9)), "a take-off at the window's start counts (it is after, not at)");
        Check(double.IsPositiveInfinity(echo.NextTakeoff(0.0, 0.45)), "a take-off after the window found");

        // Out of order: dropped. Then 3 s more: only about a span's worth stays.
        echo.Record(0.5, new EchoSample(Vector2.One, 0f, false, false));
        Check(echo.At(1.0).Velocity.X == 1f, "an out-of-order sample replaced the last one");
        for (int n = 61; n <= 240; n++)
            echo.Record(n / 60.0, default);
        Check(echo.Count is >= 60 and <= 62, $"after 4 s the echo holds {echo.Count} samples, expected a span's (61 or 62)");
        Check(echo.At(4.0 - PlayerEcho.Span).Velocity == Vector2.Zero, "the span's start isn't readable");
    }

    /// <summary>
    /// An echo of a player standing still until <paramref name="from"/> s, then moving at
    /// <paramref name="velocity"/>; sampled at 60 Hz up to <paramref name="until"/> s, the
    /// time it is read at (as in the game, which records each frame before the mobs read:
    /// recorded further ahead, the echo would forget what lies a span before its last sample).
    /// </summary>
    private static PlayerEcho StepEcho(double from, Vector2 velocity, double until)
    {
        var echo = new PlayerEcho();
        for (int n = 0; n / 60.0 <= until; n++)
            echo.Record(n / 60.0, new EchoSample(n / 60.0 >= from ? velocity : Vector2.Zero, 0f, false, false));
        return echo;
    }

    [Test("Skeleton echo: it steps sideways like a mirror image, after its own delay, and not towards the player")]
    private static void SkeletonEchoMirrorsSideways()
    {
        // Skeletons 5 m along +X; across their line to the player is ±Z.
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 5f, 5f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        store.EchoDelay[0] = 0f; // 10 ms late
        store.EchoDelay[1] = 1f; // 200 ms late
        // The player (facing the skeletons, along +X) steps to its right, +Z, at 2 m/s from t = 1 s.
        var step = new Vector2(0f, 2f);
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        DecideFrames(store, kinds, senses with { Echo = StepEcho(1.0, step, 0.9), Time = 0.9 }, 40); // time to turn to the player
        Check(store.Action[0] == MobAction.Mimic, $"the skeleton does {store.Action[0]}, expected Mimic");

        MobBrain.Decide(store, kinds, senses with { Echo = StepEcho(1.0, step, 1.1), Time = 1.1 }, RigDt);
        Vector2 early = store.Desired[0] / RigDt, late = store.Desired[1] / RigDt;
        Check(early.DistanceTo(new Vector2(0f, 2f)) < 1e-3f, $"100 ms after the step the 10 ms skeleton moves at {early}, expected (0, 2): the same way in the world");
        Check(late == Vector2.Zero, $"100 ms after the step the 200 ms skeleton already moves at {late}");
        MobBrain.Decide(store, kinds, senses with { Echo = StepEcho(1.0, step, 1.3), Time = 1.3 }, RigDt);
        Check((store.Desired[1] / RigDt).DistanceTo(new Vector2(0f, 2f)) < 1e-3f, $"300 ms after the step the 200 ms skeleton moves at {store.Desired[1] / RigDt}");

        // Facing each other, the player's right is the skeleton's left: the skeleton (facing −X) has its left at +Z.
        Vector2 skeletonLeft = new(Mathf.Cos(store.Heading[0]), -Mathf.Sin(store.Heading[0]));
        Check(Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] + Mathf.Pi / 2f)) < 0.01f, $"the skeleton faces {store.Heading[0]}, expected −π/2 (the player)");
        Check(store.Desired[0].Normalized().Dot(skeletonLeft) > 0.999f, "the player stepping to its right (+Z) doesn't move the skeleton to the skeleton's left");

        // Towards the player: no step (only the sideways part is copied).
        (MobStore towards, _) = MobsAt(MobKind.Skeleton, 5f);
        PlayerEcho approach = StepEcho(0.0, new Vector2(2f, 0f), 1.0);
        DecideFrames(towards, kinds, senses with { Echo = approach, Time = 1.0 }, 3);
        Check(towards.Desired[0].Length() < 1e-6f, $"a player walking straight at it moves it by {towards.Desired[0]}");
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

    [Test("Skeleton echo: it jumps as high as the player, a delay plus the anticipation late, crouching for it first")]
    private static void SkeletonEchoJumps()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 5f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        store.EchoDelay[0] = 0.5f;
        float delay = Mathf.Lerp(skeleton.EchoDelayMinSeconds, skeleton.EchoDelayMaxSeconds, 0.5f);

        // The player jumps at t = 1 s: 5 m/s up under 12 m/s² (peaks 1.04 m after 0.42 s).
        const float up = 5f, gravity = 12f;
        var echo = new PlayerEcho();
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f, Echo = echo };

        float highest = 0f, lastAnticipation = 0f;
        double firstLift = -1, firstCrouch = -1;
        bool rising = true;
        for (int n = 0; n <= 180; n++)
        {
            // Recorded frame by frame, as the game does.
            double now = n / 60.0, air = now - 1.0;
            float jumped = air > 0 ? (float)(up * air - 0.5 * gravity * air * air) : 0f;
            echo.Record(now, new EchoSample(Vector2.Zero, Mathf.Max(0f, jumped), jumped > 0f, false));
            MobBrain.Decide(store, kinds, senses with { Time = now }, RigDt);
            float lift = store.Lift[0], antic = store.Anticipation[0];
            Check(MobPose.Of(store, 0, skeleton).Hop == lift, "the pose doesn't lift by the copied lift");
            highest = Mathf.Max(highest, lift);
            if (lift > 0f && firstLift < 0)
                firstLift = now;
            if (antic > 0f && firstCrouch < 0)
                firstCrouch = now;
            if (antic > 0f && antic < lastAnticipation)
                rising = false;
            Check(!(lift > 0f && antic > 0f), $"at {now:F3} s it crouches ({antic}) in the air ({lift} m)");
            lastAnticipation = antic;
        }
        float peak = up * up / (2f * gravity);
        Check(Mathf.Abs(highest - peak) < 0.01f, $"the copy peaked at {highest:F3} m, the player at {peak:F3} m");
        double expected = 1.0 + delay + skeleton.AnticipationSeconds;
        Check(Math.Abs(firstLift - expected) < 2.5 / 60.0, $"the copy left the ground at {firstLift:F3} s, expected {expected:F3} s");
        Check(Math.Abs(firstCrouch - (1.0 + delay)) < 2.5 / 60.0, $"the crouch began at {firstCrouch:F3} s, expected {1.0 + delay:F3} s");
        Check(rising, "the crouch before the take-off didn't only deepen");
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
