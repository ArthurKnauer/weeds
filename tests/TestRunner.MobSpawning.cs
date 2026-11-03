using System;
using Godot;

namespace Meadow.Tests;

// Tests of the mob spawner (MobSpawning): ring samples and their area law, the despawn
// margin, the first fill, a constant count over respawns, determinism, allocations;
// marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>A store sized to the settings' count, first-filled around <paramref name="centre"/>.</summary>
    private static MobStore FilledMobs(MobSpawnSettings settings, Vector2 centre, int seed)
    {
        var store = new MobStore(settings.Count, seed);
        MobSpawning.FirstFill(store, settings, centre, seed);
        return store;
    }

    /// <summary>
    /// Checks that the distances of <paramref name="samples"/> from <paramref name="centre"/>
    /// lie in [r0, r1] and spread over it uniformly per area: in 16 rings of equal
    /// width, each holds its share (r_b+1² − r_b²) / (r1² − r0²) within 4 standard deviations.
    /// </summary>
    private static void CheckAreaLaw(ReadOnlySpan<Vector2> samples, Vector2 centre, float r0, float r1, string what)
    {
        const int bins = 16;
        Span<int> counts = stackalloc int[bins];
        foreach (Vector2 p in samples)
        {
            float r = p.DistanceTo(centre);
            Check(r >= r0 - 1e-3f && r <= r1 + 1e-3f, $"{what}: a sample at {r:F4} m, outside {r0}–{r1} m");
            counts[Math.Clamp((int)((r - r0) / (r1 - r0) * bins), 0, bins - 1)]++;
        }
        for (int b = 0; b < bins; b++)
        {
            float lo = r0 + (r1 - r0) * b / bins, hi = r0 + (r1 - r0) * (b + 1) / bins;
            double share = (hi * hi - lo * lo) / (double)(r1 * r1 - r0 * r0);
            double expected = samples.Length * share, sigma = Math.Sqrt(samples.Length * share * (1 - share));
            Check(Math.Abs(counts[b] - expected) < 4 * sigma,
                $"{what}: {counts[b]} samples at {lo:F1}–{hi:F1} m, expected {expected:F0} ± {sigma:F0} (uniform per area)");
        }
    }

    [Test("Mob spawns: ring samples stay in the ring and spread uniformly per area")]
    private static void MobRingPointsFollowTheAreaLaw()
    {
        const int draws = 100000;
        var samples = new Vector2[draws];
        var centre = new Vector2(37f, -512f);
        uint rng = MobRandom.Seed(3, -1);
        int east = 0, north = 0;
        for (int n = 0; n < draws; n++)
        {
            samples[n] = MobSpawning.RingPoint(ref rng, centre, 120f, 200f);
            if (samples[n].X > centre.X)
                east++;
            if (samples[n].Y > centre.Y)
                north++;
        }
        CheckAreaLaw(samples, centre, 120f, 200f, "ring 120–200 m");
        Check(Math.Abs(east / (double)draws - 0.5) < 0.01 && Math.Abs(north / (double)draws - 0.5) < 0.01,
            $"{east / (double)draws:P1} of the samples east, {north / (double)draws:P1} north: the angle isn't uniform");

        // A full disc (r0 = 0) and a range given backwards follow the same law.
        for (int n = 0; n < draws; n++)
            samples[n] = MobSpawning.RingPoint(ref rng, centre, 0f, 50f);
        CheckAreaLaw(samples, centre, 0f, 50f, "disc 0–50 m");
        for (int n = 0; n < draws; n++)
            samples[n] = MobSpawning.RingPoint(ref rng, centre, 200f, 120f);
        CheckAreaLaw(samples, centre, 120f, 200f, "ring given as 200–120 m");
    }

    [Test("Mob spawns: a mob spawned at the rim despawns only after walking the 10 m margin")]
    private static void MobDespawnMargin()
    {
        var settings = new MobSpawnSettings();
        Check(settings.DespawnRadius - settings.SpawnMaxRadius == 10f, $"despawn margin {settings.DespawnRadius - settings.SpawnMaxRadius} m, the plan says 10 m");
        var centre = new Vector2(5f, 8f);
        Vector2 outward = new Vector2(3f, -4f).Normalized();
        Vector2 rim = centre + outward * settings.SpawnMaxRadius;
        Check(!MobSpawning.ShouldDespawn(rim, centre, settings.DespawnRadius), "a mob at the spawn rim despawns at once");

        // Walk it straight out in 1 cm steps: it stays until it is more than the margin past the rim.
        float walked = 0f;
        while (!MobSpawning.ShouldDespawn(rim + outward * walked, centre, settings.DespawnRadius))
            walked += 0.01f;
        Check(walked > 9.98f && walked < 10.02f, $"despawned after walking {walked:F2} m out from the rim, expected 10 m");

        // The pass keeps a mob at the rim and one just inside the despawn radius, and drops one beyond it.
        var store = new MobStore(3, 1);
        store.Add(rim, 0f);
        store.Add(centre + outward * (settings.DespawnRadius - 0.01f), 0f);
        store.Add(centre - outward * (settings.DespawnRadius + 0.01f), 0f);
        Vector2 kept0 = store.Position[0], kept1 = store.Position[1];
        int respawned = MobSpawning.Respawn(store, new MobSpawnSettings { Count = 3, TeamSizeMax = 1 }, centre);
        Check(respawned == 1, $"{respawned} mobs respawned, expected the one beyond {settings.DespawnRadius} m");
        Check(store.Count == 3 && store.Position[0] == kept0 && store.Position[1] == kept1, "the pass moved a mob within the despawn radius");
        float r = store.Position[2].DistanceTo(centre);
        Check(r >= settings.SpawnMinRadius - 1e-3f && r <= settings.SpawnMaxRadius + 1e-3f, $"respawned at {r:F2} m, outside the spawn ring");

        // A despawn radius set inside the spawn ring counts as the ring's rim: no mob despawns as it spawns.
        var tight = new MobSpawnSettings { Count = 1, DespawnRadius = 150f };
        var one = new MobStore(1, 2);
        one.Add(centre + outward * (settings.SpawnMaxRadius - 0.01f), 0f); // just inside: the rim itself is at the mercy of rounding
        Check(MobSpawning.Respawn(one, tight, centre) == 0, "a mob in the spawn ring despawned with the despawn radius inside the ring");
    }

    [Test("Mob spawns: the first fill of single mobs covers the whole disc, uniformly per area")]
    private static void MobFirstFill()
    {
        var settings = new MobSpawnSettings { Count = 20000, TeamSizeMax = 1 };
        var centre = new Vector2(-90f, 44f);
        MobStore store = FilledMobs(settings, centre, 5);
        Check(store.Count == settings.Count, $"first fill placed {store.Count} mobs, expected {settings.Count}");
        CheckAreaLaw(store.Position.AsSpan(0, store.Count), centre, settings.SpawnNearRadius, settings.SpawnMaxRadius, "first fill 15–200 m");
        int left = 0;
        for (int i = 0; i < store.Count; i++)
        {
            Check(store.Heading[i] > -Mathf.Pi - 1e-6f && store.Heading[i] <= Mathf.Pi, $"mob {i} heads {store.Heading[i]}");
            if (store.Heading[i] > 0f)
                left++;
        }
        Check(Math.Abs(left / (double)store.Count - 0.5) < 0.02, $"{left / (double)store.Count:P1} of the mobs head left: headings aren't uniform");

        // A first fill restarts the store: same seed, same mobs, whatever was in it before.
        MobSpawning.FirstFill(store, new MobSpawnSettings { Count = 10 }, centre, 5);
        MobStore fresh = FilledMobs(new MobSpawnSettings { Count = 10 }, centre, 5);
        Check(store.Count == 10, $"a second first fill left {store.Count} mobs, expected 10");
        for (int i = 0; i < 10; i++)
            Check(MobsMatch(store, i, fresh, i), $"mob {i} of a refilled store differs from a new store's");

        // The count never exceeds the store's capacity.
        var small = new MobStore(4, 5);
        MobSpawning.FirstFill(small, new MobSpawnSettings(), centre, 5);
        Check(small.Count == 4, $"a store of capacity 4 holds {small.Count} mobs after the first fill");
    }

    [Test("Mob spawns: the count stays within a team of constant over many respawns, while walking and after teleports")]
    private static void MobRespawnKeepsCount()
    {
        var settings = new MobSpawnSettings();
        var brain = new MobBrainSettings { WalkSpeed = 6f }; // fast walkers leave the radius sooner
        var centre = Vector2.Zero;
        MobStore store = FilledMobs(settings, centre, 9);
        int respawns = 0;
        for (int step = 0; step < 3000; step++)
        {
            MobStep(store, brain, 1f / 30f);
            centre += new Vector2(0.5f, 0.2f); // the player runs at 15 m/s (scene XZ per step)
            if (step % 1000 == 999)
                centre += new Vector2(5000f, -3000f); // a far teleport: everyone respawns
            int removed = MobSpawning.Respawn(store, settings, centre);
            respawns += removed;
            // Respawns wait until the next team fits: up to one team (less one mob) short.
            Check(store.Count <= settings.Count && store.Count > settings.Count - settings.TeamSizeMax,
                $"step {step}: {store.Count} mobs, expected {settings.Count - settings.TeamSizeMax + 1}–{settings.Count}");
            for (int i = 0; i < store.Count; i++)
                Check(!MobSpawning.ShouldDespawn(store.Position[i], centre, settings.DespawnRadius), $"step {step}: mob {i} is beyond the despawn radius after the pass");
        }
        Check(respawns > 3 * settings.Count, $"only {respawns} respawns in 3000 steps with 3 teleports");
    }

    [Test("Mob spawns: the same seed spawns the same mobs, another seed others")]
    private static void MobSpawnsAreDeterministic()
    {
        var settings = new MobSpawnSettings();
        var brain = new MobBrainSettings { WalkSpeed = 6f };
        MobStore a = FilledMobs(settings, Vector2.Zero, 7), b = FilledMobs(settings, Vector2.Zero, 7), c = FilledMobs(settings, Vector2.Zero, 8);
        var centre = Vector2.Zero;
        int respawns = 0;
        for (int step = 0; step < 600; step++)
        {
            centre += new Vector2(0.4f, -0.3f);
            foreach (MobStore store in new[] { a, b, c })
                MobStep(store, brain, 1f / 30f);
            respawns += MobSpawning.Respawn(a, settings, centre);
            MobSpawning.Respawn(b, settings, centre);
            MobSpawning.Respawn(c, settings, centre);
        }
        Check(respawns > 0, "no mob respawned: the test doesn't cover respawns");
        Check(a.Count == b.Count, $"{a.Count} and {b.Count} mobs with the same seed");
        for (int i = 0; i < a.Count; i++)
            Check(MobsMatch(a, i, b, i), $"mob {i} differs between two runs with the same seed");
        Check(a.SpawnRng == b.SpawnRng, "the spawn streams differ between two runs with the same seed");
        int differ = 0;
        for (int i = 0; i < a.Count; i++)
            if (a.Position[i].DistanceTo(c.Position[i]) > 0.1f)
                differ++;
        Check(differ == a.Count, $"only {differ} of {a.Count} mobs stand elsewhere with another seed");
    }

    [Test("Mob spawns: a count or seed change refills a store sized to the count")]
    private static void MobRefillFollowsCountAndSeed()
    {
        var settings = new MobSpawnSettings { Count = 20 };
        var centre = new Vector2(-40f, 90f);
        MobStore first = MobSpawning.Refill(null, settings, centre, 5);
        Check(first.Capacity == 20 && first.Count == 20, $"first refill: {first.Count} mobs in a store of {first.Capacity}, expected 20 in 20");
        Check(MobSpawning.Refill(first, settings, centre, 5) == first, "an unchanged count must keep the store");

        // Raised past the capacity: a new store, not capped at the old size, and the
        // same mobs as a fresh fill (the result doesn't depend on the old store).
        settings.Count = 75;
        MobStore raised = MobSpawning.Refill(first, settings, centre, 5);
        Check(raised != first && raised.Capacity == 75 && raised.Count == 75, $"raised count: {raised.Count} mobs in a store of {raised.Capacity}, expected 75 in 75");
        MobStore fresh = FilledMobs(settings, centre, 5);
        for (int i = 0; i < raised.Count; i++)
            Check(MobsMatch(raised, i, fresh, i), $"mob {i} after raising the count differs from a fresh fill");

        // Lowered: the store shrinks too, so the buffers sized to it do.
        settings.Count = 10;
        MobStore lowered = MobSpawning.Refill(raised, settings, centre, 5);
        Check(lowered.Capacity == 10 && lowered.Count == 10, $"lowered count: {lowered.Count} mobs in a store of {lowered.Capacity}, expected 10 in 10");

        // Another seed keeps the store and places the mobs elsewhere; the old seed brings them back.
        Vector2 before = lowered.Position[0];
        Check(MobSpawning.Refill(lowered, settings, centre, 6) == lowered && lowered.Seed == 6, "a seed change must keep the store and take the seed");
        Check(lowered.Position[0].DistanceTo(before) > 0.1f, "another seed left the first mob where it was");
        MobSpawning.Refill(lowered, settings, centre, 5);
        Check(lowered.Position[0] == before, "going back to the seed must bring the same mobs back");

        settings.Count = -3;
        MobStore none = MobSpawning.Refill(lowered, settings, centre, 5);
        Check(none.Capacity == 0 && none.Count == 0, $"a negative count: {none.Count} mobs in a store of {none.Capacity}, expected none");
    }

    [Test("Mob spawns: the despawn and respawn pass allocates nothing")]
    private static void MobRespawnAllocatesNothing()
    {
        var settings = new MobSpawnSettings();
        MobStore store = FilledMobs(settings, Vector2.Zero, 17);
        var centre = Vector2.Zero;
        for (int step = 0; step < 10; step++)
            MobSpawning.Respawn(store, settings, centre += new Vector2(30f, 0f));
        long before = GC.GetAllocatedBytesForCurrentThread();
        int respawns = 0;
        for (int step = 0; step < 100; step++)
        {
            respawns += MobSpawning.Respawn(store, settings, centre += new Vector2(30f, 0f));
            if (step == 50)
                MobSpawning.FirstFill(store, settings, centre, 18);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(respawns > 0, "no mob respawned: the test doesn't cover respawns");
        Check(allocated == 0, $"100 passes and a first fill allocated {allocated} bytes");
    }

    [Test("Mob teams: sizes 1–10 as likely, one kind each, close round their centre and in the ring")]
    private static void MobTeams()
    {
        // Each size as likely; one size draws no number.
        uint rng = 77;
        var sizes = new int[11];
        for (int n = 0; n < 10000; n++)
        {
            int size = MobSpawning.DrawTeamSize(ref rng, 1, 10);
            Check(size is >= 1 and <= 10, $"team size {size} outside 1–10");
            sizes[Math.Clamp(size, 0, 10)]++;
        }
        for (int size = 1; size <= 10; size++)
            Check(Math.Abs(sizes[size] - 1000) < 120, $"{sizes[size]} teams of {size} in 10000, expected about 1000");
        uint before = rng;
        Check(MobSpawning.DrawTeamSize(ref rng, 4, 4) == 4 && rng == before, "a single size drew a number");

        // Teams of five: the first fill adds a team's members one after another.
        var fives = new MobSpawnSettings { Count = 2000, TeamSizeMin = 5, TeamSizeMax = 5, KindWeights = MobSpawnSettings.PlanWeights };
        var centre = new Vector2(30f, -20f);
        MobStore store = FilledMobs(fives, centre, 51);
        Check(store.Count == fives.Count, $"first fill placed {store.Count} teams' mobs, expected {fives.Count}");
        float reach = fives.TeamSpacing * Mathf.Sqrt(5f);
        int mixedKinds = 0;
        for (int t = 0; t + 5 <= store.Count; t += 5)
        {
            Vector2 middle = Vector2.Zero;
            for (int m = 0; m < 5; m++)
                middle += store.Position[t + m] / 5f;
            for (int m = 0; m < 5; m++)
            {
                Check(store.Position[t + m].DistanceTo(middle) < 2f * reach, $"team {t / 5}: member {m} is {store.Position[t + m].DistanceTo(middle):F1} m from the team, expected within {2f * reach:F1}");
                float r = store.Position[t + m].DistanceTo(centre);
                Check(r >= fives.SpawnNearRadius - 1e-3f && r <= fives.SpawnMaxRadius + 1e-3f, $"team {t / 5}: member {m} at {r:F1} m, outside the disc");
                if (store.Kind[t + m] != store.Kind[t])
                    mixedKinds++;
            }
        }
        Check(mixedKinds == 0, $"{mixedKinds} mobs of another kind than their team's");

        // The default teams of 1–10: mobs stand close to others, far closer than spread one by one.
        var teams = new MobSpawnSettings();
        Check(teams.TeamSizeMin == 1 && teams.TeamSizeMax == 10, $"default teams of {teams.TeamSizeMin}–{teams.TeamSizeMax}, expected 1–10");
        float clustered = MedianNearest(FilledMobs(teams, centre, 52));
        float spread = MedianNearest(FilledMobs(new MobSpawnSettings { TeamSizeMax = 1 }, centre, 52));
        Check(clustered < 3f && spread > 4f * clustered, $"median distance to the nearest mob {clustered:F1} m in teams, {spread:F1} m one by one");

        // A respawn waits until the next team fits: a teleport respawns all but less than one team, in the ring.
        int respawned = MobSpawning.Respawn(store = FilledMobs(teams, centre, 53), teams, centre + new Vector2(5000f, 0f));
        Check(store.Count <= teams.Count && store.Count > teams.Count - teams.TeamSizeMax && respawned == store.Count,
            $"after a teleport {store.Count} of {teams.Count} mobs ({respawned} respawned), expected more than {teams.Count - teams.TeamSizeMax}");
        for (int i = 0; i < store.Count; i++)
        {
            float r = store.Position[i].DistanceTo(centre + new Vector2(5000f, 0f));
            Check(r >= teams.SpawnMinRadius - 1e-3f && r <= teams.SpawnMaxRadius + 1e-3f, $"respawn {i} at {r:F1} m, outside the ring");
        }
    }

    /// <summary>The median of each mob's distance (m) to its nearest other mob.</summary>
    private static float MedianNearest(MobStore store)
    {
        var nearest = new float[store.Count];
        for (int i = 0; i < store.Count; i++)
        {
            float best = float.PositiveInfinity;
            for (int j = 0; j < store.Count; j++)
                if (j != i)
                    best = Mathf.Min(best, store.Position[i].DistanceTo(store.Position[j]));
            nearest[i] = best;
        }
        Array.Sort(nearest);
        return nearest[nearest.Length / 2];
    }
}
