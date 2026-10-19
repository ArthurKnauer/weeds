using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Where the boulders lie: a world-space grid of <see cref="CellSize"/> cells,
/// each holding a Poisson-distributed number of boulders from a hash of the
/// cell, so any cell can be laid out on its own, in any order, and always comes
/// out the same.
///
/// Sizes (the boulder's widest extent) follow a log-normal distribution, as
/// stones do: many small ones, a long tail of large ones. ln(size) is normal
/// around ln(<see cref="MedianSize"/>) with spread s, so half the boulders are
/// smaller than the median and size = median · e^(s·n) for a standard normal
/// n. <see cref="MaxSize"/> is not a bound: it sets s so that
/// <see cref="ShareAboveMax"/> of the boulders are larger,
/// s = ln(max / median) / z, where z is the standard normal value with that
/// share above it (<see cref="UpperQuantile"/>; 1 % → z = 2.33).
/// <see cref="MinSize"/> is a hard bound: a size below it is drawn again, so
/// boulders don't pile up at exactly min, and clamped only when
/// <see cref="MaxSizeDraws"/> draws all miss. Each boulder picks one of
/// <see cref="Variants"/> shapes (<see cref="BoulderMesh"/>).
/// </summary>
public sealed class BoulderLayout
{
    public readonly record struct Boulder(float X, float Z, float Size, float Yaw, int Variant);

    public float CellSize { get; init; } = 10f;
    /// <summary>Mean boulders per hectare (10 000 m²).</summary>
    public float PerHectare { get; init; } = 30f;
    /// <summary>Half the boulders are smaller (m across). The mean is a little larger: median · e^(s²/2).</summary>
    public float MedianSize { get; init; } = 0.8f;
    /// <summary>No boulder is smaller (m across).</summary>
    public float MinSize { get; init; } = 0.3f;
    /// <summary>All but <see cref="ShareAboveMax"/> of the boulders are smaller (m across).</summary>
    public float MaxSize { get; init; } = 2f;
    /// <summary>Share of the boulders larger than <see cref="MaxSize"/> (0..0.5).</summary>
    public float ShareAboveMax { get; init; } = 0.01f;
    public int Variants { get; init; } = 6;
    public int Seed { get; init; } = 9137;

    // Poisson draws stop here; at 30 per hectare and 10 m cells the mean is 0.3.
    private const int MaxPerCell = 16;
    /// <summary>Draws of a size before the last one is clamped to <see cref="MinSize"/>.</summary>
    public const int MaxSizeDraws = 8;

    /// <summary>Standard deviation s of ln(size), from the median, max and the share above max; 0 when max is not above the median.</summary>
    public float LogSpread => Mathf.Log(Mathf.Max(1f, MaxSize / MedianSize)) / UpperQuantile(Mathf.Clamp(ShareAboveMax, 1e-4f, 0.4999f));

    /// <summary>
    /// z with the share <paramref name="p"/> of a standard normal distribution
    /// above it (p &lt; 0.5): the inverse of the normal CDF at 1 − p, by
    /// Acklam's rational approximation of the tail (relative error under 1e-9).
    /// </summary>
    public static float UpperQuantile(float p)
    {
        double q = Math.Sqrt(-2.0 * Math.Log(p));
        if (p < 0.02425)
            return (float)-((((((-7.784894002430293e-03 * q - 3.223964580411365e-01) * q - 2.400758277161838e+00) * q - 2.549732539343734e+00) * q + 4.374664141464968e+00) * q + 2.938163982698783e+00)
                / ((((7.784695709041462e-03 * q + 3.224671290700398e-01) * q + 2.445134137142996e+00) * q + 3.754408661907416e+00) * q + 1.0));
        double r = (0.5 - p) * (0.5 - p), t = 0.5 - p;
        return (float)((((((-3.969683028665376e+01 * r + 2.209460984245205e+02) * r - 2.759285104469687e+02) * r + 1.383577518672690e+02) * r - 3.066479806614716e+01) * r + 2.506628277459239e+00) * t
            / (((((-5.447609879822406e+01 * r + 1.615858368580409e+02) * r - 1.556989798598866e+02) * r + 6.680131188771972e+01) * r - 1.328068155288572e+01) * r + 1.0));
    }

    /// <summary>The boulders of the cell at grid index (<paramref name="cx"/>, <paramref name="cz"/>), in world XZ.</summary>
    public void Cell(int cx, int cz, List<Boulder> into)
    {
        int count = PoissonCount(Random(cx, cz, 0), PerHectare * CellSize * CellSize / 10000f);
        for (int i = 0; i < count; i++)
        {
            int k = 1 + i * 32; // 32 hash streams per boulder, the last 16 for the size draws
            float x = (cx + Random(cx, cz, k)) * CellSize;
            float z = (cz + Random(cx, cz, k + 1)) * CellSize;
            float size = SizeFrom(cx, cz, k + 16);
            float yaw = Random(cx, cz, k + 2) * Mathf.Tau;
            int variant = Math.Min((int)(Random(cx, cz, k + 3) * Variants), Variants - 1);
            into.Add(new Boulder(x, z, size, yaw, variant));
        }
    }

    /// <summary>The boulders of every cell overlapping the square of half-size <paramref name="radius"/> around world XZ (<paramref name="x"/>, <paramref name="z"/>).</summary>
    public void Around(float x, float z, float radius, List<Boulder> into)
    {
        int x0 = Mathf.FloorToInt((x - radius) / CellSize), x1 = Mathf.FloorToInt((x + radius) / CellSize);
        int z0 = Mathf.FloorToInt((z - radius) / CellSize), z1 = Mathf.FloorToInt((z + radius) / CellSize);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
            Cell(cx, cz, into);
    }

    // Box-Muller from two hash streams per draw.
    private float SizeFrom(int cx, int cz, int k)
    {
        float spread = LogSpread, size = MedianSize;
        for (int draw = 0; draw < MaxSizeDraws; draw++)
        {
            float u1 = Math.Max(Random(cx, cz, k + draw * 2), 1e-7f);
            float u2 = Random(cx, cz, k + draw * 2 + 1);
            size = MedianSize * Mathf.Exp(spread * Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(Mathf.Tau * u2));
            if (size >= MinSize)
                return size;
        }
        return MinSize;
    }

    // Inverse CDF of the Poisson distribution with the given mean.
    private static int PoissonCount(float u, float mean)
    {
        float p = Mathf.Exp(-mean), cdf = p;
        int n = 0;
        while (u > cdf && n < MaxPerCell)
        {
            n++;
            p *= mean / n;
            cdf += p;
        }
        return n;
    }

    // Streams stay below 1024 (MaxPerCell × 32 + 1), so cells never share one.
    private float Random(int cx, int cz, int stream) =>
        WorldNoise.Hash(cx * 1024 + stream, cz ^ Seed);
}
