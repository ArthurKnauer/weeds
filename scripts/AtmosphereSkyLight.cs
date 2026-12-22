using System;
using Godot;

namespace Meadow;

/// <summary>
/// The physical sky's light, read back from the sky-light LUT (<c>atmo_ambient</c>, pass 4 of
/// <see cref="AtmosphereLutKernels"/>; docs/hillaire-sky-plan.md step 6), in our units (the sky lit by
/// <see cref="AtmosphereLuts.SolarIrradiance"/>, linear). One source for everything the sky lights
/// besides Godot's own ambient (which comes from the sky cubemap, the same LUT): the grass's sky
/// gradient (<see cref="Gradient"/>), the clouds' ambient (<see cref="CloudSkyLight.FromModel"/>) and
/// the ground under the sky cubemap (<see cref="GroundRadiance"/>).
/// </summary>
/// <param name="GroundIrradiance">The sky's irradiance on an upward plane at the camera.</param>
/// <param name="CloudIrradiance">The same at the clouds' height (<see cref="AtmosphereLutKernels.CloudHeightKm"/>).</param>
/// <param name="Zenith">The sky view's radiance at the zenith.</param>
/// <param name="HorizonToward">At the horizon (5 % up) toward the sun.</param>
/// <param name="HorizonAway">At the horizon away from the sun.</param>
/// <param name="MidToward">45° up toward the sun.</param>
/// <param name="MidAway">45° up away from it.</param>
public readonly record struct AtmosphereSkyLight(Vector3 GroundIrradiance, Vector3 CloudIrradiance, Vector3 Zenith,
    Vector3 HorizonToward, Vector3 HorizonAway, Vector3 MidToward, Vector3 MidAway)
{
    /// <summary>The height (sine) of the horizon texels: where the grass's fuzz clamps its sky direction.</summary>
    public const float HorizonUp = 0.05f;
    /// <summary>The height (sine) of the mid texels, 45°.</summary>
    public const float MidUp = 0.70710678f;

    /// <summary>The gradient's height in the physical sky: 0 at the horizon texels, 1 at the zenith
    /// (sky_common.gdshaderinc's <c>sky_gradient</c> remaps dir.y the same way).</summary>
    public static float GradientUp(float up) => Mathf.Clamp((up - HorizonUp) / (1f - HorizonUp), 0f, 1f);

    /// <summary>From the LUT's 8 texels as floats, RGBA each.</summary>
    public static AtmosphereSkyLight FromTexels(float[] rgba)
    {
        if (rgba.Length < 7 * 4)
            throw new ArgumentException($"the sky light needs 7 RGBA texels, got {rgba.Length} floats");
        Vector3 T(int i) => new(rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2]);
        return new AtmosphereSkyLight(T(0), T(1), T(2), T(3), T(4), T(5), T(6));
    }

    /// <summary>With an even sky of <paramref name="radiance"/> added (the starlight).</summary>
    public AtmosphereSkyLight Plus(Vector3 radiance) => new(GroundIrradiance + Mathf.Pi * radiance, CloudIrradiance + Mathf.Pi * radiance,
        Zenith + radiance, HorizonToward + radiance, HorizonAway + radiance, MidToward + radiance, MidAway + radiance);

    /// <summary>
    /// The analytic gradient's parameters (<c>sky_common.gdshaderinc</c>: zenith, horizon, sunset,
    /// falloff) fitted to the model, so the grass's cheap analytic sky shows the physical sky's colours:
    /// the zenith and the horizon away from the sun are the LUT's; the sunset colour is set so that
    /// <c>sky_horizon_of</c>'s 85 % share toward the sun lands on the LUT's horizon there; the falloff
    /// puts the gradient's luminance 45° up on the LUT's (the mean of toward and away), over the height
    /// <see cref="GradientUp"/>, so the horizon texels sit where the grass's fuzz looks lowest.
    /// </summary>
    public (Vector3 Zenith, Vector3 Horizon, Vector3 Sunset, float Falloff) Gradient()
    {
        Vector3 sunset = (HorizonAway + (HorizonToward - HorizonAway) / CloudSkyLight.SunsetShare).Max(Vector3.Zero);
        float horizon = Atmosphere.Luminance((HorizonToward + HorizonAway) * 0.5f);
        float mid = Atmosphere.Luminance((MidToward + MidAway) * 0.5f);
        float zenith = Atmosphere.Luminance(Zenith);
        float falloff = 1f;
        float span = zenith - horizon;
        if (Mathf.Abs(span) > 1e-6f * Mathf.Max(Mathf.Abs(zenith), 1e-12f))
        {
            // mid = mix(horizon, zenith, GradientUp(MidUp)^falloff)
            float w = Mathf.Clamp((mid - horizon) / span, 1e-3f, 0.999f);
            falloff = Mathf.Clamp(Mathf.Log(w) / Mathf.Log(GradientUp(MidUp)), 0.05f, 10f);
        }
        return (Zenith, HorizonAway, sunset, falloff);
    }

    /// <summary>The ground's radiance (a Lambertian ground of <paramref name="albedo"/>), in our units:
    /// albedo × (the sun as a Godot light lights it, colour × energy × cos, plus the sky's irradiance / π).</summary>
    public Vector3 GroundRadiance(Vector3 albedo, Vector3 sunLight, float sunUp) =>
        albedo * (sunLight * Mathf.Max(sunUp, 0f) + GroundIrradiance / Mathf.Pi);
}
