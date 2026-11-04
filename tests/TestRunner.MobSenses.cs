using System;
using Godot;

namespace Meadow.Tests;

// Tests of what the mobs sense of the player (docs/spooky-mobs.md, task 4): the
// view cone (MobSenses.IsWatched, the horizontal half view angle) and the startle
// hop after a player jump (MobAction.Startled, its pose); marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>A camera at the origin looking along +Z with a horizontal half view angle of <paramref name="halfDegrees"/>.</summary>
    private static MobSenses CameraAlongZ(float halfDegrees) => new()
    {
        Camera = Vector2.Zero,
        View = new Vector2(0f, 1f),
        CosHalfView = Mathf.Cos(Mathf.DegToRad(halfDegrees)),
    };

    /// <summary>The XZ point <paramref name="distance"/> m from the origin, <paramref name="degrees"/> off +Z (towards +X).</summary>
    private static Vector2 OffAxis(float degrees, float distance) => MobBrain.Forward(Mathf.DegToRad(degrees)) * distance;

    [Test("Mob senses: watched in front, not behind, at the cone's edge widened by the mob's radius")]
    private static void MobWatchedCone()
    {
        MobSenses senses = CameraAlongZ(45f);
        const float far = 100f;
        Check(MobSenses.IsWatched(senses, OffAxis(0f, 10f), 0.3f, far), "a mob straight ahead isn't watched");
        Check(MobSenses.IsWatched(senses, OffAxis(-40f, 10f), 0f, far), "a mob 40° to the right of a ±45° cone isn't watched");
        Check(!MobSenses.IsWatched(senses, OffAxis(180f, 10f), 0.3f, far), "a mob behind the camera is watched");
        Check(!MobSenses.IsWatched(senses, OffAxis(90f, 10f), 0.3f, far), "a mob to the side (90°) is watched");

        // Just outside the cone: its centre at 50°, 10 m away. A radius of 1 m reaches
        // asin(0.1) = 5.7° towards the cone and touches it; 0.5 m (2.9°) doesn't.
        Check(MobSenses.IsWatched(senses, OffAxis(50f, 10f), 1f, far), "a 1 m mob 50° off a ±45° cone at 10 m isn't watched, though its side is in view");
        Check(!MobSenses.IsWatched(senses, OffAxis(50f, 10f), 0.5f, far), "a 0.5 m mob 50° off a ±45° cone at 10 m is watched, though all of it is out of view");
        Check(MobSenses.IsWatched(senses, OffAxis(-50f, 10f), 1f, far), "the cone's widening works on the left only");
        Check(!MobSenses.IsWatched(senses, OffAxis(45.5f, 10f), 0f, far), "a point mob just outside the cone is watched");
        Check(MobSenses.IsWatched(senses, OffAxis(44.5f, 10f), 0f, far), "a point mob just inside the cone isn't watched");

        // Distance: beyond maxDistance nothing is watched; a mob the camera stands in always is.
        Check(!MobSenses.IsWatched(senses, OffAxis(0f, 120f), 0.6f, far), "a mob beyond the distance is watched");
        Check(MobSenses.IsWatched(senses, OffAxis(0f, 99f), 0.6f, far), "a mob just within the distance isn't watched");
        Check(MobSenses.IsWatched(senses, OffAxis(180f, 0.4f), 0.6f, far), "a mob around the camera isn't watched");

        // A wide cone (more than ±90°) sees to the sides and stops short of straight behind.
        MobSenses wide = CameraAlongZ(120f);
        Check(MobSenses.IsWatched(wide, OffAxis(110f, 10f), 0f, far), "a ±120° cone misses a mob at 110°");
        Check(!MobSenses.IsWatched(wide, OffAxis(170f, 10f), 0.3f, far), "a ±120° cone sees a mob at 170°");

        // The camera can stand anywhere and look any way.
        MobSenses moved = CameraAlongZ(45f) with { Camera = new Vector2(50f, -20f), View = new Vector2(-1f, 0f) };
        Check(MobSenses.IsWatched(moved, new Vector2(40f, -20f), 0.3f, far), "a moved camera looking along −X misses a mob in front");
        Check(!MobSenses.IsWatched(moved, new Vector2(60f, -20f), 0.3f, far), "a moved camera looking along −X sees a mob behind");

        // No view (default senses, e.g. no camera): nothing is watched.
        Check(!MobSenses.IsWatched(default, OffAxis(0f, 10f), 0.3f, far), "default senses watch a mob");
    }

    [Test("Mob senses: the horizontal half view angle follows the FOV, the aspect and the camera's keep-aspect")]
    private static void MobHalfViewAngle()
    {
        // 72° vertical at 16:9: atan(tan 36° · 16/9) = 52.25°.
        float half = Mathf.RadToDeg(MobSenses.HorizontalHalfView(72f, 16f / 9f, fovIsHorizontal: false));
        Check(Mathf.Abs(half - 52.25f) < 0.05f, $"72° vertical at 16:9 gives ±{half:F2}°, expected ±52.25°");
        half = Mathf.RadToDeg(MobSenses.HorizontalHalfView(72f, 1f, fovIsHorizontal: false));
        Check(Mathf.Abs(half - 36f) < 1e-3f, $"72° at 1:1 gives ±{half:F3}°, expected ±36°");
        half = Mathf.RadToDeg(MobSenses.HorizontalHalfView(90f, 16f / 9f, fovIsHorizontal: true));
        Check(Mathf.Abs(half - 45f) < 1e-3f, $"90° horizontal gives ±{half:F3}°, expected ±45°");
    }

    /// <summary>
    /// Skeletons at the given distances (m) along +X from the origin, each in a long
    /// wait so nothing but a startle changes their action, and the kinds' defaults.
    /// </summary>
    private static (MobStore Store, MobKindSettings[] Kinds) MobsAt(MobKind kind, params float[] distances)
    {
        var store = new MobStore(distances.Length, 31);
        foreach (float d in distances)
        {
            int i = store.Add(new Vector2(d, 0f), 0f, kind);
            store.Action[i] = MobAction.Wait;
            store.Left[i] = 100f;
        }
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        // Copying skeletons keep their distance on their own (MobBrain.Approach, its own test):
        // off here, so the tests of what they copy see only the copy.
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        (skeleton.MimicNearMinMeters, skeleton.MimicNearMaxMeters) = (0f, 0f);
        (skeleton.MimicFarMinMeters, skeleton.MimicFarMaxMeters) = (1e6f, 1e6f);
        return (store, kinds);
    }

    [Test("Mob startle: a player jump within 6 m makes a mummy hop once, farther ones don't notice")]
    private static void MobStartleWithinRadius()
    {
        // Mummies: the skeleton and the mummy hop from farther (their copied jump, TestRunner.MobSkeleton.cs).
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Mummy, 2f, 5.9f, 6.1f, 20f);
        MobKindSettings mummy = kinds[(int)MobKind.Mummy];
        Check(mummy.StartleRadius == 6f, $"startle radius {mummy.StartleRadius} m, the plan says 6 m");
        const float dt = 1f / 60f;
        var standing = new MobSenses { Player = Vector2.Zero };
        var jumping = standing with { Jumped = true };

        // No jump, no startle.
        MobBrain.Decide(store, kinds, standing, dt);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == MobAction.Wait, $"mob {i} does {store.Action[i]} without a jump");

        // Time stopped: a jump changes nothing.
        MobBrain.Decide(store, kinds, jumping, 0f);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == MobAction.Wait, $"mob {i} startled with time stopped");

        MobBrain.Decide(store, kinds, jumping, dt);
        Check(store.Action[0] == MobAction.Startled && store.Action[1] == MobAction.Startled,
            $"mobs at 2 m and 5.9 m: {store.Action[0]}, {store.Action[1]}, expected Startled");
        Check(store.Action[2] == MobAction.Wait && store.Action[3] == MobAction.Wait,
            $"mobs at 6.1 m and 20 m: {store.Action[2]}, {store.Action[3]}, expected to keep waiting");

        // The hop: standing still, the feet off the ground in the middle, back down at the end.
        float hopSeconds = mummy.HopSeconds;
        Check(hopSeconds is > 0.3f and < 0.5f, $"the hop lasts {hopSeconds} s, the plan says ~0.4 s");
        float highest = 0f;
        int frames = 0;
        Vector2 start = store.Position[0];
        while (store.Action[0] == MobAction.Startled && frames < 600)
        {
            MobPose pose = MobPose.Of(store, 0, mummy);
            Check(pose.Hop >= 0f && pose.Hop <= mummy.HopHeight + 1e-5f, $"hop {pose.Hop} m, outside 0 … {mummy.HopHeight}");
            highest = Mathf.Max(highest, pose.Hop);
            MobBrain.Decide(store, kinds, standing, dt);
            Check(store.Desired[0] == Vector2.Zero, $"a hopping mob wants to move {store.Desired[0]}");
            frames++;
        }
        Check(Mathf.Abs(frames * dt - hopSeconds) <= 2f * dt, $"the hop took {frames * dt:F3} s, expected {hopSeconds} s");
        Check(highest > 0.9f * mummy.HopHeight, $"the hop peaked at {highest} m, expected {mummy.HopHeight} m");
        Check(store.Action[0] != MobAction.Startled && MobPose.Of(store, 0, mummy).IsZero,
            $"after the hop: {store.Action[0]}, pose {MobPose.Of(store, 0, mummy)}, expected a wander action, upright");
        Check(store.Position[0] == start, "the hop moved the mob (Decide doesn't move it, but check nothing else did)");
        Check(MobPose.Of(store, 2, mummy).IsZero, "a waiting mob isn't upright");
    }

    [Test("Mob startle: trees don't hop, and a hopping mob doesn't start over")]
    private static void MobStartleSkipsTreesAndHoppers()
    {
        (MobStore trees, MobKindSettings[] kinds) = MobsAt(MobKind.Tree, 1f, 3f);
        const float dt = 1f / 60f;
        var jumping = new MobSenses { Player = Vector2.Zero, Jumped = true };
        MobBrain.Decide(trees, kinds, jumping, dt);
        // (Unwatched, the trees begin to creep instead, task 8: no hop, upright.)
        for (int i = 0; i < trees.Count; i++)
            Check(trees.Action[i] != MobAction.Startled && MobPose.Of(trees, i, kinds[(int)MobKind.Tree]).IsZero, $"tree {i} does {trees.Action[i]} after a jump nearby");

        // Every other kind hops but the skeleton and the zombie, which copy the jump through the echo instead.
        for (int k = 0; k < MobKinds.Count; k++)
        {
            if ((MobKind)k == MobKind.Tree || MobKinds.IsSkeletal((MobKind)k))
                continue;
            (MobStore store, _) = MobsAt((MobKind)k, 3f);
            MobBrain.Decide(store, kinds, jumping, dt);
            Check(store.Action[0] == MobAction.Startled, $"a {MobKinds.Name((MobKind)k)} 3 m away does {store.Action[0]} after a jump");
        }

        // One hop per jump: jumping again mid-hop doesn't restart it.
        (MobStore hopper, _) = MobsAt(MobKind.Mummy, 2f);
        MobBrain.Decide(hopper, kinds, jumping, dt);
        for (int n = 0; n < 6; n++)
            MobBrain.Decide(hopper, kinds, jumping with { Jumped = false }, dt);
        float left = hopper.Left[0];
        MobBrain.Decide(hopper, kinds, jumping, dt);
        Check(hopper.Action[0] == MobAction.Startled && Mathf.IsEqualApprox(hopper.Left[0], left - dt),
            $"a second jump mid-hop: {hopper.Action[0]}, {hopper.Left[0]} s left, expected {left - dt}");
        // Napping mobs (task 7) won't hop either: MobBrain.CanStartle is the hook, true for every action so far.
    }

    [Test("Mob startle: deciding with senses allocates nothing")]
    private static void MobSensesStepAllocatesNothing()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 1f, 2f, 3f, 4f, 5f, 8f, 12f, 30f);
        var senses = new MobSenses { Player = Vector2.Zero, Jumped = true, View = new Vector2(0f, 1f), CosHalfView = 0.5f };
        for (int step = 0; step < 10; step++)
            MobBrain.Decide(store, kinds, senses, 1f / 60f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 100; step++)
        {
            MobBrain.Decide(store, kinds, senses with { Jumped = step % 30 == 0 }, 1f / 60f);
            for (int i = 0; i < store.Count; i++)
            {
                _ = MobPose.Of(store, i, kinds[(int)store.Kind[i]]);
                _ = MobSenses.IsWatched(senses, store.Position[i], 0.3f, 100f);
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"100 steps with senses allocated {allocated} bytes");
    }
}
