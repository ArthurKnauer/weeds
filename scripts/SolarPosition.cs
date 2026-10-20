using Godot;

namespace Meadow;

/// <summary>
/// Where the sun stands for a local solar time, a time of year and a latitude
/// (the usual declination and hour-angle approximation, within about a degree;
/// no equation of time, refraction or time zones). North is -Z and east +X.
/// The year runs on a month scale: 0 is January 1st and 12 December 24th
/// (day 357), linear in between, so a month is 29.75 days.
/// </summary>
public static class SolarPosition
{
    /// <summary>Day of the year (0: January 1st) at a month on the 0 to 12 scale.</summary>
    public static float DayOfYear(float month) => month * LastDay / 12f;

    /// <summary>The month on the 0 to 12 scale of a day of the year (inverse of <see cref="DayOfYear"/>).</summary>
    public static float MonthOfDay(float day) => day * 12f / LastDay;

    /// <summary>Unit vector toward the sun.</summary>
    /// <param name="hours">Local solar time, 0 to 24 (12: the sun due south or north).</param>
    /// <param name="month">0 (January 1st) to 12 (December 24th).</param>
    /// <param name="latitude">Degrees, north positive (52: 52 N, -52: 52 S).</param>
    public static Vector3 Direction(float hours, float month, float latitude)
    {
        float day = DayOfYear(month);
        // The December solstice is about 10 days before January 1st.
        float declination = Mathf.DegToRad(-23.44f) * Mathf.Cos(Mathf.Tau / 365f * (day + 10f));
        float hourAngle = Mathf.DegToRad(15f * (hours - 12f));
        float phi = Mathf.DegToRad(Mathf.Clamp(latitude, -90f, 90f));
        float east = -Mathf.Cos(declination) * Mathf.Sin(hourAngle);
        float north = Mathf.Cos(phi) * Mathf.Sin(declination) - Mathf.Sin(phi) * Mathf.Cos(declination) * Mathf.Cos(hourAngle);
        float up = Mathf.Sin(phi) * Mathf.Sin(declination) + Mathf.Cos(phi) * Mathf.Cos(declination) * Mathf.Cos(hourAngle);
        return new Vector3(east, up, -north).Normalized();
    }

    private const float LastDay = 357f;
}
