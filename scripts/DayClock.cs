using System;

namespace Meadow;

/// <summary>
/// The time of day running on: how far <see cref="SceneSettings.SunHours"/> moves in a frame step
/// for a day length in real minutes per 24 hours (0 = stopped), and the day length's slider: logarithmic, as a minute
/// matters for a short day and not for a long one, with a stop at its low end. Pure logic, no Node.
/// </summary>
public static class DayClock
{
    /// <summary>The longest day, in minutes: real time.</summary>
    public const float MaxDayMinutes = 24f * 60f;
    /// <summary>The shortest day the sliders reach (a shorter one can be typed or given by flag).</summary>
    public const float MinDayMinutes = 0.1f;
    /// <summary>The part of the slider's travel, from its low end, that stops the day.</summary>
    public const double StopTravel = 0.05;

    /// <summary>Hours 0–24 after <paramref name="deltaSeconds"/> of a day lasting <paramref name="dayMinutes"/>
    /// real minutes; wraps past midnight. A day length of 0 or less (or no step) leaves the hours alone.
    /// In doubles: a frame of a 24 h day is about two steps of a float at 18 h, and none at 300 fps.</summary>
    public static double Advance(double hours, double deltaSeconds, float dayMinutes)
    {
        if (dayMinutes <= 0f || deltaSeconds <= 0.0)
            return hours;
        double next = hours + deltaSeconds * 24.0 / (dayMinutes * 60.0);
        next %= 24.0;
        if (next < 0.0)
            next += 24.0;
        return next;
    }

    /// <summary>Where a day length stands on the slider, 0 to 1; 0 is stopped. The ends hold what lies beyond them.</summary>
    public static double Travel(double minutes)
    {
        if (minutes <= 0.0)
            return 0.0;
        double t = Math.Log(minutes / MinDayMinutes) / Math.Log((double)MaxDayMinutes / MinDayMinutes);
        return StopTravel + (1.0 - StopTravel) * Math.Clamp(t, 0.0, 1.0);
    }

    /// <summary>The day length at a place on the slider, in round steps (<see cref="Round"/>); 0 (stopped) below <see cref="StopTravel"/>.</summary>
    public static double FromTravel(double travel)
    {
        // A hair of tolerance: the slider's own rounding must not turn the shortest day into the stop.
        if (travel < StopTravel - 1e-6)
            return 0.0;
        double t = Math.Clamp((travel - StopTravel) / (1.0 - StopTravel), 0.0, 1.0);
        return Round(MinDayMinutes * Math.Pow((double)MaxDayMinutes / MinDayMinutes, t));
    }

    /// <summary>Tenths of a minute up to 2, half minutes up to 10, minutes up to 1 h, then 5, 15 and from 12 h 30 minutes.</summary>
    private static double Round(double minutes)
    {
        double step = minutes < 2.0 ? 0.1 : minutes < 10.0 ? 0.5 : minutes < 60.0 ? 1.0 : minutes < 240.0 ? 5.0 : minutes < 720.0 ? 15.0 : 30.0;
        // The last rounding: 3 x 0.1 is 0.30000000000000004, and 0.1f is not 0.1.
        return Math.Round(Math.Clamp(Math.Round(minutes / step) * step, MinDayMinutes, MaxDayMinutes), 1);
    }

    /// <summary>A day length to read: "stop", "4.5 min", "2 h", "2 h 05 min".</summary>
    public static string LengthText(double minutes)
    {
        if (minutes <= 0.0)
            return "stop";
        if (minutes < 60.0)
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{minutes:0.#} min");
        int whole = (int)Math.Round(minutes);
        return whole % 60 == 0 ? $"{whole / 60} h" : $"{whole / 60} h {whole % 60:00} min";
    }

    /// <summary>The longest texts <see cref="LengthText"/> gives, for the width of what shows them.</summary>
    public static readonly string[] WidestLengthTexts = { "stop", "00.0 min", "00 h 00 min" };
}
