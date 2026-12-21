using System;
using Godot;

namespace Meadow;

/// <summary>
/// The look knobs of the physical sky (docs/hillaire-sky-plan.md, "Presets map to physical
/// parameters"): not physics themselves, they scale it. <see cref="AtmosphereParams.FromLook"/>
/// turns them into the air.
/// </summary>
/// <param name="Turbidity">1–10: multiplies the Mie (aerosol) scattering and extinction.</param>
/// <param name="Humidity">0–1: Mie scale height 1.2 → 2 km, phase g 0.8 → 0.7, absorption share
/// 10 % → 2 % (whiter, denser haze).</param>
/// <param name="Ozone">0–2: multiplies the ozone absorption.</param>
/// <param name="Tint">Artistic multiplier on the sky and aerial in-scatter only, never the sun.</param>
public sealed record AtmosphereLook(float Turbidity, float Humidity, float Ozone, Color Tint)
{
    /// <summary>The plan's defaults: turbidity 2, humidity 0.3, ozone 1, white tint.</summary>
    public static readonly AtmosphereLook Default = new(2f, 0.3f, 1f, Colors.White);
}

/// <summary>
/// The air of the physical sky (Hillaire 2020, sebh's UnrealEngineSkyAtmosphere defaults).
/// Lengths in km, coefficients in km⁻¹, RGB per channel.
/// </summary>
public sealed record AtmosphereParams(
    Vector3 RayleighScattering, float RayleighScaleHeight,
    float MieScattering, float MieExtinction, float MieScaleHeight, float MieG,
    Vector3 OzoneAbsorption, float OzoneCenterKm, float OzoneHalfWidthKm,
    float GroundAlbedo)
{
    /// <summary>sebh's defaults: a clear atmosphere.</summary>
    public static readonly AtmosphereParams Default = new(
        new Vector3(5.802e-3f, 13.558e-3f, 33.1e-3f), 8f,
        3.996e-3f, 4.40e-3f, 1.2f, 0.8f,
        new Vector3(0.650e-3f, 1.881e-3f, 0.085e-3f), 25f, 15f,
        0.3f);

    /// <summary>The air a look asks for (the plan's preset table): turbidity scales sebh's Mie,
    /// humidity raises and whitens it, ozone scales the ozone layer.</summary>
    public static AtmosphereParams FromLook(AtmosphereLook look)
    {
        float h = Mathf.Clamp(look.Humidity, 0f, 1f);
        float scattering = Default.MieScattering * look.Turbidity;
        float absorptionShare = Mathf.Lerp(0.10f, 0.02f, h);
        return Default with
        {
            MieScattering = scattering,
            MieExtinction = scattering / (1f - absorptionShare),
            MieScaleHeight = Mathf.Lerp(1.2f, 2.0f, h),
            MieG = Mathf.Lerp(0.8f, 0.7f, h),
            OzoneAbsorption = Default.OzoneAbsorption * look.Ozone,
        };
    }
}

/// <summary>
/// Pure C# model of the physical atmosphere (no Node): the sun's transmittance on the CPU,
/// and the parity reference for the GPU LUTs (docs/hillaire-sky-plan.md, step 2).
/// </summary>
public static class Atmosphere
{
    /// <summary>The one planet radius: the clouds' curvature (the addon's <c>planet_radius</c>, pushed by
    /// <see cref="VolumetricClouds3"/>) and the atmosphere use it.</summary>
    public const float PlanetRadiusKm = 6360f;
    /// <summary>The top of the atmosphere, 100 km up.</summary>
    public const float TopRadiusKm = PlanetRadiusKm + 100f;
    /// <summary>The sun's angular radius (0.27°): how far below the horizon its disk still shows.</summary>
    public const float SunAngularRadius = 0.27f * Mathf.Pi / 180f;
    /// <summary>The white balance's reference: the sun at 60° elevation is white.</summary>
    public const float ReferenceElevationDeg = 60f;
    /// <summary>The sun's light energy at the reference elevation in the reference air (today's
    /// Morning preset).</summary>
    public const float ReferenceSunEnergy = 1.9f;
    /// <summary>The camera's height above the ground for the sun: 1 m (the plan's +0.001 km). The
    /// camera's own height follows with the per-frame LUTs (step 5).</summary>
    public const float SunHeightKm = 0.001f;

    /// <summary>Rec. 709 luminance of a linear colour.</summary>
    public static float Luminance(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    /// <summary>Extinction (km⁻¹) per channel at a height above the ground (km).</summary>
    public static Vector3 Extinction(AtmosphereParams air, float heightKm)
    {
        float rayleigh = Mathf.Exp(-heightKm / air.RayleighScaleHeight);
        float mie = Mathf.Exp(-heightKm / air.MieScaleHeight);
        float ozone = Mathf.Max(0f, 1f - Mathf.Abs(heightKm - air.OzoneCenterKm) / air.OzoneHalfWidthKm);
        return air.RayleighScattering * rayleigh + Vector3.One * (air.MieExtinction * mie) + air.OzoneAbsorption * ozone;
    }

    /// <summary>The transmittance from a height (km) to the top of the atmosphere along a ray at
    /// cos(zenith) <paramref name="cosZenith"/>; 0 when the ray hits the ground. Midpoint rule over
    /// t = L·u² (steps dense near the start, where the air is thickest): 40 steps are within 0.25 %
    /// of a 20000-step integral at every sun height (a uniform 40 is 0.8 % off at 10°).</summary>
    public static Vector3 Transmittance(AtmosphereParams air, float heightKm, float cosZenith, int steps = 40)
    {
        double r = PlanetRadiusKm + Math.Max(heightKm, 0f);
        double mu = Math.Clamp(cosZenith, -1f, 1f);
        double ground = r * r * (mu * mu - 1.0) + (double)PlanetRadiusKm * PlanetRadiusKm;
        if (mu < 0.0 && ground >= 0.0 && -r * mu - Math.Sqrt(ground) > 0.0)
            return Vector3.Zero;
        double length = -r * mu + Math.Sqrt(r * r * (mu * mu - 1.0) + (double)TopRadiusKm * TopRadiusKm);
        double dr = 0, dg = 0, db = 0;
        for (int i = 0; i < steps; i++)
        {
            double u = (i + 0.5) / steps;
            double t = length * u * u;
            double dt = 2.0 * length * u / steps;
            double h = Math.Sqrt(r * r + t * t + 2.0 * r * t * mu) - PlanetRadiusKm;
            Vector3 e = Extinction(air, (float)h);
            dr += e.X * dt;
            dg += e.Y * dt;
            db += e.Z * dt;
        }
        return new Vector3((float)Math.Exp(-dr), (float)Math.Exp(-dg), (float)Math.Exp(-db));
    }

    /// <summary>The reference air: the default look's. <see cref="W"/> and <see cref="K"/> are fixed
    /// by it, so hazier air reddens and dims the sun against today's white.</summary>
    public static readonly AtmosphereParams ReferenceAir = AtmosphereParams.FromLook(AtmosphereLook.Default);

    private static Vector3 ReferenceTransmittance =>
        Transmittance(ReferenceAir, SunHeightKm, Mathf.Sin(Mathf.DegToRad(ReferenceElevationDeg)));

    /// <summary>The white balance (von Kries): 1 / T(60°), normalised to luminance 1, so the sun at 60°
    /// is white at the ground.</summary>
    public static readonly Vector3 W = WhiteBalance();
    /// <summary>The energy scale: the sun at 60° in the reference air has <see cref="ReferenceSunEnergy"/>.</summary>
    public static readonly float K = ReferenceSunEnergy / Luminance(W * ReferenceTransmittance);

    private static Vector3 WhiteBalance()
    {
        Vector3 t = ReferenceTransmittance;
        Vector3 inv = new(1f / t.X, 1f / t.Y, 1f / t.Z);
        return inv / Luminance(inv);
    }

    /// <summary>The white-balanced sunlight at a height (km), W·T: (lum 1, white) at 60° in the reference
    /// air. Below the horizon it fades over the sun disk's own size (the transmittance is held at the
    /// horizon's), then is 0.</summary>
    public static Vector3 SunAtGround(AtmosphereParams air, Vector3 sunDir, float heightKm)
    {
        double r = PlanetRadiusKm + Math.Max(heightKm, 0f);
        float horizon = -(float)Math.Sqrt(Math.Max(0.0, 1.0 - PlanetRadiusKm / r * (PlanetRadiusKm / r)));
        float mu = sunDir.Normalized().Y;
        float disk = Mathf.Sin(SunAngularRadius);
        float fade = Mathf.SmoothStep(horizon - disk, horizon + disk, mu);
        if (fade <= 0f)
            return Vector3.Zero;
        // Just above the geometric horizon, so a grazing ray never counts as hitting the ground.
        Vector3 t = Transmittance(air, heightKm, Mathf.Max(mu, horizon + 1e-5f));
        return W * t * fade;
    }

    /// <summary>The sun light's colour (linear, max channel 1, so a Godot light colour) and energy
    /// (K × that max): their product is K·W·T.</summary>
    public static (Vector3 Color, float Energy) SunLight(AtmosphereParams air, Vector3 sunDir, float heightKm)
    {
        Vector3 wt = SunAtGround(air, sunDir, heightKm);
        float max = Mathf.Max(wt.X, Mathf.Max(wt.Y, wt.Z));
        if (max <= 0f)
            return (Vector3.One, 0f);
        return (wt / max, K * max);
    }
}
