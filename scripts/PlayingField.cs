using System;
using Godot;

namespace Meadow;

/// <summary>
/// The pitch the mobs play on (<see cref="Goals"/> places it): a rectangle <see cref="Length"/> long, goal
/// line to goal line, and <see cref="Width"/> wide around <see cref="Centre"/> (world XZ, m), its long side
/// along <see cref="Heading"/> (a mob heading, <see cref="MobBrain.Forward"/>). The goals stand at its ends
/// (<see cref="GoalLayout.Field"/>); the mobs spawn in it (<see cref="MobSpawning"/>), the balls lie in it
/// (<see cref="Pumpkins"/>), scattered by <see cref="Scatter"/>. Plain values and functions.
/// </summary>
public sealed record PlayingField(Vector2 Centre, float Heading, float Length, float Width)
{
    /// <summary>Along the long side (unit, world XZ), towards the goal ahead; and across it.</summary>
    public Vector2 Along => MobBrain.Forward(Heading);
    public Vector2 Across => new(-Along.Y, Along.X);

    /// <summary>The point <paramref name="u"/> of the length and <paramref name="v"/> of the width in (0 … 1 each; ½, ½ the middle), world XZ.</summary>
    public Vector2 At(float u, float v) => Centre + Along * ((u - 0.5f) * Length) + Across * ((v - 0.5f) * Width);

    /// <summary>Whether <paramref name="world"/> (XZ) lies in the field, at least <paramref name="margin"/> m inside its edges.</summary>
    public bool Contains(Vector2 world, float margin = 0f)
    {
        Vector2 d = world - Centre;
        return MathF.Abs(d.Dot(Along)) <= 0.5f * Length - margin && MathF.Abs(d.Dot(Across)) <= 0.5f * Width - margin;
    }

    /// <summary>A uniform random point in the field, <paramref name="margin"/> m inside its edges.</summary>
    public Vector2 RandomPoint(ref uint rng, float margin = 0f)
    {
        float mu = Math.Clamp(margin / Length, 0f, 0.5f), mv = Math.Clamp(margin / Width, 0f, 0.5f);
        return At(MobRandom.Range(ref rng, mu, 1f - mu), MobRandom.Range(ref rng, mv, 1f - mv));
    }

    /// <summary>
    /// <paramref name="points"/>.Length Poisson-disk points in the field, <paramref name="margin"/> m inside its
    /// edges, by dart throwing: uniform candidates, each kept only at least <paramref name="spacing"/> m from
    /// every point kept before. Should the field not hold that many that far apart (after
    /// <see cref="ScatterTries"/> candidates a point), the spacing shrinks by a fifth and the throwing goes on,
    /// so every point is placed. Returns the spacing it kept to.
    /// </summary>
    public float Scatter(ref uint rng, Span<Vector2> points, float spacing, float margin = 0f)
    {
        int placed = 0, tries = 0;
        while (placed < points.Length)
        {
            Vector2 candidate = RandomPoint(ref rng, margin);
            bool clear = true;
            for (int p = 0; p < placed && clear; p++)
                clear = points[p].DistanceSquaredTo(candidate) >= spacing * spacing;
            if (clear)
            {
                points[placed++] = candidate;
                tries = 0;
            }
            else if (++tries >= ScatterTries)
            {
                spacing *= 0.8f;
                tries = 0;
            }
        }
        return spacing;
    }

    /// <summary>How many candidates <see cref="Scatter"/> throws for a point before it shrinks the spacing.</summary>
    public const int ScatterTries = 200;
}
