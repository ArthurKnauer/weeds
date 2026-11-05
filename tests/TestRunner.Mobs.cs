using System.Linq;
using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the mobs' wander brain (MobStore, MobBrain): determinism, the decision
// table, turn angles and rate, blocking, time stop, removal, allocations, the instance
// packing with poses (MobPose), every kind's mesh (MobMesh), and the Mobs node respawning on a count or seed change; marked [Test], run by TestRunner.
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
        a.Position[i] == b.Position[j] && a.Kind[i] == b.Kind[j] && a.GroundHeight[i] == b.GroundHeight[j] && a.Heading[i] == b.Heading[j] && a.Action[i] == b.Action[j]
        && a.Left[i] == b.Left[j] && a.TargetHeading[i] == b.TargetHeading[j] && a.Rng[i] == b.Rng[j]
        && a.Desired[i] == b.Desired[j] && a.Cooldown[i] == b.Cooldown[j]
        && a.SwingLeft[i] == b.SwingLeft[j] && a.SwingLength[i] == b.SwingLength[j];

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

    /// <summary>The buffer entries of an upright mob as packed before poses (yaw only), to compare the full basis with.</summary>
    private static float[] YawOnlyInstance(float x, float y, float z, float heading, float phase)
    {
        (float sin, float cos) = MathF.SinCos(heading);
        return [cos, 0f, sin, x, 0f, 1f, 0f, y, -sin, 0f, cos, z, phase, 0f, 0f, 0f];
    }

    /// <summary>Where the packed instance at <paramref name="offset"/> puts the mesh point <paramref name="p"/>.</summary>
    private static Vector3 PackedPoint(float[] b, int offset, Vector3 p) => new(
        b[offset] * p.X + b[offset + 1] * p.Y + b[offset + 2] * p.Z + b[offset + 3],
        b[offset + 4] * p.X + b[offset + 5] * p.Y + b[offset + 6] * p.Z + b[offset + 7],
        b[offset + 8] * p.X + b[offset + 9] * p.Y + b[offset + 10] * p.Z + b[offset + 11]);

    private static readonly float[] PackHeadings = [0f, 0.4f, -1.9f, Mathf.Pi, 2.7f, -Mathf.Pi / 2f];

    [Test("Mobs: an upright instance packs in Godot's MultiMesh layout, bit for bit as the yaw-only transform")]
    private static void MobInstancePacking()
    {
        var buffer = new float[2 * Mobs.InstanceFloats];
        Array.Fill(buffer, float.NaN); // an entry neither call writes shows
        Mobs.InitInstance(buffer, Mobs.InstanceFloats);
        var origin = new Vector3(3f, -2f, 7f);
        foreach (float heading in PackHeadings)
        {
            // A posed pack first: the slot is reused, so the upright pack must overwrite all of it.
            Mobs.PackInstance(buffer, Mobs.InstanceFloats, origin.X, origin.Y, origin.Z, heading, new MobPose(0.3f, 0.5f, -0.2f, 1f, 0.3f));
            Mobs.PackInstance(buffer, Mobs.InstanceFloats, origin.X, origin.Y, origin.Z, heading, default);
            float[] old = YawOnlyInstance(origin.X, origin.Y, origin.Z, heading, 0f); // the custom data as InitInstance left it
            for (int k = 0; k < old.Length; k++)
            {
                float actual = buffer[Mobs.InstanceFloats + k];
                Check(BitConverter.SingleToInt32Bits(actual) == BitConverter.SingleToInt32Bits(old[k]),
                    $"heading {heading}: float {k} is {actual}, the yaw-only pack wrote {old[k]}");
            }
            var basis = new Basis(Vector3.Up, heading);
            var godot = new float[] { basis.X.X, basis.Y.X, basis.Z.X, basis.X.Y, basis.Y.Y, basis.Z.Y, basis.X.Z, basis.Y.Z, basis.Z.Z };
            int[] rows = [0, 1, 2, 4, 5, 6, 8, 9, 10];
            for (int k = 0; k < rows.Length; k++)
                Check(Mathf.Abs(buffer[Mobs.InstanceFloats + rows[k]] - godot[k]) < 1e-6f, $"heading {heading}: basis entry {k} differs from Godot's Basis");
            // The mesh's front (+Z, row-major rows times +Z) points along the brain's forward.
            var front = new Vector2(buffer[Mobs.InstanceFloats + 2], buffer[Mobs.InstanceFloats + 10]);
            Check(front.DistanceTo(MobBrain.Forward(heading)) < 1e-6f, $"heading {heading}: front {front}, forward {MobBrain.Forward(heading)}");
        }
        for (int k = 0; k < Mobs.InstanceFloats; k++)
            Check(float.IsNaN(buffer[k]), $"float {k} of the slot before was written");
    }

    [Test("Mobs: a posed instance packs yaw x pitch x roll x squash about the feet, lifted by the hop")]
    private static void MobPosedPacking()
    {
        var buffer = new float[Mobs.InstanceFloats];
        Mobs.InitInstance(buffer, 0);
        var origin = new Vector3(-4f, 1.5f, 2f);
        var poses = new[]
        {
            new MobPose(Hop: 0.4f), new MobPose(Pitch: 0.7f), new MobPose(Roll: -0.5f), new MobPose(Yaw: 2f),
            new MobPose(Squash: 0.4f), new MobPose(Squash: -0.3f), new MobPose(0.2f, -0.3f, 0.6f, -1.2f, 0.25f),
        };
        foreach (float heading in PackHeadings)
            foreach (MobPose pose in poses)
            {
                Mobs.PackInstance(buffer, 0, origin.X, origin.Y, origin.Z, heading, pose);
                (float up, float across) = pose.Scale();
                Basis expected = new Basis(Vector3.Up, heading + pose.Yaw) * new Basis(Vector3.Right, pose.Pitch)
                    * new Basis(Vector3.Back, pose.Roll) * Basis.FromScale(new Vector3(across, up, across));
                var lifted = origin + Vector3.Up * pose.Hop;
                foreach (Vector3 p in new[] { Vector3.Zero, Vector3.Right, Vector3.Up, Vector3.Back, new Vector3(0.3f, 1.2f, -0.4f) })
                {
                    Vector3 want = expected * p + lifted, got = PackedPoint(buffer, 0, p);
                    Check(got.DistanceTo(want) < 1e-5f, $"heading {heading}, {pose}: {p} lands at {got}, expected {want}");
                }
                Check(buffer[12] == 0f && buffer[13] == 0f && buffer[14] == 0f && buffer[15] == 0f, "the custom data holds only the phase");
            }
        // A tiny pose stays next to the upright one: the posed path joins the yaw-only path.
        Mobs.PackInstance(buffer, 0, origin.X, origin.Y, origin.Z, 0.8f, new MobPose(1e-6f, 1e-6f, 1e-6f, 1e-6f, 1e-6f));
        float[] upright = YawOnlyInstance(origin.X, origin.Y, origin.Z, 0.8f, 0f);
        for (int k = 0; k < 12; k++)
            Check(Mathf.Abs(buffer[k] - upright[k]) < 1e-5f, $"a tiny pose moves float {k} from {upright[k]} to {buffer[k]}");
    }

    [Test("Mobs: a 90° pitch lies the figure on its front, a squash keeps the feet on the ground and the volume")]
    private static void MobPoseLyingAndSquash()
    {
        var buffer = new float[Mobs.InstanceFloats];
        var origin = new Vector3(5f, 2f, -3f);
        const float height = 1.43f;
        foreach (float heading in PackHeadings)
        {
            Vector2 forward = MobBrain.Forward(heading);
            Mobs.PackInstance(buffer, 0, origin.X, origin.Y, origin.Z, heading, new MobPose(Pitch: Mathf.Pi / 2f));
            Vector3 head = PackedPoint(buffer, 0, new Vector3(0f, height, 0f)) - origin;
            Check(Mathf.Abs(head.Y) < 1e-5f && new Vector2(head.X, head.Z).DistanceTo(forward * height) < 1e-5f,
                $"heading {heading}: lying, the head is at {head} from the feet, expected {height} m along {forward}");
            // The face (+Z, the front) points down into the ground, the back up.
            Vector3 face = PackedPoint(buffer, 0, new Vector3(0f, 1f, 0.2f)) - PackedPoint(buffer, 0, new Vector3(0f, 1f, 0f));
            Check(face.Y < -0.19f, $"heading {heading}: lying, the face points {face}, not down");

            foreach (float squash in new[] { 0.4f, 0.8f, -0.25f })
            {
                Mobs.PackInstance(buffer, 0, origin.X, origin.Y, origin.Z, heading, new MobPose(Squash: squash));
                foreach (Vector3 foot in new[] { new Vector3(0.1f, 0f, 0.2f), new Vector3(-0.15f, 0f, -0.1f) })
                    Check(Mathf.Abs(PackedPoint(buffer, 0, foot).Y - origin.Y) < 1e-6f, $"squash {squash}: a foot left the ground");
                float top = PackedPoint(buffer, 0, new Vector3(0f, height, 0f)).Y - origin.Y;
                Check(Mathf.Abs(top - height * (1f - squash)) < 1e-5f, $"squash {squash}: the head is {top} m up, expected {height * (1f - squash)}");
                var basis = new Basis(new Vector3(buffer[0], buffer[4], buffer[8]), new Vector3(buffer[1], buffer[5], buffer[9]), new Vector3(buffer[2], buffer[6], buffer[10]));
                Check(Mathf.Abs(basis.Determinant() - 1f) < 1e-5f, $"squash {squash}: the volume scales by {basis.Determinant()}");
            }
        }
        Check(new MobPose(Squash: 5f).Scale().Up == 1f - MobPose.MaxSquash, "a squash beyond MaxSquash is not clamped");
        Check(default(MobPose).IsZero && !new MobPose(Roll: 0.1f).IsZero, "IsZero is wrong");
    }

    [Test("Mobs: every kind's mesh loads as one surface, stands on its feet, faces +Z, winds its faces outward and fits the budget")]
    private static void MobMeshShape()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        for (int k = 0; k < MobKinds.Count; k++)
            CheckMobMesh((MobKind)k, kinds[k].Height);
    }

    private static void CheckMobMesh(MobKind kind, float height)
    {
        ArrayMesh mesh = MobMesh.CreateMesh(kind);
        string name = MobKinds.Name(kind);
        Check(mesh.GetSurfaceCount() == 1, $"{name}: {mesh.GetSurfaceCount()} surfaces, the MultiMesh draws one");
        var arrays = mesh.SurfaceGetArrays(0);
        Vector3[] positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        Vector3[] normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        Check(arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array().Length == positions.Length, $"{name}: no UVs for the atlas");
        int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        int triangles = indices.Length > 0 ? indices.Length / 3 : positions.Length / 3;
        Check(triangles is >= 300 and <= 2000, $"{name}: {triangles} triangles, budget 300-2000");

        Aabb aabb = mesh.GetAabb();
        Check(Mathf.Abs(aabb.Position.Y) < 1e-3f && Mathf.Abs(aabb.End.Y - height) < 1e-3f,
            $"{name}: height spans {aabb.Position.Y}..{aabb.End.Y}, the kind's settings say 0..{height}");
        // The toes point to the front: the feet (the lowest 5 %) lie mostly on +Z.
        float feetZ = 0f;
        int feet = 0;
        foreach (Vector3 p in positions)
            if (p.Y < 0.05f * height) { feetZ += p.Z; feet++; }
        Check(feet > 0 && feetZ / feet > 0.05f, $"{name}: feet centred at z = {feetZ / Mathf.Max(feet, 1)}: the front is not +Z");
        // The hips, the 10-30 % band of the height, are centred on the axis, so
        // the collision radius fits the body; the head, hair and arms may stick out to one side.
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (Vector3 p in positions)
            if (p.Y > 0.1f * height && p.Y < 0.3f * height)
            {
                minX = Mathf.Min(minX, p.X); maxX = Mathf.Max(maxX, p.X);
                minZ = Mathf.Min(minZ, p.Z); maxZ = Mathf.Max(maxZ, p.Z);
            }
        Check(Mathf.Abs(minX + maxX) < 0.05f && Mathf.Abs(minZ + maxZ) < 0.05f, $"{name}: the hips span x {minX}..{maxX}, z {minZ}..{maxZ}, off centre");

        // Godot's front faces wind clockwise seen from outside: (c - a) x (b - a) along the normals.
        // The Decimate modifier folds a few slivers against the model's custom normals (about 1 % of
        // the area, hidden: back-face culling changes < 40 of 640k pixels in a render), so the check
        // is by area; a flipped mesh would be inward almost everywhere.
        float inward = 0f, total = 0f;
        for (int t = 0; t < triangles; t++)
        {
            int a = indices.Length > 0 ? indices[3 * t] : 3 * t, b = indices.Length > 0 ? indices[3 * t + 1] : 3 * t + 1, c = indices.Length > 0 ? indices[3 * t + 2] : 3 * t + 2;
            Vector3 face = (positions[c] - positions[a]).Cross(positions[b] - positions[a]);
            float area = face.Length() / 2f;
            total += area;
            if (face.Dot(normals[a] + normals[b] + normals[c]) <= 0f)
                inward += area;
        }
        Check(inward < 0.02f * total, $"{name}: {inward / total:P1} of the area faces inward, at most 2 % allowed");
    }

    [Test("Mobs: in the main scene they wait for the field, then fill it with the skeleton, zombie and mummy counts; a count or seed change fills it anew")]
    private async Task MobsNodeRespawnsOnCountAndSeed()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        var mobs = main.GetNode<Mobs>("Mobs");
        int skeletons = mobs.SkeletonCount, zombies = mobs.ZombieCount, mummies = mobs.MummyCount, seed = mobs.Seed;
        try
        {
            // process_frame comes before the nodes' _Process: a few, so the goals have placed the field
            // (their second frame) and the mobs have filled it.
            async Task Frame() { for (int n = 0; n < 4; n++) await NextFrame(); }
            await Frame();
            int Kinds(MobKind kind) => mobs.Store is { } st ? Enumerable.Range(0, st.Count).Count(i => st.Kind[i] == kind) : -1;
            Check(mummies == 6, $"{mummies} mummies round the pitch, docs/soccer.md says 6");
            Check(mobs.Store is { } start && start.Count == skeletons + zombies + mummies && Kinds(MobKind.Skeleton) == skeletons
                && Kinds(MobKind.Zombie) == zombies && Kinds(MobKind.Mummy) == mummies,
                $"{mobs.Store?.Count} mobs at the start ({Kinds(MobKind.Skeleton)} skeletons, {Kinds(MobKind.Zombie)} zombies, {Kinds(MobKind.Mummy)} mummies), expected {skeletons}, {zombies} and {mummies}");

            mobs.SkeletonCount = skeletons + 10;
            await Frame();
            MobStore? raised = mobs.Store;
            Check(raised is { } r && r.Count == skeletons + 10 + zombies + mummies && r.Capacity == r.Count && Kinds(MobKind.Skeleton) == skeletons + 10,
                $"raised to {skeletons + 10} skeletons: {raised?.Count} mobs in a store of {raised?.Capacity}");

            // The first mummy: the goalies and the field players stand at their goal and kick-off spots whatever
            // the seed (docs/soccer.md, task 2).
            int Mummy(MobStore st) => Array.IndexOf(st.Kind, MobKind.Mummy, 0, st.Count);
            Vector2 before = mobs.Store!.Position[Mummy(mobs.Store)];
            mobs.Seed = seed + 1;
            await Frame();
            Check(mobs.Store!.Seed == seed + 1 && mobs.Store.Position[Mummy(mobs.Store)].DistanceTo(before) > 0.5f, "another seed must spawn the mobs elsewhere");

            mobs.SkeletonCount = 0;
            mobs.ZombieCount = 0;
            mobs.MummyCount = 0;
            await Frame();
            Check(mobs.Store is { Count: 0 }, $"counts 0 left {mobs.Store?.Count} mobs");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
