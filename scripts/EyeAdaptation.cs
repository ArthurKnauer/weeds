using Godot;

namespace Meadow;

/// <summary>
/// Eye adaptation: Godot's auto exposure, held to a narrow band around the day's exposure (<see cref="DayExposure"/>),
/// so looking into the grass opens the picture a little and looking at a bright sky closes it, over a second or two,
/// while the curve still sets how bright the day and the night are. <see cref="SceneSettings"/> switches it.
///
/// How Godot 4.8 combines them (read in its source: luminance_reduce.glsl, tonemap.glsl, camera_attributes.cpp):
/// each frame it takes the mean of every pixel's largest channel in the HDR image (after the exposure multiplier and
/// the compositor effects), moves a stored value toward it by speed × the scaled frame step, clamps that to
/// [min, max] sensitivity × 0.125 / exposure sensitivity, and multiplies the picture by scale / stored value at the
/// tonemap. So with scale = <see cref="Key"/> and the limits the same number of stops either side, a view of the
/// key's brightness is shown as without adaptation. It is a last gain: the bloom's threshold and the Purkinje shift
/// see the image before it. With everything frozen (Shift+T) the step is 0 and the gain stands still. Pure logic, no Node.
/// </summary>
public static class EyeAdaptation
{
    /// <summary>How far the eye adapts by default, in stops either way, and how fast (Godot's auto_exposure_speed).</summary>
    public const float DefaultRange = 0.6f, DefaultSpeed = 0.5f;
    public const float MaxRange = 2f;
    /// <summary>Frames after the start before it switches on. The first frame it is on Godot takes the metered
    /// brightness as it is, without the limits, and the scene's first frames (no sky light yet) are far off.</summary>
    public const int WarmUpFrames = 30;

    /// <summary>What a level view across the meadow meters: (sun elevation in degrees, mean of the pixels' largest
    /// channel after the day's exposure, before <see cref="DayExposure.TasteGain"/>), log-linear between. Measured in June at 1920x1080
    /// (docs/visual/2026-12-22-exposure-adaptation; from 13.5° down again with the opened low sun and night,
    /// docs/visual/2026-12-23-ambient-exposure). The size matters: Godot averages in steps of 8 rounding down and
    /// so leaves out the bottom and right edge: at 1080 lines 5 %, at 1440 29 %, at 900 (`--windowed`) 43 %, where a
    /// level view meters mostly sky and shows up to the whole range darker by day.</summary>
    public static readonly (float ElevationDeg, float Mean)[] KeyTable =
    {
        (-13.5f, 0.046f), (-7.3f, 0.0624f), (-2f, 0.068f), (5.5f, 0.219f), (13.5f, 0.224f), (33f, 0.41f), (61f, 0.35f),
    };

    /// <summary>How much more the same view meters once the clouds and the haze take the camera's exposure
    /// (<see cref="SceneSettings.CloudHazeExposure"/>), measured the same way
    /// (docs/visual/2026-12-22-exposure-controls).</summary>
    public static readonly (float ElevationDeg, float Gain)[] CloudKeyTable =
    {
        (-13.5f, 1.55f), (-7.3f, 1.42f), (-2f, 1.25f), (5.5f, 1.28f), (33f, 1.03f),
    };

    /// <summary>What a level view meters under the stars alone, over the same under a full moon: a dark sky, black
    /// clouds. Between a clear sky (its stars meter about half as much again) and a cloudy one (less).</summary>
    public const float StarlitKey = 0.35f;

    /// <summary>The metered brightness that leaves the picture as the day's curve has it.</summary>
    /// <param name="darkGain">The dark adaptation's gain (<see cref="DayExposure.DarkAdaptation"/>), 1 in moonlight.</param>
    /// <param name="cloudHazeExposure"><see cref="SceneSettings.CloudHazeExposure"/>.</param>
    public static float Key(float elevationDeg, float nightBrightness = 1f, float darkGain = 1f, float cloudHazeExposure = 0f, float sunsetBrightness = 1f) =>
        DayExposure.Interpolate(KeyTable, elevationDeg, true) * DayExposure.TasteGain(elevationDeg, nightBrightness, sunsetBrightness)
        * Mathf.Pow(StarlitKey, Mathf.Log(darkGain) / Mathf.Log(DayExposure.MaxDarkAdaptation))
        * Mathf.Pow(DayExposure.Interpolate(CloudKeyTable, elevationDeg, true), cloudHazeExposure);

    /// <summary>The gain Godot settles at for a view metering <paramref name="mean"/> (mirrors the engine; tests, notes).</summary>
    public static float SettledGain(float mean, float key, float rangeStops) =>
        key / Mathf.Clamp(mean, key * Mathf.Pow(2f, -rangeStops), key * Mathf.Pow(2f, rangeStops));

    /// <summary>Sets <paramref name="attributes"/> to adapt around <paramref name="key"/>.</summary>
    public static void Apply(CameraAttributesPractical attributes, float key, float rangeStops, float speed)
    {
        // Godot's limits: luminance = sensitivity × (12.5 / 100) / exposure sensitivity.
        float toSensitivity = attributes.ExposureSensitivity / 0.125f;
        float band = Mathf.Pow(2f, Mathf.Clamp(rangeStops, 0f, MaxRange));
        attributes.AutoExposureMinSensitivity = key / band * toSensitivity;
        attributes.AutoExposureMaxSensitivity = key * band * toSensitivity;
        attributes.AutoExposureScale = key;
        attributes.AutoExposureSpeed = speed;
    }
}
