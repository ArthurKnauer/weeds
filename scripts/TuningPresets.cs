using Godot;

namespace Meadow;

/// <summary>
/// A named set of tuning values on top of the defaults, picked in the tuning
/// panel's preset list. Each value is addressed like the saved file
/// (<see cref="TuningPanel.SavePath"/>): section and key; anything left out
/// keeps its default.
/// </summary>
public sealed record TuningPreset(string Name, (string Section, string Key, Variant Value)[] Values)
{
    /// <summary>The preset's value for <paramref name="section"/>/<paramref name="key"/>, if it sets one.</summary>
    public bool TryGet(string section, string key, out Variant value)
    {
        foreach (var (s, k, v) in Values)
        {
            if (s == section && k == key)
            {
                value = v;
                return true;
            }
        }
        value = default;
        return false;
    }

    /// <summary>The values as the panel loads them (<see cref="TuningPanel.ApplyValues"/>).</summary>
    public ConfigFile ToConfig()
    {
        var config = new ConfigFile();
        foreach (var (section, key, value) in Values)
            config.SetValue(section, key, value);
        return config;
    }
}

public static class TuningPresets
{
    private static (string, string, Variant) Global(string name, float value) => (TuningPanel.GlobalsSection, name, value);

    /// <summary>The first is the defaults: no changes.</summary>
    public static readonly TuningPreset[] All =
    {
        new("Default", System.Array.Empty<(string, string, Variant)>()),
        // Hues between yellow-green and green (the default spans bluish green to orange),
        // weaker octaves with the 100 m patches still strongest, more dry patches.
        new("Soft greens", new[]
        {
            Global("meadow_hue_cool", 120f), Global("meadow_hue_warm", 60f), Global("meadow_hue_amount", 1.0f),
            Global("meadow_saturation_amount", 0.12f), Global("meadow_lightness_amount", 0.12f),
            Global("meadow_dryness", 0.5f),
            Global("meadow_octave_10cm", 0.35f), Global("meadow_octave_1m", 0.35f),
            Global("meadow_octave_10m", 0.35f), Global("meadow_octave_100m", 0.75f),
        }),
        // Soft greens with thin, short blades at 2000 per m², no flowers and a
        // lighter canopy shadow.
        new("Insane", new[]
        {
            ("Mat_grass", "blade_width", (Variant)0.015f),
            ("Grass", "BladesPerSquareMeter", (Variant)2000f), ("Flowers", "BladesPerSquareMeter", (Variant)0f),
            ("CanopyShadow", "Factor", (Variant)0.75f),
            Global("blade_height", 0.315f),
            Global("meadow_hue_cool", 120f), Global("meadow_hue_warm", 60f), Global("meadow_hue_amount", 1.0f),
            Global("meadow_saturation_amount", 0.12f), Global("meadow_lightness_amount", 0.12f),
            Global("meadow_dryness", 0.5f),
            Global("meadow_octave_10cm", 0.35f), Global("meadow_octave_1m", 0.35f),
            Global("meadow_octave_10m", 0.35f), Global("meadow_octave_100m", 0.75f),
        }),
        // For diagnosing blade shading: few, wide, tall, upright, still blades
        // without tufts, translucency or canopy shadow, with strongly rounded normals.
        new("Blade debug", new[]
        {
            ("Mat_grass", "flutter", (Variant)0f), ("Mat_grass", "translucency", (Variant)0f),
            ("Mat_grass", "blade_width", (Variant)0.195f), ("Mat_grass", "blade_lean", (Variant)0f),
            ("Mat_grass", "tufts", (Variant)false), ("Mat_grass", "normal_rounding", (Variant)4f),
            ("Grass", "BladesPerSquareMeter", (Variant)0.1f),
            ("CanopyShadow", "Enabled", (Variant)false),
            ("Wind", "Strength", (Variant)0f),
            Global("blade_height", 1.475f),
        }),
        // Rocks large enough to hide grass from a standing eye, some up to ~15 m
        // across: for measuring occlusion culling (docs/perf/2026-10-19-hzb-probe).
        new("Large rocks", new[]
        {
            ("Boulders", "PerHectare", (Variant)50f), ("Boulders", "MedianSize", (Variant)1f), ("Boulders", "MaxSize", (Variant)15f),
        }),
    };

    /// <summary>The preset `--preset=NAME` names (any case, '-' for spaces: `large-rocks`), or -1.</summary>
    public static int IndexOf(string name) =>
        System.Array.FindIndex(All, p => string.Equals(p.Name.Replace(' ', '-'), name.Replace(' ', '-'), System.StringComparison.OrdinalIgnoreCase));
}
