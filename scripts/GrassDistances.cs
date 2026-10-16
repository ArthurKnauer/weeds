using System.Collections.Generic;
using Godot;

namespace Meadow;

public enum GrassDistanceKind { Density, Lod, Shading, Range, Interaction, Ground }

/// <param name="Name">What happens at this distance from the viewer.</param>
/// <param name="Meters">Horizontal distance from the viewer.</param>
public readonly record struct GrassDistance(string Name, float Meters, GrassDistanceKind Kind);

/// <summary>
/// Every distance that changes how a grass field renders, plus the ground's
/// blend to grass colour beneath it, in one list (for the
/// distance markers, see <see cref="GrassDistanceMarkers"/>). Nothing is
/// authored here: each value comes from the field's exports and its
/// material's uniforms as they are right now, so tuning moves the markers.
/// </summary>
public static class GrassDistances
{
    /// <summary>The settings the distances derive from.</summary>
    /// <param name="MaxWiden">Cap on blade widening (<c>max_widen</c>); null for cards, which do not widen.</param>
    /// <param name="LodFractions">Instance fraction per LOD level, finest first.</param>
    /// <param name="LodSegments">Blade segments per LOD level, finest first; empty for cards and GPU-driven blades.</param>
    /// <param name="FarSegments">GPU-driven blades: the distance where each blade drops to fewer segments, and how many.</param>
    /// <param name="GroundBlend">terrain.gdshader blend_start / blend_end: soil between the blades
    /// turning into the colour of the grass canopy; null without a terrain.</param>
    public sealed record Inputs(
        float FullDensityDistance, float MinDensityFraction, float NearDensityMultiplier, float NearDensityFadeStart, float NearDensityFadeEnd,
        float DrawDistance, float ShadowDistance, float UpdateDistance, IReadOnlyList<float> LodFractions,
        float? MaxWiden, float FilterStart, float FilterEnd, float RootLiftStart, float RootLiftEnd, float SpecularFadeStart, float SpecularFadeEnd, float PushRadius,
        (float Start, float End)? GroundBlend = null, IReadOnlyList<int>? LodSegments = null, (float Meters, int Segments)? FarSegments = null);

    public static Inputs InputsOf(GrassField field, ShaderMaterial? terrain = null) => new(
        field.FullDensityDistance, field.MinDensityFraction, field.NearDensityMultiplier, field.NearDensityFadeStart, field.NearDensityFadeEnd,
        field.MaxDistance, field.ShadowCastingDistance, field.UpdateDistance, field.LodFractions,
        field.Shape == GrassField.GrassShape.Blades ? field.MaterialFloat("max_widen", 5.8f) : null,
        field.MaterialFloat("filter_start", 12f), field.MaterialFloat("filter_end", 60f),
        field.MaterialFloat("root_lift_start", 12f), field.MaterialFloat("root_lift_end", 60f),
        field.MaterialFloat("specular_fade_start", 10f), field.MaterialFloat("specular_fade_end", 60f),
        field.MaterialFloat("push_radius", 1.3f),
        terrain == null ? null : (MaterialValues.Float(terrain, "blend_start", 6f), MaterialValues.Float(terrain, "blend_end", 40f)),
        field.LodSegments,
        field.UsesGpu && field.FarBladeSegments < field.BladeSegments ? (field.FarBladeDistance, field.FarBladeSegments) : null);

    public static List<GrassDistance> Of(GrassField field, ShaderMaterial? terrain = null) => Compute(InputsOf(field, terrain));

    /// <summary>The distances, nearest first.</summary>
    public static List<GrassDistance> Compute(Inputs s)
    {
        var list = new List<GrassDistance>();
        void Add(string name, float meters, GrassDistanceKind kind)
        {
            if (float.IsFinite(meters) && meters > 0f)
                list.Add(new GrassDistance(name, meters, kind));
        }

        Add("player push radius", s.PushRadius, GrassDistanceKind.Interaction);

        if (s.NearDensityMultiplier > 1f)
        {
            Add($"near density x{s.NearDensityMultiplier:0.#} fades", s.NearDensityFadeStart, GrassDistanceKind.Density);
            Add("near density blended out", s.NearDensityFadeEnd, GrassDistanceKind.Density);
        }

        // Past the full-density distance the base density falls as (full / d)^2
        // until it reaches the minimum fraction.
        float minDensity = s.FullDensityDistance / Mathf.Sqrt(s.MinDensityFraction);
        Add("thinning starts", s.FullDensityDistance, GrassDistanceKind.Density);
        Add($"thinning stops ({s.MinDensityFraction * 100f:0.#}%)", minDensity, GrassDistanceKind.Density);
        if (s.MaxWiden is float maxWiden)
        {
            // Blades widen by 1/sqrt(base density) = d / full, up to max_widen.
            float widen = s.FullDensityDistance * maxWiden;
            if (widen < minDensity)
                Add($"blade widening capped (x{maxWiden:0.#})", widen, GrassDistanceKind.Density);
            else
                Add($"blade widening stops (x{Mathf.Sqrt(1f / s.MinDensityFraction):0.#})", minDensity, GrassDistanceKind.Density);
        }

        // A chunk switches to a coarser level once its nearest point is past the
        // distance where that level holds every visible blade, plus the update
        // margin (GrassField.SelectLod). Levels below the density floor are never used.
        for (int i = 1; i < s.LodFractions.Count; i++)
        {
            float d = InverseDensityFraction(s, s.LodFractions[i]);
            if (d < 0f)
                continue;
            // Name the level where blades lose segments (GrassField.FarBladeSegments).
            string mesh = s.LodSegments is { } seg && i < seg.Count && seg[i] < seg[i - 1] ? $", {seg[i]}-segment blades" : "";
            Add($"chunk LOD {i} ({s.LodFractions[i] * 100f:0.##}%{mesh})", d + s.UpdateDistance, GrassDistanceKind.Lod);
        }

        if (s.FarSegments is var (farMeters, farSegments))
            Add($"{farSegments}-segment blades", farMeters, GrassDistanceKind.Lod);

        Add("shading filter starts", s.FilterStart, GrassDistanceKind.Shading);
        Add("shading filter full", s.FilterEnd, GrassDistanceKind.Shading);
        Add("root fade starts", s.RootLiftStart, GrassDistanceKind.Shading);
        Add("root fade full", s.RootLiftEnd, GrassDistanceKind.Shading);
        Add("specular fade starts", s.SpecularFadeStart, GrassDistanceKind.Shading);
        Add("specular gone", s.SpecularFadeEnd, GrassDistanceKind.Shading);
        if (s.GroundBlend is var (blendStart, blendEnd))
        {
            Add("ground turns grass colour", blendStart, GrassDistanceKind.Ground);
            Add("ground fully grass colour", blendEnd, GrassDistanceKind.Ground);
        }
        Add("grass shadows end", s.ShadowDistance, GrassDistanceKind.Range);
        Add("grass fade starts", s.DrawDistance * GrassLod.FadeStartFraction, GrassDistanceKind.Range);
        Add("max grass render", s.DrawDistance, GrassDistanceKind.Range);

        list.Sort((a, b) => a.Meters.CompareTo(b.Meters));
        return list;
    }

    /// <summary>
    /// Nearest distance at which <see cref="GrassLod.DensityFraction(float, float, float, float, float)"/>
    /// falls to <paramref name="fraction"/> or below (it never grows with distance);
    /// -1 if it never does within the draw distance.
    /// </summary>
    private static float InverseDensityFraction(Inputs s, float fraction) =>
        GrassLod.StartDistance(fraction, s.FullDensityDistance, s.MinDensityFraction, s.NearDensityMultiplier, s.NearDensityFadeStart, s.NearDensityFadeEnd, s.DrawDistance);
}
