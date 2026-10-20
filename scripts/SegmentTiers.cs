using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Meadow;

/// <summary>
/// How many segments a GPU-driven blade has, by its distance: tier i has
/// <see cref="Segments"/>[i] and reaches out to <see cref="Ends"/>[i] (m), the
/// last tier to the end of the field. Each tier is one mesh and two draws
/// (with and without shadows; <see cref="GrassGpuField"/>).
///
/// With a <see cref="HeightReference"/> the ends hold for a blade that tall
/// and scale with each blade's drawn height (clamped to
/// <see cref="HeightRange"/> either way): a curve drawn with n straight
/// pieces is off by about L²κ / 8n², so a blade twice as tall needs the same
/// segments twice as far away.
///
/// Written as `segments@end,...,segments`, e.g. `10@8,5@25,2`
/// (`--segment-tiers`).
/// </summary>
public sealed record SegmentTiers(int[] Segments, float[] Ends, float HeightReference = 0f)
{
    /// <summary>Most tiers the compute shader takes (two classes each).</summary>
    public const int MaxTiers = 8;

    /// <summary>Most a blade's height scales the ends, up or down.</summary>
    public const float HeightRange = 4f;

    public int Count => Segments.Length;

    /// <summary>Problems that would break the field; empty when valid.</summary>
    public List<string> Validate()
    {
        var errors = new List<string>();
        if (Segments.Length < 1 || Segments.Length > MaxTiers)
            errors.Add($"segment tiers: 1 to {MaxTiers} tiers (has {Segments.Length}).");
        if (Ends.Length != Math.Max(Segments.Length - 1, 0))
            errors.Add($"segment tiers: {Segments.Length} tiers need {Math.Max(Segments.Length - 1, 0)} ends (has {Ends.Length}).");
        if (Segments.Any(s => s < 1))
            errors.Add("segment tiers: every tier needs at least 1 segment.");
        for (int i = 0; i < Ends.Length; i++)
            if (!(Ends[i] > (i > 0 ? Ends[i - 1] : 0f)))
                errors.Add($"segment tiers: ends must be positive and rising ({string.Join(", ", Ends)}).");
        if (!(HeightReference >= 0f))
            errors.Add($"segment tiers: the height reference must not be negative (is {HeightReference}).");
        return errors;
    }

    /// <summary>The tier a blade at this distance and drawn height falls in (the compute shader's tier_of).</summary>
    public int TierOf(float distance, float height) => TierAtMetric(distance / HeightScale(height));

    /// <summary>How much a blade's height stretches the ends: 1 without a height reference.</summary>
    public float HeightScale(float height) =>
        HeightReference > 0f ? Math.Clamp(height / HeightReference, 1f / HeightRange, HeightRange) : 1f;

    /// <summary>
    /// The tiers blades between these distances may fall in, for any height up to
    /// <paramref name="maxHeight"/>: (first, last), inclusive.
    /// </summary>
    public (int First, int Last) TiersBetween(float near, float far, float maxHeight) =>
        (TierAtMetric(near / HeightScale(maxHeight)), TierAtMetric(far / HeightScale(0f)));

    private int TierAtMetric(float metric)
    {
        int tier = 0;
        while (tier < Ends.Length && metric >= Ends[tier])
            tier++;
        return tier;
    }

    public static SegmentTiers Parse(string text, float heightReference = 0f)
    {
        var segments = new List<int>();
        var ends = new List<float>();
        string[] parts = text.Split(',', StringSplitOptions.TrimEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string[] pair = parts[i].Split('@', StringSplitOptions.TrimEntries);
            bool last = i == parts.Length - 1;
            if (pair.Length != (last ? 1 : 2) || !int.TryParse(pair[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int s))
                throw new FormatException($"segment tiers: expected segments@end,...,segments like 10@8,5@25,2, got '{text}'.");
            segments.Add(s);
            if (!last)
            {
                if (!float.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float end))
                    throw new FormatException($"segment tiers: bad end '{pair[1]}' in '{text}'.");
                ends.Add(end);
            }
        }
        return new SegmentTiers(segments.ToArray(), ends.ToArray(), heightReference);
    }

    public override string ToString() =>
        string.Join(",", Segments.Select((s, i) => i < Ends.Length ? string.Create(CultureInfo.InvariantCulture, $"{s}@{Ends[i]}") : s.ToString(CultureInfo.InvariantCulture)))
        + (HeightReference > 0f ? string.Create(CultureInfo.InvariantCulture, $" (by height, {HeightReference} m)") : "");
}
