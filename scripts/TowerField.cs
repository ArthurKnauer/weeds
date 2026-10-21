using System;
using System.Collections.Generic;

namespace Meadow;

/// <summary>Where a relit tower stands relative to the first one (<see cref="CloudField.TowerBearing"/>).</summary>
/// <param name="BearingOffset">Degrees from the first tower's bearing; negative: to the left.</param>
/// <param name="Distance">Horizontal distance from the viewer in metres.</param>
/// <param name="Scale">Size of the card relative to the baked cloud.</param>
/// <param name="Mirrored">Drawn mirrored, so copies of one card don't read as copies.</param>
public readonly record struct TowerPlacement(float BearingOffset, float Distance, float Scale, bool Mirrored);

/// <summary>
/// A seeded scatter of relit towers around the first one, to see how their
/// silver linings and cloud-on-cloud shadows (<see cref="CardShadow"/>)
/// overlap: random bearings across the view, distances and sizes.
/// </summary>
public static class TowerField
{
    /// <summary>Largest bearing offset in degrees, either side: about a wide view.</summary>
    public const float Spread = 40f;
    public const float MinDistance = 15_000f, MaxDistance = 90_000f;
    public const float MinScale = 0.4f, MaxScale = 2f;

    public static List<TowerPlacement> Scatter(int count, int seed)
    {
        var rng = new Random(seed);
        float Lerp(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        var towers = new List<TowerPlacement>(count);
        for (int i = 0; i < count; i++)
            towers.Add(new TowerPlacement(Lerp(-Spread, Spread), Lerp(MinDistance, MaxDistance), Lerp(MinScale, MaxScale),
                rng.NextDouble() < 0.5));
        return towers;
    }
}
