using Godot;

namespace Meadow;

/// <summary>
/// Sun colour and energy, sky and haze for one time of day; where the sun
/// stands is <see cref="SceneSettings"/>'s sun position. Sky colours are sRGB,
/// as the <c>sky_*_color</c> shader globals store them. The first preset,
/// golden hour, is read from the scene as authored (see <see cref="SceneSettings"/>).
/// </summary>
/// <param name="FogHeight">Height (m, world) below which the height fog thickens.</param>
/// <param name="FogHeightDensity">How fast it thickens per metre below <paramref name="FogHeight"/>,
/// while the valley mist is on (<see cref="SceneSettings.ValleyMist"/>).</param>
/// <param name="Look">The physical sky's look; null is <see cref="AtmosphereLook.Default"/>.</param>
public sealed record LightingPreset(
    string Name, Color SunColor, float SunEnergy,
    Vector3 SkyZenith, Vector3 SkyHorizon, Vector3 SkySunset, Color FogColor, float FogDensity,
    float FogHeight, float FogHeightDensity, AtmosphereLook? Look = null)
{
    /// <summary>The physical sky's knobs (<see cref="SceneSettings.SkyModel"/> Hillaire); the sun, sky and
    /// fog colours above are the hand-tuned sky's only.</summary>
    public AtmosphereLook Air => Look ?? AtmosphereLook.Default;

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
        new Color(1f, 0.95f, 0.88f), 1.9f,
        new Vector3(0.2f, 0.45f, 0.86f), new Vector3(0.78f, 0.87f, 0.95f), new Vector3(0.98f, 0.92f, 0.82f),
        new Color(0.8f, 0.85f, 0.9f), 0.002f, -4f, 0.005f,
        // A fresh morning: clear air, a little more humid than the evening (dew), the mist's ceiling as the old fog's.
        new AtmosphereLook(1.8f, 0.5f, 1f, Colors.White) { MistHeight = -4f });
}

/// <summary>
/// A weather for the physical sky (<see cref="SceneSettings.Weather"/>, plan step 9): only the air's knobs
/// (<see cref="AtmosphereLook"/>), never colours; the sun's colour, the sky and the haze follow from them.
/// </summary>
public sealed record WeatherPreset(string Name, AtmosphereLook Look)
{
    /// <summary>Weather 0: the lighting preset's own air.</summary>
    public const string FromLighting = "Lighting preset";

    /// <summary>The named weathers, after <see cref="FromLighting"/>.</summary>
    public static readonly WeatherPreset[] All =
    {
        // Polar air after a front: little aerosol, dry; a deep blue sky, a white sun almost to the horizon.
        new("Clear", new AtmosphereLook(1f, 0.1f, 1f, Colors.White)),
        // A hot still afternoon: three to four times the aerosol, moist and tall (2 km) haze, a milky horizon.
        new("Hazy summer", new AtmosphereLook(7f, 0.6f, 1f, Colors.White)),
        // Saturated air after a cool night: dense white haze and mist pooled in the hollows.
        new("Humid morning", new AtmosphereLook(5f, 0.95f, 1f, Colors.White) { MistHeight = 4f, MistDensity = 4f }),
        // Wildfire smoke far upwind: lots of dry, absorbing aerosol (brown: more absorbed in blue).
        new("Smoky", new AtmosphereLook(10f, 0.2f, 1f, Colors.White) { SmokeTint = new Color(0.85f, 0.65f, 0.42f) }),
    };

    /// <summary>The weather menu's names: <see cref="FromLighting"/> then <see cref="All"/>.</summary>
    public static string[] Names => [FromLighting, .. System.Array.ConvertAll(All, w => w.Name)];
}
