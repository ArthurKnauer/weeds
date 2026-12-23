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
    private static (float Elevation, float Luminance, Vector3 Color)[] EveningLight(float[] hours, float month, float latitude, float moonAge, bool direct = true)
    {
        var air = Atmosphere.ReferenceAir;
        float radius = Atmosphere.PlanetRadiusKm + 0.001f;
        float phase = SkyEphemeris.MoonOverSun(SkyEphemeris.PhaseAngleDeg(moonAge));
        var result = new (float, float, Vector3)[hours.Length];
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
                Vector3 sky = AtmosphereSkyLight.FromTexels(Halves(rd.TextureGetData(k.Ambient, 0))).GroundIrradiance / (Mathf.Pi * gain);
                Vector3 beams = Atmosphere.K * (Atmosphere.SunAtGround(air, sun, Atmosphere.SunHeightKm) * Mathf.Max(sun.Y, 0f)
                    + Atmosphere.SunAtGround(air, moon, Atmosphere.SunHeightKm) * SkyEphemeris.MoonTint * phase * Mathf.Max(moon.Y, 0f));
                Vector3 light = sky + beams * (direct ? 1f : 0f);
                result[i] = (elevation, Atmosphere.Luminance(light), light);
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

    /// <summary>What a white ground shows, lit by <paramref name="skyLight"/>: both gains once
    /// (<see cref="SurfaceAmbientOnce"/> checks that Godot shows it so).</summary>
    private static float ShownInSkyLight(float skyLight, float elevation, float sunsetBrightness = 1f, float nightBrightness = 1f) =>
        skyLight * DayExposure.PreExposure(elevation, nightBrightness, sunsetBrightness) * DayExposure.Camera(elevation);

    [Test("Exposure: from sunset the sky-lit ground only darkens, without a cliff, to a dim night (the model's light x the curve)")]
    private static void ExposureEveningFalls()
    {
        // Lit by the sky alone (no direct moon): what the shaded meadow gets, the darkest part of the picture.
        float previous = float.PositiveInfinity, darkest = float.PositiveInfinity, atSunset = 0f, night = 0f;
        foreach (var (e, light, _) in EveningLight(LongEvening(), 12f, 52f, SkyEphemeris.FullMoonAge, false))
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

    [Test("Default brightness: with the game's own sunset and night settings the evening only darkens, without a cliff")]
    private static void DefaultEveningFalls()
    {
        var settings = new SceneSettings();
        (float sunset, float night) = (settings.SunsetBrightness, settings.NightBrightness);
        settings.Free();
        float previous = float.PositiveInfinity, darkest = float.PositiveInfinity, rise = 0f, drop = 1f, atSunset = 0f;
        foreach (var (e, light, _) in EveningLight(LongEvening(), 12f, 52f, SkyEphemeris.FullMoonAge, false))
        {
            if (e <= -13f)
                break;
            float shown = ShownInSkyLight(light, e, sunset, night);
            if (e > 0f)
                atSunset = shown;
            rise = Mathf.Max(rise, shown / darkest);
            if (!float.IsPositiveInfinity(previous))
                drop = Mathf.Min(drop, shown / previous);
            darkest = Mathf.Min(darkest, shown);
            previous = shown;
        }
        GD.Print($"    sunset x{sunset}, night x{night}: ground {atSunset:0.0000} -> {darkest:0.0000}, most it rises x{rise:0.000}, steepest step x{drop:0.000}");
        Check(rise <= 1.04f, $"the evening brightens again: x{rise}");
        Check(drop >= 0.83f, $"the picture drops at once: x{drop}"); // the darker night falls faster than the curve's own (.86)
        Check(darkest < atSunset * 0.4f, $"night {darkest} not dark beside sunset's {atSunset}");
    }

    [Test("Sunset brightness: the evening only darkens over its whole range, day and night are left alone, no jumps")]
    private static void SunsetBrightnessRange()
    {
        var evening = EveningLight(LongEvening(), 12f, 52f, SkyEphemeris.FullMoonAge, false);
        for (float b = DayExposure.MinSunsetBrightness; b <= DayExposure.MaxSunsetBrightness + 1e-4f; b += 0.05f)
        {
            // From the horizon down as ExposureEveningFalls has it; above it the sun itself still lights the meadow.
            float previous = float.PositiveInfinity, darkest = float.PositiveInfinity, rise = 0f, drop = 1f;
            foreach (var (e, light, _) in evening)
            {
                if (e <= -13f)
                    break;
                float shown = ShownInSkyLight(light, e, b);
                rise = Mathf.Max(rise, shown / darkest);
                if (!float.IsPositiveInfinity(previous))
                    drop = Mathf.Min(drop, shown / previous);
                Check(shown <= darkest * 1.04f, $"sunset brightness {b:0.00}: the picture brightens at {e:0.0} deg: {darkest} -> {shown}");
                Check(float.IsPositiveInfinity(previous) || shown >= previous * 0.86f, $"sunset brightness {b:0.00}: the picture drops at {e:0.0} deg: {previous} -> {shown}");
                darkest = Mathf.Min(darkest, shown);
                previous = shown;
            }
            foreach (float e in new[] { -40f, DayExposure.NightDeg, DayExposure.SunsetUntilDeg, DayExposure.SunsetFromDeg, 13.5f, 60f })
                Check(DayExposure.PreExposure(e, 1f, b) == DayExposure.PreExposure(e), $"it must not touch day or night: {e} deg at {b}");
            Check(Mathf.Abs(DayExposure.PreExposure(0f, 1f, b) / DayExposure.PreExposure(0f) / b - 1f) < 1e-4f, "in full at the horizon");
            float last = DayExposure.SunsetGain(-15f, b);
            for (float e = -15f; e <= 15f; e += 0.1f)
            {
                float g = DayExposure.SunsetGain(e, b);
                Check(Mathf.Abs(Mathf.Log(g / last)) < 0.025f, $"it jumps at {e} deg: {last} -> {g}");
                last = g;
            }
            GD.Print($"    x{b:0.00}: most it rises over the darkest so far x{rise:0.000}, steepest step x{drop:0.000}");
        }
    }

    /// <summary>The dark adaptation's gain and the light on the grass (lux: twilight, moon and stars) as the scene has them.</summary>
    private static (float Gain, float Lux) DarkGain(float hours, float month, float latitude, float moonAge, float strength = 1f)
    {
        float moonOverSun = SkyEphemeris.MoonOverSun(SkyEphemeris.PhaseAngleDeg(moonAge));
        Vector3 moon = SkyEphemeris.MoonDirection(hours, month, latitude, moonAge);
        float e = DayExposure.Elevation(SolarPosition.Direction(hours, month, latitude));
        return (SceneSettings.DarkGain(e, moon, moonOverSun, AtmosphereLook.Default, strength),
            DayExposure.TwilightOnGrass * DayExposure.Interpolate(DayExposure.SkyLuxTable, e, true) + SceneSettings.MoonGroundLux(moon, moonOverSun, AtmosphereLook.Default) + NightSky.StarlightLux);
    }

    [Test("Dark adaptation: 1 in full moonlight, 26 under the stars, monotonic in the moonlight, off at 0 and by day")]
    private static void DarkAdaptationGain()
    {
        const float night = -30f, stars = NightSky.StarlightLux;
        float table = SceneSettings.MoonGroundLux(DayExposure.TableMoon(night), SkyEphemeris.MoonOverSun(0f), AtmosphereLook.Default);
        float most = DayExposure.DarkAdaptation(0f, table, night);
        Check(Mathf.Abs(most / DayExposure.MaxDarkAdaptation - 1f) < 0.03f, $"the stars alone open it in full: {most}, the ratio {(table + stars) / stars} (DarkestRatio)");
        Check(DayExposure.DarkAdaptation(table, table, night) == 1f && DayExposure.DarkAdaptation(1f, table, night) == 1f, "the table's own light and more leave it");
        const float step = 1e-5f;
        float last = most;
        for (float lux = step; lux < 0.1f; lux += step)
        {
            float g = DayExposure.DarkAdaptation(lux, table, night);
            Check(g >= 1f && g <= last && g > last * 0.98f, $"gain {last} -> {g} as the moonlight grows to {lux} lux");
            Check(g * (lux + stars) >= last * (lux - step + stars) * 0.9999f, $"less light looks brighter at {lux} lux");
            last = g;
        }
        foreach (float lux in new[] { 0f, 0.001f, 0.2f })
        {
            for (float e = -40f; e < 90f; e += 0.5f)
            {
                Check(DayExposure.DarkAdaptation(lux, table, e, 0f) == 1f, "strength 0 is the exposure as it was");
                Check(e < 0f || DayExposure.DarkAdaptation(lux, table, e) == 1f, $"no moon matters at {e} deg");
            }
            Check(Mathf.Abs(DayExposure.DarkAdaptation(lux, table, night, 0.5f) / Mathf.Sqrt(DayExposure.DarkAdaptation(lux, table, night)) - 1f) < 1e-4f, "half the strength is half the stops");
        }
    }

    [Test("Dark adaptation: a full moon's night keeps its exposure in any season; over any day it moves no faster than the light")]
    private static void DarkAdaptationOverDays()
    {
        float worst = 0f, worstShown = 0f;
        foreach (float latitude in new[] { 52f, 30f, 0f, -35f })
            foreach (float month in new[] { 0f, 3f, 6f, 9f, 11.8f })
                foreach (float age in new[] { 0f, 3f, 7.4f, 11f, SkyEphemeris.FullMoonAge, 18f, 22f, 26f })
                {
                    var last = DarkGain(0f, month, latitude, age);
                    for (int minute = 1; minute <= 24 * 60; minute++)
                    {
                        var now = DarkGain(minute / 60f, month, latitude, age);
                        Check(age != SkyEphemeris.FullMoonAge || now.Gain == 1f, $"full moon, month {month}, latitude {latitude}, minute {minute}: gain {now.Gain}");
                        // The gain only answers the light: against it, and by less.
                        float gain = Mathf.Abs(Mathf.Log(now.Gain / last.Gain)), light = Mathf.Abs(Mathf.Log(now.Lux / last.Lux));
                        Check(gain <= light + 0.02f, $"month {month}, latitude {latitude}, moon {age}, minute {minute}: gain x{Mathf.Exp(gain)}, light x{Mathf.Exp(light)}");
                        worst = Mathf.Max(worst, gain);
                        worstShown = Mathf.Max(worstShown, light);
                        last = now;
                    }
                }
        GD.Print($"    fastest a minute of the day: the gain x{Mathf.Exp(worst):0.00}, the light x{Mathf.Exp(worstShown):0.00}");
    }

    [Test("Dark adaptation: the sky light it reckons with is the model's; a moonless evening settles into a starlit night without a hump")]
    private static void DarkAdaptationEvening()
    {
        float darkest = float.PositiveInfinity, atSunset = 0f, night = 0f, worst = 0f;
        foreach (var (e, light, _) in EveningLight(LongEvening(), 12f, 52f, 0f, false))
        {
            float lux = light * Purkinje.SunIlluminanceLux / Atmosphere.ReferenceSunEnergy, table = DayExposure.Interpolate(DayExposure.SkyLuxTable, e, true);
            float error = Mathf.Abs(table - lux) / (lux + NightSky.StarlightLux);
            worst = Mathf.Max(worst, error);
            Check(error < 0.12f, $"SkyLuxTable at {e:0.00} deg: {table} lux, the model {lux}");
            float gain = SceneSettings.DarkGain(e, SunAt(-60f), 0f, AtmosphereLook.Default, 1f);
            float shown = ShownInSkyLight(DayExposure.TwilightOnGrass * light + NightSky.StarlightRadiance, e) * gain;
            if (e > 0f)
                atSunset = shown;
            Check(shown <= darkest * 1.3f, $"the evening brightens at {e:0.0} deg: {darkest} -> {shown}");
            darkest = Mathf.Min(darkest, shown);
            night = shown;
        }
        GD.Print($"    sky-lit grass: sunset {atSunset:0.0000}, darkest {darkest:0.0000}, starlit night {night:0.0000}; SkyLuxTable within {worst * 100f:0} %");
        Check(night > atSunset * 0.05f && night < atSunset * 0.2f, $"starlit night {night} not dim but readable beside sunset's {atSunset}");
    }

    [Test("Starlight: the sky that lights the scene is as bright as the one drawn (NIGHT_GLOW, within 30 %)")]
    private static void StarlightMatchesGlow()
    {
        float glow = 1.9e-9f * Atmosphere.Luminance(Mathf.Pi * Atmosphere.K * Atmosphere.W);
        GD.Print($"    starlight {NightSky.StarlightRadiance:0.00e0}, drawn glow {glow:0.00e0}");
        Check(FileAccess.GetFileAsString("res://shaders/sky.gdshader").Contains("NIGHT_GLOW = 1.9e-9;"), "NIGHT_GLOW changed: change it here");
        Check(Mathf.Abs(NightSky.StarlightRadiance / glow - 1f) < 0.3f, $"starlight {NightSky.StarlightRadiance} vs the drawn glow {glow}");
        Check(Mathf.IsEqualApprox(NightSky.StarlightRadiance * Purkinje.CdPerUnit(1f) * Mathf.Pi, NightSky.StarlightLux), "in the Purkinje shift's units");
    }

    [Test("Exposure: monotonic, without jumps; the camera moves by day only, the pre-exposure from a low sun down")]
    private static void ExposureMonotonic()
    {
        float camera = float.PositiveInfinity, pre = float.PositiveInfinity;
        for (float e = -40f; e <= 90f; e += 0.1f)
        {
            float c = DayExposure.Camera(e), p = DayExposure.PreExposure(e);
            if (!float.IsPositiveInfinity(camera))
            {
                // Together: the sunset's own share may let the pre-exposure stand still where the camera moves.
                Check(c <= camera + 1e-5f && c * p <= camera * pre * 1.00001f, $"exposure must not rise with the sun: at {e} deg {camera} x {pre} -> {c} x {p}");
                Check(c > camera - 0.08f && p > pre * 0.75f, $"exposure jumps at {e} deg: {camera} x {pre} -> {c} x {p}");
            }
            Check(e < 20f || p == 1f, $"pre-exposure {p} under a high sun ({e} deg)");
            Check(e > 0f || c == DayExposure.CameraTable[0].Exposure, $"the camera {c} moves below the horizon ({e} deg)");
            Check(e < 0f || DayExposure.PreExposure(e, 2f) == p, "the night's brightness must not touch the day");
            (camera, pre) = (c, p);
        }
        Check(Mathf.Abs(DayExposure.PreExposure(-20f, 2f) / DayExposure.PreExposure(-20f) - 2f) < 1e-4f, "night brightness in full by night");
        Check(Mathf.IsEqualApprox(DayExposure.Elevation(SunAt(30f)), 30f), "elevation of a direction");
    }

    [Test("Camera exposure: a surface's sky light and reflections count it once, and match the far ground's light")]
    private async Task SurfaceAmbientOnce()
    {
        // Godot 4.8 counts the multiplier twice; the sky shader divides one out (camera_exposure). Rendered: a white matt
        // floor and a metal one under the scene's own sky, in a world without lights, tonemap linear, read as half floats.
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var settings = main.GetNode<SceneSettings>("SceneSettings");
            var sky = (ShaderMaterial)main.GetNode<WorldEnvironment>("WorldEnvironment").Environment.Sky.SkyMaterial;
            (settings.SunMonth, settings.SunLatitude, settings.Exposure) = (6f, 52f, DayExposure.Mode.Fixed);
            foreach (float hours in new[] { 13f, 20.5f, 23f })
            {
                settings.SunHours = hours;
                float mattAtOne = 0f, metalAtOne = 0f;
                foreach (float m in new[] { 1f, 2f, 3.2f })
                {
                    settings.FixedExposure = m;
                    settings.SunHours = hours; // applies it
                    for (int i = 0; i < 8; i++)
                        await NextFrame();
                    Check(Mathf.IsEqualApprox(SceneSettings.CameraExposure, m), $"camera_exposure {SceneSettings.CameraExposure}, the camera has {m}");
                    float matt = await FloorUnderSky(sky, m, 0f), metal = await FloorUnderSky(sky, m, 1f);
                    float far = Atmosphere.Luminance(AtmosphereLuts.SkyLight!.Value.GroundIrradiance / Mathf.Pi) * m;
                    GD.Print($"    {hours} h, multiplier {m}: matt floor {matt:0.00000}, far ground {far:0.00000}, metal {metal:0.00000}");
                    if (m == 1f)
                        (mattAtOne, metalAtOne) = (matt, metal);
                    Check(matt > 1e-5f && Mathf.Abs(matt / mattAtOne / m - 1f) < 0.02f, $"ambient at {hours} h: {mattAtOne} -> {matt} for a multiplier of {m}");
                    Check(metal > 1e-5f && Mathf.Abs(metal / metalAtOne / m - 1f) < 0.02f, $"reflections at {hours} h: {metalAtOne} -> {metal} for a multiplier of {m}");
                    // By night the last twilight is a thin band on the horizon, which Godot's blurred radiance map spreads: +20 % at 23 h.
                    Check(Mathf.Abs(matt / far - 1f) < (hours > 22f ? 0.25f : 0.1f), $"near and far ground differ at {hours} h, multiplier {m}: {matt} vs {far}");
                }
            }
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    /// <summary>The luminance of a white floor (matt, or metal at <paramref name="metallic"/> 1) seen from above in a
    /// world of its own with nothing but <paramref name="skyMaterial"/>, at a camera multiplier.</summary>
    private async Task<float> FloorUnderSky(ShaderMaterial skyMaterial, float multiplier, float metallic)
    {
        var viewport = new SubViewport
        {
            OwnWorld3D = true, Size = new Vector2I(64, 64), UseHdr2D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        using var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = skyMaterial, ProcessMode = Sky.ProcessModeEnum.Quality },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky, ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
        };
        viewport.AddChild(new WorldEnvironment { Environment = environment, CameraAttributes = new CameraAttributesPractical { ExposureMultiplier = multiplier } });
        viewport.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(100f, 100f) },
            // Godot fades reflections where the ambient light is dim, by its absolute value: off, to see the map itself.
            MaterialOverride = new StandardMaterial3D { DisableSpecularOcclusion = true, AlbedoColor = Colors.White, Roughness = metallic > 0f ? 0.3f : 1f, Metallic = metallic, MetallicSpecular = metallic },
        });
        viewport.AddChild(new Camera3D { Position = new Vector3(0f, 5f, 0f), RotationDegrees = new Vector3(-90f, 0f, 0f), Current = true });
        AddChild(viewport);
        try
        {
            for (int i = 0; i < 6; i++)
                await NextFrame();
            using Image image = viewport.GetTexture().GetImage();
            Check(image.GetFormat() is Image.Format.Rgbah or Image.Format.Rgbh, $"not an HDR image: {image.GetFormat()}");
            Color c = image.GetPixel(32, 32);
            return Atmosphere.Luminance(new Vector3(c.R, c.G, c.B));
        }
        finally
        {
            RemoveChild(viewport);
            viewport.Free();
        }
    }

    [Test("Clouds and haze: the camera's exposure in full at 1, none at 0, in stops between; both read the one value")]
    private static void OwnRadianceExposure()
    {
        foreach (float m in new[] { 1f, 1.1f, 3.2f })
        {
            Check(SceneSettings.OwnRadianceExposureOf(m, 0f) == 1f && SceneSettings.OwnRadianceExposureOf(m, 1f) == m, $"the ends at {m}");
            Check(Mathf.IsEqualApprox(SceneSettings.OwnRadianceExposureOf(m, 0.5f), Mathf.Sqrt(m)), $"half the stops at {m}");
        }
        Check(FileAccess.GetFileAsString("res://shaders/haze.gdshaderinc").Contains("ap.rgb * own_radiance_exposure"), "the haze's in-scatter takes it");
        Check(FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3HostHaze.glslinc").Contains("return cloud * params.aerial_extinction.w"), "the clouds take it after their haze");
        Check(FileAccess.GetFileAsString("res://addons/SunshineClouds3/SunshineClouds3.gd").Contains("encode_float(732, meadow_exposure)"), "written where the shader reads it");
    }

    [Test("F7: the rows of the dark, starlight, cloud exposure and long sun path controls reach what they set, with their defaults")]
    private async Task ExposureControlRows()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        TuningKit.TuningState state = main.GetNode<GameTuningPanel>("Hud/TuningPanel").State;
        try
        {
            await NextFrame();
            var settings = main.GetNode<SceneSettings>("SceneSettings");
            Check(settings.SunsetBrightness == 0.6f && settings.NightBrightness == 0.25f && settings.DarkAdaptation == 1f && settings.Starlight == 1f && settings.CloudHazeExposure == 1f, "the defaults");
            Check(!state.Value("clouds3:light_cache").AsBool() && !VolumetricClouds3.Default("light_cache").AsBool(), "the long sun path is off by default");
            state.Set("SceneSettings:DarkAdaptation", 0.25);
            state.Set("SceneSettings:Starlight", 2.0);
            settings.SunHours = 20.25f; // the sun on the horizon
            float sunset = AtmosphereLuts.PreExposure;
            state.Set("SceneSettings:SunsetBrightness", 1.5);
            Check(Mathf.Abs(AtmosphereLuts.PreExposure / sunset - 1.5f / 0.6f) < 0.02f, $"a brighter sunset at once: {sunset} -> {AtmosphereLuts.PreExposure}");
            state.Set("SceneSettings:CloudHazeExposure", 0.0);
            var blue = main.GetNode<PurkinjeShift>("Player/Head/Camera3D/PurkinjeShift");
            Check(blue.Strength == 0.6f, "the night blue's default");
            state.Set("Player/Head/Camera3D/PurkinjeShift:Strength", 0.5);
            Check(blue.Strength == 0.5f, "the night blue row sets it");
            state.Set("clouds3:light_cache", true);
            Check(settings.DarkAdaptation == 0.25f && settings.Starlight == 2f && SceneSettings.OwnRadianceExposure == 1f, "the rows set them");
            var effects = main.GetNode<Clouds>("Clouds").Camera.Compositor.CompositorEffects;
            Check(System.Linq.Enumerable.Any(effects, e => e.Get("light_cache").VariantType == Variant.Type.Bool && e.Get("light_cache").AsBool()), "the clouds take the long sun path at once");
            // The sun's and the moon's disk; a file with the sun's old radius and radiance still counts.
            var sky = (ShaderMaterial)main.GetNode<SceneSettings>("SceneSettings").WorldEnvironment.Environment.Sky.SkyMaterial;
            string[] disks = { "sun_disk_size", "sun_disk_brightness", "moon_disk_size", "moon_disk_brightness" };
            foreach (string disk in disks)
            {
                Check(state.Value(GameTuningPanel.SkyMaterial + disk).AsSingle() == (disk.EndsWith("size") ? 3f : 1f), $"{disk}: 3 times the real size at its own brightness by default");
                state.Set(GameTuningPanel.SkyMaterial + disk, 2.5);
                Check(sky.GetShaderParameter(disk).AsSingle() == 2.5f, $"the {disk} row sets it");
                state.Set(GameTuningPanel.SkyMaterial + disk, 1.0);
            }
            var old = new ConfigFile();
            old.SetValue("values", GameTuningPanel.SkyMaterial + "physical_sun_angular_radius", 0.54);
            old.SetValue("values", GameTuningPanel.SkyMaterial + "physical_sun_disk_intensity", 11.46);
            GameTuningPanel.ApplyOldSunDisk(state, old);
            Check(Mathf.IsEqualApprox(sky.GetShaderParameter(disks[0]).AsSingle(), 2f) && Mathf.IsEqualApprox(sky.GetShaderParameter(disks[1]).AsSingle(), 2f), "the old values, converted");
            foreach (string disk in disks)
                state.Set(GameTuningPanel.SkyMaterial + disk, 1.0);
            string saved = state.ChangedValues().EncodeToText();
            foreach (string path in new[] { "PurkinjeShift:Strength", "SceneSettings:SunsetBrightness", "SceneSettings:DarkAdaptation", "SceneSettings:Starlight", "SceneSettings:CloudHazeExposure", "clouds3:light_cache" })
                Check(saved.Contains(path), $"{path} is saved with the tuned values");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("F7: the moon's age: full by default, saved, and it moves moon, light, sky and exposure at once")]
    private async Task MoonAgeRow()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        TuningKit.TuningState state = main.GetNode<GameTuningPanel>("Hud/TuningPanel").State;
        const string row = "SceneSettings:MoonAge";
        try
        {
            await NextFrame();
            var settings = main.GetNode<SceneSettings>("SceneSettings");
            var sun = main.GetNode<DirectionalLight3D>("Sun");
            Check(System.Linq.Enumerable.Contains(GameTuningSpec().PlacedPaths, row), "the panel has a row for it");
            Check(settings.MoonAge == SkyEphemeris.FullMoonAge && !state.ChangedValues().EncodeToText().Contains(row), "a full moon by default, nothing to save");
            (settings.SunMonth, settings.SunHours) = (12f, 23f); // a December night: no twilight left
            Vector3 fullDirection = settings.Luts!.MoonDirection;
            float fullMoon = settings.Luts.MoonOverSun.Y, fullEnergy = sun.LightEnergy, fullExposure = AtmosphereLuts.PreExposure;
            float fullDisk = ShaderGlobals.Get("moon_disk_scale").AsSingle();
            state.Set(row, 0.0);
            // No frame in between: everything follows the one set.
            Vector3 expected = SkyEphemeris.MoonDirection(23f, settings.SunMonth, settings.SunLatitude, 0f);
            Check(settings.Luts.MoonDirection.IsEqualApprox(expected) && !expected.IsEqualApprox(fullDirection), "the moon's place");
            Check(settings.Luts.MoonOverSun.Y < fullMoon * 1e-3f, "the sky's moonlight");
            Check(sun.LightEnergy < fullEnergy * 1e-2f, $"the moon's light: {sun.LightEnergy}, was {fullEnergy}");
            Check(AtmosphereLuts.PreExposure > fullExposure * 10f, $"the exposure: {AtmosphereLuts.PreExposure}, was {fullExposure}");
            Check(ShaderGlobals.Get("moon_disk_scale").AsSingle() != fullDisk, "the moon's disk");
            Check(state.ChangedValues().EncodeToText().Contains(row), "it is saved with the tuned values");
            state.Set(row, state.Default(row));
            Check(settings.MoonAge == SkyEphemeris.FullMoonAge && AtmosphereLuts.PreExposure == fullExposure && sun.LightEnergy == fullEnergy, "its default is the full moon again");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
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
        Check(EyeAdaptation.Key(-20f, 1f, 1f) == EyeAdaptation.Key(-20f), "moonlight without dark adaptation: the key as it was");
        Check(Mathf.Abs(EyeAdaptation.Key(-20f, 1f, DayExposure.MaxDarkAdaptation) / EyeAdaptation.Key(-20f) - EyeAdaptation.StarlitKey) < 1e-3f, "a starlit view meters darker");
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
