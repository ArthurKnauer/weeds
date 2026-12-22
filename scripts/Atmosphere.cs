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
    /// <summary>The plan's defaults: turbidity 2, humidity 0.3, ozone 1, white tint, no smoke, no mist.</summary>
    public static readonly AtmosphereLook Default = new(2f, 0.3f, 1f, Colors.White);

    /// <summary>Smoke: the aerosol's single-scattering albedo per channel (linear, 0.2–1). White is clean
    /// haze; a brown (more absorbed in blue) adds per-channel Mie absorption, so the sun reddens and the
    /// haze browns (plan step 9).</summary>
    public Color SmokeTint { get; init; } = Colors.White;
    /// <summary>The valley mist's ceiling (m, world height): an extra Mie layer below it (plan step 7).</summary>
    public float MistHeight { get; init; } = -4f;
    /// <summary>The valley mist's extinction once 20 m below its ceiling (km⁻¹); 0 is no mist. 5 km⁻¹ is a
    /// visibility of about 600 m.</summary>
    public float MistDensity { get; init; }

    /// <summary>Componentwise blend from <paramref name="a"/> (t 0) to <paramref name="b"/> (t 1).</summary>
    public static AtmosphereLook Lerp(AtmosphereLook a, AtmosphereLook b, float t) =>
        new(Mathf.Lerp(a.Turbidity, b.Turbidity, t), Mathf.Lerp(a.Humidity, b.Humidity, t), Mathf.Lerp(a.Ozone, b.Ozone, t), a.Tint.Lerp(b.Tint, t))
        {
            SmokeTint = a.SmokeTint.Lerp(b.SmokeTint, t),
            MistHeight = Mathf.Lerp(a.MistHeight, b.MistHeight, t),
            MistDensity = Mathf.Lerp(a.MistDensity, b.MistDensity, t),
        };

    /// <summary>The valley mist for the aerial perspective: ceiling (km, world height) and extinction (km⁻¹).</summary>
    public Vector2 Mist => new(MistHeight / 1000f, Mathf.Max(MistDensity, 0f));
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
    /// <summary>Extra Mie absorption per channel (km⁻¹ at the ground, the Mie profile): smoke (<see cref="AtmosphereLook.SmokeTint"/>).</summary>
    public Vector3 MieAbsorption { get; init; } = Vector3.Zero;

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
            MieAbsorption = SmokeAbsorption(scattering, look.SmokeTint),
        };
    }

    /// <summary>The absorption that gives scattering <paramref name="scattering"/> the albedo <paramref name="smoke"/>
    /// per channel: σa = σs·(1/albedo − 1), zero for white.</summary>
    public static Vector3 SmokeAbsorption(float scattering, Color smoke)
    {
        static float Of(float albedo, float s) => s * (1f / Mathf.Clamp(albedo, 0.2f, 1f) - 1f);
        return new Vector3(Of(smoke.R, scattering), Of(smoke.G, scattering), Of(smoke.B, scattering));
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
        return air.RayleighScattering * rayleigh + (Vector3.One * air.MieExtinction + air.MieAbsorption) * mie + air.OzoneAbsorption * ozone;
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

    // ---- The LUTs' mappings and a reference sky, as in shaders/atmosphere_maths.gdshaderinc
    // (the GPU LUTs' parity tests compare against these) ----

    /// <summary>Radius (km) and cos(zenith) of a transmittance LUT coordinate (Bruneton, sebh).</summary>
    public static (float R, float Mu) TransmittanceLutParams(float u, float v)
    {
        double h = Math.Sqrt((double)TopRadiusKm * TopRadiusKm - (double)PlanetRadiusKm * PlanetRadiusKm);
        double rho = h * v;
        double r = Math.Sqrt(rho * rho + (double)PlanetRadiusKm * PlanetRadiusKm);
        double dMin = TopRadiusKm - r, dMax = rho + h;
        double d = dMin + u * (dMax - dMin);
        double mu = d == 0.0 ? 1.0 : (h * h - rho * rho - d * d) / (2.0 * r * d);
        return ((float)r, (float)Math.Clamp(mu, -1.0, 1.0));
    }

    /// <summary>The view's cos(zenith) and cos(azimuth from the sun) of a sky-view LUT coordinate
    /// (texture uv, texel centres at (i + 0.5) / size) at radius r (sebh, non-linear latitude).</summary>
    public static (float ViewCos, float LightCos) SkyViewLutParams(float u, float v, float r, int width = 192, int height = 108)
    {
        double x = (u - 0.5 / width) * (width / (width - 1.0));
        double y = (v - 0.5 / height) * (height / (height - 1.0));
        double beta = Math.Acos(Math.Sqrt(Math.Max(0.0, (double)r * r - (double)PlanetRadiusKm * PlanetRadiusKm)) / r);
        double zenithHorizon = Math.PI - beta;
        double viewCos;
        if (y < 0.5)
        {
            double c = 1.0 - 2.0 * y;
            viewCos = Math.Cos(zenithHorizon * (1.0 - c * c));
        }
        else
        {
            double c = 2.0 * y - 1.0;
            viewCos = Math.Cos(zenithHorizon + beta * c * c);
        }
        return ((float)viewCos, (float)-(x * x * 2.0 - 1.0));
    }

    private static double RaySphere(Vector3 o, Vector3 d, double radius)
    {
        double b = o.Dot(d), c = o.Dot(o) - radius * radius, disc = b * b - c;
        if (disc < 0.0)
            return -1.0;
        double s = Math.Sqrt(disc), t0 = -b - s, t1 = -b + s;
        return t0 >= 0.0 ? t0 : t1 >= 0.0 ? t1 : -1.0;
    }

    /// <summary>
    /// A slow reference of one sky pixel: the in-scatter toward the camera at radius r (on +y) from
    /// direction <paramref name="dir"/> (unit, y up), lit by <paramref name="solar"/> from
    /// <paramref name="sun"/>: single scattering (Rayleigh and Henyey-Greenstein Mie phases, the
    /// planet's shadow, the sun's transmittance from <see cref="Transmittance"/>) plus multiple
    /// scattering from <paramref name="multiScatter"/> (radius, sun cos(zenith)) × the scattering,
    /// <paramref name="steps"/> uniform steps with Frostbite's per-step integral. No ground bounce
    /// (the sky view has none).
    /// </summary>
    public static Vector3 SkyRadiance(AtmosphereParams air, float r, Vector3 dir, Vector3 sun, Vector3 solar,
        Func<float, float, Vector3> multiScatter, int steps = 400)
    {
        var pos = new Vector3(0f, r, 0f);
        double tBottom = RaySphere(pos, dir, PlanetRadiusKm), tTop = RaySphere(pos, dir, TopRadiusKm);
        double tMax = tBottom >= 0.0 ? (tTop > 0.0 ? Math.Min(tTop, tBottom) : tBottom) : tTop;
        if (tMax <= 0.0)
            return Vector3.Zero;
        float cosTheta = dir.Dot(sun);
        float g = air.MieG;
        float miePhase = (1f - g * g) / (4f * Mathf.Pi * Mathf.Pow(1f + g * g - 2f * g * cosTheta, 1.5f));
        float rayleighPhase = 3f / (16f * Mathf.Pi) * (1f + cosTheta * cosTheta);
        Vector3 l = Vector3.Zero, throughput = Vector3.One;
        double dt = tMax / steps;
        for (int i = 0; i < steps; i++)
        {
            double t = (i + 0.5) * dt;
            Vector3 p = pos + dir * (float)t;
            float pr = p.Length();
            Vector3 up = p / pr;
            float h = Mathf.Max(pr - PlanetRadiusKm, 0f);
            Vector3 rayleigh = air.RayleighScattering * Mathf.Exp(-h / air.RayleighScaleHeight);
            float mie = air.MieScattering * Mathf.Exp(-h / air.MieScaleHeight);
            Vector3 extinction = Extinction(air, h);
            Vector3 scattering = rayleigh + Vector3.One * mie;
            float sunMu = sun.Dot(up);
            bool shadowed = RaySphere(p - up * 0.01f, sun, PlanetRadiusKm) >= 0.0;
            Vector3 toSun = shadowed ? Vector3.Zero : Transmittance(air, h, sunMu, 200);
            Vector3 s = toSun * (rayleigh * rayleighPhase + Vector3.One * (mie * miePhase)) + multiScatter(pr, sunMu) * scattering;
            Vector3 sampleT = new(Mathf.Exp(-extinction.X * (float)dt), Mathf.Exp(-extinction.Y * (float)dt), Mathf.Exp(-extinction.Z * (float)dt));
            l += throughput * (s - s * sampleT) / extinction;
            throughput *= sampleT;
        }
        return l * solar;
    }

    /// <summary>The valley mist's ramp below its ceiling (km): atmosphere_maths' ATMO_MIST_RAMP_KM.</summary>
    public const float MistRampKm = 0.02f;

    /// <summary>The valley mist's extinction (km⁻¹) at a height (km, world, may be below 0): 0 at and above the
    /// ceiling <paramref name="mist"/>.X (km), rising to <paramref name="mist"/>.Y over <see cref="MistRampKm"/>
    /// below it (plan step 7; atmosphere_maths' <c>atmo_mist_extinction</c>). It scatters as the Mie aerosol.</summary>
    public static float MistExtinction(float heightKm, Vector2 mist) =>
        mist.Y <= 0f || heightKm >= mist.X ? 0f : mist.Y * (1f - Mathf.Exp(-(mist.X - heightKm) / MistRampKm));

    /// <summary>
    /// The aerial perspective's reference (plan step 7): the in-scatter toward the camera at radius r (on +y)
    /// from the air over the first <paramref name="distanceKm"/> along <paramref name="dir"/>, and its
    /// transmittance per channel, as the froxels build it: single scattering with the planet's shadow
    /// (scaled by <paramref name="cloudSun"/>, the clouds' shadow, 1 lit) plus multiple scattering, the valley
    /// mist as extra Mie, <paramref name="steps"/> uniform steps.
    /// </summary>
    public static (Vector3 InScatter, Vector3 Transmittance) AerialPerspective(AtmosphereParams air, float r, Vector3 dir, Vector3 sun,
        Vector3 solar, Func<float, float, Vector3> multiScatter, float distanceKm, Vector2 mist = default, float cloudSun = 1f, int steps = 400)
    {
        var pos = new Vector3(0f, r, 0f);
        float cosTheta = dir.Dot(sun);
        float g = air.MieG;
        float miePhase = (1f - g * g) / (4f * Mathf.Pi * Mathf.Pow(1f + g * g - 2f * g * cosTheta, 1.5f));
        float rayleighPhase = 3f / (16f * Mathf.Pi) * (1f + cosTheta * cosTheta);
        Vector3 l = Vector3.Zero, throughput = Vector3.One;
        double dt = distanceKm / (double)steps;
        for (int i = 0; i < steps; i++)
        {
            double t = (i + 0.5) * dt;
            Vector3 p = pos + dir * (float)t;
            float pr = p.Length();
            Vector3 up = p / pr;
            float hRaw = pr - PlanetRadiusKm;
            float h = Mathf.Max(hRaw, 0f);
            Vector3 rayleigh = air.RayleighScattering * Mathf.Exp(-h / air.RayleighScaleHeight);
            float mistExt = MistExtinction(hRaw, mist);
            float mie = air.MieScattering * Mathf.Exp(-h / air.MieScaleHeight) + mistExt;
            Vector3 extinction = Extinction(air, h) + Vector3.One * mistExt;
            Vector3 scattering = rayleigh + Vector3.One * mie;
            float sunMu = sun.Dot(up);
            bool shadowed = RaySphere(p - up * 0.01f, sun, PlanetRadiusKm) >= 0.0;
            Vector3 toSun = shadowed ? Vector3.Zero : Transmittance(air, h, sunMu, 200) * cloudSun;
            Vector3 s = toSun * (rayleigh * rayleighPhase + Vector3.One * (mie * miePhase)) + multiScatter(pr, sunMu) * scattering;
            Vector3 sampleT = new(Mathf.Exp(-extinction.X * (float)dt), Mathf.Exp(-extinction.Y * (float)dt), Mathf.Exp(-extinction.Z * (float)dt));
            l += throughput * (s - s * sampleT) / extinction;
            throughput *= sampleT;
        }
        return (l * solar, throughput);
    }
}
