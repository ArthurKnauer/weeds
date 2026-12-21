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

    [Test("Sky model: old keeps the preset's sun, Hillaire takes it from the atmosphere")]
    private async Task SkyModelSun()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var canopy = main.GetNode<CanopyShadow>("Sun/CanopySun");
        var settings = main.GetNode<SceneSettings>("SceneSettings");
        AddChild(main);
        try
        {
            await NextFrame();
            Check(settings.SkyModel == SceneSettings.SkyModelKind.HandTuned, "the hand-tuned sky by default");
            settings.SunHours = 13f;
            settings.ApplyLighting(1);
            LightingPreset morning = settings.Lightings[1];
            Check(canopy.SunColor == morning.SunColor && canopy.TotalEnergy == morning.SunEnergy, "old: exactly the preset's sun");

            settings.SkyModel = SceneSettings.SkyModelKind.Hillaire;
            var (color, energy) = SceneSettings.PhysicalSun(SolarPosition.Direction(13f, settings.SunMonth, settings.SunLatitude), morning.Air);
            Check(canopy.SunColor.IsEqualApprox(color) && Mathf.IsEqualApprox(canopy.TotalEnergy, energy), "Hillaire: the atmosphere's sun");

            settings.SkyModel = SceneSettings.SkyModelKind.HandTuned;
            Check(canopy.SunColor == morning.SunColor && canopy.TotalEnergy == morning.SunEnergy, "back to old: the preset's sun again");
        }
        finally
        {
            settings.SkyModel = SceneSettings.SkyModelKind.HandTuned;
            settings.ApplyLighting(0);
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
