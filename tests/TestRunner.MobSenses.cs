using System;
using Godot;

namespace Meadow.Tests;

// Tests of what the mobs sense of the player (docs/spooky-mobs.md, task 4): the startle
// hop after a player jump (MobAction.Startled, its pose). The view cone's tests went with
// the tree and the acts (2026-11-05). Marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>
    /// Mobs of <paramref name="kind"/> at the given distances (m) along +X from the origin, each in a long
    /// wait so nothing but a startle or a hit changes their action, and the kinds' defaults.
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
        return (store, MobKindSettings.Defaults());
    }

    [Test("Mob startle: a player jump within 6 m makes a mummy hop once, farther ones don't notice")]
    private static void MobStartleWithinRadius()
    {
        // Mummies: the skeleton and the zombie never hop (TestRunner.MobSkeleton.cs).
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

    [Test("Mob startle: a hopping mob doesn't start over")]
    private static void MobStartleSkipsHoppers()
    {
        const float dt = 1f / 60f;
        var jumping = new MobSenses { Player = Vector2.Zero, Jumped = true };
        // One hop per jump: jumping again mid-hop doesn't restart it.
        (MobStore hopper, MobKindSettings[] kinds) = MobsAt(MobKind.Mummy, 2f);
        MobBrain.Decide(hopper, kinds, jumping, dt);
        for (int n = 0; n < 6; n++)
            MobBrain.Decide(hopper, kinds, jumping with { Jumped = false }, dt);
        float left = hopper.Left[0];
        MobBrain.Decide(hopper, kinds, jumping, dt);
        Check(hopper.Action[0] == MobAction.Startled && Mathf.IsEqualApprox(hopper.Left[0], left - dt),
            $"a second jump mid-hop: {hopper.Action[0]}, {hopper.Left[0]} s left, expected {left - dt}");
    }

    [Test("Mob startle: deciding with senses allocates nothing")]
    private static void MobSensesStepAllocatesNothing()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Mummy, 1f, 2f, 3f, 4f, 5f, 8f, 12f, 30f);
        var senses = new MobSenses { Player = Vector2.Zero, Jumped = true };
        for (int step = 0; step < 10; step++)
            MobBrain.Decide(store, kinds, senses, 1f / 60f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 100; step++)
        {
            MobBrain.Decide(store, kinds, senses with { Jumped = step % 30 == 0 }, 1f / 60f);
            for (int i = 0; i < store.Count; i++)
                _ = MobPose.Of(store, i, kinds[(int)store.Kind[i]]);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"100 steps with senses allocated {allocated} bytes");
    }
}
