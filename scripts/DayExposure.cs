using Godot;

namespace Meadow;

/// <summary>
/// Exposure over the day for the physical sky (docs/hillaire-sky-plan.md step 10): a fixed curve over the
/// sun's elevation, so bench and screenshot runs stay deterministic (Godot's auto exposure depends on the
/// frames before). The physical sky is much darker at low sun than at noon (as real light is); the curve
/// opens the exposure as the sun sinks, as an eye or a camera would, but less than the light falls, so
/// golden hour and sunset still read darker than noon. Past civil twilight (−6°) it closes again to
/// <see cref="Table"/>'s night value by −12°: the night is lit by the moon light (SceneSettings),
/// tuned at about exposure 1, which a twilight exposure would turn into daylight. Pure logic, no Node.
/// </summary>
public static class DayExposure
{
    public enum Mode { Fixed, Curve, Auto }

    /// <summary>(sun elevation in degrees, exposure multiplier), elevation rising; held flat outside. Falling
    /// from <see cref="PeakDeg"/> up, rising from the night to it.</summary>
    public static readonly (float ElevationDeg, float Exposure)[] Table =
    {
        (-12f, 1.3f), (-6f, 5f), (-3f, 5f), (0f, 3.2f), (2f, 2.5f), (5f, 2.0f), (8f, 1.7f), (12f, 1.45f), (20f, 1.25f), (40f, 1.1f), (90f, 1.1f),
    };

    /// <summary>Where the exposure is widest: civil twilight.</summary>
    public const float PeakDeg = -3f;

    /// <summary>The exposure multiplier for a sun at <paramref name="elevationDeg"/> (piecewise linear in the table).</summary>
    public static float At(float elevationDeg)
    {
        if (elevationDeg <= Table[0].ElevationDeg)
            return Table[0].Exposure;
        for (int i = 1; i < Table.Length; i++)
        {
            var (e1, x1) = Table[i];
            if (elevationDeg <= e1)
            {
                var (e0, x0) = Table[i - 1];
                return Mathf.Lerp(x0, x1, (elevationDeg - e0) / (e1 - e0));
            }
        }
        return Table[^1].Exposure;
    }

    /// <summary>The pre-exposure (<see cref="AtmosphereLuts.PreExposure"/>) over the sun's elevation (degrees,
    /// multiplier), log-linear between, held flat outside: the eye adapting from daylight to the night, where
    /// the full moon gives 1/400 000 of the sun's light. 1 by day and through civil twilight's first half (the
    /// day's pictures are unchanged), then rising with the twilight's fall into the night. Night's value: the
    /// full moon high lights the meadow about as the old hand-tuned moon (energy 0.3) did.</summary>
    public static readonly (float ElevationDeg, float PreExposure)[] PreExposureTable =
    {
        (-15f, 6e4f), (-12f, 8e3f), (-9f, 1e3f), (-6f, 60f), (-3f, 1f),
    };

    public static float PreExposureAt(float elevationDeg)
    {
        var t = PreExposureTable;
        if (elevationDeg <= t[0].ElevationDeg)
            return t[0].PreExposure;
        for (int i = 1; i < t.Length; i++)
        {
            if (elevationDeg <= t[i].ElevationDeg)
            {
                float f = (elevationDeg - t[i - 1].ElevationDeg) / (t[i].ElevationDeg - t[i - 1].ElevationDeg);
                return Mathf.Exp(Mathf.Lerp(Mathf.Log(t[i - 1].PreExposure), Mathf.Log(t[i].PreExposure), f));
            }
        }
        return t[^1].PreExposure;
    }

    /// <summary>The elevation (degrees) of a unit direction toward the sun.</summary>
    public static float Elevation(Vector3 sun) => Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(sun.Normalized().Y, -1f, 1f)));
}
