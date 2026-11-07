using System;
using Godot;

namespace Meadow.Tests;

// Tests of the skeleton's rig (docs/spooky-mobs.md, *Rig*): the procedural rig
// (MobRig: springs, walk cycle, squash and stretch) and the rigged mesh from the
// Blender export (MobMesh.LoadRig). (The echo's tests went with the echo, 2026-11-05.)
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float RigDt = 1f / 60f;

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

    [Test("Rig: the head looks at the target within 80 degrees yaw and 45 pitch, keeping its side behind")]
    private static void RigLookAngles()
    {
        float Deg(float r) => Mathf.RadToDeg(r);
        Vector2 ahead = MobRig.LookAngles(new Vector3(0f, 0f, 5f), 0f);
        Check(Mathf.Abs(ahead.X) < 1e-4f && Mathf.Abs(ahead.Y) < 1e-4f, $"ahead: {ahead}");
        Vector2 left = MobRig.LookAngles(new Vector3(5f, 0f, 0f), 0f);
        Check(Mathf.Abs(Deg(left.X) - 80f) < 1e-3f && Mathf.Abs(left.Y) < 1e-4f, $"left: {left}");
        Vector2 right = MobRig.LookAngles(new Vector3(-5f, 0f, 0f), 0f);
        Check(Mathf.Abs(Deg(right.X) + 80f) < 1e-3f, $"right: {right}");
        Vector2 mild = MobRig.LookAngles(new Vector3(5f, 0f, 5f * MathF.Sqrt(3f)), 0f);
        Check(Mathf.Abs(Deg(mild.X) - 30f) < 1e-2f, $"30 degrees to the left: {mild}");
        Vector2 high = MobRig.LookAngles(new Vector3(0f, 5f * MathF.Sqrt(3f), 5f), 0f);
        Check(Mathf.Abs(Deg(high.Y) - 45f) < 1e-3f, $"60 degrees up: {high}");
        Vector2 low = MobRig.LookAngles(new Vector3(0f, -5f, 5f), 0f);
        Check(Mathf.Abs(Deg(low.Y) + 45f) < 1e-3f, $"45 down: {low}");
        Vector2 slight = MobRig.LookAngles(new Vector3(0f, 2f, 5f), 0f);
        Check(Mathf.Abs(Deg(slight.Y) - Deg(MathF.Atan2(2f, 5f))) < 1e-3f, $"unclamped pitch: {slight}");
        Vector2 behind = MobRig.LookAngles(new Vector3(1f, 0f, -5f), 0f);
        Check(Mathf.Abs(Deg(behind.X) - 80f) < 1e-3f, $"behind, left: {behind}");
        // At the seam the head keeps the side it had, whichever side of straight back the target is.
        foreach (float side in new[] { 1f, -1f })
            foreach (float x in new[] { 0.01f, -0.01f, 0f })
            {
                Vector2 seam = MobRig.LookAngles(new Vector3(x, 0f, -5f), side * 0.5f);
                Check(Mathf.Abs(Deg(seam.X) - side * 80f) < 1e-3f, $"seam x {x}, previous side {side}: {seam}");
            }
        Vector2 on = MobRig.LookAngles(Vector3.Zero, 0.3f);
        Check(on == default, $"on the head: {on}");

        // The eased look reaches the target and holds at any frame rate; dt 0 changes nothing.
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        foreach (float dt in new[] { RigDt, 0.1f })
        {
            var state = default(RigState);
            var drive = new RigDrive(default, 0f, 0f, 0f, Look: new Vector2(1f, -0.5f));
            for (int n = 0; n < (int)(3f / dt); n++)
                MobRig.Animate(ref state, drive, skeleton, dt);
            Check((state.Look - drive.Look).Length() < 1e-3f, $"dt {dt}: the look ended at {state.Look}");
        }
        var frozen = default(RigState);
        MobRig.Animate(ref frozen, new RigDrive(default, 0f, 0f, 0f, Look: new Vector2(1f, 0f)), skeleton, 0f);
        Check(frozen.Look == default, "a stopped world moves the head");
    }

    [Test("Rig: holding a ball reaches both arms forward, eases in and out, gives way to the kick, and stands still at dt 0")]
    private static void RigHoldArms()
    {
        // The arm bone points along its side (x: left) in the T-pose; held, it reaches forward (z) and a little down.
        foreach (bool left in new[] { true, false })
        {
            Vector3 tip = MobRig.HoldArm(left) * new Vector3(left ? 1f : -1f, 0f, 0f);
            Check(tip.Z > 0.7f && tip.Y < 0.1f, $"{(left ? "left" : "right")} arm reaches {tip}");
            Check(tip.X * (left ? 1f : -1f) >= 0f && MathF.Abs(tip.X) < 0.6f, $"{(left ? "left" : "right")} arm splays to {tip}");
        }
        Check(Mathf.Abs(MobRig.HoldShare(1f, 1f)) < 1e-6f && Mathf.Abs(MobRig.HoldShare(1f, 0f) - 1f) < 1e-6f, "the kick layer does not give way");
        MobKindSettings skeleton = MobKindSettings.Defaults()[(int)MobKind.Skeleton];
        foreach (float dt in new[] { RigDt, 0.1f })
        {
            var state = default(RigState);
            var holding = new RigDrive(default, 0f, 0f, 0f, Hold: 1f);
            float t = 0f;
            for (; t < 0.15f - 1e-4f; t += dt)
                MobRig.Animate(ref state, holding, skeleton, dt);
            float expected = 1f - MathF.Exp(-t / MobRig.HoldSeconds);
            Check(MathF.Abs(state.Hold - expected) < 1e-3f, $"dt {dt}: after {t} s the hold is {state.Hold}, not {expected}");
            for (int n = 0; n < (int)(3f / dt); n++)
                MobRig.Animate(ref state, holding, skeleton, dt);
            Check(state.Hold > 0.999f, $"dt {dt}: holds at {state.Hold}");
            for (int n = 0; n < (int)(3f / dt); n++)
                MobRig.Animate(ref state, default, skeleton, dt);
            Check(state.Hold < 1e-3f, $"dt {dt}: lets go to {state.Hold}");
        }
        var frozen = default(RigState);
        MobRig.Animate(ref frozen, new RigDrive(default, 0f, 0f, 0f, Hold: 1f), skeleton, 0f);
        Check(frozen.Hold == 0f, "a stopped world moves the arms");
    }
}
