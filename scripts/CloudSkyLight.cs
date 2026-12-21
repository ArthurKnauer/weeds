using Godot;

namespace Meadow;

/// <summary>
/// The light our sky (<c>sky.gdshader</c>, <c>sky_common.gdshaderinc</c>) sheds on a
/// cloud, averaged analytically from the same colours, for SunshineClouds3's ambient
/// (<see cref="VolumetricClouds3"/>). Scene units, linear: the radiance a white diffuse
/// surface lit by it would have, as Godot's ambient light from the sky.
/// </summary>
/// <param name="Above">The sky seen by a surface facing up: the cosine-weighted average of the
/// upper hemisphere: the sky light on a cloud.</param>
/// <param name="Ground">The meadow's radiance seen from above: the light from below.</param>
public readonly record struct CloudSkyLight(Vector3 Above, Vector3 Ground)
{
    // These mirror the sky shader (guarded by a unit test against its source):
    /// <summary>sky_horizon(): how far the horizon turns to the sunset colour on the sun's side.</summary>
    internal const float SunsetShare = 0.85f;
    /// <summary>The sun glow's tint and its lobes (weight, power of the cosine to the sun).</summary>
    internal static readonly Vector3 GlowWarm = new(1f, 0.62f, 0.32f);
    internal static readonly (float Weight, float Power)[] GlowLobes = { (0.05f, 4f), (0.25f, 24f), (0.6f, 400f) };

    /// <param name="zenith">sky_zenith_linear (night blended in, as the shaders read it).</param>
    /// <param name="horizon">sky_horizon_linear.</param>
    /// <param name="sunset">sky_sunset_linear.</param>
    /// <param name="falloff">sky_horizon_falloff: the gradient is horizon → zenith by up^falloff.</param>
    /// <param name="toLight">Unit direction towards the light (sun, or the moon at night).</param>
    /// <param name="lightRadiance">The light's linear colour times its whole energy.</param>
    /// <param name="sunlit">Whether the light is the sun: only the sun has a glow.</param>
    /// <param name="sunGlow">The sky material's sun_glow.</param>
    /// <param name="groundAlbedo">Linear albedo of the ground under the clouds.</param>
    public static CloudSkyLight From(Vector3 zenith, Vector3 horizon, Vector3 sunset, float falloff,
        Vector3 toLight, Vector3 lightRadiance, bool sunlit, float sunGlow, Vector3 groundAlbedo)
    {
        // sky_horizon() warms the horizon by pow(max(cos(azimuth to the sun), 0), 2): 1/4 on average.
        Vector3 horizonMean = horizon.Lerp(sunset, SunsetShare * 0.25f);
        Vector3 above = horizonMean.Lerp(zenith, AboveZenithWeight(falloff));
        if (sunlit && sunGlow > 0f)
        {
            // A lobe pow(cos, n) holds 2π/(n+1) of solid angle around the sun; the horizon cutting
            // a low sun's wide lobe is left out (small).
            float lobes = 0f;
            foreach (var (weight, power) in GlowLobes)
                lobes += weight / (power + 1f);
            Vector3 glow = lightRadiance * GlowWarm * sunGlow * lobes;
            // Weighted by the cosine to the vertical, normalised by π.
            above += glow * (2f * Mathf.Max(toLight.Y, 0f));
        }
        Vector3 groundLight = lightRadiance * Mathf.Max(toLight.Y, 0f) + above;
        return new CloudSkyLight(above, groundAlbedo * groundLight);
    }

    /// <summary>The physical sky's light on a cloud (docs/hillaire-sky-plan.md step 6): above, the sky's
    /// irradiance at the clouds' height / π (the radiance a white surface there has); below, the meadow
    /// lit by the sun (as a Godot light, colour × energy) and the sky at the ground.</summary>
    public static CloudSkyLight FromModel(AtmosphereSkyLight sky, Vector3 toLight, Vector3 lightRadiance, Vector3 groundAlbedo) =>
        new(sky.CloudIrradiance / Mathf.Pi, sky.GroundRadiance(groundAlbedo, lightRadiance, toLight.Y));

    /// <summary>Cosine-weighted mean of up^falloff over the upper hemisphere: 2 / (falloff + 2).</summary>
    internal static float AboveZenithWeight(float falloff) => 2f / (falloff + 2f);
}
