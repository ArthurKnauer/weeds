using System;
using Godot;

namespace Meadow.Tests;

// The physical sky's weather and exposure (docs/hillaire-sky-plan.md steps 9-10): the look's knobs
// mapped to the air, the blend between looks, the valley mist's source and the exposure curve.
public partial class TestRunner
{
    /// <summary>Single-scattering sky radiance (no multiple scattering, enough to compare hues).</summary>
    private static Vector3 SingleScatterSky(AtmosphereParams air, Vector3 dir, Vector3 sun) =>
        Atmosphere.SkyRadiance(air, Atmosphere.PlanetRadiusKm + 0.001f, dir, sun, AtmosphereLuts.SolarIrradiance, (_, _) => Vector3.Zero, 120);

    /// <summary>The horizon 3° up, summed toward, beside and away from the sun (the sky light's horizon texels and between).</summary>
    private static Vector3 HorizonSky(AtmosphereParams air, Vector3 sun)
    {
        float c = Mathf.Cos(Mathf.DegToRad(3f)), s = Mathf.Sin(Mathf.DegToRad(3f));
        return SingleScatterSky(air, new Vector3(c, s, 0f), sun) + SingleScatterSky(air, new Vector3(0f, s, c), sun) + SingleScatterSky(air, new Vector3(-c, s, 0f), sun);
    }

    private static float BlueOverRed(Vector3 c) => c.Z / c.X;

    [Test("Weather: more turbidity dims the midday sun and whitens the horizon; humidity whitens it too")]
    private static void WeatherTurbidity()
    {
        Vector3 noon = SunAt(60f);
        AtmosphereLook clear = AtmosphereLook.Default with { Turbidity = 2f }, hazy = AtmosphereLook.Default with { Turbidity = 6f };
        float clearSun = SceneSettings.PhysicalSun(noon, clear).Energy, hazySun = SceneSettings.PhysicalSun(noon, hazy).Energy;
        Check(hazySun < clearSun * 0.99f, $"turbidity 6 midday sun {hazySun} must be dimmer than turbidity 2's {clearSun}");
        float clearSpread = BlueOverRed(HorizonSky(AtmosphereParams.FromLook(clear), noon));
        float hazySpread = BlueOverRed(HorizonSky(AtmosphereParams.FromLook(hazy), noon));
        Check(hazySpread < clearSpread, $"turbidity 6 horizon b/r {hazySpread} must be whiter than turbidity 2's {clearSpread}");
        float dry = BlueOverRed(HorizonSky(AtmosphereParams.FromLook(AtmosphereLook.Default with { Humidity = 0.2f }), noon));
        float humid = BlueOverRed(HorizonSky(AtmosphereParams.FromLook(AtmosphereLook.Default with { Humidity = 0.8f }), noon));
        Check(humid < dry, $"humidity 0.8 horizon b/r {humid} must be whiter than humidity 0.2's {dry}");
    }

    [Test("Weather: smoke absorbs only with a coloured albedo and reddens the sun")]
    private static void WeatherSmoke()
    {
        Check(AtmosphereParams.FromLook(AtmosphereLook.Default).MieAbsorption == Vector3.Zero, "white smoke tint: no extra absorption");
        var smoky = AtmosphereLook.Default with { SmokeTint = new Color(0.9f, 0.75f, 0.55f) };
        Vector3 a = AtmosphereParams.FromLook(smoky).MieAbsorption;
        Check(a.X > 0f && a.X < a.Y && a.Y < a.Z, $"brown smoke absorbs blue most: {a}");
        var (clean, cleanEnergy) = SceneSettings.PhysicalSun(SunAt(20f), AtmosphereLook.Default);
        var (smoke, smokeEnergy) = SceneSettings.PhysicalSun(SunAt(20f), smoky);
        Check(smoke.B / smoke.R < clean.B / clean.R && smokeEnergy < cleanEnergy, $"smoky sun {smoke} x {smokeEnergy} redder and dimmer than {clean} x {cleanEnergy}");
        byte[] block = AtmosphereLutKernels.ParamBlock(AtmosphereParams.FromLook(smoky), Atmosphere.PlanetRadiusKm, 0.5f, Vector3.One);
        Check(Mathf.IsEqualApprox(BitConverter.ToSingle(block, 88), a.Z), "the GPU block carries the smoke's absorption (offset 80)");
    }

    [Test("Weather: the GPU transmittance with smoke matches the C# model within 0.5 % (above 1e-4)")]
    private static void WeatherSmokeParity() =>
        // Floor 1e-4: smoky blue at the horizon is ~1e-7, below fp16's resolution there.
        TransmittanceParity(AtmosphereParams.FromLook(WeatherPreset.All[Array.FindIndex(WeatherPreset.All, w => w.Name == "Smoky")].Look), 1e-4f);

    [Test("Weather: a blend is continuous, ends at the target and survives a change mid-blend")]
    private static void WeatherBlend()
    {
        AtmosphereLook clear = WeatherPreset.All[0].Look, smoky = WeatherPreset.All[^1].Look, humid = WeatherPreset.All[2].Look;
        var blend = new AtmosphereBlend(clear);
        blend.SetTarget(smoky, true);
        Check(blend.Current == clear, "a blend starts where the air is");
        const float dt = 1f / 60f;
        // Smoothstep's steepest slope is 1.5 per blend: a frame moves the turbidity at most 1.5 × Δ × dt / 3 s.
        float maxStep = 1.5f * Mathf.Abs(smoky.Turbidity - clear.Turbidity) * dt / AtmosphereBlend.Seconds * 1.01f;
        AtmosphereLook last = blend.Current;
        for (int frame = 0; frame < 90; frame++)
        {
            blend.Advance(dt);
            Check(Mathf.Abs(blend.Current.Turbidity - last.Turbidity) <= maxStep, $"frame {frame}: turbidity jumped {last.Turbidity} -> {blend.Current.Turbidity}");
            last = blend.Current;
        }
        blend.SetTarget(humid, true);
        Check(blend.Current == last, "a new target mid-blend starts from the air as it is, no jump");
        for (int frame = 0; frame < 200; frame++)
        {
            blend.Advance(dt);
            Check(Mathf.Abs(blend.Current.MistDensity - last.MistDensity) <= 1.5f * humid.MistDensity * dt / AtmosphereBlend.Seconds * 1.01f,
                $"frame {frame}: mist jumped {last.MistDensity} -> {blend.Current.MistDensity}");
            last = blend.Current;
        }
        Check(!blend.Blending && blend.Current == humid, $"after {AtmosphereBlend.Seconds} s the air is the target: {blend.Current}");
        blend.SetTarget(clear, false);
        Check(blend.Current == clear && !blend.Blending, "without a blend the air is the target at once");
    }

    [Test("Weather: the presets differ only in the air's knobs, each visibly")]
    private static void WeatherPresetsDiffer()
    {
        var airs = new System.Collections.Generic.List<AtmosphereParams> { AtmosphereParams.FromLook(AtmosphereLook.Default) };
        foreach (WeatherPreset w in WeatherPreset.All)
        {
            Check(w.Look.Tint == Colors.White, $"{w.Name}: no artistic tint, only physics");
            AtmosphereParams air = AtmosphereParams.FromLook(w.Look);
            foreach (AtmosphereParams other in airs)
                Check(Mathf.Abs(air.MieScattering / other.MieScattering - 1f) > 0.2f || air.MieAbsorption != other.MieAbsorption || w.Look.MistDensity > 0f,
                    $"{w.Name}: its air must differ from the others'");
            airs.Add(air);
        }
        Check(WeatherPreset.Names[0] == WeatherPreset.FromLighting && WeatherPreset.Names.Length == WeatherPreset.All.Length + 1, "weather 0 is the lighting preset's air");
    }

    [Test("Weather: the valley mist comes from the look, else from the valley-mist toggle")]
    private static void WeatherMist()
    {
        var misty = AtmosphereLook.Default with { MistHeight = 2f, MistDensity = 6f };
        Check(SceneSettings.MistFor(misty, false, 0f) == new Vector2(0.002f, 6f), "the look's mist: ceiling in km, extinction km⁻¹");
        Check(SceneSettings.MistFor(AtmosphereLook.Default, false, 0.005f).Y == 0f, "no look mist, toggle off: none");
        Check(Mathf.IsEqualApprox(SceneSettings.MistFor(AtmosphereLook.Default, true, 0.005f).Y, 5f), "no look mist, toggle on: its 0.005 /m as 5 km⁻¹");
    }

    [Test("Exposure over the day: monotonic either side of twilight, continuous, fixed by the sun alone")]
    private static void DayExposureCurve()
    {
        float previous = float.NaN;
        for (float e = -20f; e <= 90f; e += 0.1f)
        {
            float x = DayExposure.At(e);
            if (!float.IsNaN(previous))
            {
                Check(Mathf.Abs(previous - x) < 0.08f, $"exposure jumps at {e} deg: {previous} -> {x}");
                if (e > DayExposure.PeakDeg + 0.05f)
                    Check(x <= previous + 1e-4f, $"by day exposure must not rise with the sun: {x} at {e} deg after {previous}");
                else
                    Check(x >= previous - 1e-4f, $"into the night exposure must not rise as the sun sinks: {x} at {e} deg after {previous}");
            }
            Check(x >= 1f && x <= 8f, $"exposure {x} at {e} deg out of range");
            previous = x;
        }
        Check(DayExposure.At(65f) < DayExposure.At(7.8f) && DayExposure.At(7.8f) < DayExposure.At(1.7f), "noon < golden < sunset");
        Check(DayExposure.At(-30f) < 1.5f, "the moonlit night is near the scene's own exposure");
        Check(Mathf.IsEqualApprox(DayExposure.Elevation(SunAt(30f)), 30f), "elevation of a direction");
    }
}
