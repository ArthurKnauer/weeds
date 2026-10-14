using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The grass density curve and the LOD plan built on it: pure functions of
/// <see cref="GrassField"/>'s settings, kept apart from the streaming so they
/// can be tested and shown (<see cref="GrassDistances"/>) on their own.
/// </summary>
public static class GrassLod
{
    /// <summary>Near density boost blends out between NearDensityDistance and this multiple of it
    /// (mirrored in <c>density_fraction</c>, guarded by the GPU parity test).</summary>
    public const float NearBlendFactor = 1.5f;
    /// <summary>Plants fade out from this fraction of the draw distance to all of it
    /// (<c>FADE_START</c> in grass_common.gdshaderinc).</summary>
    public const float FadeStartFraction = 0.7f;

    /// <summary>
    /// Fraction of a chunk's instances shown at a distance. Mirrors
    /// <c>density_fraction</c> in grass_common.gdshaderinc (guarded by a GPU parity test).
    /// </summary>
    public static float DensityFraction(float distance, float fullDistance, float minFraction, float nearMultiplier, float nearDistance)
    {
        float f = fullDistance / Mathf.Max(distance, fullDistance);
        float baseFraction = Mathf.Max(f * f, minFraction);
        float near = 1f - Mathf.SmoothStep(nearDistance, nearDistance * NearBlendFactor + 1e-3f, distance);
        return baseFraction * (1f + (nearMultiplier - 1f) * near) / nearMultiplier;
    }

    /// <summary>
    /// Blade count and density fraction per LOD, finest first: the count shrinks
    /// by <paramref name="step"/> (in (0, 1)) per level, and the last level is
    /// exactly <paramref name="minFraction"/> (which must be in (0, 1]): the
    /// shader never shows fewer, and far chunks, most of the field, need no more.
    /// Empty when there are no blades.
    /// </summary>
    public static List<(int Count, float Fraction)> PlanLods(int fullCount, float minFraction, float step)
    {
        var levels = new List<(int, float)>();
        if (fullCount <= 0)
            return levels;

        float fraction = 1f;
        while (true)
        {
            levels.Add(Level(fraction));
            if (fraction * step < minFraction)
            {
                if (fraction > minFraction)
                    levels.Add(Level(minFraction));
                return levels;
            }
            fraction *= step;
        }

        (int, float) Level(float f) => (Mathf.Max(1, Mathf.CeilToInt(fullCount * f)), f);
    }

    /// <summary>
    /// Nearest distance at which <see cref="DensityFraction(float, float, float, float, float)"/>
    /// drops to <paramref name="fraction"/>: where a LOD level holding that
    /// fraction starts to be used. 0 if it already is at the viewer, -1 if it
    /// never is within <paramref name="maxDistance"/>.
    /// </summary>
    public static float StartDistance(float fraction, float fullDistance, float minFraction, float nearMultiplier, float nearDistance, float maxDistance)
    {
        float F(float d) => DensityFraction(d, fullDistance, minFraction, nearMultiplier, nearDistance);
        float lo = 0f, hi = maxDistance;
        if (F(lo) <= fraction)
            return 0f;
        if (F(hi) > fraction)
            return -1f;
        for (int i = 0; i < 40; i++)
        {
            float mid = (lo + hi) * 0.5f;
            if (F(mid) <= fraction)
                hi = mid;
            else
                lo = mid;
        }
        return hi;
    }

    /// <summary>
    /// Blade segments per LOD level from where each level starts (see
    /// <see cref="StartDistance"/>): levels never used closer than
    /// <paramref name="farDistance"/> get <paramref name="farSegments"/>, but
    /// never more than <paramref name="segments"/>.
    /// </summary>
    public static int[] PlanSegments(IReadOnlyList<float> startDistances, int segments, int farSegments, float farDistance)
    {
        int far = Mathf.Min(farSegments, segments);
        var plan = new int[startDistances.Count];
        for (int i = 0; i < plan.Length; i++)
            plan[i] = startDistances[i] < 0f || startDistances[i] >= farDistance ? far : segments;
        return plan;
    }

    /// <summary>Coarsest level (fractions finest first) that still contains every blade the shader may show.</summary>
    public static int SelectLevel(IReadOnlyList<float> fractions, float required)
    {
        for (int i = fractions.Count - 1; i >= 0; i--)
        {
            if (fractions[i] >= required)
                return i;
        }
        return 0;
    }
}
