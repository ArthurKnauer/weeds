using Godot;

namespace Meadow;

/// <summary>
/// Exposure over the day for the physical sky (docs/hillaire-sky-plan.md step 10): a fixed curve over the sun's
/// elevation, so bench and screenshot runs stay deterministic. The light falls to 1/50 000 from sunset to a moonlit
/// night; the exposure opens as the sun sinks, as an eye would, but by less than the light falls, so the picture
/// darkens steadily into a dim, readable night (tested against the model's own light, tests/TestRunner.Exposure.cs).
///
/// Two gains make it up. The camera's exposure multiplier (<see cref="Camera"/>) opens by day and stands still from the
/// horizon down; the pre-exposure of the light sources (<see cref="PreExposure"/>) opens from a low sun on. Most of
/// it is the pre-exposure's, as moonlight unscaled would sink below what the half-float LUTs and buffers hold. Both scale
/// the whole picture alike: Godot 4.8 counts the multiplier twice in the sky's ambient light and reflections (baked into
/// the sky's radiance map, applied again as <c>IBL_exposure_normalization</c>) and not at all in what writes scene radiance
/// itself (clouds, the haze's in-scatter); the sky shader and <see cref="SceneSettings.OwnRadianceExposure"/> make up for it.
/// Until 2026-12-23 the double count lit the sky-lit meadow up to 3.2 times too much against the sky; now the picture as a
/// whole opens further from a low sun down, so the meadow stays about as bright and the sky is brighter
/// (docs/visual/2026-12-23-ambient-exposure). Pure logic, no Node.
/// </summary>
public static class DayExposure
{
    public enum Mode { Fixed, Curve, Auto }

    /// <summary>The camera's exposure multiplier by day: (sun elevation in degrees, multiplier), elevation rising,
    /// linear between, held flat outside: from the horizon down only the pre-exposure moves.</summary>
    public static readonly (float ElevationDeg, float Exposure)[] CameraTable =
    {
        (0f, 3.2f), (2f, 2.5f), (5f, 2.0f), (8f, 1.7f), (12f, 1.45f), (20f, 1.25f), (40f, 1.1f), (90f, 1.1f),
    };

    /// <summary>The pre-exposure: (sun elevation in degrees, gain), linear in log between, held flat outside, 1 under a high
    /// sun. Below the horizon each knot is what a sky-lit ground should show there over the light the model gives it
    /// under a full moon (which stands as high as the sun is low). The close knots, −8.5° to −10°, are where the last
    /// sunlit air sets; below it the moon's sky takes over. Above it, a low sun: between keeping the meadow and keeping the
    /// sky as they were with the double count, more to the meadow's side the lower the sun.</summary>
    public static readonly (float ElevationDeg, float Gain)[] PreExposureTable =
    {
        (-13.5f, 34200f), (-13f, 33000f), (-12f, 21300f), (-11f, 15200f), (-10f, 9910f), (-9.6f, 7840f), (-9.35f, 6160f),
        (-9.1f, 3390f), (-8.8f, 1910f), (-8.5f, 1340f), (-8f, 890f), (-7f, 440f), (-6f, 205f), (-5.5f, 122f),
        (-5f, 59.4f), (-4.5f, 35.6f), (-4f, 23.3f), (-3f, 11.5f), (-2f, 6.41f), (-1f, 3.61f), (0f, 2.19f), (2f, 1.72f),
        (5.5f, 1.42f), (12f, 1.1f), (20f, 1f),
    };

    /// <summary>From here down <c>nightBrightness</c> counts in full.</summary>
    public const float NightDeg = -12f;

    /// <summary>From here up <c>sunsetBrightness</c> no longer counts: below the golden hour the game starts at.</summary>
    public const float SunsetFromDeg = 12f;
    /// <summary>From here down neither: the last sunlit air has set, and the moon's light falls too slowly to hide a gain letting go.</summary>
    public const float SunsetUntilDeg = -10f;
    /// <summary>The default sunset over the two tables', at the horizon. They hold the meadow as bright as before the double count
    /// went, which left the sky 7x exposed at sunset and the clouds pale; a little less gives them their colour back
    /// (chosen by eye and measured, docs/visual/2026-12-23-time-and-sunset-controls).</summary>
    public const float SunsetExposure = 0.7f;
    /// <summary>The range of <c>sunsetBrightness</c>: over all of it the evening only darkens (tested).</summary>
    public const float MinSunsetBrightness = 0.6f, MaxSunsetBrightness = 2f;

    /// <summary>The camera's exposure multiplier for a sun at <paramref name="elevationDeg"/>.</summary>
    public static float Camera(float elevationDeg) => Interpolate(CameraTable, elevationDeg, false);

    /// <summary>The light sources' pre-exposure (<see cref="AtmosphereLuts.PreExposure"/>). <paramref name="nightBrightness"/>
    /// scales the night (a taste setting, 1 the tables' own; the default is <see cref="SceneSettings.NightBrightness"/>'s), coming in between the horizon and <see cref="NightDeg"/>;
    /// <paramref name="sunsetBrightness"/> the sunset and the dusk (<see cref="SunsetGain"/>).</summary>
    public static float PreExposure(float elevationDeg, float nightBrightness = 1f, float sunsetBrightness = 1f) =>
        Interpolate(PreExposureTable, elevationDeg, true) * TasteGain(elevationDeg, nightBrightness, sunsetBrightness);

    /// <summary>What the two brightness settings make of the tables at this height, the default sunset's own share included.</summary>
    internal static float TasteGain(float elevationDeg, float nightBrightness, float sunsetBrightness) =>
        NightGain(elevationDeg, nightBrightness) * SunsetGain(elevationDeg, sunsetBrightness);

    /// <summary><paramref name="sunsetBrightness"/> times <see cref="SunsetExposure"/>, in full at the horizon and none from
    /// <see cref="SunsetFromDeg"/> up and <see cref="SunsetUntilDeg"/> down. Below the horizon it lets go slowly at first, then faster, as
    /// the light itself falls: let go evenly, a darker sunset would brighten again in the dusk.</summary>
    internal static float SunsetGain(float elevationDeg, float sunsetBrightness)
    {
        float down = Mathf.Clamp(elevationDeg / SunsetUntilDeg, 0f, 1f);
        float share = elevationDeg >= 0f ? 1f - Mathf.SmoothStep(0f, SunsetFromDeg, elevationDeg) : 1f - down * down;
        return Mathf.Pow(SunsetExposure * sunsetBrightness, share);
    }

    /// <summary><paramref name="nightBrightness"/>'s share at this height: 1 by day, all of it from <see cref="NightDeg"/> down.</summary>
    internal static float NightGain(float elevationDeg, float nightBrightness) =>
        Mathf.Pow(nightBrightness, Mathf.Clamp(elevationDeg / NightDeg, 0f, 1f));

    /// <summary>The sky's light on open ground (lux) by the height of the sun (degrees): the model's own, default air,
    /// log-linear between (tested against the GPU LUTs). The moon's sky is the same at the moon's share of the sun.</summary>
    public static readonly (float ElevationDeg, float Lux)[] SkyLuxTable =
    {
        (-24.3f, 6e-8f), (-22.2f, 6e-7f), (-20.5f, 4.7e-6f), (-18.9f, 2.05e-5f), (-17.1f, 6.1e-5f), (-15.3f, 2.5e-4f), (-14.1f, 4.5e-4f),
        (-13.5f, 6.3e-4f), (-13.2f, 8.7e-4f), (-12.9f, 2.2e-3f), (-12.65f, 4.4e-3f), (-12.26f, 8.2e-3f), (-11.6f, 1.52e-2f), (-10.4f, 3.55e-2f),
        (-9.7f, 6.15e-2f), (-9.4f, 8.6e-2f), (-9.1f, 0.2f), (-8.9f, 0.33f), (-8.4f, 0.67f), (-7.8f, 1.22f), (-7.1f, 2.24f), (-6.4f, 4.2f), (-5.8f, 7.7f),
        (-5.4f, 14.5f), (-4.4f, 47f), (-3.1f, 141f), (-1.7f, 370f), (-0.3f, 825f), (1f, 1340f), (2.5f, 1980f), (4.6f, 2800f),
        (8.9f, 4060f), (16.2f, 5440f), (26.7f, 6690f), (47f, 8220f), (83f, 9400f),
    };

    /// <summary>The last twilight stands on the horizon, which upright grass faces: it lights the meadow this many times as much
    /// as flat ground (diffuse light on the grass at 23 h in June, measured against starlight's). Without it a moonless
    /// June night came out twice as bright as a moonlit one.</summary>
    internal const float TwilightOnGrass = 3f;

    /// <summary>How far the eye opens beyond the table under the stars alone.</summary>
    public const float MaxDarkAdaptation = 26f;
    /// <summary>The light the table is made for over the light of the stars alone, late at night in the default air.</summary>
    internal const float DarkestRatio = 58f;

    /// <summary>Toward the full moon the table is made for: as high as the sun is low (a degree less, so a real one is never
    /// the darker), no higher than where the table ends.</summary>
    internal static Vector3 TableMoon(float sunElevationDeg)
    {
        float a = Mathf.DegToRad(Mathf.Clamp(-sunElevationDeg - 1f, -90f, 12.5f));
        return new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
    }

    /// <summary>The gain, on top of <see cref="PreExposure"/>, for a night with less light than the full moon's the table is
    /// made for, as the eye adapts to the dark. It follows the light on the ground alone (twilight, the moon and its sky,
    /// the stars), so moonrise and moonset move it as smoothly as they move the light: 1 under any full moon, up to
    /// <see cref="MaxDarkAdaptation"/> under the stars, and never so much that less light looks brighter.</summary>
    /// <param name="moonLux">The moon's light on the ground now, its sky's included (<see cref="SceneSettings.MoonGroundLux"/>).</param>
    /// <param name="tableMoonLux">The same for a full moon at <see cref="TableMoon"/>.</param>
    /// <param name="strength">0 leaves the night as the table has it, 1 is all of it; in stops, linear between.</param>
    public static float DarkAdaptation(float moonLux, float tableMoonLux, float elevationDeg, float strength = 1f)
    {
        if (strength <= 0f || elevationDeg >= 0f || moonLux >= tableMoonLux)
            return 1f;
        float always = TwilightOnGrass * Interpolate(SkyLuxTable, elevationDeg, true) + NightSky.StarlightLux;
        // In stops, a little less at first than near the end: the table itself already opens for the last twilight.
        float x = Mathf.Min(Mathf.Log((tableMoonLux + always) / (Mathf.Max(moonLux, 0f) + always)) / Mathf.Log(DarkestRatio), 1f);
        return Mathf.Pow(MaxDarkAdaptation, x * (0.78f + 0.22f * x) * strength);
    }

    /// <summary>The table's value at <paramref name="elevationDeg"/>, linear or log-linear between knots, flat outside.</summary>
    internal static float Interpolate((float ElevationDeg, float Value)[] table, float elevationDeg, bool log)
    {
        if (elevationDeg <= table[0].ElevationDeg)
            return table[0].Value;
        for (int i = 1; i < table.Length; i++)
        {
            var (e1, x1) = table[i];
            if (elevationDeg <= e1)
            {
                var (e0, x0) = table[i - 1];
                float f = (elevationDeg - e0) / (e1 - e0);
                return log ? x0 * Mathf.Pow(x1 / x0, f) : Mathf.Lerp(x0, x1, f);
            }
        }
        return table[^1].Value;
    }

    /// <summary>The elevation (degrees) of a unit direction toward the sun.</summary>
    public static float Elevation(Vector3 sun) => Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(sun.Normalized().Y, -1f, 1f)));
}
