using System;

namespace Meadow;

/// <summary>
/// The time of day running on: how far <see cref="SceneSettings.SunHours"/> moves in a frame step
/// for a day length in real minutes per 24 hours (0 = stopped). The step is the scaled frame step,
/// so T (<see cref="GameTime"/>) stops the day with everything else.
/// </summary>
public static class DayClock
{
    /// <summary>The longest day the menu offers, in minutes.</summary>
    public const float MaxDayMinutes = 120f;

    /// <summary>Hours 0–24 after <paramref name="deltaSeconds"/> of a day lasting <paramref name="dayMinutes"/>
    /// real minutes; wraps past midnight. A day length of 0 or less (or no step) leaves the hours alone.</summary>
    public static float Advance(float hours, double deltaSeconds, float dayMinutes)
    {
        if (dayMinutes <= 0f || deltaSeconds <= 0.0)
            return hours;
        double next = hours + deltaSeconds * 24.0 / (dayMinutes * 60.0);
        next %= 24.0;
        if (next < 0.0)
            next += 24.0;
        return (float)next;
    }
}
