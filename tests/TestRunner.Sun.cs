using Godot;

namespace Meadow.Tests;

// Tests of the sun position from time of day, month and latitude; marked [Test], run by TestRunner.
public partial class TestRunner
{
    private static float Elevation(Vector3 sun) => Mathf.RadToDeg(Mathf.Asin(sun.Y));

    [Test("Sun position: month 0 is January 1st, 12 December 24th")]
    private static void SunMonthToDay()
    {
        Check(Mathf.IsEqualApprox(SolarPosition.DayOfYear(0f), 0f), "month 0 is day 0 (January 1st)");
        Check(Mathf.IsEqualApprox(SolarPosition.DayOfYear(12f), 357f), "month 12 is day 357 (December 24th)");
    }

    [Test("Sun position: noon elevation by season and latitude")]
    private static void SunNoonElevation()
    {
        // Declination about +23.4 deg near the June solstice (day ~171, month ~5.75).
        float june = SolarPosition.MonthOfDay(171f);
        float noon52 = Elevation(SolarPosition.Direction(12f, june, 52f));
        Check(Mathf.Abs(noon52 - (90f - 52f + 23.44f)) < 0.5f, $"52 N June noon: expected ~61.4 deg, got {noon52}");
        float noonSouth = Elevation(SolarPosition.Direction(12f, june, -52f));
        Check(Mathf.Abs(noonSouth - (90f - 52f - 23.44f)) < 0.5f, $"52 S June noon: expected ~14.6 deg, got {noonSouth}");
        // Near the March equinox (day ~79): 90 - latitude at noon, and up at 6 h.
        float march = SolarPosition.MonthOfDay(79f);
        float equinox = Elevation(SolarPosition.Direction(12f, march, 52f));
        Check(Mathf.Abs(equinox - 38f) < 1f, $"52 N equinox noon: expected ~38 deg, got {equinox}");
        Check(Mathf.Abs(Elevation(SolarPosition.Direction(6f, march, 52f))) < 1f, "equinox sunrise near 6 h");
    }

    [Test("Sun position: rises east, sets west, noon south in the north and north in the south")]
    private static void SunCompass()
    {
        // North is -Z, east +X.
        Vector3 morning = SolarPosition.Direction(8f, 6f, 52f);
        Vector3 evening = SolarPosition.Direction(16f, 6f, 52f);
        Check(morning.X > 0f && evening.X < 0f, $"morning east, evening west: {morning}, {evening}");
        Check(SolarPosition.Direction(12f, 6f, 52f).Z > 0f, "52 N: the noon sun is south (+Z)");
        Check(SolarPosition.Direction(12f, 6f, -52f).Z < 0f, "52 S: the noon sun is north (-Z)");
        Check(Mathf.IsEqualApprox(SolarPosition.Direction(9.3f, 3.1f, 47f).Length(), 1f), "unit vector");
        Check(SolarPosition.Direction(0f, 6f, 52f).Y < 0f, "midnight: below the horizon");
    }

    [Test("Day clock: the day length sets the pace, 0 stops it, midnight wraps without a jump")]
    private static void DayClockAdvance()
    {
        Check(DayClock.Advance(18.5f, 1.0, 0f) == 18.5f, "day length 0: stopped");
        Check(DayClock.Advance(18.5f, 0.0, 10f) == 18.5f, "no step (T): stopped");
        // A 24-minute day: one real minute is one hour.
        Check(Mathf.IsEqualApprox(DayClock.Advance(6f, 60.0, 24f), 7f), "24 min day: 60 s is 1 h");
        Check(Mathf.IsEqualApprox(DayClock.Advance(23.5f, 60.0, 24f), 0.5f), "wraps past midnight");
        // Many small steps add up like one big one (no drift from float rounding over a day).
        float h = 12f;
        for (int i = 0; i < 60 * 60; i++)
            h = DayClock.Advance(h, 1.0 / 60.0, 1f); // 60 s of frames, a 1-minute day: one full turn
        Check(Mathf.Abs(h - 12f) < 0.01f, $"a full day returns to noon, got {h}");
        // Midnight is seamless: sun, moon and stars at 24 h equal those at 0 h.
        Check(SolarPosition.Direction(23.9999f, 6f, 52f).DistanceTo(SolarPosition.Direction(0f, 6f, 52f)) < 1e-3f, "sun continuous at midnight");
        Check(SkyEphemeris.MoonDirection(23.9999f, 6f, 52f, 10f).DistanceTo(SkyEphemeris.MoonDirection(0f, 6f, 52f, 10f)) < 1e-3f, "moon continuous at midnight");
        Basis a = SkyEphemeris.EquatorialToScene(23.9999f, 6f, 52f), b = SkyEphemeris.EquatorialToScene(0f, 6f, 52f);
        Check((a.X - b.X).Length() + (a.Y - b.Y).Length() + (a.Z - b.Z).Length() < 1e-3f, "stars continuous at midnight");
    }
}
