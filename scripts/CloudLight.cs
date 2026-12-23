using Godot;

namespace Meadow;

/// <summary>
/// The direct light on the clouds, by the air at each height: the C# side of
/// <c>shaders/cloud_light.gdshaderinc</c> (parity test in tests/TestRunner.CloudLight.cs), and which of the sun and the
/// moon it is. Near sunset the light at a cloud's base has crossed more air than at its top; after it the planet's
/// shadow climbs the cloud.
/// </summary>
public static class CloudLight
{
    /// <summary>How far the clouds are drawn (km; the addon's max_distance): over the farthest ones the sun stands higher.</summary>
    public const float ReachKm = 150f;

    /// <summary>The light at a cloud <paramref name="heightKm"/> up and <paramref name="towardKm"/> along the ground
    /// toward the light, over its light above the air (per channel): cloud_light's <c>cloud_sunlight()</c>.</summary>
    public static Vector3 Sunlight(AtmosphereParams air, float sinElevation, float heightKm, float towardKm = 0f)
    {
        float mu = Mathf.Clamp(sinElevation + towardKm / Atmosphere.PlanetRadiusKm, -1f, 1f);
        return Atmosphere.SunAtGround(air, new Vector3(Mathf.Sqrt(1f - mu * mu), mu, 0f), heightKm) / Atmosphere.W;
    }

    /// <summary>The body that lights the clouds: toward it, and its light above the air (colour × energy, before the
    /// exposure). The sun until its last light on the tops of the farthest clouds is weaker than the moon's: later than on
    /// the ground, so the switch falls where neither shows against the twilight.</summary>
    public static (Vector3 Direction, Vector3 Light) Choose(AtmosphereParams air, Vector3 sun, Vector3 moon, Vector3 moonOverSun, float ceilingKm)
    {
        Vector3 above = Atmosphere.K * Atmosphere.W;
        float bySun = Atmosphere.Luminance(above * Sunlight(air, sun.Y, ceilingKm, ReachKm));
        float byMoon = Atmosphere.Luminance(above * moonOverSun * Sunlight(air, moon.Y, ceilingKm));
        return byMoon > bySun || bySun <= 0f ? (moon, above * moonOverSun) : (sun, above);
    }
}
