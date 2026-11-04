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
    /// <summary>The first fill covers the disc from here to <see cref="SpawnMaxRadius"/> (or <see cref="FirstFillMaxRadius"/>), so the start isn't empty.</summary>
    public float SpawnNearRadius { get; set; } = 15f;
    /// <summary>Respawns appear in the ring <see cref="SpawnMinRadius"/> … <see cref="SpawnMaxRadius"/>, out of sight of the player.</summary>
    public float SpawnMinRadius { get; set; } = 120f;
    public float SpawnMaxRadius { get; set; } = 200f;
    /// <summary>
    /// A mob farther than this despawns. The margin above <see cref="SpawnMaxRadius"/>
    /// (10 m) keeps a mob just spawned at the rim from despawning at once.
    /// </summary>
    public float DespawnRadius { get; set; } = 210f;
    /// <summary>
    /// The first fill reaches out to this (m), at most <see cref="SpawnMaxRadius"/>
    /// (the default, infinity, means that rim). <c>--mob-near</c> sets 30 m, so
    /// the mobs stand close for a screenshot or a look in game.
    /// </summary>
    public float FirstFillMaxRadius { get; set; } = float.PositiveInfinity;
    /// <summary>
    /// The spawn mix: relative odds of each kind, indexed by <see cref="MobKind"/>
    /// (<see cref="MobKinds.Count"/> entries, missing ones count as 0). They need
    /// not sum to 1; all zero spawns skeletons. Every new mob draws its kind
    /// from them, so the mix stays the same as mobs come and go. Skeletons
    /// only for now (2026-11-02); <see cref="PlanWeights"/> is the plan's mix.
    /// </summary>
    public float[] KindWeights { get; set; } = [1f, 0f, 0f, 0f];
    /// <summary>The spawn mix of docs/spooky-mobs.md, every kind: a new copy on each read.</summary>
    public static float[] PlanWeights => [0.35f, 0.3f, 0.2f, 0.15f];
    /// <summary>
    /// When set, every new mob is this kind, whatever <see cref="KindWeights"/>
    /// say (<c>--mob-kind=NAME</c>). Kept apart from the weights, so a tuned or
    /// saved mix doesn't undo the flag.
    /// </summary>
    public MobKind? OnlyKind { get; set; }
    /// <summary>
    /// Mobs spawn in teams of <see cref="TeamSizeMin"/> … <see cref="TeamSizeMax"/> (each size as
    /// likely), one kind each, spread over a disc of <see cref="TeamSpacing"/> · √size m round the
    /// team's centre (1.5 m: ten within 4.7 m). Respawns wait until the next team fits, so the count
    /// can sit up to one team short of <see cref="Count"/>. 1 … 1 spreads single mobs, as before teams.
    /// </summary>
    public int TeamSizeMin { get; set; } = 1;
    /// <summary>
    /// The field the mobs live in (<see cref="Goals.Field"/>), or null: the disc around the player as before.
    /// In the field: exactly <see cref="FieldCounts"/> mobs of each kind (indexed by <see cref="MobKind"/>), in
    /// teams of <see cref="FieldTeamMin"/> … <see cref="FieldTeamMax"/> around Poisson-disk centres at least
    /// <see cref="FieldTeamSpacing"/> m apart (<see cref="PlayingField.Scatter"/>), <see cref="FieldMargin"/>
    /// m inside its edges; nobody despawns for distance, and a mob whose time is up (squashed) is replaced
    /// by one of its kind somewhere in the field, at least <see cref="FieldRespawnAway"/> m from the player.
    /// Of each kind that keeps a goal (<see cref="MobGoalie.Keepers"/>), one of its count is that goal's goalie,
    /// placed and replaced at the goal (<see cref="MobGoalie"/>): a soccer team, ten field players and a goalie.
    /// </summary>
    public PlayingField? Field { get; set; }
    public int[] FieldCounts { get; set; } = [11, 11, 0, 0];
    public int FieldTeamMin { get; set; } = 1;
    public int FieldTeamMax { get; set; } = 4;
    public float FieldTeamSpacing { get; set; } = 10f;
    public float FieldMargin { get; set; } = 3f;
    public float FieldRespawnAway { get; set; } = 15f;
    /// <summary>How many mobs the field holds: the sum of <see cref="FieldCounts"/>.</summary>
    public int FieldTotal
    {
        get
        {
            int total = 0;
            foreach (int count in FieldCounts)
                total += Math.Max(0, count);
            return total;
        }
    }
    public int TeamSizeMax { get; set; } = 10;
    public float TeamSpacing { get; set; } = 1.5f;
}

/// <summary>
/// Where the mobs appear and when they go (docs/mobs.md, *Spawner*): the
/// first fill spreads <see cref="MobSpawnSettings.Count"/> mobs over the disc
/// around the player, and each frame <see cref="Respawn"/> removes those that
/// walked (or were left) beyond the despawn radius and adds as many again in
/// the ring, so the count stays constant. Every spot is uniform per area,
/// r = sqrt(lerp(r0², r1², u)), and every new mob faces a uniform heading and
/// draws its kind from the spawn mix (<see cref="MobSpawnSettings.KindWeights"/>).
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

    /// <summary>
    /// The debug flags among the user <paramref name="args"/>: <c>--mob-kind=NAME</c>
    /// spawns only that kind (<see cref="MobSpawnSettings.OnlyKind"/>; an unknown
    /// name is reported and ignored), <c>--mob-near</c> puts the first fill within
    /// 5–30 m. Respawns still come in the ring.
    /// </summary>
    public static void ApplyFlags(MobSpawnSettings settings, string[] args)
    {
        if (CommandLine.Value(args, "--mob-kind") is { } name)
        {
            if (MobKinds.TryParse(name, out MobKind kind))
                settings.OnlyKind = kind;
            else
                GD.PushError($"--mob-kind={name}: not a mob kind (skeleton, zombie, mummy or tree)");
        }
        if (CommandLine.Has(args, "--mob-near"))
        {
            settings.SpawnNearRadius = NearFillFrom;
            settings.FirstFillMaxRadius = NearFillTo;
        }
    }

    /// <summary>The first fill's disc with <c>--mob-near</c> (m).</summary>
    public const float NearFillFrom = 5f, NearFillTo = 30f;

    /// <summary>
    /// A kind from the settings' mix (<see cref="MobSpawnSettings.KindWeights"/>,
    /// or <see cref="MobSpawnSettings.OnlyKind"/>), consuming one random number
    /// either way, so the flag doesn't shift the stream it draws from.
    /// </summary>
    public static MobKind PickKind(ref uint rng, MobSpawnSettings settings)
    {
        float pick = MobRandom.Next01(ref rng);
        if (settings.OnlyKind is { } only)
            return only;
        float[] weights = settings.KindWeights;
        int kinds = Math.Min(weights.Length, MobKinds.Count);
        float total = 0f;
        for (int k = 0; k < kinds; k++)
            total += Mathf.Max(0f, weights[k]);
        if (total <= 0f)
            return MobKind.Skeleton;
        pick *= total;
        // The last kind with a weight takes a pick rounded up to the total.
        int chosen = 0;
        for (int k = 0; k < kinds; k++)
        {
            float weight = Mathf.Max(0f, weights[k]);
            if (weight <= 0f)
                continue;
            chosen = k;
            if (pick < weight)
                break;
            pick -= weight;
        }
        return (MobKind)chosen;
    }

    /// <summary>Whether a mob at <paramref name="position"/> is more than <paramref name="radius"/> from <paramref name="centre"/>.</summary>
    public static bool ShouldDespawn(Vector2 position, Vector2 centre, float radius) =>
        position.DistanceSquaredTo(centre) > radius * radius;

    /// <summary>
    /// Restarts <paramref name="store"/> from <paramref name="seed"/> (<see cref="MobStore.Clear"/>)
    /// and fills it with the settings' count (at most its capacity), in teams
    /// (<see cref="MobSpawnSettings.TeamSizeMax"/>; the last one cut to fit) spread uniformly
    /// per area over the disc <see cref="MobSpawnSettings.SpawnNearRadius"/> …
    /// <see cref="MobSpawnSettings.SpawnMaxRadius"/> (or <see cref="MobSpawnSettings.FirstFillMaxRadius"/>) around <paramref name="centre"/>.
    /// For the start, and for a count or seed change.
    /// </summary>
    public static void FirstFill(MobStore store, MobSpawnSettings settings, Vector2 centre, int seed)
    {
        store.Clear(seed);
        Radii(settings, out float near, out _, out float max, out _);
        Fill(store, settings, centre, near, Mathf.Clamp(settings.FirstFillMaxRadius, near, max), whole: true);
    }

    /// <summary>
    /// <see cref="FirstFill"/> for a count or seed change (or a teleport): a
    /// <paramref name="store"/> that is null or whose capacity isn't the
    /// settings' count (negative: 0) is replaced by a new one holding exactly
    /// that many, so a raised count isn't capped and a lowered one doesn't keep
    /// the old size (the caller sizes its per-instance buffers to the capacity).
    /// Returns the store filled, the same one when it was the right size.
    /// </summary>
    public static MobStore Refill(MobStore? store, MobSpawnSettings settings, Vector2 centre, int seed, Vector2 worldOffset = default)
    {
        int count = settings.Field != null ? settings.FieldTotal : Math.Max(0, settings.Count);
        if (store == null || store.Capacity != count)
            store = new MobStore(count, seed);
        if (settings.Field != null)
            FillField(store, settings, settings.Field, seed, worldOffset);
        else
            FirstFill(store, settings, centre, seed);
        return store;
    }

    /// <summary>
    /// Restarts <paramref name="store"/> from <paramref name="seed"/> and fills <paramref name="field"/> with the
    /// settings' <see cref="MobSpawnSettings.FieldCounts"/>, in teams (sizes drawn per kind, the last cut to
    /// fit) around Poisson-disk centres. Positions are scene XZ: the field's world XZ less
    /// <paramref name="worldOffset"/> (<see cref="WorldOrigin.Offset"/>).
    /// </summary>
    public static void FillField(MobStore store, MobSpawnSettings settings, PlayingField field, int seed, Vector2 worldOffset)
    {
        store.Clear(seed);
        Span<int> players = stackalloc int[MobKinds.Count];
        for (int k = 0; k < MobKinds.Count && k < settings.FieldCounts.Length; k++)
            players[k] = Math.Max(0, settings.FieldCounts[k]);
        for (int goal = 0; goal < MobGoalie.Keepers.Length; goal++)
        {
            int keeper = (int)MobGoalie.Keepers[goal];
            if (players[keeper] > 0 && store.Count < store.Capacity)
            {
                players[keeper]--;
                AddGoalie(store, field, goal, worldOffset);
            }
        }
        int smallest = Math.Max(1, Math.Min(settings.FieldTeamMin, settings.FieldTeamMax));
        int largest = Math.Max(smallest, Math.Max(settings.FieldTeamMin, settings.FieldTeamMax));
        // The teams first (kind, size), then their centres, as many as there are.
        Span<int> teamKind = stackalloc int[MaxFieldTeams], teamSize = stackalloc int[MaxFieldTeams];
        int teams = 0;
        for (int k = 0; k < MobKinds.Count && k < settings.FieldCounts.Length; k++)
        {
            for (int left = players[k]; left > 0 && teams < MaxFieldTeams;)
            {
                int size = Math.Min(left, DrawTeamSize(ref store.SpawnRng, smallest, largest));
                teamKind[teams] = k;
                teamSize[teams++] = size;
                left -= size;
            }
        }
        Span<Vector2> centres = stackalloc Vector2[teams];
        field.Scatter(ref store.SpawnRng, centres, settings.FieldTeamSpacing, settings.FieldMargin);
        for (int t = 0; t < teams; t++)
        {
            float spread = teamSize[t] > 1 ? Mathf.Max(0f, settings.TeamSpacing) * Mathf.Sqrt(teamSize[t]) : 0f;
            for (int m = 0; m < teamSize[t] && store.Count < store.Capacity; m++)
            {
                Vector2 at = centres[t];
                if (spread > 0f)
                {
                    Vector2 near = RingPoint(ref store.SpawnRng, centres[t], 0f, spread);
                    if (field.Contains(near))
                        at = near;
                }
                int i = store.Add(at - worldOffset, MobRandom.Range(ref store.SpawnRng, -Mathf.Pi, Mathf.Pi), (MobKind)teamKind[t]);
                store.Kind[i] = (MobKind)teamKind[t];
            }
        }
    }

    // Goal `goal`'s goalie, of the kind that keeps it, at home facing the field.
    private static void AddGoalie(MobStore store, PlayingField field, int goal, Vector2 worldOffset)
    {
        Vector2 home = MobGoalie.Home(field, goal);
        float facing = MobBrain.HeadingTo(MobGoalie.GoalOf(field, goal).Inward, 0f);
        int i = store.Add(home - worldOffset, facing, MobGoalie.Keepers[goal]);
        MobGoalie.Appoint(store, i, goal);
    }

    /// <summary>The most teams a field fill makes (every mob alone at the most).</summary>
    public const int MaxFieldTeams = 256;

    /// <summary>
    /// The field's per-frame pass (<see cref="Respawn"/> with a field): removes the mobs whose time is up and
    /// adds one of each missing kind's somewhere in the field, at least
    /// <see cref="MobSpawnSettings.FieldRespawnAway"/> from the player (<paramref name="player"/>, scene XZ; a
    /// few tries, then anywhere). Nobody goes for distance. Returns how many it added.
    /// </summary>
    public static int RespawnField(MobStore store, MobSpawnSettings settings, PlayingField field, Vector2 player, Vector2 worldOffset)
    {
        for (int i = store.Count - 1; i >= 0; i--)
            if (MobBrain.Gone(store, i))
                store.RemoveAt(i);
        int before = store.Count;
        Span<int> have = stackalloc int[MobKinds.Count];
        Span<bool> kept = stackalloc bool[MobGoalie.Keepers.Length];
        for (int i = 0; i < store.Count; i++)
        {
            have[(int)store.Kind[i]]++;
            if ((uint)store.Goal[i] < (uint)kept.Length)
                kept[store.Goal[i]] = true;
        }
        // A goalie gone comes back at its goal first.
        for (int goal = 0; goal < kept.Length; goal++)
        {
            int keeper = (int)MobGoalie.Keepers[goal];
            if (!kept[goal] && keeper < settings.FieldCounts.Length && have[keeper] < settings.FieldCounts[keeper] && store.Count < store.Capacity)
            {
                AddGoalie(store, field, goal, worldOffset);
                have[keeper]++;
            }
        }
        float away = settings.FieldRespawnAway;
        for (int k = 0; k < MobKinds.Count && k < settings.FieldCounts.Length; k++)
        {
            for (; have[k] < settings.FieldCounts[k] && store.Count < store.Capacity; have[k]++)
            {
                Vector2 at = field.RandomPoint(ref store.SpawnRng, settings.FieldMargin) - worldOffset;
                for (int tries = 0; tries < 8 && at.DistanceSquaredTo(player) < away * away; tries++)
                    at = field.RandomPoint(ref store.SpawnRng, settings.FieldMargin) - worldOffset;
                store.Add(at, MobRandom.Range(ref store.SpawnRng, -Mathf.Pi, Mathf.Pi), (MobKind)k);
            }
        }
        return store.Count - before;
    }

    /// <summary>
    /// The per-frame pass: removes every mob more than the despawn radius from
    /// <paramref name="centre"/> (the player, scene XZ) or whose time is up (<see cref="MobBrain.Gone"/>:
    /// squashed by the player 2 s ago) and adds new ones in the
    /// ring <see cref="MobSpawnSettings.SpawnMinRadius"/> … <see cref="MobSpawnSettings.SpawnMaxRadius"/>,
    /// a team at a time, while the next team fits under the settings' count (at most its capacity;
    /// a store holding more keeps them). Returns how many mobs it added.
    /// Removal moves the last mob into the freed slot (<see cref="MobStore.RemoveAt"/>),
    /// so mobs' indices change: anything kept per index outside the store is stale afterwards.
    /// </summary>
    public static int Respawn(MobStore store, MobSpawnSettings settings, Vector2 centre, Vector2 worldOffset = default)
    {
        if (settings.Field != null)
            return RespawnField(store, settings, settings.Field, centre, worldOffset);
        Radii(settings, out _, out float min, out float max, out float despawn);
        // Backwards: the mob RemoveAt moves into slot i comes from above i, so it has been checked.
        for (int i = store.Count - 1; i >= 0; i--)
            if (ShouldDespawn(store.Position[i], centre, despawn) || MobBrain.Gone(store, i))
                store.RemoveAt(i);
        int before = store.Count;
        Fill(store, settings, centre, min, max, whole: false);
        return store.Count - before;
    }

    /// <summary>
    /// Adds teams (<see cref="SpawnTeam"/>) in the ring <paramref name="r0"/> … <paramref name="r1"/>
    /// toward the settings' count: until it is reached (<paramref name="whole"/>: the last team is cut
    /// to fit) or the next team (<see cref="MobStore.NextTeam"/>, drawn once and kept until it spawns)
    /// no longer fits.
    /// </summary>
    private static void Fill(MobStore store, MobSpawnSettings settings, Vector2 centre, float r0, float r1, bool whole)
    {
        int target = Math.Min(Math.Max(0, settings.Count), store.Capacity);
        TeamSizes(settings, out int smallest, out int largest);
        while (store.Count < target)
        {
            if (store.NextTeam <= 0)
                store.NextTeam = DrawTeamSize(ref store.SpawnRng, smallest, largest);
            // A team larger than the whole count (or than the sizes since tuned) is that large.
            int size = Math.Min(Math.Min(store.NextTeam, largest), target);
            int room = target - store.Count;
            if (size > room)
            {
                if (!whole)
                    break;
                size = room;
            }
            store.NextTeam = 0;
            SpawnTeam(store, settings, centre, r0, r1, size);
        }
    }

    /// <summary>
    /// Adds <paramref name="size"/> mobs of one kind round a centre in the ring <paramref name="r0"/> …
    /// <paramref name="r1"/>, uniformly over a disc of <see cref="MobSpawnSettings.TeamSpacing"/> · √size m
    /// and kept in the ring. A team of one stands at its centre: the stream runs as before teams.
    /// </summary>
    private static void SpawnTeam(MobStore store, MobSpawnSettings settings, Vector2 centre, float r0, float r1, int size)
    {
        float spread = size > 1 ? Mathf.Max(0f, settings.TeamSpacing) * Mathf.Sqrt(size) : 0f;
        // The centre that far inside the ring where it is wide enough, so the team isn't flattened on its edge.
        float c0 = r0 + spread, c1 = r1 - spread;
        if (c0 > c1)
            c0 = c1 = 0.5f * (r0 + r1);
        Vector2 team = RingPoint(ref store.SpawnRng, centre, c0, c1);
        MobKind kind = MobKind.Skeleton;
        for (int m = 0; m < size; m++)
        {
            Vector2 position = team;
            if (spread > 0f)
            {
                position += RingPoint(ref store.SpawnRng, Vector2.Zero, 0f, spread);
                Vector2 away = position - centre;
                float distance = away.Length();
                if (distance > 0f)
                    position = centre + away * (Mathf.Clamp(distance, r0, r1) / distance);
            }
            int i = store.Add(position, MobRandom.Range(ref store.SpawnRng, -Mathf.Pi, Mathf.Pi));
            // From the mob's own stream: where mobs appear doesn't depend on the mix. Every member
            // draws, so its stream runs the same whatever the team; the first one's kind is the team's.
            MobKind drawn = PickKind(ref store.Rng[i], settings);
            if (m == 0)
                kind = drawn;
            store.Kind[i] = kind;
        }
    }

    /// <summary>A team's size, <paramref name="smallest"/> … <paramref name="largest"/>; one size draws nothing.</summary>
    public static int DrawTeamSize(ref uint rng, int smallest, int largest) =>
        smallest >= largest ? smallest
            : smallest + Math.Min(largest - smallest, (int)(MobRandom.Next01(ref rng) * (largest - smallest + 1)));

    /// <summary>The settings' team sizes, tolerating bad values: at least 1, smallest ≤ largest.</summary>
    private static void TeamSizes(MobSpawnSettings settings, out int smallest, out int largest)
    {
        smallest = Math.Max(1, Math.Min(settings.TeamSizeMin, settings.TeamSizeMax));
        largest = Math.Max(smallest, Math.Max(settings.TeamSizeMin, settings.TeamSizeMax));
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
