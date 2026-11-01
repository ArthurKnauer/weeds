using System;
using Godot;

namespace Meadow.Tests;

// Tests of the tree, which only moves when you're not looking (docs/spooky-mobs.md, task 8),
// from hand-made senses: watched, it freezes exactly (position, heading, action, pose, a wander
// walk too); unwatched within 60 m it creeps towards the player at 2 m/s, facing it, and stops
// 6 m away, never closer; beyond 60 m it wanders slowly as before. "Watched" uses the tree's
// visual size (its mesh's sphere, not the trunk's collision radius), and the camera's pitch:
// from high up, looking down, a tree behind the level view is in view. A jump never hops a
// tree. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float TreeDt = 1f / 60f;

    /// <summary>
    /// The player at the origin, its camera 1.7 m above it looking level along +Z with
    /// Godot's default 72° vertical FOV at 16:9 (±52.25° across).
    /// </summary>
    private static MobSenses TreeSenses()
    {
        float half = MobSenses.HorizontalHalfView(72f, 16f / 9f, fovIsHorizontal: false);
        float diagonal = MobSenses.DiagonalHalfView(72f, 16f / 9f, fovIsHorizontal: false);
        return new MobSenses
        {
            Player = Vector2.Zero,
            PlayerRadius = 0.3f,
            Camera = Vector2.Zero,
            View = new Vector2(0f, 1f),
            CosHalfView = Mathf.Cos(half),
            Eye = new Vector3(0f, 1.7f, 0f),
            Look = new Vector3(0f, 0f, 1f),
            CosHalfDiagonal = Mathf.Cos(diagonal),
        };
    }

    /// <summary>One tree at <paramref name="position"/> facing <paramref name="heading"/>, doing <paramref name="action"/>.</summary>
    private static (MobStore Store, MobKindSettings[] Kinds) TreeAt(Vector2 position, MobAction action, float left, float heading = 0f, int seed = 43)
    {
        var store = new MobStore(1, seed);
        store.Add(position, heading, MobKind.Tree);
        store.Action[0] = action;
        store.Left[0] = left;
        store.TargetHeading[0] = heading;
        return (store, MobKindSettings.Defaults());
    }

    /// <summary>A frame: the brain, then every mob moves its whole wanted step.</summary>
    private static void TreeStep(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt = TreeDt)
    {
        MobBrain.Decide(store, kinds, senses, dt);
        for (int i = 0; i < store.Count; i++)
            MobBrain.Resolve(store, i, store.Position[i] + store.Desired[i], kinds[(int)store.Kind[i]]);
    }

    // Everything of mob i the brain or the drawing reads.
    private static (Vector2, float, float, float, MobAction, float, MobPose) TreeState(MobStore store, int i, MobKindSettings tree) =>
        (store.Position[i], store.Heading[i], store.Left[i], store.TargetHeading[i], store.Action[i], store.Cooldown[i], MobPose.Of(store, i, tree));

    [Test("Tree: the watch radius covers its mesh (branches poking into view count as watched)")]
    private static void TreeWatchRadiusCoversMesh()
    {
        MobKindSettings tree = MobKindSettings.Defaults()[(int)MobKind.Tree];
        Vector3[] vertices = MobMesh.CreateMesh(MobKind.Tree).SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var centre = new Vector3(0f, tree.Height / 2f, 0f);
        float farthest = 0f;
        foreach (Vector3 v in vertices)
            farthest = Mathf.Max(farthest, v.DistanceTo(centre));
        Check(farthest <= tree.WatchRadius, $"the tree's mesh reaches {farthest:F3} m from its middle, beyond its watch radius {tree.WatchRadius} m");
        Check(tree.WatchRadius < farthest + 0.15f, $"watch radius {tree.WatchRadius} m, much more than the mesh's {farthest:F3} m");
        Check(tree.WatchRadius > tree.Radius, "the watch radius is the trunk's");
    }

    [Test("Mob senses: the diagonal half view angle and the pitched view cone (flying high, looking down)")]
    private static void MobPitchedViewCone()
    {
        // 72° vertical at 16:9: atan(√(tan² 36° + (tan 36° · 16/9)²)) = 55.99°.
        float diagonal = Mathf.RadToDeg(MobSenses.DiagonalHalfView(72f, 16f / 9f, fovIsHorizontal: false));
        float expected = Mathf.RadToDeg(MathF.Atan(MathF.Tan(Mathf.DegToRad(36f)) * MathF.Sqrt(1f + 256f / 81f)));
        Check(Mathf.Abs(diagonal - expected) < 0.01f && Mathf.Abs(diagonal - 55.99f) < 0.05f, $"diagonal ±{diagonal:F2}°, expected ±{expected:F2}°");
        diagonal = Mathf.RadToDeg(MobSenses.DiagonalHalfView(90f, 1f, fovIsHorizontal: true));
        Check(Mathf.Abs(diagonal - 54.74f) < 0.01f, $"90° at 1:1 gives a diagonal of ±{diagonal:F2}°, expected ±54.74°");

        MobSenses level = TreeSenses();
        const float far = 250f;
        Check(MobSenses.IsWatched(level, new Vector3(0f, 1.84f, 20f), 2.35f, far), "a tree ahead isn't watched");
        Check(!MobSenses.IsWatched(level, new Vector3(0f, 1.84f, -20f), 2.35f, far), "a tree behind is watched");
        Check(!MobSenses.IsWatched(level, new Vector3(0f, 1.84f, 300f), 2.35f, far), "a tree beyond the distance is watched");

        // Flying 80 m up, looking straight down: the ground below is in view whichever way the
        // level view (here the body's heading, +Z) points; the horizon isn't.
        MobSenses down = level with { Eye = new Vector3(0f, 80f, 0f), Look = new Vector3(0f, -1f, 0f) };
        Check(MobSenses.IsWatched(down, new Vector3(0f, 1.84f, -20f), 2.35f, far), "looking down from 80 m, a tree 20 m 'behind' isn't watched");
        Check(MobSenses.IsWatched(down, new Vector3(30f, 1.84f, 0f), 2.35f, far), "looking down from 80 m, a tree 30 m to the side isn't watched");
        Check(MobSenses.IsWatched(down, new Vector3(0f, 1.84f, 100f), 2.35f, far), "looking down, a tree ahead on the level view isn't watched (the level test errs safe)");
        Check(!MobSenses.IsWatched(down, new Vector3(0f, 1.84f, -200f), 2.35f, far), "looking down from 80 m, a tree 200 m behind is watched");

        // A tree beside the screen's edge, its branches poking in: watched at 15 m, not at 60 m
        // (asin(2.35 / 15) = 9°, asin(2.35 / 60) = 2.2°), 8° outside the ±52.25° cone (the
        // pitched cone is round, ±55.99° across: it errs safe by ~4° at the sides).
        float edge = Mathf.RadToDeg(Mathf.Acos(level.CosHalfView)) + 8f;
        Vector2 nearEdge = OffAxis(edge, 15f), farEdge = OffAxis(edge, 60f);
        Check(MobSenses.IsWatched(level, new Vector3(nearEdge.X, 1.84f, nearEdge.Y), 2.35f, far), "a tree whose branches reach into view isn't watched");
        Check(!MobSenses.IsWatched(level, new Vector3(farEdge.X, 1.84f, farEdge.Y), 2.35f, far), "a tree wholly out of view at 60 m is watched");
        Check(!MobSenses.IsWatched(default, new Vector3(0f, 0f, 10f), 2.35f, far), "default senses watch a tree");
    }

    [Test("Tree: watched, it freezes exactly (position, heading, action, pose), mid-walk too, whatever the player does")]
    private static void TreeFrozenWhileWatched()
    {
        MobSenses senses = TreeSenses();
        float edge = Mathf.RadToDeg(Mathf.Acos(senses.CosHalfView)) + 8f;
        // Ahead walking, ahead creeping, at the screen's edge (branches in view) turning, far ahead waiting.
        (Vector2 At, MobAction Action, float Left, float Target)[] cases =
        [
            (new Vector2(0f, 20f), MobAction.Walk, 10f, 0f),
            (new Vector2(3f, 30f), MobAction.Creep, 0f, 0f),
            (OffAxis(edge, 15f), MobAction.Turn, 0f, 2f),
            (new Vector2(-5f, 120f), MobAction.Walk, 10f, 0f),
            (new Vector2(0f, 10f), MobAction.Wait, 3f, 0f),
        ];
        foreach ((Vector2 at, MobAction startAction, float startLeft, float startTarget) in cases)
        {
            (MobStore store, MobKindSettings[] kinds) = TreeAt(at, startAction, startLeft, 0.5f);
            store.TargetHeading[0] = startTarget == 0f ? 0.5f : startTarget;
            MobKindSettings tree = kinds[(int)MobKind.Tree];
            var before = TreeState(store, 0, tree);
            for (int n = 0; n < 10 * 60; n++)
            {
                // The player walks about, crouches and jumps: nothing of it counts while the tree is watched.
                TreeStep(store, kinds, senses with { Jumped = n % 50 == 0, Crouching = n % 120 < 60, Speed = 4f });
                Check(store.Desired[0] == Vector2.Zero, $"a watched tree ({startAction} at {at}) wants to move {store.Desired[0]}");
            }
            var after = TreeState(store, 0, tree);
            Check(after == before, $"a watched tree ({startAction} at {at}) changed in 10 s: {before} → {after}");
        }

        // Flying high and looking down: a tree "behind" the level view is in view, and frozen.
        MobSenses down = senses with { Eye = new Vector3(0f, 80f, 0f), Look = new Vector3(0f, -1f, 0f) };
        (MobStore below, MobKindSettings[] belowKinds) = TreeAt(new Vector2(0f, -20f), MobAction.Wait, 3f);
        var start = TreeState(below, 0, belowKinds[(int)MobKind.Tree]);
        for (int n = 0; n < 5 * 60; n++)
            TreeStep(below, belowKinds, down);
        Check(TreeState(below, 0, belowKinds[(int)MobKind.Tree]) == start, $"a tree below a camera looking down moved: {below.Position[0]}, {below.Action[0]}");
    }

    [Test("Tree: unwatched within 60 m it creeps towards the player at 2 m/s, facing it, and stops 6 m away, never closer")]
    private static void TreeCreepsWhenNotWatched()
    {
        MobKindSettings defaults = MobKindSettings.Defaults()[(int)MobKind.Tree];
        Check(defaults.CreepRadius == 60f && defaults.CreepStopDistance == 6f && defaults.CreepSpeed == 2f,
            $"creep within {defaults.CreepRadius} m at {defaults.CreepSpeed} m/s to {defaults.CreepStopDistance} m, the plan says 60 m, 2 m/s, 6 m");
        MobSenses senses = TreeSenses();
        // Behind the camera, facing away from the player, waiting (and once mid-walk away from it).
        foreach (MobAction startAction in new[] { MobAction.Wait, MobAction.Walk })
        {
            (MobStore store, MobKindSettings[] kinds) = TreeAt(new Vector2(4f, -40f), startAction, 20f, Mathf.Pi);
            MobKindSettings tree = kinds[(int)MobKind.Tree];
            float start = store.Position[0].Length(), closest = start;
            TreeStep(store, kinds, senses);
            Check(store.Action[0] == MobAction.Creep, $"an unwatched tree 40 m behind the camera ({startAction}) does {store.Action[0]}, expected Creep");
            int frames = 0;
            while (frames < 60 * 60)
            {
                TreeStep(store, kinds, senses);
                frames++;
                float distance = store.Position[0].Length();
                closest = Mathf.Min(closest, distance);
                Check(store.Desired[0].Length() <= tree.CreepSpeed * TreeDt + 1e-5f, $"the tree creeps {store.Desired[0].Length() / TreeDt:F2} m/s");
                Check(MobPose.Of(store, 0, tree).IsZero, $"a creeping tree is posed {MobPose.Of(store, 0, tree)}");
                if (frames == 60)
                {
                    float facing = Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - MobBrain.HeadingTo(-store.Position[0], 0f)));
                    Check(facing < 0.02f, $"after 1 s the creeping tree faces {Mathf.RadToDeg(facing):F1}° off the player");
                }
                if (frames == 10 * 60)
                    Check(Mathf.Abs(start - distance - 20f) < 0.1f, $"in 10 s the tree crept {start - distance:F2} m closer, expected 20 m (2 m/s)");
            }
            float end = store.Position[0].Length();
            Check(closest >= tree.CreepStopDistance - 1e-3f, $"the tree came {closest:F3} m close, the plan says it stops 6 m away");
            Check(end < tree.CreepStopDistance + 0.01f, $"after a minute the tree stands {end:F3} m away, expected 6 m");
            Check(store.Action[0] == MobAction.Creep, $"the tree at 6 m does {store.Action[0]}, expected to keep creeping (standing)");
            float facingEnd = Mathf.Abs(MobBrain.WrapAngle(store.Heading[0] - MobBrain.HeadingTo(-store.Position[0], 0f)));
            Check(facingEnd < 0.01f, $"the tree at 6 m faces {Mathf.RadToDeg(facingEnd):F1}° off the player");

            // The player walks up to it: it doesn't back off, it doesn't come any closer either.
            Vector2 at = store.Position[0];
            TreeStep(store, kinds, senses with { Player = at * 0.5f });
            Check(store.Desired[0] == Vector2.Zero, $"the tree moves {store.Desired[0]} with the player 3 m away");
        }

        // Turn around and it freezes where it got to; turn back and it creeps on.
        (MobStore turned, MobKindSettings[] turnedKinds) = TreeAt(new Vector2(0f, -40f), MobAction.Wait, 20f);
        for (int n = 0; n < 5 * 60; n++)
            TreeStep(turned, turnedKinds, senses);
        Vector2 crept = turned.Position[0];
        Check(crept.Length() < 33f, $"the tree crept to {crept.Length():F1} m in 5 s");
        MobSenses looking = senses with { View = new Vector2(0f, -1f), Look = new Vector3(0f, 0f, -1f) };
        for (int n = 0; n < 5 * 60; n++)
            TreeStep(turned, turnedKinds, looking);
        Check(turned.Position[0] == crept, $"the watched tree moved from {crept} to {turned.Position[0]}");
        TreeStep(turned, turnedKinds, senses);
        TreeStep(turned, turnedKinds, senses);
        Check(turned.Position[0].Length() < crept.Length(), "looked away from again, the tree didn't creep on");
    }

    [Test("Tree: beyond 60 m (unwatched) it wanders slowly as usual, and stops creeping when the player gets away")]
    private static void TreeFarWanders()
    {
        MobSenses senses = TreeSenses();
        (MobStore store, MobKindSettings[] kinds) = TreeAt(new Vector2(0f, -100f), MobAction.Walk, 5f);
        MobKindSettings tree = kinds[(int)MobKind.Tree];
        Vector2 start = store.Position[0];
        int seen = 0;
        for (int n = 0; n < 2 * 60 * 60; n++) // ≤ 36 m at 0.3 m/s: it stays beyond 60 m
        {
            TreeStep(store, kinds, senses);
            seen |= 1 << (int)store.Action[0];
            Check(store.Desired[0].Length() <= tree.Brain.WalkSpeed * TreeDt + 1e-5f, $"the far tree moves {store.Desired[0].Length() / TreeDt:F2} m/s");
        }
        Check((seen & (1 << (int)MobAction.Creep)) == 0, "a tree 100 m away crept");
        Check((seen & (1 << (int)MobAction.Walk)) != 0 && store.Position[0] != start, "the far tree didn't wander");

        // A creeping tree the player leaves behind (beyond 60 m + the let-go) goes back to wandering.
        (MobStore left, _) = TreeAt(new Vector2(0f, -50f), MobAction.Wait, 5f);
        TreeStep(left, kinds, senses);
        Check(left.Action[0] == MobAction.Creep, $"a tree 50 m behind does {left.Action[0]}");
        TreeStep(left, kinds, senses with { Player = new Vector2(0f, 30f), Camera = new Vector2(0f, 30f), Eye = new Vector3(0f, 1.7f, 30f) });
        Check(left.Action[0] != MobAction.Creep, $"a tree 80 m from the player does {left.Action[0]}, expected a wander action");
    }

    [Test("Tree: a jump nearby never hops it, creeping or frozen; with time stopped nothing changes")]
    private static void TreeNoStartleNoTimeStop()
    {
        MobSenses senses = TreeSenses();
        // Unwatched 4 m behind the jumping player (closer than the stop distance: it stands): no hop.
        (MobStore behind, MobKindSettings[] kinds) = TreeAt(new Vector2(0f, -4f), MobAction.Wait, 5f);
        MobKindSettings tree = kinds[(int)MobKind.Tree];
        for (int n = 0; n < 60; n++)
        {
            TreeStep(behind, kinds, senses with { Jumped = n % 10 == 0 });
            Check(behind.Action[0] != MobAction.Startled && MobPose.Of(behind, 0, tree).IsZero, $"an unwatched tree 4 m from a jump does {behind.Action[0]}");
        }
        // Creeping 20 m behind: a jump doesn't interrupt it.
        (MobStore creeping, _) = TreeAt(new Vector2(0f, -20f), MobAction.Creep, 0f);
        TreeStep(creeping, kinds, senses with { Jumped = true });
        Check(creeping.Action[0] == MobAction.Creep, $"a jump made a creeping tree {creeping.Action[0]}");

        // Time stopped: an unwatched tree within 60 m doesn't begin to creep, a creeping one doesn't move.
        (MobStore stopped, _) = TreeAt(new Vector2(0f, -30f), MobAction.Wait, 5f);
        var before = TreeState(stopped, 0, tree);
        var creepBefore = TreeState(creeping, 0, tree);
        for (int n = 0; n < 10; n++)
        {
            TreeStep(stopped, kinds, senses with { Jumped = true }, 0f);
            TreeStep(creeping, kinds, senses, 0f);
        }
        Check(TreeState(stopped, 0, tree) == before && TreeState(creeping, 0, tree) == creepBefore, "a tree changed with time stopped");
    }

    [Test("Tree: watching, creeping and wandering allocate nothing")]
    private static void TreeStepAllocatesNothing()
    {
        var store = new MobStore(8, 43);
        for (int i = 0; i < 8; i++)
            store.Add(MobBrain.Forward(i * Mathf.Tau / 8f) * (10f + 15f * i), i, MobKind.Tree);
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        MobSenses senses = TreeSenses();
        for (int step = 0; step < 10; step++)
            TreeStep(store, kinds, senses);
        int seen = 0, watched = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 60 * 20; step++)
        {
            // The camera turns once around in 20 s, so each tree is watched part of the time.
            float turn = step * Mathf.Tau / (60f * 20f);
            Vector2 view = MobBrain.Forward(turn);
            TreeStep(store, kinds, senses with { View = view, Look = new Vector3(view.X, -0.3f, view.Y).Normalized(), Jumped = step % 100 == 0 });
            for (int i = 0; i < store.Count; i++)
            {
                _ = MobPose.Of(store, i, kinds[(int)store.Kind[i]]);
                seen |= 1 << (int)store.Action[i];
                if (MobBrain.Watched(store, i, kinds[(int)MobKind.Tree], senses))
                    watched++;
            }
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"20 s of tree steps allocated {allocated} bytes");
        Check((seen & (1 << (int)MobAction.Creep)) != 0, "no tree crept in the allocation test");
        Check((seen & ((1 << (int)MobAction.Walk) | (1 << (int)MobAction.Wait) | (1 << (int)MobAction.Turn))) != 0, "no far tree wandered in the allocation test");
        Check(watched > 0, "no tree was watched in the allocation test");
    }
}
