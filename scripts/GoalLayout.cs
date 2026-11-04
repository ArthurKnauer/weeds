using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// A goal (<see cref="Goals"/>): the middle of its line on the ground (world XZ, m) and which way it
/// faces (a mob heading, <see cref="MobBrain.Forward"/>: the line runs across it).
/// </summary>
public readonly record struct Goal(Vector2 Centre, float Yaw);

/// <summary>
/// Where the goals stand and when a ball scores (<see cref="Goals"/>). The goals are Poisson-disk
/// samples, by dart throwing: every cell of <see cref="CellSize"/> holds a candidate somewhere inside it
/// with a random rank, the candidates are thrown in the order of their ranks, and each one stands as a
/// goal unless a goal thrown before it already stands within <see cref="MinSpacing"/>. So the goals are
/// random but evenly spread, never closer than <see cref="MinSpacing"/>, the gaps filled (about one per
/// 20 000 m²). Whether a candidate stands depends only on the ranks around it, so it is worked out locally
/// (<see cref="InCell"/>, remembering answers in a cache) and is the same wherever the player comes from.
/// Each goal is two posts <see cref="Width"/> apart and a crossbar <see cref="Height"/> up, cylinders
/// <see cref="PostRadius"/> thick, turned any way. Plain static functions.
/// </summary>
public static class GoalLayout
{
    /// <summary>The goal's mouth (m): the posts' inner sides this far apart, the crossbar's underside this high.</summary>
    public const float Width = 12f, Height = 6f, PostRadius = 0.2f;
    /// <summary>The candidates' cells (m), and the least distance (m) between two goals.</summary>
    public const float CellSize = 55f, MinSpacing = 110f;

    /// <summary>
    /// Whether cell (<paramref name="x"/>, <paramref name="z"/>)'s candidate stands as a goal for
    /// <paramref name="seed"/>, and which. <paramref name="cache"/> keeps the answers for that seed (its
    /// neighbours' answers are worked out on the way); null: a cache for this call only.
    /// </summary>
    public static bool InCell(int x, int z, int seed, out Goal goal, Dictionary<Vector2I, bool>? cache = null)
    {
        goal = Candidate(x, z, seed).Goal;
        return Stands(x, z, seed, cache ?? new Dictionary<Vector2I, bool>());
    }

    // Whether cell (x, z)'s candidate stands: no better-ranked candidate within the spacing stands itself
    // (equal ranks: the lower cell first). Recursion goes only to better ranks, so it ends.
    private static bool Stands(int x, int z, int seed, Dictionary<Vector2I, bool> cache)
    {
        var cell = new Vector2I(x, z);
        if (cache.TryGetValue(cell, out bool known))
            return known;
        (Goal goal, float rank) = Candidate(x, z, seed);
        int reach = Mathf.CeilToInt(MinSpacing / CellSize);
        bool stands = true;
        for (int dz = -reach; dz <= reach && stands; dz++)
        {
            for (int dx = -reach; dx <= reach; dx++)
            {
                if (dx == 0 && dz == 0)
                    continue;
                (Goal other, float otherRank) = Candidate(x + dx, z + dz, seed);
                bool before = otherRank < rank || (otherRank == rank && (dz < 0 || (dz == 0 && dx < 0)));
                if (before && other.Centre.DistanceSquaredTo(goal.Centre) < MinSpacing * MinSpacing && Stands(x + dx, z + dz, seed, cache))
                {
                    stands = false;
                    break;
                }
            }
        }
        cache[cell] = stands;
        return stands;
    }

    // Cell (x, z)'s candidate: where in the cell, which way it faces, and its rank (0 … 1).
    private static (Goal Goal, float Rank) Candidate(int x, int z, int seed)
    {
        uint rng = MobRandom.Seed(seed, unchecked(x * 73856093 ^ z * 19349663));
        float rank = MobRandom.Next01(ref rng);
        float u = MobRandom.Next01(ref rng), v = MobRandom.Next01(ref rng);
        var goal = new Goal(new Vector2((x + u) * CellSize, (z + v) * CellSize), MobRandom.Range(ref rng, -Mathf.Pi, Mathf.Pi));
        return (goal, rank);
    }

    /// <summary>The cell (world XZ) a point lies in.</summary>
    public static Vector2I CellOf(Vector2 world) => new(Mathf.FloorToInt(world.X / CellSize), Mathf.FloorToInt(world.Y / CellSize));

    /// <summary>The direction along the goal's line (unit XZ): from the middle towards the post on its left (+).</summary>
    public static Vector2 Across(float yaw) => new(MathF.Cos(yaw), -MathF.Sin(yaw));

    /// <summary>
    /// Whether a ball whose centre moved from <paramref name="from"/> to <paramref name="to"/> (one frame;
    /// scene space, like <paramref name="centre"/>, the middle of the goal line, and <paramref name="baseHeight"/>,
    /// the goal's foot) crossed the goal's mouth, either way: through its plane between the posts' inner
    /// sides and under the crossbar's underside, the ball's centre above the foot.
    /// </summary>
    public static bool Crosses(Vector2 centre, float yaw, float baseHeight, Vector3 from, Vector3 to)
    {
        Vector2 normal = MobBrain.Forward(yaw), across = Across(yaw);
        float z0 = (new Vector2(from.X, from.Z) - centre).Dot(normal), z1 = (new Vector2(to.X, to.Z) - centre).Dot(normal);
        if (z0 == z1 || (z0 > 0f) == (z1 > 0f))
            return false;
        float t = z0 / (z0 - z1);
        Vector3 at = from.Lerp(to, t);
        float side = (new Vector2(at.X, at.Z) - centre).Dot(across), up = at.Y - baseHeight;
        return MathF.Abs(side) < 0.5f * Width && up > 0f && up < Height;
    }
}
