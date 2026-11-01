using System;
using Godot;

namespace Meadow;

/// <summary>
/// Tunables of the mob spawner (<see cref="MobSpawning"/>), radii in metres
/// around the player. Out-of-range values are tolerated: a negative count or
/// radius counts as 0, radii given in the wrong order are sorted (near ≤ min
/// ≤ max), and a despawn radius inside the spawn ring counts as its rim.
/// </summary>
public sealed class MobSpawnSettings
{
    /// <summary>How many mobs there are; the store must hold that many, more are not placed.</summary>
    public int Count { get; set; } = 50;
    /// <summary>The first fill covers the disc from here to <see cref="SpawnMaxRadius"/>, so the start isn't empty.</summary>
    public float SpawnNearRadius { get; set; } = 15f;
    /// <summary>Respawns appear in the ring <see cref="SpawnMinRadius"/> … <see cref="SpawnMaxRadius"/>, out of sight of the player.</summary>
    public float SpawnMinRadius { get; set; } = 120f;
    public float SpawnMaxRadius { get; set; } = 200f;
    /// <summary>
    /// A mob farther than this despawns. The margin above <see cref="SpawnMaxRadius"/>
    /// (10 m) keeps a mob just spawned at the rim from despawning at once.
    /// </summary>
    public float DespawnRadius { get; set; } = 210f;
}

/// <summary>
/// Where the mobs appear and when they go (docs/mobs.md, *Spawner*): the
/// first fill spreads <see cref="MobSpawnSettings.Count"/> mobs over the disc
/// around the player, and each frame <see cref="Respawn"/> removes those that
/// walked (or were left) beyond the despawn radius and adds as many again in
/// the ring, so the count stays constant. Every spot is uniform per area,
/// r = sqrt(lerp(r0², r1², u)), and every new mob faces a uniform heading.
///
/// Plain static functions over a <see cref="MobStore"/>, drawing from its
/// spawner stream (<see cref="MobStore.SpawnRng"/>): no allocation, and the
/// same seed and the same player path give the same mobs.
/// </summary>
public static class MobSpawning
{
    /// <summary>
    /// A uniform point (per area) of the ring <paramref name="r0"/> … <paramref name="r1"/>
    /// around <paramref name="centre"/> (scene XZ); r0 = 0 gives the full disc.
    /// Radii given backwards are read the right way round. Consumes two random numbers.
    /// </summary>
    public static Vector2 RingPoint(ref uint rng, Vector2 centre, float r0, float r1)
    {
        float inner = Mathf.Max(0f, Mathf.Min(r0, r1)), outer = Mathf.Max(0f, Mathf.Max(r0, r1));
        float r = Mathf.Sqrt(Mathf.Lerp(inner * inner, outer * outer, MobRandom.Next01(ref rng)));
        float angle = Mathf.Tau * MobRandom.Next01(ref rng);
        return centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
    }

    /// <summary>Whether a mob at <paramref name="position"/> is more than <paramref name="radius"/> from <paramref name="centre"/>.</summary>
    public static bool ShouldDespawn(Vector2 position, Vector2 centre, float radius) =>
        position.DistanceSquaredTo(centre) > radius * radius;

    /// <summary>
    /// Restarts <paramref name="store"/> from <paramref name="seed"/> (<see cref="MobStore.Clear"/>)
    /// and fills it with the settings' count (at most its capacity), uniformly
    /// per area over the disc <see cref="MobSpawnSettings.SpawnNearRadius"/> …
    /// <see cref="MobSpawnSettings.SpawnMaxRadius"/> around <paramref name="centre"/>.
    /// For the start, and for a count or seed change.
    /// </summary>
    public static void FirstFill(MobStore store, MobSpawnSettings settings, Vector2 centre, int seed)
    {
        store.Clear(seed);
        Radii(settings, out float near, out _, out float max, out _);
        Fill(store, settings, centre, near, max);
    }

    /// <summary>
    /// <see cref="FirstFill"/> for a count or seed change (or a teleport): a
    /// <paramref name="store"/> that is null or whose capacity isn't the
    /// settings' count (negative: 0) is replaced by a new one holding exactly
    /// that many, so a raised count isn't capped and a lowered one doesn't keep
    /// the old size (the caller sizes its per-instance buffers to the capacity).
    /// Returns the store filled, the same one when it was the right size.
    /// </summary>
    public static MobStore Refill(MobStore? store, MobSpawnSettings settings, Vector2 centre, int seed)
    {
        int count = Math.Max(0, settings.Count);
        if (store == null || store.Capacity != count)
            store = new MobStore(count, seed);
        FirstFill(store, settings, centre, seed);
        return store;
    }

    /// <summary>
    /// The per-frame pass: removes every mob more than the despawn radius from
    /// <paramref name="centre"/> (the player, scene XZ) and adds new ones in the
    /// ring <see cref="MobSpawnSettings.SpawnMinRadius"/> … <see cref="MobSpawnSettings.SpawnMaxRadius"/>
    /// until the store holds the settings' count again (at most its capacity;
    /// a store holding more keeps them). Returns how many mobs it added.
    /// Removal moves the last mob into the freed slot (<see cref="MobStore.RemoveAt"/>),
    /// so mobs' indices change: anything kept per index outside the store is stale afterwards.
    /// </summary>
    public static int Respawn(MobStore store, MobSpawnSettings settings, Vector2 centre)
    {
        Radii(settings, out _, out float min, out float max, out float despawn);
        // Backwards: the mob RemoveAt moves into slot i comes from above i, so it has been checked.
        for (int i = store.Count - 1; i >= 0; i--)
            if (ShouldDespawn(store.Position[i], centre, despawn))
                store.RemoveAt(i);
        int before = store.Count;
        Fill(store, settings, centre, min, max);
        return store.Count - before;
    }

    /// <summary>Adds mobs in the ring <paramref name="r0"/> … <paramref name="r1"/> until the store holds the settings' count.</summary>
    private static void Fill(MobStore store, MobSpawnSettings settings, Vector2 centre, float r0, float r1)
    {
        int target = Math.Min(Math.Max(0, settings.Count), store.Capacity);
        while (store.Count < target)
        {
            Vector2 position = RingPoint(ref store.SpawnRng, centre, r0, r1);
            store.Add(position, MobRandom.Range(ref store.SpawnRng, -Mathf.Pi, Mathf.Pi));
        }
    }

    /// <summary>The settings' radii, tolerating bad values: none negative, near ≤ min ≤ max ≤ despawn.</summary>
    private static void Radii(MobSpawnSettings settings, out float near, out float min, out float max, out float despawn)
    {
        max = Mathf.Max(0f, Mathf.Max(settings.SpawnMinRadius, settings.SpawnMaxRadius));
        min = Mathf.Max(0f, Mathf.Min(settings.SpawnMinRadius, settings.SpawnMaxRadius));
        near = Mathf.Clamp(settings.SpawnNearRadius, 0f, min);
        despawn = Mathf.Max(settings.DespawnRadius, max);
    }
}
