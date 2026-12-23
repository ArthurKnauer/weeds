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

    /// <summary>The smallest and largest droplets (µm) <see cref="DropletFit"/> holds for.</summary>
    public const float MinDroplet = 5f, MaxDroplet = 50f;

    /// <summary>The parameters of the droplets' phase function for a diameter (µm, held in 5..50): x g_HG, y g_D, z α,
    /// w w_D. Jendersie and d'Eon, "An Approximate Mie Scattering Function for Fog and Cloud Rendering", SIGGRAPH 2023
    /// Talks, equations 4 to 7 (https://doi.org/10.1145/3587421.3595409).</summary>
    public static Vector4 DropletFit(float diameter)
    {
        float d = Mathf.Clamp(diameter, MinDroplet, MaxDroplet);
        return new Vector4(
            Mathf.Exp(-0.0990567f / (d - 1.67154f)),
            Mathf.Exp(-2.20679f / (d + 3.91029f) - 0.428934f),
            Mathf.Exp(3.62489f - 8.29288f / (d + 5.52825f)),
            Mathf.Exp(-0.599085f / (d - 0.641583f) - 0.665888f));
    }

    /// <summary>cloud_light's <c>cloud_droplet_phase()</c>: a blend of Henyey-Greenstein and Draine (equation 3).</summary>
    public static double DropletPhase(double cosTheta, Vector4 fit)
    {
        static double Draine(double u, double g, double alpha)
        {
            double denom = (1 - g) * (1 - g) + 2 * g * (1 - u);
            return (1 - g * g) * (1 + alpha * u * u) / (4 * System.Math.PI * denom * System.Math.Sqrt(denom) * (1 + alpha * (1 + 2 * g * g) / 3));
        }
        return (1 - fit.W) * Draine(cosTheta, fit.X, 0) + fit.W * Draine(cosTheta, fit.Y, fit.Z);
    }

    /// <summary>cloud_light's <c>cloud_backlit_glow()</c>: the glow of a cloud with the light behind it, at an optical depth
    /// <paramref name="tau"/> toward the light, whose peak toward the light a thick cloud loses.</summary>
    public static double BacklitGlow(double lobe, double silver, double even, double tau)
    {
        const double diffuseDepth = 12;
        double peak = tau * (1 + tau / diffuseDepth * (tau / diffuseDepth)), forward = System.Math.Exp(-0.3 * peak);
        return (System.Math.Min(lobe, even) * (1 - forward) + lobe * forward) / (1 + 0.3 * tau) + lobe * forward + silver * System.Math.Exp(-0.35 * peak);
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
