using System;
using Godot;

namespace Meadow.Tests;

// Tests of the mob kinds (docs/spooky-mobs.md, task 2): the spawn mix follows the
// kind weights, the same seed gives the same kinds, the store keeps each mob's
// kind through removals and clears, --mob-kind and --mob-near, and every kind
// walking by its own settings; marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>How many of the first <see cref="MobStore.Count"/> mobs are of each kind.</summary>
    private static int[] KindCounts(MobStore store)
    {
        var counts = new int[MobKinds.Count];
        for (int i = 0; i < store.Count; i++)
            counts[(int)store.Kind[i]]++;
        return counts;
    }

    [Test("Mob kinds: the defaults match the plan (skeletons only for now, radii, kind names)")]
    private static void MobKindDefaults()
    {
        var spawn = new MobSpawnSettings();
        float[] expected = [1f, 0f, 0f, 0f];
        Check(spawn.KindWeights.Length == MobKinds.Count, $"{spawn.KindWeights.Length} kind weights for {MobKinds.Count} kinds");
        for (int k = 0; k < MobKinds.Count; k++)
            Check(spawn.KindWeights[k] == expected[k], $"{(MobKind)k} weight {spawn.KindWeights[k]}, the plan says {expected[k]}");
        Check(spawn.OnlyKind == null, $"the default spawns only {spawn.OnlyKind}");

        MobKindSettings[] kinds = MobKindSettings.Defaults();
        Check(kinds.Length == MobKinds.Count, $"{kinds.Length} kind settings for {MobKinds.Count} kinds");
        for (int k = 0; k < kinds.Length; k++)
        {
            Check(kinds[k].Kind == (MobKind)k, $"kind settings {k} are for {kinds[k].Kind}");
            // The zombie is the skeleton's clone: its radius too.
            MobKind sized = MobKinds.IsSkeletal((MobKind)k) ? MobKind.Skeleton : (MobKind)k;
            float radius = 0.3f * MobMesh.Scale(sized);
            Check(kinds[k].Radius == radius, $"{(MobKind)k} radius {kinds[k].Radius} m, the plan says {radius} m");
            Check(kinds[k].Height > 1f, $"{(MobKind)k} height {kinds[k].Height} m");
            for (int other = 0; other < k; other++)
                Check(kinds[k].Brain != kinds[other].Brain, $"{(MobKind)k} and {(MobKind)other} share one brain settings object");
        }
        // Each call makes new objects, so one node's tuning doesn't leak into another's.
        Check(MobKindSettings.Defaults()[0] != kinds[0], "Defaults() returned the same settings twice");

        foreach ((string name, MobKind kind) in new[] { ("skeleton", MobKind.Skeleton), ("Zombie", MobKind.Zombie), ("MUMMY", MobKind.Mummy) })
            Check(MobKinds.TryParse(name, out MobKind parsed) && parsed == kind, $"\"{name}\" doesn't parse as {kind}");
        foreach (string bad in new[] { "", "ghost", "3", "skeletons", "tree" })
            Check(!MobKinds.TryParse(bad, out _), $"\"{bad}\" parses as a kind");
        Check(MobKinds.Name(MobKind.Mummy) == "mummy", $"Name(Mummy) is \"{MobKinds.Name(MobKind.Mummy)}\"");
    }

    [Test("Mob kinds: spawns follow the kind weights, in the first fill and in respawns")]
    private static void MobKindsFollowTheWeights()
    {
        // Single mobs: a team shares its kind, so teams would need more mobs for the same precision.
        var settings = new MobSpawnSettings { Count = 20000, KindWeights = MobSpawnSettings.PlanWeights, TeamSizeMax = 1 };
        MobStore store = FilledMobs(settings, Vector2.Zero, 31);
        int[] counts = KindCounts(store);
        // The plan's weights sum to 0.85 since the tree's share went: each kind's share is its weight over that.
        float total = 0f;
        foreach (float weight in settings.KindWeights)
            total += weight;
        for (int k = 0; k < MobKinds.Count; k++)
        {
            float share = counts[k] / (float)store.Count, expected = settings.KindWeights[k] / total;
            Check(Mathf.Abs(share - expected) < 0.01f, $"first fill: {share:P1} {(MobKind)k}, the weight says {expected:P0}");
        }

        // Respawns draw from the same mix: teleport far each pass, so every mob respawns.
        var respawned = new int[MobKinds.Count];
        var centre = Vector2.Zero;
        for (int pass = 0; pass < 5; pass++)
        {
            MobSpawning.Respawn(store, settings, centre += new Vector2(5000f, 0f));
            int[] now = KindCounts(store);
            for (int k = 0; k < MobKinds.Count; k++)
                respawned[k] += now[k];
        }
        for (int k = 0; k < MobKinds.Count; k++)
        {
            float share = respawned[k] / (5f * store.Count), expected = settings.KindWeights[k] / total;
            Check(Mathf.Abs(share - expected) < 0.01f, $"respawns: {share:P1} {(MobKind)k}, the weight says {expected:P0}");
        }

        // Weights need not sum to 1; a zero weight never comes up, negative counts as 0, all zero spawns skeletons.
        var odd = new MobSpawnSettings { Count = 20000, KindWeights = [-1f, 3f, 1f], TeamSizeMax = 1 };
        counts = KindCounts(FilledMobs(odd, Vector2.Zero, 32));
        Check(counts[(int)MobKind.Skeleton] == 0, $"{counts[0]} skeletons at weight −1");
        Check(Mathf.Abs(counts[(int)MobKind.Zombie] / 20000f - 0.75f) < 0.01f, $"{counts[1] / 20000f:P1} zombies at 3:1, expected 75 %");
        odd.KindWeights = [0f, 3f, 0f];
        counts = KindCounts(FilledMobs(odd, Vector2.Zero, 32));
        Check(counts[(int)MobKind.Zombie] == 20000, $"{counts[1]} zombies of 20000 with every other weight 0");
        counts = KindCounts(FilledMobs(new MobSpawnSettings { Count = 100, KindWeights = [0f, 0f, 0f] }, Vector2.Zero, 33));
        Check(counts[(int)MobKind.Skeleton] == 100, $"all weights 0: {counts[0]} of 100 skeletons");
    }

    [Test("Mob kinds: the same seed spawns the same kinds, another seed others")]
    private static void MobKindsAreDeterministic()
    {
        var settings = new MobSpawnSettings { KindWeights = MobSpawnSettings.PlanWeights };
        MobStore a = FilledMobs(settings, Vector2.Zero, 7), b = FilledMobs(settings, Vector2.Zero, 7), c = FilledMobs(settings, Vector2.Zero, 8);
        var centre = Vector2.Zero;
        int differ = 0, respawns = 0;
        for (int pass = 0; pass < 20; pass++)
        {
            centre += new Vector2(80f, 0f);
            respawns += MobSpawning.Respawn(a, settings, centre);
            MobSpawning.Respawn(b, settings, centre);
            MobSpawning.Respawn(c, settings, centre);
            for (int i = 0; i < a.Count; i++)
            {
                Check(a.Kind[i] == b.Kind[i], $"pass {pass}: mob {i} is a {a.Kind[i]} and a {b.Kind[i]} with the same seed");
                if (a.Kind[i] != c.Kind[i])
                    differ++;
            }
        }
        Check(respawns > settings.Count, $"only {respawns} respawns: the test doesn't cover them");
        // Two independent draws from the mix differ with odds 1 − Σ w² ≈ 0.65 (the weights over their sum).
        Check(differ > 0.5f * 20 * settings.Count, $"only {differ} of {20 * settings.Count} kinds differ with another seed");

        // The kind doesn't depend on what the store held before a first fill.
        MobSpawning.FirstFill(a, settings, centre, 8);
        MobStore fresh = FilledMobs(settings, centre, 8);
        for (int i = 0; i < a.Count; i++)
            Check(MobsMatch(a, i, fresh, i), $"mob {i} of a refilled store differs from a new store's");
    }

    [Test("Mob kinds: Add, RemoveAt and Clear keep every mob's kind")]
    private static void MobStoreKeepsKinds()
    {
        var store = new MobStore(8, 3);
        for (int i = 0; i < 8; i++)
            Check(store.Add(new Vector2(i, 0f), 0f, (MobKind)(i % MobKinds.Count)) == i, $"mob {i} went to another slot");
        for (int i = 0; i < 8; i++)
            Check(store.Kind[i] == (MobKind)(i % MobKinds.Count), $"mob {i} is a {store.Kind[i]}, added as a {(MobKind)(i % MobKinds.Count)}");

        store.RemoveAt(2); // mob 7 (a zombie) moves into slot 2
        Check(store.Kind[2] == MobKind.Zombie && store.Position[2] == new Vector2(7f, 0f), $"slot 2 holds a {store.Kind[2]} at {store.Position[2]}, expected mob 7's zombie");
        store.RemoveAt(store.Count - 1); // the last one (mob 6, a skeleton): nothing moves
        MobKind[] left = [MobKind.Skeleton, MobKind.Zombie, MobKind.Zombie, MobKind.Skeleton, MobKind.Zombie, MobKind.Mummy];
        Check(store.Count == left.Length, $"{store.Count} mobs after two removals of 8");
        for (int i = 0; i < left.Length; i++)
            Check(store.Kind[i] == left[i], $"slot {i} is a {store.Kind[i]}, expected a {left[i]}");

        // Add without a kind adds a skeleton, also in a slot a zombie had; Clear empties the store and kinds start anew.
        store.Clear(3);
        int added = store.Add(Vector2.Zero, 0f);
        Check(store.Count == 1 && store.Kind[added] == MobKind.Skeleton, $"after Clear, Add made a {store.Kind[added]}, expected the default skeleton");
        store.Add(Vector2.One, 0f, MobKind.Mummy);
        Check(store.Kind[1] == MobKind.Mummy, $"after Clear, Add(Mummy) made a {store.Kind[1]}");
    }

    [Test("Mob kinds: --mob-kind spawns only that kind, --mob-near fills 5–30 m")]
    private static void MobKindAndNearFlags()
    {
        string[] args = ["--windowed", "--mob-kind=zombie", "--mob-near"];
        var settings = new MobSpawnSettings { Count = 2000, TeamSizeMax = 1 }; // single mobs, for the area law
        MobSpawning.ApplyFlags(settings, args);
        Check(settings.OnlyKind == MobKind.Zombie, $"--mob-kind=zombie gave OnlyKind {settings.OnlyKind}");
        Check(settings.SpawnNearRadius == 5f && settings.FirstFillMaxRadius == 30f,
            $"--mob-near: first fill {settings.SpawnNearRadius}–{settings.FirstFillMaxRadius} m, expected 5–30 m");

        MobStore store = FilledMobs(settings, new Vector2(12f, -7f), 41);
        Check(store.Count == 2000, $"{store.Count} mobs, expected 2000");
        CheckAreaLaw(store.Position.AsSpan(0, store.Count), new Vector2(12f, -7f), 5f, 30f, "--mob-near first fill");
        Check(KindCounts(store)[(int)MobKind.Zombie] == store.Count, $"{KindCounts(store)[(int)MobKind.Zombie]} of {store.Count} zombies in the first fill");
        // Respawns stay one kind and come back in the ring, not near.
        int respawned = MobSpawning.Respawn(store, settings, new Vector2(5000f, 0f));
        Check(respawned == store.Count && KindCounts(store)[(int)MobKind.Zombie] == store.Count, $"{respawned} respawned, {KindCounts(store)[(int)MobKind.Zombie]} of them zombies");
        for (int i = 0; i < store.Count; i++)
            Check(store.Position[i].DistanceTo(new Vector2(5000f, 0f)) >= settings.SpawnMinRadius - 1e-3f, $"respawn {i} inside the ring");

        // The kind doesn't change which mobs' streams the brain sees: OnlyKind draws from the stream like the mix.
        var mix = new MobSpawnSettings { Count = 50 };
        MobStore mixed = FilledMobs(mix, Vector2.Zero, 42);
        mix.OnlyKind = MobKind.Mummy;
        MobStore mummies = FilledMobs(mix, Vector2.Zero, 42);
        for (int i = 0; i < mixed.Count; i++)
            Check(mummies.Kind[i] == MobKind.Mummy && mummies.Rng[i] == mixed.Rng[i] && mummies.Position[i] == mixed.Position[i],
                $"mob {i}: OnlyKind changed its place or stream, or isn't a mummy");

        // Without the flags nothing changes; a bad kind is ignored (the error goes to the log).
        var plain = new MobSpawnSettings();
        MobSpawning.ApplyFlags(plain, ["--windowed", "--mob-kind=ghost"]);
        Check(plain.OnlyKind == null && plain.SpawnNearRadius == 15f && float.IsPositiveInfinity(plain.FirstFillMaxRadius),
            $"an unknown kind or missing --mob-near changed the settings: {plain.OnlyKind}, {plain.SpawnNearRadius}–{plain.FirstFillMaxRadius} m");
        // The default first fill still reaches the spawn rim (single mobs, for the area law).
        CheckAreaLaw(FilledMobs(new MobSpawnSettings { Count = 5000, TeamSizeMax = 1 }, Vector2.Zero, 43).Position.AsSpan(0, 5000), Vector2.Zero, 15f, 200f, "default first fill");
    }

    [Test("Mob kinds: each kind walks by its own brain settings")]
    private static void MobKindsUseTheirBrain()
    {
        MobKindSettings[] kinds = MobKindSettings.Defaults();
        for (int k = 0; k < kinds.Length; k++)
        {
            kinds[k].Brain.WalkSpeed = 0.5f + k;
            kinds[k].Brain.WalkWeight = 1f;
            kinds[k].Brain.TurnWeight = 0f;
            kinds[k].Brain.WaitWeight = 0f;
            kinds[k].NapWeight = 0f; // the mummy's fourth weight
            kinds[k].Brain.WalkMin = kinds[k].Brain.WalkMax = 2f + 10f * k;
        }
        var store = new MobStore(8, 5);
        for (int i = 0; i < 8; i++)
            store.Add(new Vector2(10f * i, 0f), 0f, (MobKind)(i % MobKinds.Count));
        const float dt = 1f / 60f;
        var nobody = new MobSenses { Player = new Vector2(-1000f, 0f) }; // no player near: no kind reacts (the skeleton copies within 15 m)
        MobBrain.Decide(store, kinds, nobody, dt); // the first step draws each mob's walk from its kind's range
        for (int i = 0; i < store.Count; i++)
        {
            MobBrainSettings brain = kinds[(int)store.Kind[i]].Brain;
            Check(store.Action[i] == MobAction.Walk && store.Left[i] == brain.WalkMin, $"mob {i} ({store.Kind[i]}): {store.Action[i]} {store.Left[i]} m, expected a walk of {brain.WalkMin} m");
        }
        MobBrain.Decide(store, kinds, nobody, dt);
        for (int i = 0; i < store.Count; i++)
        {
            float expected = kinds[(int)store.Kind[i]].Brain.WalkSpeed * dt;
            Check(Mathf.IsEqualApprox(store.Desired[i].Length(), expected), $"mob {i} ({store.Kind[i]}) steps {store.Desired[i].Length()} m, its kind's speed gives {expected}");
        }

        // The per-kind step allocates nothing either.
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 100; step++)
            MobBrain.Decide(store, kinds, nobody, dt);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"100 per-kind steps allocated {allocated} bytes");
    }
}
