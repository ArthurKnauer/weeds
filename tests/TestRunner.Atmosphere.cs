using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the physical atmosphere model (scripts/Atmosphere.cs) and the sun it lights
// (docs/hillaire-sky-plan.md, steps 2 and 3); marked [Test], run by TestRunner.
public partial class TestRunner
{
    private static Vector3 SunAt(float elevationDeg)
    {
        float e = Mathf.DegToRad(elevationDeg);
        return new Vector3(Mathf.Cos(e), Mathf.Sin(e), 0f);
    }

    private static float RelativeError(Vector3 a, Vector3 b) => Mathf.Max(
        Mathf.Abs(a.X / b.X - 1f), Mathf.Max(Mathf.Abs(a.Y / b.Y - 1f), Mathf.Abs(a.Z / b.Z - 1f)));

    /// <summary>sebh's transmittance written out on its own: a uniform midpoint rule in double,
    /// from the ground at <paramref name="heightKm"/> to the top, sebh's default air.</summary>
    private static Vector3 BruteForceTransmittance(double heightKm, double mu, int steps)
    {
        const double r0 = 6360.0, top = 6460.0;
        double r = r0 + heightKm;
        double length = -r * mu + Math.Sqrt(r * r * (mu * mu - 1.0) + top * top);
        double[] rayleigh = { 5.802e-3, 13.558e-3, 33.1e-3 }, ozone = { 0.650e-3, 1.881e-3, 0.085e-3 };
        double[] depth = new double[3];
        for (int i = 0; i < steps; i++)
        {
            double t = length * (i + 0.5) / steps;
            double h = Math.Sqrt(r * r + t * t + 2.0 * r * t * mu) - r0;
            double ozoneDensity = Math.Max(0.0, 1.0 - Math.Abs(h - 25.0) / 15.0);
            for (int c = 0; c < 3; c++)
                depth[c] += (rayleigh[c] * Math.Exp(-h / 8.0) + 4.40e-3 * Math.Exp(-h / 1.2) + ozone[c] * ozoneDensity) * length / steps;
        }
        return new Vector3((float)Math.Exp(-depth[0]), (float)Math.Exp(-depth[1]), (float)Math.Exp(-depth[2]));
    }

    /// <summary>The valley mist layer (atmosphere_maths' <c>atmo_mist_extinction</c>) from the environment's height fog:
    /// ceiling <paramref name="fogHeight"/> (m, world) in km, extinction 1000 × the fog's thickening per metre (km⁻¹;
    /// Morning's 0.005 is 5 km⁻¹, a visibility of ~600 m once 20 m below the ceiling).</summary>
    private static Vector2 MistOf(float fogHeight, float fogHeightDensity) => new(fogHeight / 1000f, Mathf.Max(fogHeightDensity, 0f) * 1000f);

    [Test("Atmosphere: a vertical ray matches the closed form")]
    private static void AtmosphereVerticalClosedForm()
    {
        var air = AtmosphereParams.Default;
        Vector3 rayleigh = air.RayleighScattering * air.RayleighScaleHeight * (1f - Mathf.Exp(-100f / air.RayleighScaleHeight));
        float mie = air.MieExtinction * air.MieScaleHeight * (1f - Mathf.Exp(-100f / air.MieScaleHeight));
        Vector3 depth = rayleigh + Vector3.One * mie + air.OzoneAbsorption * air.OzoneHalfWidthKm;
        Vector3 expected = new(Mathf.Exp(-depth.X), Mathf.Exp(-depth.Y), Mathf.Exp(-depth.Z));
        // The integrator converges to it; at the default 40 steps the ozone tent's kink costs 1.5e-4 in blue.
        Vector3 fine = Atmosphere.Transmittance(air, 0f, 1f, 400);
        Check(MaxAbs(fine - expected) < 1e-5f, $"400 steps: {fine} vs closed form {expected}");
        Vector3 coarse = Atmosphere.Transmittance(air, 0f, 1f);
        Check(MaxAbs(coarse - expected) < 2e-4f, $"40 steps: {coarse} vs closed form {expected}");
    }

    private static float MaxAbs(Vector3 v) => Mathf.Max(Mathf.Abs(v.X), Mathf.Max(Mathf.Abs(v.Y), Mathf.Abs(v.Z)));

    [Test("Atmosphere: the sun at 60, 10, 2, 0 deg against a brute-force integral and reference values")]
    private static void AtmosphereSunTransmittance()
    {
        var air = AtmosphereParams.Default;
        // Written down once (2026-12-21) from a 20000-step uniform midpoint integral of sebh's
        // formulas (UnrealEngineSkyAtmosphere defaults, 1 m above the ground) in Python.
        (float Elevation, Vector3 T)[] reference =
        {
            (60f, new Vector3(0.931553f, 0.848908f, 0.731133f)),
            (10f, new Vector3(0.713178f, 0.459551f, 0.221735f)),
            (2f, new Vector3(0.331286f, 0.085411f, 0.006170f)),
            (0f, new Vector3(0.106961f, 0.00963021f, 5.23817e-5f)),
        };
        float previousRedness = 0f;
        foreach (var (elevation, expected) in reference)
        {
            float mu = Mathf.Sin(Mathf.DegToRad(elevation));
            Vector3 t = Atmosphere.Transmittance(air, Atmosphere.SunHeightKm, mu);
            Check(t.X > 0f && t.Z > 0f && !float.IsNaN(t.Z), $"{elevation} deg: T {t} must be positive");
            Vector3 brute = BruteForceTransmittance(Atmosphere.SunHeightKm, mu, 2000);
            Check(RelativeError(t, brute) < 0.005f, $"{elevation} deg: {t} vs 2000-step {brute}");
            Check(RelativeError(t, expected) < 0.005f, $"{elevation} deg: {t} vs reference {expected}");
            float redness = t.X / t.Z;
            Check(redness > previousRedness, $"{elevation} deg: r/b {redness} must rise as the sun sinks");
            previousRedness = redness;
        }
        Check(Atmosphere.Transmittance(air, Atmosphere.SunHeightKm, -0.1f) == Vector3.Zero, "a ray into the ground sees no sun");
    }

    [Test("Atmosphere: the white-balanced sun at 60 deg is white, with the reference energy")]
    private static void AtmosphereWhiteBalance()
    {
        Vector3 wt = Atmosphere.SunAtGround(Atmosphere.ReferenceAir, SunAt(Atmosphere.ReferenceElevationDeg), Atmosphere.SunHeightKm);
        Vector3 white = wt / Atmosphere.Luminance(wt);
        Check(MaxAbs(white - Vector3.One) < 1e-5f, $"normalize_lum(W·T(60)) = {white}");
        Check(Mathf.Abs(Atmosphere.Luminance(Atmosphere.W) - 1f) < 1e-5f, "W has luminance 1");
        var (color, energy) = Atmosphere.SunLight(Atmosphere.ReferenceAir, SunAt(60f), Atmosphere.SunHeightKm);
        Check(MaxAbs(color - Vector3.One) < 1e-5f && Mathf.Abs(energy - Atmosphere.ReferenceSunEnergy) < 1e-4f,
            $"60 deg: colour {color}, energy {energy} (want white, {Atmosphere.ReferenceSunEnergy})");
    }

    [Test("Atmosphere: one planet radius for the atmosphere and the clouds' curvature")]
    private static void AtmospherePlanetRadius()
    {
        Check(VolumetricClouds3.OurDefaults.TryGetValue("planet_radius", out Variant pushed)
            && Mathf.IsEqualApprox((float)pushed.AsDouble(), Atmosphere.PlanetRadiusKm),
            $"VolumetricClouds3 pushes planet_radius {pushed}, the atmosphere has {Atmosphere.PlanetRadiusKm}");
    }

    [Test("Physical sun: golden hour warmer than noon, energy rising with the sun, colour a light's")]
    private static void PhysicalSunColour()
    {
        var look = AtmosphereLook.Default;
        var (noon, noonEnergy) = SceneSettings.PhysicalSun(SolarPosition.Direction(13f, 6f, 48f), look);
        var (golden, goldenEnergy) = SceneSettings.PhysicalSun(SolarPosition.Direction(19f, 6f, 48f), look);
        Check(golden.R / golden.B > noon.R / noon.B, $"19 h {golden} must be warmer than 13 h {noon}");
        Check(goldenEnergy < noonEnergy, $"19 h energy {goldenEnergy} must be below 13 h {noonEnergy}");
        float previous = -1f;
        for (float e = -0.5f; e <= 90f; e += 0.5f)
        {
            var (color, energy) = SceneSettings.PhysicalSun(SunAt(e), look);
            Check(energy >= previous, $"energy must not fall as the sun rises: {energy} at {e} deg after {previous}");
            Check(color.R <= 1f && color.G <= 1f && color.B <= 1f, $"{e} deg: a light colour stays <= 1, got {color}");
            previous = energy;
        }
        Check(SceneSettings.PhysicalSun(SunAt(-0.6f), look).Energy == 0f, "the sun's disk is gone 0.6 deg below the horizon");
        Check(SceneSettings.PhysicalSun(SunAt(0f), look).Energy > 0f, "the sun at the horizon still shines");
    }

    [Test("The sun takes its colour and energy from the atmosphere, the exposure the day curve")]
    private async Task AtmosphereSun()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var canopy = main.GetNode<CanopyShadow>("Sun/CanopySun");
        var settings = main.GetNode<SceneSettings>("SceneSettings");
        AddChild(main);
        try
        {
            await NextFrame();
            settings.SunHours = 13f;
            settings.ApplyLighting(1);
            // The preset's air blends in over a few seconds: the sun follows the air of the moment.
            var (color, energy) = SceneSettings.PhysicalSun(SolarPosition.Direction(13f, settings.SunMonth, settings.SunLatitude), settings.Air);
            Check(canopy.SunColor.IsEqualApprox(color) && Mathf.IsEqualApprox(canopy.TotalEnergy, energy), "the atmosphere's sun");
            var env = main.GetNode<WorldEnvironment>("WorldEnvironment");
            float expected = DayExposure.Camera(DayExposure.Elevation(SolarPosition.Direction(13f, settings.SunMonth, settings.SunLatitude)));
            Check(env.CameraAttributes is CameraAttributesPractical { AutoExposureEnabled: false } day && Mathf.IsEqualApprox(day.ExposureMultiplier, expected),
                $"the day exposure curve's {expected}");
        }
        finally
        {
            settings.ApplyLighting(0);
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}

// The GPU LUTs (scripts/AtmosphereLuts.cs, plan steps 4-5) against the C# model.
public partial class TestRunner
{
    /// <summary>The LUTs built once on a local device for <paramref name="air"/> (camera 1 m up, sun at
    /// <paramref name="sunElevationDeg"/>, lit by <see cref="AtmosphereLuts.SolarIrradiance"/>), read back as floats (RGBA).</summary>
    private static (float[] Transmittance, float[] MultiScatter, float[] SkyView, float[] Ambient) BuildAtmosphereLuts(AtmosphereParams air, float sunElevationDeg)
    {
        RenderingDevice rd = RenderingServer.CreateLocalRenderingDevice();
        Check(rd != null, "no local RenderingDevice");
        AtmosphereLutKernels? k = AtmosphereLutKernels.Create(rd!, out string error);
        try
        {
            Check(k != null, error);
            k!.SetParams(AtmosphereLutKernels.ParamBlock(air, Atmosphere.PlanetRadiusKm + 0.001f,
                Mathf.Sin(Mathf.DegToRad(sunElevationDeg)), AtmosphereLuts.SolarIrradiance));
            k.DispatchAir();
            k.DispatchSkyView();
            k.DispatchAmbient();
            rd!.Submit();
            rd.Sync();
            return (Halves(rd.TextureGetData(k.Transmittance, 0)), Halves(rd.TextureGetData(k.MultiScatter, 0)), Halves(rd.TextureGetData(k.SkyView, 0)),
                Halves(rd.TextureGetData(k.Ambient, 0)));
        }
        finally
        {
            k?.Dispose();
            rd!.Free();
        }
    }

    private static float[] Halves(byte[] data)
    {
        var f = new float[data.Length / 2];
        for (int i = 0; i < f.Length; i++)
            f[i] = (float)BitConverter.ToHalf(data, i * 2);
        return f;
    }

    private static Vector3 Texel(float[] lut, int width, int x, int y) =>
        new(lut[(y * width + x) * 4], lut[(y * width + x) * 4 + 1], lut[(y * width + x) * 4 + 2]);

    private static float RelativeErrorFloor(Vector3 a, Vector3 b, float floor)
    {
        Vector3 d = (a - b).Abs();
        return Mathf.Max(d.X / Mathf.Max(b.X, floor), Mathf.Max(d.Y / Mathf.Max(b.Y, floor), d.Z / Mathf.Max(b.Z, floor)));
    }

    [Test("Atmosphere LUTs: the GPU transmittance matches Atmosphere.Transmittance at 16 texels within 0.5 %")]
    private static void AtmosphereTransmittanceParity() => TransmittanceParity(Atmosphere.ReferenceAir);

    /// <summary>The GPU transmittance LUT for <paramref name="air"/> against the C# model at 16 texels, within 0.5 %.</summary>
    private static void TransmittanceParity(AtmosphereParams air, float floor = 1e-6f)
    {
        var (lut, _, _, _) = BuildAtmosphereLuts(air, 30f);
        const int w = AtmosphereLutKernels.TransmittanceWidth, h = AtmosphereLutKernels.TransmittanceHeight;
        float worst = 0f;
        foreach (int x in new[] { 0, 85, 170, w - 1 })
            foreach (int y in new[] { 0, 21, 42, h - 1 })
            {
                var (r, mu) = Atmosphere.TransmittanceLutParams((x + 0.5f) / w, (y + 0.5f) / h);
                Vector3 expected = Atmosphere.Transmittance(air, r - Atmosphere.PlanetRadiusKm, mu);
                Vector3 gpu = Texel(lut, w, x, y);
                float error = RelativeErrorFloor(gpu, expected, floor);
                worst = Mathf.Max(worst, error);
                Check(error < 0.005f, $"texel ({x}, {y}) r {r} mu {mu}: GPU {gpu} vs C# {expected}");
            }
        GD.Print($"    transmittance parity: worst {worst * 100f:0.000} %");
    }

    [Test("Atmosphere LUTs: multiple scattering stays below 1 and grows with the ground albedo")]
    private static void AtmosphereMultiScatterBounds()
    {
        var (_, dark, _, _) = BuildAtmosphereLuts(Atmosphere.ReferenceAir with { GroundAlbedo = 0.1f }, 30f);
        var (_, bright, _, _) = BuildAtmosphereLuts(Atmosphere.ReferenceAir with { GroundAlbedo = 0.6f }, 30f);
        float max = 0f;
        for (int i = 0; i < dark.Length; i++)
        {
            if (i % 4 == 3)
                continue;
            Check(float.IsFinite(dark[i]) && dark[i] >= 0f && bright[i] <= 1f, $"MS value {i}: {dark[i]} / {bright[i]} out of [0, 1]");
            Check(bright[i] >= dark[i] - 1e-4f, $"MS value {i}: albedo 0.6 gives {bright[i]}, less than albedo 0.1's {dark[i]}");
            max = Mathf.Max(max, bright[i]);
        }
        Check(max > 0f, "the MS LUT is black");
        GD.Print($"    multiple scattering: max {max:0.0000} (albedo 0.6)");
    }

    /// <summary>The MS LUT read back, sampled as the GPU does (sub-texel uv, bilinear, clamped).</summary>
    private static Func<float, float, Vector3> MultiScatterSampler(float[] ms)
    {
        const int n = AtmosphereLutKernels.MultiScatterSize;
        return (pr, sunMu) =>
        {
            float u = Mathf.Clamp(sunMu * 0.5f + 0.5f, 0f, 1f), v = Mathf.Clamp((pr - Atmosphere.PlanetRadiusKm) / (Atmosphere.TopRadiusKm - Atmosphere.PlanetRadiusKm), 0f, 1f);
            u = (u + 0.5f / n) * (n / (n + 1f));
            v = (v + 0.5f / n) * (n / (n + 1f));
            float fx = Mathf.Clamp(u * n - 0.5f, 0f, n - 1f), fy = Mathf.Clamp(v * n - 0.5f, 0f, n - 1f);
            int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, n - 1), y1 = Math.Min(y0 + 1, n - 1);
            float tx = fx - x0, ty = fy - y0;
            return Texel(ms, n, x0, y0).Lerp(Texel(ms, n, x1, y0), tx).Lerp(Texel(ms, n, x0, y1).Lerp(Texel(ms, n, x1, y1), tx), ty);
        };
    }

    /// <summary>The sky's irradiance on an upward plane at radius r from the C# reference sky: a midpoint
    /// rule in sin²(zenith) (cosine-weighted, E = π · mean L) and azimuth, the sun at azimuth 0.</summary>
    private static Vector3 ReferenceIrradiance(AtmosphereParams air, float r, Vector3 sun, Func<float, float, Vector3> ms, int rings, int azimuths)
    {
        Vector3 sum = Vector3.Zero;
        for (int i = 0; i < rings; i++)
        {
            float sin2 = (i + 0.5f) / rings, s = Mathf.Sqrt(sin2), c = Mathf.Sqrt(1f - sin2);
            for (int j = 0; j < azimuths; j++)
            {
                float phi = Mathf.Tau * j / azimuths;
                var dir = new Vector3(Mathf.Cos(phi) * s, c, Mathf.Sin(phi) * s);
                sum += Atmosphere.SkyRadiance(air, r, dir, sun, AtmosphereLuts.SolarIrradiance, ms, 80);
            }
        }
        return sum * (Mathf.Pi / (rings * azimuths));
    }

    [Test("Sky light: one source: the irradiance (Godot's sky, the clouds' ambient) matches the C# sky, the grass's gradient the sky view")]
    private static void AtmosphereSkyLightParity()
    {
        var air = Atmosphere.ReferenceAir;
        foreach (float elevation in new[] { 30f, 8f })
        {
            var (_, ms, skyView, texels) = BuildAtmosphereLuts(air, elevation);
            AtmosphereSkyLight light = AtmosphereSkyLight.FromTexels(texels);
            Func<float, float, Vector3> msAt = MultiScatterSampler(ms);
            Vector3 sun = SunAt(elevation);
            float ground = Atmosphere.PlanetRadiusKm + 0.001f, cloud = Atmosphere.PlanetRadiusKm + AtmosphereLutKernels.CloudHeightKm;

            // Irradiance at the camera and at the clouds against a dense C# integral.
            foreach (var (name, r, gpu) in new[] { ("ground", ground, light.GroundIrradiance), ("cloud", cloud, light.CloudIrradiance) })
            {
                Vector3 expected = ReferenceIrradiance(air, r, sun, msAt, 16, 48);
                float error = RelativeError(gpu, expected);
                GD.Print($"    sun {elevation} deg, {name} irradiance: GPU {gpu} C# {expected}, {error * 100f:0.0} %");
                Check(error < 0.05f, $"sun {elevation}: {name} irradiance GPU {gpu} vs C# {expected}");
            }

            // The clouds' ambient is that irradiance / π.
            CloudSkyLight clouds = CloudSkyLight.FromModel(light, sun, Vector3.One, new Vector3(0.1f, 0.1f, 0.1f));
            Check(clouds.Above.IsEqualApprox(light.CloudIrradiance / Mathf.Pi), $"the clouds' ambient {clouds.Above} is not the irradiance / π");
            Check(clouds.Ground.IsEqualApprox(0.1f * (Vector3.One * sun.Y + light.GroundIrradiance / Mathf.Pi)), "the clouds' ground light: albedo × (sun + sky / π)");

            // The gradient texels are the sky view's: the zenith row of the LUT read back, and the C# sky.
            const int w = AtmosphereLutKernels.SkyViewWidth;
            Vector3 zenithRow = Vector3.Zero;
            for (int x = 0; x < w; x++)
                zenithRow += Texel(skyView, w, x, 0) / w;
            Check(RelativeError(light.Zenith, zenithRow) < 0.02f, $"sun {elevation}: zenith texel {light.Zenith} vs the sky view's top row {zenithRow}");
            float side = Mathf.Sqrt(1f - AtmosphereSkyLight.HorizonUp * AtmosphereSkyLight.HorizonUp);
            foreach (var (name, gpu, dir) in new[] {
                         ("zenith", light.Zenith, Vector3.Up),
                         ("horizon toward", light.HorizonToward, new Vector3(side, AtmosphereSkyLight.HorizonUp, 0f)),
                         ("horizon away", light.HorizonAway, new Vector3(-side, AtmosphereSkyLight.HorizonUp, 0f)) })
            {
                Vector3 expected = Atmosphere.SkyRadiance(air, ground, dir, sun, AtmosphereLuts.SolarIrradiance, msAt);
                float error = RelativeError(gpu, expected);
                GD.Print($"    sun {elevation} deg, {name}: GPU {gpu} C# {expected}, {error * 100f:0.0} %");
                Check(error < 0.04f, $"sun {elevation}: {name} GPU {gpu} vs C# {expected}");
            }

            // The fitted gradient (sky_common.gdshaderinc's maths, as CloudSkyLight mirrors it) lands on the texels.
            string common = FileAccess.GetFileAsString("res://shaders/sky_common.gdshaderinc");
            Check(common.Contains(FormattableString.Invariant($"(dir.y - {AtmosphereSkyLight.HorizonUp:0.0#}) * (1.0 / {1f - AtmosphereSkyLight.HorizonUp:0.0#})")),
                "sky_gradient's physical height changed: update AtmosphereSkyLight.GradientUp");
            var (zenith, horizon, sunset, falloff) = light.Gradient();
            Check(zenith == light.Zenith && horizon == light.HorizonAway, "the gradient's zenith and horizon away from the sun are the texels");
            Vector3 toward = horizon.Lerp(sunset, CloudSkyLight.SunsetShare);
            Check(RelativeErrorFloor(toward, light.HorizonToward, 1e-3f) < 1e-3f, $"sky_horizon toward the sun {toward} vs the texel {light.HorizonToward}");
            float mid = Atmosphere.Luminance((light.MidToward + light.MidAway) * 0.5f);
            float hMean = Atmosphere.Luminance((light.HorizonToward + light.HorizonAway) * 0.5f);
            float fitted = Mathf.Lerp(hMean, Atmosphere.Luminance(zenith), Mathf.Pow(AtmosphereSkyLight.GradientUp(AtmosphereSkyLight.MidUp), falloff));
            Check(Mathf.Abs(fitted / mid - 1f) < 0.01f, $"sun {elevation}: the gradient 45 deg up {fitted} vs the LUT's {mid} (falloff {falloff})");
            GD.Print($"    sun {elevation} deg: falloff {falloff:0.00}");
        }
    }

    [Test("Atmosphere LUTs: the sky view matches the C# reference sky at 5 directions within 3 %")]
    private static void AtmosphereSkyViewParity()
    {
        var air = Atmosphere.ReferenceAir;
        const float elevation = 30f;
        var (_, ms, sky, _) = BuildAtmosphereLuts(air, elevation);
        const int w = AtmosphereLutKernels.SkyViewWidth, h = AtmosphereLutKernels.SkyViewHeight;
        float r = Atmosphere.PlanetRadiusKm + 0.001f;
        var sun = SunAt(elevation);
        Func<float, float, Vector3> MultiScatter = MultiScatterSampler(ms);
        // The zenith, 22 deg up toward and away from the sun, 2 deg up to the side, the horizon toward the sun.
        (string Name, int X, int Y)[] texels = { ("zenith", 96, 0), ("22 toward", 10, 27), ("22 away", 180, 27), ("2 side", 136, 46), ("horizon toward", 20, 52) };
        foreach (var (name, x, y) in texels)
        {
            var (viewCos, lightCos) = Atmosphere.SkyViewLutParams((x + 0.5f) / w, (y + 0.5f) / h, r);
            float viewSin = Mathf.Sqrt(Mathf.Max(0f, 1f - viewCos * viewCos));
            var dir = new Vector3(viewSin * lightCos, viewCos, viewSin * Mathf.Sqrt(Mathf.Max(0f, 1f - lightCos * lightCos)));
            Vector3 expected = Atmosphere.SkyRadiance(air, r, dir, sun, AtmosphereLuts.SolarIrradiance, MultiScatter);
            Vector3 gpu = Texel(sky, w, x, y);
            float error = RelativeError(gpu, expected);
            GD.Print($"    sky view {name} (elevation {Mathf.RadToDeg(Mathf.Asin(viewCos)):0.0}): GPU {gpu} C# {expected}, {error * 100f:0.0} %");
            Check(error < 0.03f, $"{name}: GPU {gpu} vs C# {expected}");
        }
    }

    [Test("Atmosphere LUTs: the air LUTs once, the sky view and sky light each frame; none while disabled")]
    private async Task AtmosphereLutsDispatches()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var settings = main.GetNode<SceneSettings>("SceneSettings");
        AddChild(main);
        AtmosphereLuts? luts = null;
        try
        {
            for (int i = 0; i < 3; i++)
                await NextFrame();
            luts = settings.Luts!;
            int air = luts.AirBuilds, views = luts.SkyViewBuilds;
            for (int i = 0; i < 5; i++)
                await NextFrame();
            Check(air == 1, $"the air LUTs built {air} times, want once");
            Check(luts.AirBuilds == air, $"steady state: the air LUTs rebuilt ({luts.AirBuilds - air} times in 5 frames)");
            Check(luts.SkyViewBuilds - views >= 4, $"the sky view built {luts.SkyViewBuilds - views} times in 5 frames");
            for (int i = 0; i < 10 && AtmosphereLuts.SkyLight == null; i++)
                await NextFrame();
            Check(luts.SkyLightReads > 0 && AtmosphereLuts.SkyLight is { } light && light.CloudIrradiance.Y > 0f,
                $"the sky light read back ({luts.SkyLightReads} reads, {AtmosphereLuts.SkyLight})");
            luts.Enabled = false;
            await NextFrame();
            views = luts.SkyViewBuilds;
            for (int i = 0; i < 3; i++)
                await NextFrame();
            Check(luts.SkyViewBuilds == views, "disabled: no more dispatches");
        }
        finally
        {
            if (luts != null)
                luts.Enabled = true;
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    // ---- The aerial perspective (plan steps 7-8) ----

    /// <summary>The froxels built on a local device: camera 1 m up, the view-projection identity (column (x, y)
    /// looks along (ndc x, ndc y, 0.5)), the sun at <paramref name="sunElevationDeg"/> toward +x. With
    /// <paramref name="blackShadow"/> the clouds' shadow map is one opaque texel covering everything, strength 1.
    /// <paramref name="shadows"/> (default: with the black map) turns the cloud shadows on; without the black map they
    /// then read the lit placeholder. Also returns the MS LUT and the shadow loss read back.</summary>
    private static (float[] Aerial, float[] MultiScatter, float[] Loss) BuildAerial(AtmosphereParams air, float sunElevationDeg, Vector2 mist,
        bool blackShadow, bool? shadows = null, Vector3 moon = default, float moonShare = 0f)
    {
        RenderingDevice rd = RenderingServer.CreateLocalRenderingDevice();
        Check(rd != null, "no local RenderingDevice");
        AtmosphereLutKernels? k = AtmosphereLutKernels.Create(rd!, out string error);
        Rid shadow = default;
        try
        {
            Check(k != null, error);
            k!.SetParams(AtmosphereLutKernels.ParamBlock(air, Atmosphere.PlanetRadiusKm + 0.001f,
                Mathf.Sin(Mathf.DegToRad(sunElevationDeg)), AtmosphereLuts.SolarIrradiance));
            if (blackShadow)
                shadow = rd!.TextureCreate(new RDTextureFormat
                {
                    Width = 1, Height = 1, Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat,
                    UsageBits = RenderingDevice.TextureUsageBits.SamplingBit,
                }, new RDTextureView(), new Godot.Collections.Array<byte[]> { new byte[8] });
            var centre = new Vector4(0f, 0f, 0f, 0.5f);
            k.SetAerialParams(AtmosphereLutKernels.AerialBlock(Projection.Identity, SunAt(sunElevationDeg), AtmosphereLuts.AerialMaxKm,
                Vector3.Zero, AtmosphereLuts.AerialMargin, mist, AtmosphereLutKernels.CloudHeightKm, shadows ?? blackShadow, centre, centre, 1f, 0.5f,
                0, moon, Vector3.One * moonShare));
            k.DispatchAir();
            k.DispatchAerial(shadow, moonShare > 0f);
            rd!.Submit();
            rd.Sync();
            return (Halves(rd.TextureGetData(k.Aerial, 0)), Halves(rd.TextureGetData(k.MultiScatter, 0)), Halves(rd.TextureGetData(k.AerialShadowLoss, 0)));
        }
        finally
        {
            k?.Dispose();
            if (shadow.IsValid)
                rd!.FreeRid(shadow);
            rd!.Free();
        }
    }

    private const int AerialColumnX = 48, AerialColumnY = 27;

    /// <summary>Column (<see cref="AerialColumnX"/>, <see cref="AerialColumnY"/>)'s view direction (identity view-projection) and slice i's distance (km).</summary>
    private static Vector3 AerialDir()
    {
        float Ndc(int c, int n) => ((c + 0.5f) / n * 2f - 1f) * AtmosphereLuts.AerialMargin;
        return new Vector3(Ndc(AerialColumnX, AtmosphereLutKernels.AerialColumnsX), Ndc(AerialColumnY, AtmosphereLutKernels.AerialColumnsY), 0.5f).Normalized();
    }

    private static float AerialSliceKm(int i)
    {
        float f = (i + 0.5f) / AtmosphereLutKernels.AerialSlices;
        return AtmosphereLuts.AerialMaxKm * f * f;
    }

    private static Vector4 Froxel(float[] v, int x, int y, int z)
    {
        int at = ((z * AtmosphereLutKernels.AerialColumnsY + y) * AtmosphereLutKernels.AerialColumnsX + x) * 4;
        return new Vector4(v[at], v[at + 1], v[at + 2], v[at + 3]);
    }

    [Test("Aerial perspective: a froxel matches the C# model's in-scatter and transmittance at 1, 5 and 20 km within 5 %, with and without the valley mist")]
    private static void AerialPerspectiveParity()
    {
        var air = Atmosphere.ReferenceAir;
        const float elevation = 20f;
        Vector3 dir = AerialDir(), sun = SunAt(elevation);
        float r = Atmosphere.PlanetRadiusKm + 0.001f;
        foreach (Vector2 mist in new[] { Vector2.Zero, MistOf(50f, 0.005f) })
        {
            var (froxels, ms, _) = BuildAerial(air, elevation, mist, false);
            Func<float, float, Vector3> msAt = MultiScatterSampler(ms);
            foreach (int slice in new[] { 5, 12, 25 })
            {
                float d = AerialSliceKm(slice);
                var (l, t) = Atmosphere.AerialPerspective(air, r, dir, sun, AtmosphereLuts.SolarIrradiance, msAt, d, mist);
                Vector4 gpu = Froxel(froxels, AerialColumnX, AerialColumnY, slice);
                var gl = new Vector3(gpu.X, gpu.Y, gpu.Z);
                float meanT = (t.X + t.Y + t.Z) / 3f;
                float le = RelativeError(gl, l), te = Mathf.Abs(gpu.W - meanT) / meanT;
                GD.Print($"    aerial {d:0.0} km mist {mist.Y}: in-scatter GPU {gl} C# {l} ({le * 100f:0.0} %), T {gpu.W:0.0000} vs {meanT:0.0000}");
                Check(le < 0.05f && te < 0.05f, $"slice {slice} ({d} km, mist {mist}): GPU {gpu} vs C# {l}, {meanT}");
            }
        }
    }

    [Test("Aerial perspective: the valley mist thickens the air only below its ceiling")]
    private static void AerialMistOnlyBelow()
    {
        Vector2 mist = MistOf(20f, 0.005f);
        Check(Atmosphere.MistExtinction(0.021f, mist) == 0f && Atmosphere.MistExtinction(0.02f, mist) == 0f, "no mist at or above the ceiling");
        Check(Atmosphere.MistExtinction(0.0f, mist) > 0f && Atmosphere.MistExtinction(-0.05f, mist) > Atmosphere.MistExtinction(0.0f, mist), "mist below, thicker deeper");
        var air = Atmosphere.ReferenceAir;
        Vector3 Ms(float r, float mu) => Vector3.Zero;
        var sun = SunAt(30f);
        // A ray rising from 1 m: over a ceiling at -1 m the mist changes nothing; under one at 50 m it thickens.
        var level = new Vector3(0f, 0.02f, 1f).Normalized();
        float r = Atmosphere.PlanetRadiusKm + 0.001f;
        var (_, clear) = Atmosphere.AerialPerspective(air, r, level, sun, Vector3.One, Ms, 3f, default, 1f, 100);
        var (_, under) = Atmosphere.AerialPerspective(air, r, level, sun, Vector3.One, Ms, 3f, MistOf(-1f, 0.005f), 1f, 100);
        var (_, misty) = Atmosphere.AerialPerspective(air, r, level, sun, Vector3.One, Ms, 3f, MistOf(50f, 0.005f), 1f, 100);
        Check(clear.IsEqualApprox(under), $"a ceiling below the ray must not change it: {clear} vs {under}");
        Check(misty.X < clear.X * 0.9f, $"a ceiling above the ray must thicken it: {misty} vs {clear}");
    }

    [Test("Aerial perspective: under a fully shadowing cloud map the in-scatter is at most the multiple scattering's")]
    private static void AerialCloudShadowBound()
    {
        var air = Atmosphere.ReferenceAir;
        const float elevation = 20f;
        var (lit, ms, _) = BuildAerial(air, elevation, Vector2.Zero, false);
        var (shadowed, _, loss) = BuildAerial(air, elevation, Vector2.Zero, true);
        Func<float, float, Vector3> msAt = MultiScatterSampler(ms);
        Vector3 dir = AerialDir(), sun = SunAt(elevation);
        float r = Atmosphere.PlanetRadiusKm + 0.001f;
        foreach (int slice in new[] { 5, 12, 25 })
        {
            float d = AerialSliceKm(slice);
            var (msOnly, _) = Atmosphere.AerialPerspective(air, r, dir, sun, AtmosphereLuts.SolarIrradiance, msAt, d, default, 0f);
            Vector4 s = Froxel(shadowed, AerialColumnX, AerialColumnY, slice), l = Froxel(lit, AerialColumnX, AerialColumnY, slice);
            GD.Print($"    shadowed {d:0.0} km: {s.X:0.0000} (MS only {msOnly.X:0.0000}, lit {l.X:0.0000})");
            Check(s.X <= msOnly.X * 1.05f && s.Y <= msOnly.Y * 1.05f && s.Z <= msOnly.Z * 1.05f, $"slice {slice}: shadowed {s} over MS only {msOnly}");
            Check(s.X < l.X && Mathf.IsEqualApprox(s.W, l.W), $"slice {slice}: the shadow must dim only the in-scatter ({s} vs lit {l})");
            // The loss the sky subtracts is what the shadow took out: lit minus shadowed (half-float rounding).
            Vector4 o = Froxel(loss, AerialColumnX, AerialColumnY, slice);
            var want = new Vector3(l.X - s.X, l.Y - s.Y, l.Z - s.Z);
            Check(RelativeError(new Vector3(o.X, o.Y, o.Z), want) < 0.02f, $"slice {slice}: loss {o} vs lit - shadowed {want}");
        }
    }

    [Test("Aerial perspective: with the cloud shadows on but a clear map, the shadow loss is exactly 0 and the froxels match no shadows bit for bit")]
    private static void AerialShadowLossClearIsZero()
    {
        var air = Atmosphere.ReferenceAir;
        var (off, _, _) = BuildAerial(air, 20f, Vector2.Zero, false, false);
        var (on, _, loss) = BuildAerial(air, 20f, Vector2.Zero, false, true);
        int nonZero = 0, differ = 0;
        for (int i = 0; i < loss.Length; i++)
        {
            if ((i & 3) != 3 && loss[i] != 0f)
                nonZero++;
            if (on[i] != off[i])
                differ++;
        }
        Check(nonZero == 0, $"{nonZero} loss channels not 0 under a clear map");
        Check(differ == 0, $"{differ} froxel channels differ between a clear map and no shadows");
    }
}
