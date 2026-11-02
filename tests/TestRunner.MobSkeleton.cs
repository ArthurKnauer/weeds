using System;
using Godot;

namespace Meadow.Tests;

// Tests of the skeleton's copycat and collapse (docs/spooky-mobs.md, task 5), from
// hand-made senses: within the mimic radius it copies the player's jump (the hop),
// crouch (a squash) and turns to face it; the moving player bumping into it collapses it for
// a while, then it wanders again. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float SkeletonDt = 1f / 60f;

    /// <summary>Steps the brain <paramref name="frames"/> times with the same senses.</summary>
    private static void DecideFrames(MobStore store, MobKindSettings[] kinds, in MobSenses senses, int frames)
    {
        for (int n = 0; n < frames; n++)
            MobBrain.Decide(store, kinds, senses, SkeletonDt);
    }

    [Test("Skeleton mimic: within 15 m it turns to face the player, farther ones and other kinds don't")]
    private static void SkeletonMimicsHeading()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 5f, 14f, 16f, 40f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        Check(skeleton.MimicRadius == 15f, $"mimic radius {skeleton.MimicRadius} m, the plan says 15 m");
        const float playerHeading = 2.5f;
        var senses = new MobSenses { Player = Vector2.Zero, Heading = playerHeading, PlayerRadius = 0.3f };

        DecideFrames(store, kinds, senses, 2);
        Check(store.Action[0] == MobAction.Mimic && store.Action[1] == MobAction.Mimic,
            $"skeletons at 5 m and 14 m: {store.Action[0]}, {store.Action[1]}, expected Mimic");
        Check(store.Action[2] == MobAction.Wait && store.Action[3] == MobAction.Wait,
            $"skeletons at 16 m and 40 m: {store.Action[2]}, {store.Action[3]}, expected to keep waiting");

        // It turns at its mimic turn rate, standing, and ends facing the player.
        float maxTurn = Mathf.DegToRad(skeleton.MimicTurnRateDegrees) * SkeletonDt;
        for (int n = 0; n < 120; n++)
        {
            float before = store.Heading[0];
            MobBrain.Decide(store, kinds, senses, SkeletonDt);
            float turned = Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - before));
            Check(turned <= maxTurn + 1e-5f, $"a mimicking skeleton turned {Mathf.RadToDeg(turned):F2}° in a frame, more than its rate");
            Check(store.Desired[0] == Vector2.Zero && store.Desired[1] == Vector2.Zero, "a mimicking skeleton wants to move");
        }
        for (int i = 0; i < 2; i++)
        {
            float toPlayer = MobBrain.HeadingTo(senses.Player - store.Position[i], 0f);
            Check(Mathf.Abs(MobBrain.WrapAngle(store.Heading[i] - toPlayer)) < 1e-4f,
                $"skeleton {i} faces {store.Heading[i]:F3}, the player lies at {toPlayer:F3}");
        }
        Check(store.Heading[2] == 0f && store.Heading[3] == 0f, "a skeleton out of reach turned");
        Check(MobPose.Of(store, 0, skeleton).IsZero, "a mimicking skeleton isn't upright while the player stands");

        // It follows the player moving round it, whatever way the player looks.
        DecideFrames(store, kinds, senses with { Player = store.Position[0] + new Vector2(0f, -3f), Heading = -1f }, 120);
        Check(Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - Mathf.Pi)) < 1e-4f, $"skeleton faces {store.Heading[0]:F3} with the player behind it (−Z), expected π");

        // Other kinds don't copy.
        for (int k = 0; k < MobKinds.Count; k++)
        {
            if ((MobKind)k == MobKind.Skeleton)
                continue;
            (MobStore other, _) = MobsAt((MobKind)k, 5f);
            DecideFrames(other, kinds, senses, 60);
            // (An unwatched tree turns, though, to face the player and creep, task 8.)
            Check(other.Action[0] != MobAction.Mimic && (other.Heading[0] == 0f || (MobKind)k == MobKind.Tree),
                $"a {MobKinds.Name((MobKind)k)} at 5 m does {other.Action[0]}, heading {other.Heading[0]}");
        }

        // The player walking off: it lets go (beyond the radius plus the margin) and wanders.
        DecideFrames(store, kinds, senses with { Player = new Vector2(-100f, 0f) }, 2);
        Check(store.Action[0] is MobAction.Walk or MobAction.Turn or MobAction.Wait,
            $"with the player 105 m away the skeleton does {store.Action[0]}, expected a wander action");
        // ... but not just past the rim: a player at 15.5 m still holds it.
        (MobStore rim, _) = MobsAt(MobKind.Skeleton, 14f);
        DecideFrames(rim, kinds, senses, 2);
        DecideFrames(rim, kinds, senses with { Player = new Vector2(-1.5f, 0f) }, 10);
        Check(rim.Action[0] == MobAction.Mimic, $"at 15.5 m (radius + {MobBrain.MimicLetGo} m let-go) the skeleton does {rim.Action[0]}");
    }

    [Test("Skeleton mimic: a player jump within 15 m makes it hop, beyond it doesn't")]
    private static void SkeletonMimicsJump()
    {
        // 10 m: beyond the startle radius (6 m), within the mimic radius.
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 10f, 16f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        var standing = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        DecideFrames(store, kinds, standing, 2);
        MobBrain.Decide(store, kinds, standing with { Jumped = true }, SkeletonDt);
        Check(store.Action[0] == MobAction.Startled, $"a skeleton at 10 m does {store.Action[0]} after a jump, expected the hop");
        Check(store.Action[1] == MobAction.Wait, $"a skeleton at 16 m does {store.Action[1]} after a jump, expected to keep waiting");

        // A zombie at 10 m doesn't hop (only the startle radius).
        (MobStore zombie, _) = MobsAt(MobKind.Zombie, 10f);
        MobBrain.Decide(zombie, kinds, standing with { Jumped = true }, SkeletonDt);
        Check(zombie.Action[0] == MobAction.Wait, $"a zombie at 10 m does {zombie.Action[0]} after a jump");

        // The same hop as the startle; afterwards it copies the player again.
        float highest = 0f;
        int frames = 0;
        while (store.Action[0] == MobAction.Startled && frames < 600)
        {
            highest = Mathf.Max(highest, MobPose.Of(store, 0, skeleton).Hop);
            MobBrain.Decide(store, kinds, standing, SkeletonDt);
            frames++;
        }
        Check(highest > 0.9f * skeleton.HopHeight, $"the copied hop peaked at {highest} m, expected {skeleton.HopHeight} m");
        DecideFrames(store, kinds, standing, 1);
        Check(store.Action[0] == MobAction.Mimic, $"after its hop the skeleton does {store.Action[0]}, expected Mimic again");
    }

    [Test("Skeleton mimic: it squashes to ~0.6 of its height while the player crouches, and stands up again")]
    private static void SkeletonMimicsCrouch()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 8f, 16f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        var standing = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        var crouching = standing with { Crouching = true };
        DecideFrames(store, kinds, crouching, 60);
        MobPose pose = MobPose.Of(store, 0, skeleton);
        Check(store.Action[0] == MobAction.Mimic, $"the skeleton at 8 m does {store.Action[0]}");
        Check(pose.Squash is > 0.35f and < 0.45f && pose.Hop == 0f && pose.Pitch == 0f && pose.Roll == 0f,
            $"crouch copy: pose {pose}, expected a squash of ~0.4 (0.6 tall) only");
        Check(MobPose.Of(store, 1, skeleton).IsZero, "a skeleton at 16 m squashes for a crouch");

        // It eases into the squash rather than snapping (more than a frame).
        (MobStore easing, _) = MobsAt(MobKind.Skeleton, 8f);
        DecideFrames(easing, kinds, crouching, 3);
        float early = MobPose.Of(easing, 0, skeleton).Squash;
        Check(early > 0f && early < skeleton.MimicSquash, $"two frames into a crouch the squash is {early}, expected between 0 and {skeleton.MimicSquash}");

        DecideFrames(store, kinds, standing, 60);
        Check(MobPose.Of(store, 0, skeleton).IsZero, $"after the player stood up: pose {MobPose.Of(store, 0, skeleton)}, expected upright");
    }

    [Test("Skeleton collapse: the moving player bumping into it collapses it for ~2 s, a standing one doesn't; then it wanders")]
    private static void SkeletonCollapses()
    {
        // A bump is closer than the mob's radius plus the player's 0.3 m.
        float bump = MobKindSettings.Defaults()[(int)MobKind.Skeleton].Radius + 0.3f;
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, bump - 0.1f, bump - 0.1f, bump + 0.1f);
        MobKindSettings skeleton = kinds[(int)MobKind.Skeleton];
        Check(skeleton.CollapseSeconds is > 1.5f and < 2.5f, $"collapse lasts {skeleton.CollapseSeconds} s, the plan says 2 s");
        var standing = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        var walking = standing with { Speed = 4f };

        // A standing player as close doesn't knock it over; it only copies.
        DecideFrames(store, kinds, standing, 30);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == MobAction.Mimic, $"skeleton {i} next to a standing player does {store.Action[i]}");

        // Mob 1 moves out of reach; the walking player bumps mob 0 only (mob 2 is 0.1 m beyond a bump).
        store.Position[1] = new Vector2(40f, 0f);
        MobBrain.Decide(store, kinds, walking, SkeletonDt);
        Check(store.Action[0] == MobAction.Collapsed, $"a skeleton the walking player ran into does {store.Action[0]}");
        Check(store.Action[2] != MobAction.Collapsed, $"a skeleton {bump + 0.1f:F2} m from the walking player collapsed");

        // Collapsed: flat, rattling, standing still; neither another bump nor a jump restarts it.
        float minRoll = float.MaxValue, maxRoll = float.MinValue;
        int frames = 0;
        float lastLeft = store.Left[0];
        while (store.Action[0] == MobAction.Collapsed && frames < 600)
        {
            MobPose pose = MobPose.Of(store, 0, skeleton);
            float elapsed = frames * SkeletonDt;
            if (elapsed > 0.2f && elapsed < skeleton.CollapseSeconds - 0.3f)
                Check(pose.Squash > 0.6f, $"{elapsed:F2} s into the collapse the squash is {pose.Squash}, expected flat");
            Check(Mathf.Abs(pose.Roll) <= Mathf.DegToRad(skeleton.RattleDegrees) + 1e-5f, $"rattle roll {pose.Roll} beyond its amplitude");
            minRoll = Mathf.Min(minRoll, pose.Roll);
            maxRoll = Mathf.Max(maxRoll, pose.Roll);
            MobBrain.Decide(store, kinds, walking with { Jumped = frames == 30 }, SkeletonDt);
            Check(store.Desired[0] == Vector2.Zero, "a collapsed skeleton wants to move");
            Check(store.Action[0] != MobAction.Collapsed || store.Left[0] < lastLeft, "the collapse restarted");
            Check(store.Action[0] != MobAction.Startled, "a collapsed skeleton hopped");
            lastLeft = store.Left[0];
            frames++;
        }
        Check(Mathf.Abs(frames * SkeletonDt - skeleton.CollapseSeconds) <= 2f * SkeletonDt,
            $"the collapse took {frames * SkeletonDt:F3} s, expected {skeleton.CollapseSeconds} s");
        Check(minRoll < -0.5f * Mathf.DegToRad(skeleton.RattleDegrees) && maxRoll > 0.5f * Mathf.DegToRad(skeleton.RattleDegrees),
            $"the rattle rolled {minRoll:F3} … {maxRoll:F3} rad, expected both ways");

        // Popped back up: with the player gone it wanders, upright.
        var away = standing with { Player = new Vector2(-200f, 0f) };
        Check(store.Action[0] is MobAction.Walk or MobAction.Turn or MobAction.Wait, $"after the collapse: {store.Action[0]}, expected a wander action");
        bool walked = false;
        for (int n = 0; n < 60 * 60; n++)
        {
            MobBrain.Decide(store, kinds, away, SkeletonDt);
            Check(store.Action[0] is MobAction.Walk or MobAction.Turn or MobAction.Wait, $"with the player gone the skeleton does {store.Action[0]}");
            Check(MobPose.Of(store, 0, skeleton).IsZero, "a wandering skeleton isn't upright");
            walked |= store.Desired[0] != Vector2.Zero;
            store.Position[0] += store.Desired[0];
        }
        Check(walked, "the skeleton never walked in a minute after the collapse");

        // Other kinds don't collapse.
        (MobStore zombie, _) = MobsAt(MobKind.Zombie, 0.4f);
        MobBrain.Decide(zombie, kinds, walking, SkeletonDt);
        Check(zombie.Action[0] != MobAction.Collapsed, "a zombie collapsed");
    }

    [Test("Skeleton: with time stopped, a bump, a crouch, a jump or a turn change nothing")]
    private static void SkeletonTimeStop()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 0.4f, 8f, 14f);
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        DecideFrames(store, kinds, senses with { Crouching = true, Heading = 1f }, 10); // mimicking, half turned, squashing
        MobAction[] action = (MobAction[])store.Action.Clone();
        float[] heading = (float[])store.Heading.Clone(), left = (float[])store.Left.Clone();
        var everything = senses with { Speed = 5f, Jumped = true, Crouching = false, Heading = -2f };
        for (int n = 0; n < 10; n++)
            MobBrain.Decide(store, kinds, everything, 0f);
        for (int i = 0; i < store.Count; i++)
            Check(store.Action[i] == action[i] && store.Heading[i] == heading[i] && store.Left[i] == left[i],
                $"mob {i} changed with time stopped: {store.Action[i]} {store.Heading[i]} {store.Left[i]}");
    }

    [Test("Skeleton: mimic, the copied hop and the collapse allocate nothing")]
    private static void SkeletonStepAllocatesNothing()
    {
        (MobStore store, MobKindSettings[] kinds) = MobsAt(MobKind.Skeleton, 0.4f, 0.5f, 3f, 8f, 12f, 14.5f, 20f, 40f);
        var senses = new MobSenses { Player = Vector2.Zero, PlayerRadius = 0.3f };
        for (int step = 0; step < 10; step++)
            MobBrain.Decide(store, kinds, senses, SkeletonDt);
        int seen = 0; // a bit per action
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 300; step++)
        {
            var now = senses with
            {
                Jumped = step % 40 == 0,
                Crouching = step % 100 < 50,
                Speed = step % 150 == 75 ? 4f : 0f,
                Heading = step * 0.01f,
            };
            MobBrain.Decide(store, kinds, now, SkeletonDt);
            for (int i = 0; i < store.Count; i++)
            {
                _ = MobPose.Of(store, i, kinds[(int)store.Kind[i]]);
                seen |= 1 << (int)store.Action[i];
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"300 skeleton steps allocated {allocated} bytes");
        foreach (MobAction a in new[] { MobAction.Mimic, MobAction.Startled, MobAction.Collapsed })
            Check((seen & (1 << (int)a)) != 0, $"no skeleton did {a} in the allocation test");
    }
}
