using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the mobs' wander brain (MobStore, MobBrain): determinism, the decision
// table, turn angles and rate, blocking, time stop, removal, allocations, and the mob mesh
// (MobMesh), and the Mobs node respawning on a count or seed change; marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>A store of <paramref name="count"/> mobs on a 10 m grid, all facing +Z, each on its own ground height.</summary>
    private static MobStore MobsOnGrid(int count, int seed)
    {
        var store = new MobStore(count, seed);
        for (int i = 0; i < count; i++)
        {
            int added = store.Add(new Vector2(i % 8 * 10f, i / 8 * 10f), 0f);
            store.GroundHeight[added] = 0.5f * i + 1f;
        }
        return store;
    }

    /// <summary>One frame with nothing in the way: every mob moves by its whole wanted step.</summary>
    private static void MobStep(MobStore store, MobBrainSettings settings, float dt)
    {
        MobBrain.Decide(store, settings, dt);
        for (int i = 0; i < store.Count; i++)
            MobBrain.Resolve(store, i, store.Position[i] + store.Desired[i], settings);
    }

    private static bool MobsMatch(MobStore a, int i, MobStore b, int j) =>
        a.Position[i] == b.Position[j] && a.GroundHeight[i] == b.GroundHeight[j] && a.Heading[i] == b.Heading[j] && a.Action[i] == b.Action[j]
        && a.Left[i] == b.Left[j] && a.TargetHeading[i] == b.TargetHeading[j] && a.Rng[i] == b.Rng[j]
        && a.Desired[i] == b.Desired[j];

    [Test("Mobs: the same seed walks the same path, another seed a different one")]
    private static void MobPathsAreDeterministic()
    {
        var settings = new MobBrainSettings();
        MobStore a = MobsOnGrid(16, 7), b = MobsOnGrid(16, 7), c = MobsOnGrid(16, 8);
        for (int step = 0; step < 1000; step++)
        {
            MobStep(a, settings, 1f / 60f);
            MobStep(b, settings, 1f / 60f);
            MobStep(c, settings, 1f / 60f);
        }
        for (int i = 0; i < a.Count; i++)
            Check(MobsMatch(a, i, b, i), $"mob {i} differs between two runs with the same seed");
        int moved = 0, differ = 0;
        for (int i = 0; i < a.Count; i++)
        {
            if (a.Position[i] != new Vector2(i % 8 * 10f, i / 8 * 10f))
                moved++;
            if (a.Position[i].DistanceTo(c.Position[i]) > 0.1f)
                differ++;
        }
        Check(moved == a.Count, $"only {moved} of {a.Count} mobs moved in 1000 steps");
        Check(differ == a.Count, $"only {differ} of {a.Count} mobs walk elsewhere with another seed");
    }

    [Test("Mobs: the decision table picks actions as often as their weights say")]
    private static void MobActionFrequencies()
    {
        var settings = new MobBrainSettings { WalkWeight = 0.5f, TurnWeight = 0.3f, WaitWeight = 0.2f };
        uint rng = MobRandom.Seed(1, 2);
        const int draws = 100000;
        var counts = new int[3];
        for (int n = 0; n < draws; n++)
            counts[(int)MobBrain.NextAction(ref rng, settings)]++;
        float walk = counts[(int)MobAction.Walk] / (float)draws, turn = counts[(int)MobAction.Turn] / (float)draws, wait = counts[(int)MobAction.Wait] / (float)draws;
        Check(Mathf.Abs(walk - 0.5f) < 0.01f && Mathf.Abs(turn - 0.3f) < 0.01f && Mathf.Abs(wait - 0.2f) < 0.01f,
            $"walk {walk:P1}, turn {turn:P1}, wait {wait:P1}; expected 50 %, 30 %, 20 %");

        // Weights need not sum to 1, and a zero weight never comes up.
        var noWait = new MobBrainSettings { WalkWeight = 3f, TurnWeight = 1f, WaitWeight = 0f };
        Array.Clear(counts);
        for (int n = 0; n < draws; n++)
            counts[(int)MobBrain.NextAction(ref rng, noWait)]++;
        Check(counts[(int)MobAction.Wait] == 0, $"{counts[(int)MobAction.Wait]} waits at weight 0");
        Check(Mathf.Abs(counts[(int)MobAction.Walk] / (float)draws - 0.75f) < 0.01f, $"walk {counts[(int)MobAction.Walk] / (float)draws:P1} at weights 3:1, expected 75 %");

        // Every action comes up in a running store too.
        var store = MobsOnGrid(16, 3);
        var seen = new bool[3];
        for (int step = 0; step < 2000; step++)
        {
            MobStep(store, settings, 1f / 60f);
            for (int i = 0; i < store.Count; i++)
                seen[(int)store.Action[i]] = true;
        }
        Check(seen[0] && seen[1] && seen[2], $"actions seen in a running store: walk {seen[0]}, turn {seen[1]}, wait {seen[2]}");
    }

    [Test("Mobs: turn angles peak near 30°, rarely near 0° or 180°, left and right alike")]
    private static void MobTurnAngles()
    {
        var settings = new MobBrainSettings();
        uint rng = MobRandom.Seed(5, 9);
        const int draws = 200000;
        var bins = new int[36]; // 5° each
        int left = 0, below5 = 0, above150 = 0;
        double sum = 0;
        for (int n = 0; n < draws; n++)
        {
            float angle = MobBrain.TurnAngle(ref rng, settings);
            float degrees = Mathf.Abs(Mathf.RadToDeg(angle));
            Check(degrees <= 180f, $"turn of {degrees}°");
            bins[Math.Min((int)(degrees / 5f), bins.Length - 1)]++;
            if (angle > 0f)
                left++;
            if (degrees < 5f)
                below5++;
            if (degrees > 150f)
                above150++;
            sum += degrees;
        }
        int mode = 0;
        for (int b = 1; b < bins.Length; b++)
            if (bins[b] > bins[mode])
                mode = b;
        Check(mode * 5 >= 20 && mode * 5 + 5 <= 40, $"most turns in {mode * 5}–{mode * 5 + 5}°, expected within 20–40°");
        // Beta(2, 6): P(x < 5/180) ≈ 1.6 %, P(x > 150/180) ≈ 0.02 %, mean 45°.
        Check(below5 < draws * 0.025, $"{below5 / (float)draws:P2} of the turns below 5°");
        Check(above150 < draws * 0.001, $"{above150 / (float)draws:P3} of the turns above 150°");
        Check(Math.Abs(sum / draws - 45.0) < 0.5, $"mean turn {sum / draws:F2}°, expected 45°");
        Check(Mathf.Abs(left / (float)draws - 0.5f) < 0.01f, $"{left / (float)draws:P1} of the turns to the left");
    }

    [Test("Mobs: they turn no faster than the turn rate and walk within the walk range")]
    private static void MobTurnRateAndWalkLengths()
    {
        var settings = new MobBrainSettings { TurnRateDegrees = 90f, WalkMin = 3f, WalkMax = 15f };
        const float dt = 1f / 60f;
        float maxTurn = Mathf.DegToRad(settings.TurnRateDegrees) * dt;
        var store = MobsOnGrid(32, 11);
        var walked = new float[store.Count];
        int walks = 0;
        float shortest = float.MaxValue, longest = 0f, fastest = 0f;
        for (int step = 0; step < 6000; step++)
        {
            for (int i = 0; i < store.Count; i++)
                if (store.Action[i] != MobAction.Walk)
                    walked[i] = 0f;
            var before = new (MobAction Action, float Left, float Heading)[store.Count];
            for (int i = 0; i < store.Count; i++)
                before[i] = (store.Action[i], store.Left[i], store.Heading[i]);
            MobStep(store, settings, dt);
            for (int i = 0; i < store.Count; i++)
            {
                float turned = Mathf.Abs(MobBrain.WrapAngle(store.Heading[i] - before[i].Heading));
                fastest = Mathf.Max(fastest, turned);
                Check(turned <= maxTurn + 1e-5f, $"mob {i} turned {Mathf.RadToDeg(turned):F3}° in one frame, at most {Mathf.RadToDeg(maxTurn):F3}°");
                if (before[i].Action != MobAction.Walk)
                    continue;
                walked[i] += store.Desired[i].Length();
                // Within a walk what is left only shrinks by the step; anything else is the next action.
                bool same = store.Action[i] == MobAction.Walk && store.Left[i] < before[i].Left - store.Desired[i].Length() + 1e-4f;
                if (same)
                    continue;
                Check(walked[i] >= settings.WalkMin - 1e-3f && walked[i] <= settings.WalkMax + 1e-3f,
                    $"mob {i} walked {walked[i]:F3} m, outside {settings.WalkMin}–{settings.WalkMax} m");
                shortest = Mathf.Min(shortest, walked[i]);
                longest = Mathf.Max(longest, walked[i]);
                walks++;
                walked[i] = 0f;
            }
        }
        Check(walks > 100, $"only {walks} walks finished");
        Check(fastest > maxTurn * 0.99f, $"never turned at the full rate: fastest {Mathf.RadToDeg(fastest):F3}° per frame");
        Check(shortest < 5f && longest > 13f, $"walks from {shortest:F2} to {longest:F2} m don't span the range");
    }

    [Test("Mobs: a blocked walk ends and the mob turns next")]
    private static void MobBlockedWalkTurns()
    {
        var settings = new MobBrainSettings();
        var store = MobsOnGrid(2, 4);
        for (int i = 0; i < store.Count; i++)
        {
            store.Action[i] = MobAction.Walk;
            store.Left[i] = 10f;
            store.TargetHeading[i] = store.Heading[i];
        }
        MobBrain.Decide(store, settings, 1f / 60f);
        Vector2 wanted = store.Desired[0];
        Check(Mathf.IsEqualApprox(wanted.Length(), settings.WalkSpeed / 60f), $"wanted step {wanted.Length()} m, expected {settings.WalkSpeed / 60f}");
        Check(wanted.Y > 0f && Mathf.Abs(wanted.X) < 1e-6f, $"heading 0 walks along {wanted}, expected +Z");

        // Mob 0 runs into a wall; mob 1 falls short by less than the tolerance and walks on.
        Vector2 start0 = store.Position[0];
        MobBrain.Resolve(store, 0, start0, settings);
        MobBrain.Resolve(store, 1, store.Position[1] + store.Desired[1] * (1f - 0.5f * MobBrain.BlockTolerance / store.Desired[1].Length()), settings);
        Check(store.Action[0] == MobAction.Turn, $"blocked mob does {store.Action[0]}, expected Turn");
        Check(store.TargetHeading[0] != store.Heading[0], "blocked mob turns by nothing");
        Check(store.Position[0] == start0, "blocked mob moved");
        Check(store.Action[1] == MobAction.Walk && store.Left[1] > 9f, $"mob just short of its step stopped walking: {store.Action[1]}, {store.Left[1]} m left");
    }

    [Test("Mobs: a step of dt = 0 changes nothing")]
    private static void MobTimeStop()
    {
        var settings = new MobBrainSettings();
        MobStore store = MobsOnGrid(16, 21), copy = MobsOnGrid(16, 21);
        for (int step = 0; step < 300; step++)
        {
            MobStep(store, settings, 1f / 60f);
            MobStep(copy, settings, 1f / 60f);
        }
        // Some mobs stand at the very end of an action: dt = 0 must not draw the next one.
        store.Left[0] = 0f;
        copy.Left[0] = 0f;
        for (int step = 0; step < 100; step++)
            MobStep(store, settings, 0f);
        for (int i = 0; i < store.Count; i++)
        {
            Check(store.Desired[i] == Vector2.Zero, $"mob {i} wants to move {store.Desired[i]} with time stopped");
            store.Desired[i] = copy.Desired[i];
            Check(MobsMatch(store, i, copy, i), $"mob {i} changed with time stopped");
        }
    }

    [Test("Mobs: removing one keeps every other mob's state, the moved one included")]
    private static void MobRemoveAt()
    {
        var settings = new MobBrainSettings();
        MobStore store = MobsOnGrid(6, 13), reference = MobsOnGrid(6, 13);
        for (int step = 0; step < 200; step++)
        {
            MobStep(store, settings, 1f / 60f);
            MobStep(reference, settings, 1f / 60f);
        }
        store.RemoveAt(1); // the last mob (5) moves into slot 1
        Check(store.Count == 5, $"count {store.Count} after removing one of 6");
        int[] from = [0, 5, 2, 3, 4];
        for (int step = 0; step < 500; step++)
        {
            MobStep(store, settings, 1f / 60f);
            MobStep(reference, settings, 1f / 60f);
        }
        for (int i = 0; i < store.Count; i++)
            Check(MobsMatch(store, i, reference, from[i]), $"mob in slot {i} (was {from[i]}) walks differently after the removal");

        store.RemoveAt(store.Count - 1); // the last one: nothing moves
        Check(store.Count == 4 && MobsMatch(store, 3, reference, 3), "removing the last mob changed another");
        int added = store.Add(Vector2.Zero, 0f);
        Check(added == 4 && store.Count == 5, $"Add after removals went to slot {added}, count {store.Count}");
        Check(store.GroundHeight[added] == 0f, $"a new mob starts on ground height {store.GroundHeight[added]}, not 0");
        // A respawn in a freed slot draws its own numbers, not those the slot's first mob started with.
        MobStore fresh = MobsOnGrid(6, 13);
        for (int i = 0; i < fresh.Count; i++)
            Check(store.Rng[4] != fresh.Rng[i], $"the new mob starts with mob {i}'s random numbers");
    }

    [Test("Mobs: stepping the brain allocates nothing")]
    private static void MobStepAllocatesNothing()
    {
        var settings = new MobBrainSettings();
        var store = MobsOnGrid(64, 17);
        for (int step = 0; step < 10; step++)
            MobStep(store, settings, 1f / 60f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 100; step++)
            MobStep(store, settings, 1f / 60f);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"100 steps allocated {allocated} bytes");
    }

    // The Mobs node relies on this: it stores the position of a mob that moved its
    // whole wanted step (or stood still) itself and calls Resolve only for near mobs
    // that boulders may have cut short.
    [Test("Mobs: resolving the whole wanted step only stores the position")]
    private static void MobResolveUnblockedIsAStore()
    {
        var settings = new MobBrainSettings();
        MobStore resolved = MobsOnGrid(16, 23), stored = MobsOnGrid(16, 23);
        for (int step = 0; step < 2000; step++)
        {
            MobStep(resolved, settings, 1f / 60f);
            MobBrain.Decide(stored, settings, 1f / 60f);
            for (int i = 0; i < stored.Count; i++)
                stored.Position[i] += stored.Desired[i];
        }
        for (int i = 0; i < resolved.Count; i++)
            Check(MobsMatch(resolved, i, stored, i), $"mob {i} differs when its unblocked steps skip Resolve");
    }

    [Test("Mobs: an instance packs in Godot's MultiMesh layout, yawed to face the heading")]
    private static void MobInstancePacking()
    {
        var buffer = new float[2 * Mobs.InstanceFloats];
        Array.Fill(buffer, float.NaN); // an entry neither call writes shows
        Mobs.InitInstance(buffer, Mobs.InstanceFloats);
        var origin = new Vector3(3f, -2f, 7f);
        foreach (float heading in new[] { 0f, 0.4f, -1.9f, Mathf.Pi, 2.7f })
        {
            Mobs.PackInstance(buffer, Mobs.InstanceFloats, origin.X, origin.Y, origin.Z, heading, 0.25f);
            var basis = new Basis(Vector3.Up, heading);
            var expected = new float[]
            {
                basis.X.X, basis.Y.X, basis.Z.X, origin.X,
                basis.X.Y, basis.Y.Y, basis.Z.Y, origin.Y,
                basis.X.Z, basis.Y.Z, basis.Z.Z, origin.Z,
                0.25f, 0f, 0f, 0f,
            };
            for (int k = 0; k < expected.Length; k++)
            {
                float actual = buffer[Mobs.InstanceFloats + k];
                Check(Mathf.Abs(actual - expected[k]) < 1e-6f, $"heading {heading}: float {k} is {actual}, Basis says {expected[k]}");
            }
            // The mesh's front (+Z, row-major rows times +Z) points along the brain's forward.
            var front = new Vector2(buffer[Mobs.InstanceFloats + 2], buffer[Mobs.InstanceFloats + 10]);
            Check(front.DistanceTo(MobBrain.Forward(heading)) < 1e-6f, $"heading {heading}: front {front}, forward {MobBrain.Forward(heading)}");
        }
        for (int k = 0; k < Mobs.InstanceFloats; k++)
            Check(float.IsNaN(buffer[k]), $"float {k} of the slot before was written");
    }

    /// <summary>Distance of <paramref name="p"/> from the centre segment of the mob's capsule.</summary>
    private static float FromMobAxis(Vector3 p) =>
        p.DistanceTo(new Vector3(0f, Mathf.Clamp(p.Y, MobMesh.Radius, MobMesh.Height - MobMesh.Radius), 0f));

    [Test("Mobs: the mesh stays in budget, stands on its feet, faces +Z and winds its faces outward")]
    private static void MobMeshShape()
    {
        MobMesh.Geometry g = MobMesh.Build();
        int triangles = g.Indices.Length / 3;
        Check(triangles == MobMesh.TriangleCount, $"{triangles} triangles, TriangleCount says {MobMesh.TriangleCount}");
        Check(triangles is >= 300 and <= 500, $"{triangles} triangles, budget 300-500");
        Check(g.Normals.Length == g.Positions.Length && g.Colors.Length == g.Positions.Length, "normal or colour count differs from the vertex count");
        foreach (int index in g.Indices)
            Check(index >= 0 && index < g.Positions.Length, $"index {index} out of range");

        float minY = float.MaxValue, maxY = float.MinValue;
        int pupilsLeft = 0, pupilsRight = 0;
        for (int v = 0; v < g.Positions.Length; v++)
        {
            Vector3 p = g.Positions[v];
            minY = Mathf.Min(minY, p.Y);
            maxY = Mathf.Max(maxY, p.Y);
            Check(Mathf.Abs(g.Normals[v].Length() - 1f) < 1e-4f, $"vertex {v}: normal length {g.Normals[v].Length()}");
            bool eye = g.Colors[v] == MobMesh.ScleraColor || g.Colors[v] == MobMesh.PupilColor;
            if (eye)
            {
                Check(p.Z > 0f && Mathf.Abs(p.Y - MobMesh.EyeHeight) <= MobMesh.EyeRadius + 1e-4f, $"eye vertex {v} at {p} is not on the front at eye height");
                if (g.Colors[v] == MobMesh.PupilColor)
                {
                    // Pupils look ahead and stand out of the body, one on each side.
                    Check(g.Normals[v].Z > 0.8f && FromMobAxis(p) > MobMesh.Radius, $"pupil vertex {v} at {p} is hidden or looks away from +Z");
                    if (p.X > 0f) pupilsLeft++; else pupilsRight++;
                }
            }
            else
                Check(Mathf.Abs(FromMobAxis(p) - MobMesh.Radius) < 1e-4f, $"body vertex {v} at {p} is off the capsule");
        }
        Check(Mathf.Abs(minY) < 1e-4f && Mathf.Abs(maxY - MobMesh.Height) < 1e-4f, $"height spans {minY}..{maxY}, expected 0..{MobMesh.Height}");
        Check(pupilsLeft > 0 && pupilsLeft == pupilsRight, $"pupil vertices: {pupilsLeft} on +X, {pupilsRight} on -X");

        // Godot's front faces wind clockwise seen from outside: (c - a) x (b - a) along the normals.
        for (int t = 0; t < g.Indices.Length; t += 3)
        {
            int a = g.Indices[t], b = g.Indices[t + 1], c = g.Indices[t + 2];
            Vector3 face = (g.Positions[c] - g.Positions[a]).Cross(g.Positions[b] - g.Positions[a]);
            Check(face.Length() > 1e-8f, $"triangle {t / 3} is degenerate");
            Check(face.Dot(g.Normals[a] + g.Normals[b] + g.Normals[c]) > 0f, $"triangle {t / 3} faces inward");
        }

        Aabb aabb = MobMesh.CreateMesh(g).GetAabb();
        Check(Mathf.Abs(aabb.Position.Y) < 1e-4f && Mathf.Abs(aabb.End.Y - MobMesh.Height) < 1e-4f
            && Mathf.Abs(aabb.Position.X + MobMesh.Radius) < 1e-4f && Mathf.Abs(aabb.End.X - MobMesh.Radius) < 1e-4f
            && Mathf.Abs(aabb.Position.Z + MobMesh.Radius) < 1e-4f && Mathf.Abs(aabb.End.Z - MobMesh.FrontReach) < 1e-4f,
            $"mesh AABB {aabb}, expected x and back z at the radius, front z at {MobMesh.FrontReach}, y 0..{MobMesh.Height}");
    }

    [Test("Mobs: the node respawns on a count or seed change, its store sized to the count")]
    private async Task MobsNodeRespawnsOnCountAndSeed()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        var mobs = main.GetNode<Mobs>("Mobs");
        int count = mobs.Count, seed = mobs.Seed;
        try
        {
            // process_frame comes before the nodes' _Process: two, so the mobs have stepped.
            async Task Frame() { await NextFrame(); await NextFrame(); }
            await Frame();
            Check(mobs.Store is { } start && start.Count == count, $"{mobs.Store?.Count} mobs at the start, expected {count}");

            mobs.Count = count + 150;
            await Frame();
            MobStore? raised = mobs.Store;
            Check(raised is { } r && r.Count == count + 150 && r.Capacity == count + 150,
                $"raised to {count + 150}: {raised?.Count} mobs in a store of {raised?.Capacity}");

            mobs.Count = 7;
            await Frame();
            Check(mobs.Store is { } l && l.Count == 7 && l.Capacity == 7, $"lowered to 7: {mobs.Store?.Count} mobs in a store of {mobs.Store?.Capacity}");

            Vector2 before = mobs.Store!.Position[0];
            mobs.Seed = seed + 1;
            await Frame();
            Check(mobs.Store!.Seed == seed + 1 && mobs.Store.Position[0].DistanceTo(before) > 0.5f, "another seed must spawn the mobs elsewhere");

            mobs.Count = 0;
            await Frame();
            Check(mobs.Store is { Count: 0 }, $"count 0 left {mobs.Store?.Count} mobs");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
