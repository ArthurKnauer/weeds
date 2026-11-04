using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the capsule collisions (docs/spooky-mobs.md, task 18): skeletons push each other
// apart through the boulders' Slide, pairs from a uniform grid; the player slides round them
// and a skeleton that steps into the player is pushed out. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float CollisionDt = 1f / 60f;

    /// <summary>Flat ground at y = 0, not a node: for <see cref="MobMotion"/> without a scene.</summary>
    private sealed class PlaneGround : IGround
    {
        public bool TryGetHeight(Vector3 position, out float height)
        {
            height = 0f;
            return true;
        }
    }

    /// <summary>
    /// A wall filling x ≥ <see cref="WallX"/>, blocking like <see cref="BoulderCollision.Slide"/>:
    /// a body whose circle would reach into it keeps its x; one already in it moves freely.
    /// </summary>
    private sealed class WallObstacles : IObstacles
    {
        public float WallX;

        public Vector3 Slide(Vector3 from, Vector3 to, float radius, float stepHeight)
        {
            bool Blocked(float x) => x + radius > WallX;
            if (!Blocked(to.X) || Blocked(from.X))
                return to;
            return to with { X = from.X };
        }
    }

    /// <summary>No obstacles at all.</summary>
    private sealed class OpenObstacles : IObstacles
    {
        public Vector3 Slide(Vector3 from, Vector3 to, float radius, float stepHeight) => to;
    }

    /// <summary>A motion step on flat ground, every mob near (the player far off, out of every mob's reach).</summary>
    private static MobMotion OpenMotion(IObstacles? obstacles = null)
    {
        var ground = new PlaneGround();
        return new MobMotion(ground, obstacles ?? new OpenObstacles(), ground, new MobMotionSettings { NearRadius = 10000f });
    }

    /// <summary>Senses with the player 500 m away: no skeleton copies it, and its body touches nothing.</summary>
    private static readonly MobSenses FarPlayer = new() { Player = new Vector2(0f, 500f), PlayerRadius = 0.3f, PlayerHeight = 1.73f };

    /// <summary>A store of skeletons (or <paramref name="kind"/>) standing at <paramref name="spots"/>, waiting a long time.</summary>
    private static MobStore StandingMobs(MobKind kind, params Vector2[] spots)
    {
        var store = new MobStore(spots.Length, 77);
        foreach (Vector2 spot in spots)
        {
            int i = store.Add(spot, 0f, kind);
            store.Action[i] = MobAction.Wait;
            store.Left[i] = 1000f;
        }
        return store;
    }

    /// <summary>The smallest gap (m) between two mobs' circles; negative when some overlap.</summary>
    private static float SmallestGap(MobStore store, MobKindSettings[] kinds)
    {
        float gap = float.PositiveInfinity;
        for (int a = 0; a < store.Count; a++)
        for (int b = a + 1; b < store.Count; b++)
        {
            float reach = kinds[(int)store.Kind[a]].Radius + kinds[(int)store.Kind[b]].Radius;
            gap = MathF.Min(gap, store.Position[a].DistanceTo(store.Position[b]) - reach);
        }
        return gap;
    }

    [Test("Mob capsules: they touch where their circles and their height spans overlap")]
    private static void MobCapsulesOverlap()
    {
        var skull = new MobBody(new Vector2(0f, 0f), 0.45f, 0f, 2.15f);
        Check(skull.Overlaps(new MobBody(new Vector2(0.7f, 0f), 0.3f, 0f, 1.73f)), "side by side, 0.7 m apart, radii 0.45 + 0.3");
        Check(!skull.Overlaps(new MobBody(new Vector2(0.8f, 0f), 0.3f, 0f, 1.73f)), "0.8 m apart, radii 0.45 + 0.3");
        Check(!skull.Overlaps(new MobBody(new Vector2(0.75f, 0f), 0.3f, 0f, 1.73f)), "touching exactly isn't overlapping");
        Check(!skull.Overlaps(new MobBody(Vector2.Zero, 0.3f, 2.2f, 3.93f)), "a player above the skull (feet at 2.2 m)");
        Check(skull.Overlaps(new MobBody(Vector2.Zero, 0.3f, 2.1f, 3.83f)), "feet 5 cm below the top of the skull");
        Check(!skull.Overlaps(new MobBody(Vector2.Zero, 0.3f, -3f, 0f)), "a body whose top is at the skeleton's feet");
        Check(!new MobBody(Vector2.Zero, 0.3f, 0f, 0f).Overlaps(skull), "a body of no height touches nothing");
    }

    [Test("Mob grid: finds every pair in neighbouring cells exactly once")]
    private static void MobGridFindsPairs()
    {
        var grid = new MobGrid();
        int[] pairs = [];
        uint rng = 5u;
        foreach (int count in new[] { 0, 1, 2, 37, 400 })
        {
            var points = new Vector2[count];
            for (int i = 0; i < count; i++)
                points[i] = new Vector2(MobRandom.Range(ref rng, -25f, 15f), MobRandom.Range(ref rng, -40f, -5f));
            if (count >= 2)
                points[1] = points[0]; // two on one spot
            const float cell = 1.2f;
            grid.Build(points, cell);
            int found = grid.CandidatePairs(ref pairs);

            var seen = new HashSet<(int, int)>();
            for (int n = 0; n < found; n++)
            {
                int a = pairs[2 * n], b = pairs[2 * n + 1];
                Check(a < b, $"pair ({a}, {b}) not in order");
                Check(seen.Add((a, b)), $"pair ({a}, {b}) found twice");
            }
            // Every pair closer than a cell must be there (they lie in the same or neighbouring cells).
            int close = 0;
            for (int a = 0; a < count; a++)
            for (int b = a + 1; b < count; b++)
            {
                if (points[a].DistanceTo(points[b]) >= cell)
                    continue;
                close++;
                Check(seen.Contains((a, b)), $"{count} points: pair ({a}, {b}) {points[a].DistanceTo(points[b]):F3} m apart missing");
            }
            // Only neighbours: no pair farther apart than a cell's diagonal twice.
            foreach ((int a, int b) in seen)
                Check(points[a].DistanceTo(points[b]) < 2f * cell * MathF.Sqrt(2f) + 1e-4f, $"pair ({a}, {b}) isn't in neighbouring cells");
            Check(count < 37 || close > 0, "the test points never come close");
        }
    }

    [Test("Mob collisions: two skeletons walking into each other end at least the two radii apart")]
    private static void MobCollisionsWalkingIntoEachOther()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        float radius = kinds[(int)MobKind.Skeleton].Radius;
        Check(Mathf.IsEqualApprox(radius, 0.45f), $"skeleton radius {radius} m, the plan says 0.45 m");
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(-1.5f, 0f), new Vector2(1.5f, 0f));
        store.Heading[0] = Mathf.Pi / 2f; // facing +X, each other
        store.Heading[1] = -Mathf.Pi / 2f;
        for (int i = 0; i < 2; i++)
        {
            store.Action[i] = MobAction.Walk;
            store.Left[i] = 10f;
            store.TargetHeading[i] = store.Heading[i];
        }
        MobMotion motion = OpenMotion();
        float closest = float.PositiveInfinity;
        bool[] turned = new bool[2];
        for (int n = 0; n < 600; n++)
        {
            motion.Step(store, kinds, FarPlayer, CollisionDt);
            float gap = SmallestGap(store, kinds);
            closest = MathF.Min(closest, gap);
            Check(gap > -1e-4f, $"frame {n}: the skeletons overlap by {-gap:F4} m");
            for (int i = 0; i < 2; i++)
                turned[i] |= n < 120 && store.Action[i] == MobAction.Turn;
        }
        Check(closest < 0.02f, $"they never met (closest gap {closest:F3} m)");
        // They meet after ~0.6 s, long before their 10 m walks end: the bump ended them, as a boulder does.
        Check(turned[0] && turned[1], $"the bump didn't turn them (turned: {turned[0]}, {turned[1]})");
    }

    [Test("Mob collisions: a crowd of 20 started on one spot spreads out with no overlap left")]
    private static void MobCollisionsCrowdSpreads()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var spots = new Vector2[20];
        Array.Fill(spots, new Vector2(3f, -7f));
        MobStore store = StandingMobs(MobKind.Skeleton, spots);
        MobMotion motion = OpenMotion();
        for (int n = 0; n < 120; n++)
            motion.Step(store, kinds, FarPlayer, CollisionDt);
        float gap = SmallestGap(store, kinds);
        Check(gap > -1e-3f, $"after 2 s two of the crowd still overlap by {-gap:F4} m");
        // Twenty bodies of 0.45 m pack within ~2.1 m; the first pushes, all at once, spread them wider.
        for (int i = 0; i < store.Count; i++)
            Check(store.Position[i].DistanceTo(spots[0]) < 5f, $"skeleton {i} was flung {store.Position[i].DistanceTo(spots[0]):F2} m");

        // The same start spreads the same way (no hidden state, no clock).
        MobStore again = StandingMobs(MobKind.Skeleton, spots);
        MobMotion second = OpenMotion();
        for (int n = 0; n < 120; n++)
            second.Step(again, kinds, FarPlayer, CollisionDt);
        for (int i = 0; i < store.Count; i++)
            Check(again.Position[i] == store.Position[i], $"skeleton {i} spread to {again.Position[i]}, before to {store.Position[i]}");
    }

    [Test("Mob collisions: only near mobs of colliding kinds push each other")]
    private static void MobCollisionsOnlyNearColliders()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        Check(kinds[(int)MobKind.Skeleton].Collides, "skeletons must collide");
        for (int k = 0; k < MobKinds.Count; k++)
            Check(MobKinds.IsSkeletal((MobKind)k) || !kinds[k].Collides, $"{MobKinds.Name((MobKind)k)}s collide, only the skeletons and zombies do");

        // A mummy on a skeleton's spot: neither moves.
        var store = new MobStore(2, 3);
        store.Add(Vector2.Zero, 0f, MobKind.Skeleton);
        store.Add(Vector2.Zero, 0f, MobKind.Mummy);
        for (int i = 0; i < 2; i++)
        {
            store.Action[i] = MobAction.Wait;
            store.Left[i] = 1000f;
        }
        MobMotion motion = OpenMotion();
        for (int n = 0; n < 10; n++)
            motion.Step(store, kinds, FarPlayer, CollisionDt);
        Check(store.Position[0] == Vector2.Zero && store.Position[1] == Vector2.Zero, $"a zombie and a skeleton pushed: {store.Position[0]}, {store.Position[1]}");

        // Two skeletons beyond the near radius: free of collisions, like the boulders.
        MobStore far = StandingMobs(MobKind.Skeleton, new Vector2(100f, 500f), new Vector2(100.2f, 500f));
        var ground = new PlaneGround();
        var nearOnly = new MobMotion(ground, new OpenObstacles(), ground, new MobMotionSettings { NearRadius = 40f });
        for (int n = 0; n < 10; n++)
            nearOnly.Step(far, kinds, FarPlayer, CollisionDt);
        Check(far.Position[0] == new Vector2(100f, 500f) && far.Position[1] == new Vector2(100.2f, 500f), "far skeletons pushed");
    }

    [Test("Mob collisions: a skeleton inside the player is pushed out, one under a jumping player isn't")]
    private static void MobCollisionsPushedOutOfPlayer()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        float reach = kinds[(int)MobKind.Skeleton].Radius + 0.3f;
        var player = new MobSenses { Player = new Vector2(10f, 10f), PlayerRadius = 0.3f, PlayerFeet = 0f, PlayerHeight = 1.73f };
        // On both sides of the player, clear of each other.
        MobStore store = StandingMobs(MobKind.Skeleton, new Vector2(10.5f, 10f), new Vector2(9.55f, 10f));
        MobMotion motion = OpenMotion();
        motion.Step(store, kinds, player, CollisionDt);
        for (int i = 0; i < store.Count; i++)
        {
            float distance = store.Position[i].DistanceTo(player.Player);
            Check(distance > reach - 1e-4f, $"skeleton {i} is {distance:F4} m from the player, inside the two radii ({reach} m)");
        }
        Check(store.Position[0].X > 10.5f && Mathf.IsEqualApprox(store.Position[0].Y, 10f, 1e-4f)
              && store.Position[1].X < 9.55f && Mathf.IsEqualApprox(store.Position[1].Y, 10f, 1e-4f),
            $"the skeletons went to {store.Position[0]} and {store.Position[1]}, expected straight away from the player");

        // The player in the air above their heads: nobody is pushed.
        MobStore under = StandingMobs(MobKind.Skeleton, new Vector2(10.5f, 10f));
        motion.Step(under, kinds, player with { PlayerFeet = 2.5f }, CollisionDt);
        Check(under.Position[0] == new Vector2(10.5f, 10f), $"a skeleton under the jumping player moved to {under.Position[0]}");
    }

    [Test("Mob collisions: pushes never put a skeleton into a boulder")]
    private static void MobCollisionsPushesStayOutOfBoulders()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        float radius = kinds[(int)MobKind.Skeleton].Radius;
        var wall = new WallObstacles { WallX = 0f };
        var spots = new Vector2[10];
        Array.Fill(spots, new Vector2(-radius - 0.01f, 4f));
        MobStore store = StandingMobs(MobKind.Skeleton, spots);
        // And the player pressing one against the wall from the other side.
        MobMotion motion = OpenMotion(wall);
        var player = FarPlayer with { Player = new Vector2(-radius - 0.5f, 4f) };
        for (int n = 0; n < 180; n++)
        {
            motion.Step(store, kinds, n < 60 ? player : FarPlayer, CollisionDt);
            for (int i = 0; i < store.Count; i++)
                Check(store.Position[i].X + radius <= wall.WallX + 1e-5f, $"frame {n}: skeleton {i} at x {store.Position[i].X:F4} reaches into the wall");
        }
        float gap = SmallestGap(store, kinds);
        Check(gap > -1e-3f, $"pinned against the wall, two still overlap by {-gap:F4} m after 3 s");
    }

    [Test("Mob collisions: the player stops at the two radii, slides past, and passes over a skull")]
    private static void MobCollisionsPlayerSlides()
    {
        const float playerRadius = 0.3f, eye = 1.73f;
        MobBody[] bodies = [new MobBody(new Vector2(2f, 0f), 0.45f, 0f, 2.15f)];
        const float reach = 0.75f;

        // Walking straight at it: stops where the circles touch, never inside.
        Vector3 p = Vector3.Zero;
        for (int n = 0; n < 100; n++)
        {
            p = MobCollision.SlideAround(bodies, p, p + new Vector3(0.04f, 0f, 0f), playerRadius, eye);
            Check(new Vector2(p.X, p.Z).DistanceTo(bodies[0].Centre) > reach - 1e-4f, $"step {n}: the player at {p} is inside the skeleton");
        }
        Check(Mathf.IsEqualApprox(p.X, 2f - reach, 1e-3f) && p.Z == 0f, $"the player stopped at {p}, expected x = {2f - reach}");

        // Strafing past it a little off the line: it slides round and on.
        p = new Vector3(0f, 0f, 0.3f);
        for (int n = 0; n < 100; n++)
        {
            p = MobCollision.SlideAround(bodies, p, p + new Vector3(0.04f, 0f, 0f), playerRadius, eye);
            Check(new Vector2(p.X, p.Z).DistanceTo(bodies[0].Centre) > reach - 1e-4f, $"strafing, step {n}: the player at {p} is inside the skeleton");
        }
        Check(p.X > 2f + reach, $"strafing past, the player got stuck at {p}");

        // In the air above the skull: nothing in the way.
        var high = new Vector3(2f, 2.2f, 0f);
        Vector3 over = MobCollision.SlideAround(bodies, high - new Vector3(0.1f, 0f, 0f), high, playerRadius, eye);
        Check(over == high, $"above the skull the player was moved to {over}");

        // Already inside (the skeleton was pushed there against a boulder): out is free, further in isn't.
        var inside = new Vector3(2f - 0.5f, 0f, 0f);
        Vector3 outward = inside - new Vector3(0.04f, 0f, 0f);
        Check(MobCollision.SlideAround(bodies, inside, outward, playerRadius, eye) == outward, "the player inside can't step out");
        Vector3 deeper = MobCollision.SlideAround(bodies, inside, inside + new Vector3(0.04f, 0f, 0f), playerRadius, eye);
        Check(new Vector2(deeper.X, deeper.Z).DistanceTo(bodies[0].Centre) > 0.5f - 1e-4f, $"the player inside got deeper: {deeper}");
    }

    /// <summary>A node with one body, like <see cref="Mobs"/> with one skeleton, for the player to walk into.</summary>
    private sealed partial class OneBody : Node, IBodies
    {
        public MobBody Body;

        public Vector3 Slide(Vector3 from, Vector3 to, float radius, float height) =>
            MobCollision.SlideAround([Body], from, to, radius, height);
    }

    [Test("Mob collisions: the player walking into a skeleton stops at the two radii")]
    private async Task MobCollisionsPlayerController()
    {
        var ground = new FlatGround { Elevation = 0f };
        var body = new OneBody { Body = new MobBody(new Vector2(0f, -2f), 0.45f, 0f, 2.15f) };
        var player = new PlayerController { Ground = ground, Bodies = body };
        AddChild(ground);
        AddChild(body);
        AddChild(player);
        await NextFrame();
        try
        {
            // The body looks along −Z: forward walks straight at the skeleton.
            Input.ActionPress(InputActions.MoveForward);
            // 1.5 s whatever the frame rate: at 4.2 m/s the 1.25 m to the skeleton take well under that.
            ulong start = Time.GetTicksMsec();
            for (int n = 0; n < 5000 && Time.GetTicksMsec() - start < 1500; n++)
                await NextFrame();
            Vector3 p = player.GlobalPosition;
            float distance = new Vector2(p.X, p.Z).DistanceTo(body.Body.Centre);
            Check(Mathf.IsEqualApprox(distance, 0.3f + 0.45f, 1e-3f), $"the player stopped {distance:F4} m from the skeleton, expected the two radii (0.75 m), at {p}");
        }
        finally
        {
            Input.ActionRelease(InputActions.MoveForward);
            player.QueueFree();
            body.QueueFree();
            ground.QueueFree();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Mob collisions: a step with collisions allocates nothing")]
    private static void MobCollisionsAllocateNothing()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        var spots = new Vector2[30];
        for (int i = 0; i < spots.Length; i++)
            spots[i] = new Vector2(i % 5 * 0.3f, i / 5 * 0.3f);
        MobStore store = StandingMobs(MobKind.Skeleton, spots);
        MobMotion motion = OpenMotion(new WallObstacles { WallX = 1.5f });
        var player = FarPlayer with { Player = new Vector2(0.5f, 0.5f) };
        for (int n = 0; n < 5; n++)
            motion.Step(store, kinds, player, CollisionDt); // warm-up: the scratch arrays grow once
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int n = 0; n < 100; n++)
            motion.Step(store, kinds, player, CollisionDt);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"100 steps allocated {allocated} bytes");
    }
}
