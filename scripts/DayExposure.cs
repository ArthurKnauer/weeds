using Godot;

namespace Meadow;

/// <summary>
/// Exposure over the day for the physical sky (docs/hillaire-sky-plan.md step 10): a fixed curve over the sun's
/// elevation, so bench and screenshot runs stay deterministic. The light falls to 1/50 000 from sunset to a moonlit
/// night; the exposure opens as the sun sinks, as an eye would, but by less than the light falls, so the picture
/// darkens steadily into a dim, readable night (tested against the model's own light, tests/TestRunner.Exposure.cs).
///
/// Two gains make it up and exactly one moves at any time: by day the camera's exposure multiplier
/// (<see cref="Camera"/>), from the horizon down, where that stands still, the pre-exposure of the light sources
/// (<see cref="PreExposure"/>). Twilight belongs to the pre-exposure for two reasons. Moonlight unscaled would sink
/// below what the half-float LUTs and buffers hold. And the pre-exposure scales everything alike, while Godot 4.8's
/// multiplier does not: it counts twice in the sky's ambient light and reflections (baked into the sky's radiance map,
/// then applied again as <c>IBL_exposure_normalization</c>), once in lights, sky and emission, and not at all in what
/// writes scene radiance itself (the clouds, the haze's in-scatter). Moving it changes the ground against the sky.
/// (Until 2026-12-22 both moved in twilight: docs/visual/2026-12-22-exposure-adaptation.) Pure logic, no Node.
/// </summary>
public static class DayExposure
{
    public enum Mode { Fixed, Curve, Auto }

    /// <summary>The camera's exposure multiplier by day: (sun elevation in degrees, multiplier), elevation rising,
    /// linear between, held flat outside: from the horizon down the pre-exposure takes over.</summary>
    public static readonly (float ElevationDeg, float Exposure)[] CameraTable =
    {
        (0f, 3.2f), (2f, 2.5f), (5f, 2.0f), (8f, 1.7f), (12f, 1.45f), (20f, 1.25f), (40f, 1.1f), (90f, 1.1f),
    };

    /// <summary>The pre-exposure by twilight and night: (sun elevation in degrees, gain), linear in log between, held
    /// flat outside, 1 by day. Each knot is what a sky-lit ground should show there over the light the model gives it
    /// under a full moon (which stands as high as the sun is low). The close knots, −8.5° to −10°, are where the last
    /// sunlit air sets; below it the moon's sky takes over.</summary>
    public static readonly (float ElevationDeg, float Gain)[] PreExposureTable =
    {
        (-13.5f, 15900f), (-13f, 15000f), (-12f, 9050f), (-11f, 5850f), (-10f, 3540f), (-9.6f, 2800f), (-9.35f, 2200f),
        (-9.1f, 1210f), (-8.8f, 681f), (-8.5f, 478f), (-8f, 318f), (-7f, 157f), (-6f, 73.2f), (-5.5f, 43.4f),
        (-5f, 21.2f), (-4.5f, 12.7f), (-4f, 8.31f), (-3f, 4.12f), (-2f, 2.29f), (-1f, 1.39f), (0f, 1f),
    };

    /// <summary>From here down <c>nightBrightness</c> counts in full.</summary>
    public const float NightDeg = -12f;

    /// <summary>The camera's exposure multiplier for a sun at <paramref name="elevationDeg"/>.</summary>
    public static float Camera(float elevationDeg) => Interpolate(CameraTable, elevationDeg, false);

    /// <summary>The light sources' pre-exposure (<see cref="AtmosphereLuts.PreExposure"/>). <paramref name="nightBrightness"/>
    /// scales the night (a taste setting, 1 the default), coming in between the horizon and <see cref="NightDeg"/>.</summary>
    public static float PreExposure(float elevationDeg, float nightBrightness = 1f) =>
        elevationDeg >= 0f ? 1f
            : Interpolate(PreExposureTable, elevationDeg, true) * NightGain(elevationDeg, nightBrightness);

    /// <summary><paramref name="nightBrightness"/>'s share at this height: 1 by day, all of it from <see cref="NightDeg"/> down.</summary>
    internal static float NightGain(float elevationDeg, float nightBrightness) =>
        Mathf.Pow(nightBrightness, Mathf.Clamp(elevationDeg / NightDeg, 0f, 1f));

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
