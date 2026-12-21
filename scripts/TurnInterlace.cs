namespace Meadow;

/// <summary>
/// Whether the camera turns fast enough for the clouds to trace more rays per frame (Tailfin's
/// motion-adaptive interlace, <c>cloud-sampling.ts:133</c>): at interlace 8 a pixel is traced only
/// every 8th frame, and while turning the reprojected rest smears. Turning starts above
/// <see cref="EnterDegPerSecond"/> and ends once the speed stayed below <see cref="ExitDegPerSecond"/>
/// for <see cref="HoldSeconds"/> (hysteresis: mouse frames without a move read 0 and must not flip it).
/// Pure logic, unit-tested; <see cref="VolumetricClouds3"/> feeds it the camera's angular speed.
/// </summary>
public sealed class TurnInterlace
{
    public float EnterDegPerSecond { get; set; } = 10f;
    public float ExitDegPerSecond { get; set; } = 5f;
    public float HoldSeconds { get; set; } = 0.25f;

    public bool Turning { get; private set; }
    private float _slowFor;

    /// <summary>One frame: the camera's angular speed and the frame's length; returns <see cref="Turning"/>.</summary>
    public bool Step(float degPerSecond, float delta)
    {
        if (degPerSecond > EnterDegPerSecond)
        {
            Turning = true;
            _slowFor = 0f;
        }
        else if (Turning)
        {
            _slowFor = degPerSecond < ExitDegPerSecond ? _slowFor + delta : 0f;
            if (_slowFor >= HoldSeconds)
                Turning = false;
        }
        return Turning;
    }

    /// <summary>The interlace to use: the base one, or <paramref name="turning"/>'s while turning
    /// (never more than the base; 0 = off).</summary>
    public static int Effective(int baseInterlace, int turningInterlace, bool turning) =>
        turning && turningInterlace > 0 && turningInterlace < baseInterlace ? turningInterlace : baseInterlace;
}
