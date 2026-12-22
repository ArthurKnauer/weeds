using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the day's exposure curve (scripts/DayExposure.cs); marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>The luminance of a white, flat, open ground before any exposure (pre-exposure and camera divided out)
    /// along an evening: the sun's and the moon's direct light and the sky's irradiance / π (the GPU LUTs, lit at a
    /// gain that keeps them inside half floats).</summary>
    private static (float Elevation, float Luminance)[] EveningLight(float[] hours, float month, float latitude, float moonAge, bool direct = true)
    {
        var air = Atmosphere.ReferenceAir;
        float radius = Atmosphere.PlanetRadiusKm + 0.001f;
        float phase = SkyEphemeris.MoonOverSun(SkyEphemeris.PhaseAngleDeg(moonAge));
        var result = new (float, float)[hours.Length];
        RenderingDevice rd = RenderingServer.CreateLocalRenderingDevice();
        AtmosphereLutKernels? k = AtmosphereLutKernels.Create(rd, out string error);
        try
        {
            Check(k != null, error);
            for (int i = 0; i < hours.Length; i++)
            {
                Vector3 sun = SolarPosition.Direction(hours[i], month, latitude);
                Vector3 moon = SkyEphemeris.MoonDirection(hours[i], month, latitude, moonAge);
                float elevation = DayExposure.Elevation(sun);
                float gain = Mathf.Pow(10f, Mathf.Clamp(-elevation * 0.4f, 0f, 5f));
                Vector3 solar = Mathf.Pi * Atmosphere.K * Atmosphere.W * gain, moonSolar = solar * SkyEphemeris.MoonTint * phase;
                Vector3 frame = AtmosphereLutKernels.MoonInSunFrame(sun, moon);
                k!.SetParams(AtmosphereLutKernels.ParamBlock(air, radius, sun.Y, solar, AtmosphereLutKernels.CloudHeightKm, frame, moonSolar, 1f));
                k.DispatchAir();
                k.DispatchSkyView();
                k.DispatchSkyViewMoon(AtmosphereLutKernels.ParamBlock(air, radius, frame.Y, moonSolar));
                k.DispatchAmbient(true);
                rd.Submit();
                rd.Sync();
                float sky = Atmosphere.Luminance(AtmosphereSkyLight.FromTexels(Halves(rd.TextureGetData(k.Ambient, 0))).GroundIrradiance) / Mathf.Pi / gain;
                Vector3 beams = Atmosphere.K * (Atmosphere.SunAtGround(air, sun, Atmosphere.SunHeightKm) * Mathf.Max(sun.Y, 0f)
                    + Atmosphere.SunAtGround(air, moon, Atmosphere.SunHeightKm) * SkyEphemeris.MoonTint * phase * Mathf.Max(moon.Y, 0f));
                result[i] = (elevation, sky + Atmosphere.Luminance(beams) * (direct ? 1f : 0f));
            }
        }
        finally
        {
            k?.Dispose();
            rd.Free();
        }
        return result;
    }

    /// <summary>December evening under a full moon: the sun sinks from 2° to 61° below the horizon, through every
    /// height the curve has; the moon rises as it sinks.</summary>
    private static float[] LongEvening()
    {
        var hours = new float[120];
        for (int i = 0; i < hours.Length; i++)
            hours[i] = 15.5f + i * 0.03f;
        return hours;
    }

    /// <summary>What a white ground shows, lit by <paramref name="skyLight"/>: Godot counts the camera's multiplier
    /// twice in the sky's ambient (see <see cref="DayExposure"/>).</summary>
    private static float ShownInSkyLight(float skyLight, float elevation) =>
        skyLight * DayExposure.PreExposure(elevation) * DayExposure.Camera(elevation) * DayExposure.Camera(elevation);

    [Test("Exposure: from sunset the sky-lit ground only darkens, without a cliff, to a dim night (the model's light x the curve)")]
    private static void ExposureEveningFalls()
    {
        // Lit by the sky alone (no direct moon): what the shaded meadow gets, the darkest part of the picture.
        float previous = float.PositiveInfinity, darkest = float.PositiveInfinity, atSunset = 0f, night = 0f;
        foreach (var (e, light) in EveningLight(LongEvening(), 12f, 52f, SkyEphemeris.FullMoonAge, false))
        {
            float shown = ShownInSkyLight(light, e);
            if (e > 0f)
                atSunset = shown;
            // Once the sun's last light is gone the moon climbs and the night slowly brightens with it.
            if (e > -13f)
            {
                // 4 %: ripple between the curve's knots, under a grey level.
                Check(shown <= darkest * 1.04f, $"the picture brightens at {e:0.0} deg: {darkest} -> {shown}");
                darkest = Mathf.Min(darkest, shown);
                Check(float.IsPositiveInfinity(previous) || shown >= previous * 0.86f, $"the picture drops at {e:0.0} deg: {previous} -> {shown}");
                night = shown;
            }
            else
                Check(shown < atSunset * 0.5f, $"night at {e:0.0} deg as bright as sunset: {shown} vs {atSunset}");
            previous = shown;
        }
        GD.Print($"    sky-lit ground: sunset {atSunset:0.0000}, night {night:0.0000}");
        Check(night > atSunset * 0.15f && night < atSunset * 0.4f, $"night {night} not dim but readable beside sunset's {atSunset}");
    }

    [Test("Exposure: monotonic, without jumps, and only one of the camera and the pre-exposure moves at a time")]
    private static void ExposureOneAtATime()
    {
        float camera = float.PositiveInfinity, pre = float.PositiveInfinity;
        for (float e = -40f; e <= 90f; e += 0.1f)
        {
            float c = DayExposure.Camera(e), p = DayExposure.PreExposure(e);
            if (!float.IsPositiveInfinity(camera))
            {
                Check(c <= camera + 1e-5f && p <= pre * 1.00001f, $"exposure must not rise with the sun: at {e} deg {camera} x {pre} -> {c} x {p}");
                Check(c > camera - 0.08f && p > pre * 0.75f, $"exposure jumps at {e} deg: {camera} x {pre} -> {c} x {p}");
            }
            Check(e >= 0f ? p == 1f : c == DayExposure.CameraTable[0].Exposure, $"camera {c} and pre-exposure {p} both at work at {e} deg");
            Check(e < 0f || DayExposure.PreExposure(e, 2f) == 1f, "the night's brightness must not touch the day");
            (camera, pre) = (c, p);
        }
        Check(Mathf.Abs(DayExposure.PreExposure(-20f, 2f) / DayExposure.PreExposure(-20f) - 2f) < 1e-4f, "night brightness in full by night");
        Check(Mathf.IsEqualApprox(DayExposure.Elevation(SunAt(30f)), 30f), "elevation of a direction");
    }

    [Test("Eye adaptation: a level view is left alone, others move within the range, the way the engine reads the limits")]
    private static void EyeAdaptationRange()
    {
        const float stops = 0.6f;
        for (float e = -30f; e <= 70f; e += 5f)
        {
            float key = EyeAdaptation.Key(e);
            Check(Mathf.IsEqualApprox(EyeAdaptation.SettledGain(key, key, stops), 1f), $"the key's own brightness must keep the curve's exposure at {e} deg");
            Check(EyeAdaptation.SettledGain(key * 0.8f, key, stops) > 1f && EyeAdaptation.SettledGain(key * 1.2f, key, stops) < 1f, "darker views open, brighter ones close");
            foreach (float mean in new[] { 0f, key / 100f, key * 100f })
                Check(Mathf.Abs(Mathf.Log(EyeAdaptation.SettledGain(mean, key, stops)) / Mathf.Log(2f)) < stops + 1e-3f, $"out of range for a view of {mean}");

            using var attributes = new CameraAttributesPractical();
            EyeAdaptation.Apply(attributes, key, stops, 0.5f);
            // Godot's own conversion (camera_attributes.cpp).
            float min = attributes.AutoExposureMinSensitivity * (12.5f / 100f) / attributes.ExposureSensitivity;
            float max = attributes.AutoExposureMaxSensitivity * (12.5f / 100f) / attributes.ExposureSensitivity;
            Check(Mathf.Abs(attributes.AutoExposureScale / min / Mathf.Pow(2f, stops) - 1f) < 1e-3f
                && Mathf.Abs(attributes.AutoExposureScale / max * Mathf.Pow(2f, stops) - 1f) < 1e-3f, $"limits {min}..{max} around {attributes.AutoExposureScale}");
        }
        Check(Mathf.IsEqualApprox(EyeAdaptation.Key(-20f, 2f), 2f * EyeAdaptation.Key(-20f)), "a brighter night is metered as one");
    }

    [Test("Eye adaptation: off in tests, on by its switch, only with the day's curve")]
    private async Task EyeAdaptationSwitch()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var settings = main.GetNode<SceneSettings>("SceneSettings");
        AddChild(main);
        try
        {
            for (int i = 0; i <= EyeAdaptation.WarmUpFrames; i++)
                await NextFrame();
            var env = main.GetNode<WorldEnvironment>("WorldEnvironment");
            bool Adapts() => env.CameraAttributes is { AutoExposureEnabled: true };
            Check(!settings.EyeAdaptation && !Adapts(), "off where runs must repeat");
            float curve = env.CameraAttributes!.ExposureMultiplier;
            settings.EyeAdaptation = true;
            Check(Adapts() && env.CameraAttributes!.ExposureMultiplier == curve, "on: auto exposure around the curve's exposure");
            settings.Exposure = DayExposure.Mode.Fixed;
            Check(!Adapts(), "not with a fixed exposure");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
