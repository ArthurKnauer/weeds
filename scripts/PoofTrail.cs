using System;
using Godot;

namespace Meadow;

/// <summary>
/// The flight between a poof out and a poof in (<see cref="Pumpkins"/>, a restart's ball and taker): how long it takes
/// for a distance, where on its arc a thing is at a moment, and how many trail puffs (<see cref="Puff"/>) have been
/// laid by then. Pure, so the arc and the timing are unit-tested.
/// </summary>
public static class PoofTrail
{
    /// <summary>The flight lasts this (s) for a hop and this at <see cref="FarMeters"/> or more.</summary>
    public const float MinSeconds = 0.5f, MaxSeconds = 1f, FarMeters = 40f;
    /// <summary>The arc peaks at this share of the distance, at most <see cref="MaxArc"/> m.</summary>
    public const float ArcShare = 0.2f, MaxArc = 6f;
    /// <summary>A trail puff every this many seconds, <see cref="PuffSeconds"/> long.</summary>
    public const float Spacing = 0.05f, PuffSeconds = 0.5f;
    /// <summary>The trail puffs' size (m across) for the ball and for a player (times its scale).</summary>
    public const float BallPuffSize = 1.3f, TakerPuffSize = 1.6f;

    /// <summary>Flight time (s) over <paramref name="meters"/>: 0.5 s growing to 1 s at 40 m, quick but followable.</summary>
    public static float Seconds(float meters) => MinSeconds + (MaxSeconds - MinSeconds) * Math.Clamp(meters / FarMeters, 0f, 1f);

    /// <summary>Where the flight from <paramref name="from"/> to <paramref name="to"/> is at <paramref name="t"/> (0 … 1): straight along, rising on an arc.</summary>
    public static Vector3 At(Vector3 from, Vector3 to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float arc = MathF.Min(MaxArc, ArcShare * from.DistanceTo(to));
        return from.Lerp(to, t) + Vector3.Up * (arc * 4f * t * (1f - t));
    }

    /// <summary>The trail puffs laid by <paramref name="age"/> s into a flight of <paramref name="total"/> s (the first at the start, none after the end).</summary>
    public static int Laid(float age, float total) => (int)(MathF.Min(age, total) / Spacing) + 1;
}
