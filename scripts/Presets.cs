using Godot;

namespace Meadow;

/// <summary>
/// Sun, sky and haze for one time of day. Sky colours are sRGB, as the
/// <c>sky_*_color</c> shader globals store them. The first preset, golden
/// hour, is read from the scene as authored (see <see cref="SceneSettings"/>).
/// </summary>
/// <param name="SunDirection">Unit vector towards the sun.</param>
/// <param name="FogHeight">Height (m, world) below which the height fog thickens.</param>
/// <param name="FogHeightDensity">How fast it thickens per metre below <paramref name="FogHeight"/>,
/// while the valley mist is on (<see cref="SceneSettings.ValleyMist"/>).</param>
public sealed record LightingPreset(
    string Name, Vector3 SunDirection, Color SunColor, float SunEnergy,
    Vector3 SkyZenith, Vector3 SkyHorizon, Vector3 SkySunset, Color FogColor, float FogDensity,
    float FogHeight, float FogHeightDensity)
{
    /// <summary>The <see cref="Godot.Environment"/> properties a preset sets, by property name.</summary>
    public static readonly string[] EnvironmentProperties = { "fog_light_color", "fog_density", "fog_height" };

    /// <summary>This preset's value of one of <see cref="EnvironmentProperties"/>.</summary>
    public Variant EnvironmentValue(string property) => property switch
    {
        "fog_light_color" => FogColor,
        "fog_density" => FogDensity,
        "fog_height" => FogHeight,
        _ => throw new System.ArgumentException($"not a lighting preset property: {property}"),
    };

    /// <summary>Mid-morning: a higher, whiter sun, a deeper blue sky and a cool, light haze.</summary>
    public static readonly LightingPreset Morning = new(
        "Morning",
        new Vector3(-0.55f, 0.6f, -0.58f).Normalized(),
        new Color(1f, 0.95f, 0.88f), 1.9f,
        new Vector3(0.2f, 0.45f, 0.86f), new Vector3(0.78f, 0.87f, 0.95f), new Vector3(0.98f, 0.92f, 0.82f),
        new Color(0.8f, 0.85f, 0.9f), 0.002f, -4f, 0.005f);
}
