using System;
using Godot;

namespace Meadow.Tests;

// Tests of the skeleton and the zombie away from the ball, from hand-made senses: a player
// jump never makes them hop (the mummy hops), and time stopped or their steps change and
// allocate nothing. The copycat (copying the player's crouch, turn, strafe and jump) and
// its tests went on 2026-11-05 for the soccer plan (docs/soccer.md); the stun's shake is in
// TestRunner.MobStun.cs. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float SkeletonDt = 1f / 60f;

    /// <summary>Steps the brain <paramref name="frames"/> times with the same senses.</summary>
    private static void DecideFrames(MobStore store, MobKindSettings[] kinds, in MobSenses senses, int frames)
    {
        for (int n = 0; n < frames; n++)
            MobBrain.Decide(store, kinds, senses, SkeletonDt);
    }

    [Test("Skeleton: a player jump makes no skeleton or zombie hop, at any distance; a mummy within 6 m hops")]
    private static void SkeletonNeverHops()
    {
        var standing = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        foreach (MobKind kind in new[] { MobKind.Skeleton, MobKind.Zombie })
        {
            (MobStore store, MobKindSettings[] kinds) = MobsAt(kind, 1f, 3f, 5f, 10f);
            for (int n = 0; n < 120; n++)
            {
                MobBrain.Decide(store, kinds, standing with { Jumped = n % 10 == 0 }, SkeletonDt);
                for (int i = 0; i < store.Count; i++)
                    Check(store.Action[i] != MobAction.Startled, $"a {MobKinds.Name(kind)} {store.Position[i].Length()} m from a jump hopped");
            }
        }
        (MobStore mummies, MobKindSettings[] all) = MobsAt(MobKind.Mummy, 3f, 10f);
        MobBrain.Decide(mummies, all, standing with { Jumped = true }, SkeletonDt);
        Check(mummies.Action[0] == MobAction.Startled, $"a mummy at 3 m does {mummies.Action[0]} after a jump, expected Startled");
        Check(mummies.Action[1] == MobAction.Wait, $"a mummy at 10 m does {mummies.Action[1]} after a jump, expected to keep waiting");
    }

    [Test("Skeleton: with time stopped, a jump, an attack or a turn change nothing")]
    private static void SkeletonTimeStop()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 0.4f, 8f, 14f);
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f, PlayerHeight = 1.7f };
        DecideFrames(store, kinds, senses, 90); // wandering
        MobAction[] action = (MobAction[])store.Action.Clone();
        float[] heading = (float[])store.Heading.Clone(), left = (float[])store.Left.Clone();
        var everything = senses with { Jumped = true, Attack = AttackSphere.InFront(Vector3.Zero, 0f, 1.1f, 1.2f, 0.9f) };
        for (int n = 0; n < 10; n++)
            MobBrain.Decide(store, kinds, everything, 0f);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == action[i] && store.Heading[i] == heading[i] && store.Left[i] == left[i],
                $"mob {i} changed with time stopped: {store.Action[i]} {store.Heading[i]} {store.Left[i]}");
    }

    [Test("Skeleton: wandering and stunned steps allocate nothing")]
    private static void SkeletonStepAllocatesNothing()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 0.4f, 0.5f, 1.2f, 3f, 8f, 12f, 14.5f, 20f, 40f);
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f, PlayerHeight = 1.7f };
        AttackSphere hit = AttackSphere.InFront(Vector3.Zero, 0f, 1.1f, 1.2f, 0.9f);
        for (int step = 0; step < 10; step++)
            MobBrain.Decide(store, kinds, senses, SkeletonDt);
        int seen = 0; // a bit per action
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 300; step++)
        {
            var now = senses with { Jumped = step % 40 == 0, Attack = step % 100 == 0 ? hit : default };
            MobBrain.Decide(store, kinds, now, SkeletonDt);
            for (int i = 0; i < store.Count; i++)
            {
                _ = MobPose.Of(store, i, kinds[(int)store.Kind[i]]);
                seen |= 1 << (int)store.Action[i];
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"300 skeleton steps allocated {allocated} bytes");
        Check((seen & (1 << (int)MobAction.Stunned)) != 0, "no skeleton was stunned in the allocation test");
    }
}
