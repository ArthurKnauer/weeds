using System;
using Godot;

namespace Meadow;

/// <summary>
/// The night sky's geometry and brightness, pure logic (docs/visual/2026-12-22-moon-stars/notes.md):
/// the celestial sphere's rotation for <see cref="SolarPosition"/>'s time, month and latitude (the stars),
/// the moon's place and phase from its age, and brightness from magnitudes, all relative to the sun's
/// irradiance above the atmosphere (<see cref="AtmosphereLuts.SolarIrradiance"/>).
/// Accuracy: about a degree (the sun's own approximation; the moon on the ecliptic, its ±5° inclination,
/// parallax and orbit eccentricity left out; no precession: the catalogue's J2000 is the sky).
/// </summary>
public static class SkyEphemeris
{
    public const double ObliquityDeg = 23.44;
    /// <summary>Days from new moon to new moon.</summary>
    public const double SynodicMonth = 29.530588;
    /// <summary>The age of a full moon (days).</summary>
    public const float FullMoonAge = (float)(SynodicMonth / 2);
    /// <summary>The sun's apparent V magnitude.</summary>
    public const double SunMagnitude = -26.74;
    /// <summary>The moon's mean angular radius (degrees).</summary>
    public const float MoonAngularRadiusDeg = 0.259f;

    /// <summary>The sun's ecliptic longitude (radians) on a day of the year (0: January 1st), circular orbit:
    /// the December solstice (270°) 10 days before January 1st, as <see cref="SolarPosition"/>'s declination.</summary>
    public static double SunLongitude(float month) =>
        (270.0 + 360.0 / 365.0 * (SolarPosition.DayOfYear(month) + 10.0)) * Math.PI / 180.0;

    /// <summary>Equatorial unit vector (x toward RA 0, z the north pole) of a right ascension and declination (radians).</summary>
    public static Vector3 Equatorial(double ra, double dec) =>
        new((float)(Math.Cos(dec) * Math.Cos(ra)), (float)(Math.Cos(dec) * Math.Sin(ra)), (float)Math.Sin(dec));

    /// <summary>Equatorial unit vector of a point on the ecliptic at a longitude (radians).</summary>
    public static Vector3 Ecliptic(double longitude)
    {
        double e = ObliquityDeg * Math.PI / 180.0;
        return new((float)Math.Cos(longitude), (float)(Math.Cos(e) * Math.Sin(longitude)), (float)(Math.Sin(e) * Math.Sin(longitude)));
    }

    /// <summary>Local sidereal time (radians): the sun's right ascension plus its hour angle (local solar time).</summary>
    public static double SiderealTime(float hours, float month)
    {
        Vector3 sun = Ecliptic(SunLongitude(month));
        return Math.Atan2(sun.Y, sun.X) + (hours - 12.0) * Math.PI / 12.0;
    }

    /// <summary>The rotation from equatorial vectors to scene directions (north -Z, east +X, up +Y), as
    /// <see cref="SolarPosition.Direction"/> places a body of declination δ at hour angle H.</summary>
    public static Basis EquatorialToScene(float hours, float month, float latitude)
    {
        double lst = SiderealTime(hours, month);
        double phi = Mathf.DegToRad(Mathf.Clamp(latitude, -90f, 90f));
        double cl = Math.Cos(lst), sl = Math.Sin(lst), cp = Math.Cos(phi), sp = Math.Sin(phi);
        // Local equatorial q (x: the meridian on the equator, y: east, z: the pole): x = cos δ cos H, y = -cos δ sin H.
        // q = A·e with A's rows (cl, sl, 0), (-sl, cl, 0), (0, 0, 1). Scene = (east, up, -north):
        // east = q.y, up = cp q.x + sp q.z, north = -sp q.x + cp q.z.
        var east = new Vector3((float)-sl, (float)cl, 0f);
        var up = new Vector3((float)(cp * cl), (float)(cp * sl), (float)sp);
        var north = new Vector3((float)(-sp * cl), (float)(-sp * sl), (float)cp);
        // Rows of the matrix are the scene axes' equatorial vectors: Basis takes columns, so transpose.
        return new Basis(east, up, -north).Transposed();
    }

    /// <summary>Unit vector toward the moon at an age (days since new moon): on the ecliptic, its elongation
    /// growing uniformly over the synodic month (0 with the sun, 180° full).</summary>
    public static Vector3 MoonDirection(float hours, float month, float latitude, float ageDays)
    {
        double lon = SunLongitude(month) + 2.0 * Math.PI * ageDays / SynodicMonth;
        return (EquatorialToScene(hours, month, latitude) * Ecliptic(lon)).Normalized();
    }

    /// <summary>The sun's direction from the same rotation (within half a degree of <see cref="SolarPosition"/>).</summary>
    public static Vector3 SunDirection(float hours, float month, float latitude) =>
        (EquatorialToScene(hours, month, latitude) * Ecliptic(SunLongitude(month))).Normalized();

    /// <summary>The moon's phase angle (degrees, 0 full, 180 new) from its age.</summary>
    public static float PhaseAngleDeg(float ageDays)
    {
        double elongation = 360.0 * ageDays / SynodicMonth % 360.0;
        double e = elongation > 180.0 ? 360.0 - elongation : elongation;
        return (float)(180.0 - e);
    }

    /// <summary>The share of the disk lit, (1 + cos i) / 2.</summary>
    public static float IlluminatedFraction(float phaseAngleDeg) => 0.5f * (1f + Mathf.Cos(Mathf.DegToRad(phaseAngleDeg)));

    /// <summary>The moon's V magnitude at a phase angle (Allen's: −12.73 + 0.026|i| + 4·10⁻⁹ i⁴).</summary>
    public static double MoonMagnitude(float phaseAngleDeg)
    {
        double i = Math.Abs(phaseAngleDeg);
        return -12.73 + 0.026 * i + 4e-9 * i * i * i * i;
    }

    /// <summary>Irradiance of a body of V magnitude m over the sun's: 10^(−0.4 (m − m_sun)).</summary>
    public static double IrradianceOverSun(double magnitude) => Math.Pow(10.0, -0.4 * (magnitude - SunMagnitude));

    /// <summary>The moon's irradiance over the sun's at a phase angle (full: about 1/400 000).</summary>
    public static float MoonOverSun(float phaseAngleDeg) =>
        phaseAngleDeg >= 179.5f ? 0f : (float)IrradianceOverSun(MoonMagnitude(phaseAngleDeg));

    /// <summary>The mean over the moon's disk of the Lommel–Seeliger brightness 2 cos i / (cos i + cos e) at a
    /// phase angle (1 full): sky.gdshader's moon_disk() shades the disk by it, and divides by this mean so the
    /// disk's light is the phase curve's (<see cref="MoonOverSun"/>).</summary>
    public static float LommelSeeligerDiskMean(float phaseAngleDeg, int steps = 64)
    {
        double a = phaseAngleDeg * Math.PI / 180.0, sx = Math.Sin(a), sz = Math.Cos(a);
        double sum = 0;
        int n = 0;
        for (int j = 0; j < steps; j++)
            for (int k = 0; k < steps; k++)
            {
                double x = (k + 0.5) / steps * 2 - 1, y = (j + 0.5) / steps * 2 - 1, rr = x * x + y * y;
                if (rr >= 1)
                    continue;
                double ce = Math.Sqrt(1 - rr), ci = Math.Max(x * sx + ce * sz, 0);
                sum += 2 * ci / Math.Max(ci + ce, 1e-9);
                n++;
            }
        return (float)(sum / n);
    }

    // Before MoonTint: static fields initialise in order.
    private static readonly Vector3 SunRgb = BlackBodyRgb(BvToTemperature(0.65f));

    /// <summary>The moonlight's colour over the sunlight's (luminance 1): the regolith reflects red more
    /// (B−V 0.92 against the sun's 0.65).</summary>
    public static readonly Vector3 MoonTint = Luminance1(BvColor(0.92f));

    /// <summary>A star's effective temperature (K) from its B−V colour index (Ballesteros 2012).</summary>
    public static float BvToTemperature(float bv) => 4600f * (1f / (0.92f * bv + 1.7f) + 1f / (0.92f * bv + 0.62f));

    /// <summary>The colour of a star of B−V <paramref name="bv"/> as linear RGB with luminance 1, relative
    /// to the sun's (B−V 0.65 is white): a black body of <see cref="BvToTemperature"/> through the CIE 1931
    /// observer (Wyman, Sloan and Shirley's fit) to linear sRGB, divided by the sun's.</summary>
    public static Vector3 BvColor(float bv)
    {
        Vector3 c = BlackBodyRgb(BvToTemperature(bv)) / SunRgb;
        return Luminance1(c.Max(Vector3.Zero));
    }

    private static Vector3 Luminance1(Vector3 c) => c / Mathf.Max(0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z, 1e-6f);

    /// <summary>Linear sRGB of a black body (unnormalised), 380–780 nm in 5 nm steps.</summary>
    public static Vector3 BlackBodyRgb(float kelvin)
    {
        double x = 0, y = 0, z = 0;
        for (double nm = 380; nm <= 780; nm += 5)
        {
            double l = nm * 1e-9;
            double planck = 1.0 / (Math.Pow(l, 5) * (Math.Exp(1.4388e-2 / (l * kelvin)) - 1.0));
            x += planck * (G(nm, 1.056, 599.8, 37.9, 31.0) + G(nm, 0.362, 442.0, 16.0, 26.7) + G(nm, -0.065, 501.1, 20.4, 26.2));
            y += planck * (G(nm, 0.821, 568.8, 46.9, 40.5) + G(nm, 0.286, 530.9, 16.3, 31.1));
            z += planck * (G(nm, 1.217, 437.0, 11.8, 36.0) + G(nm, 0.681, 459.0, 26.0, 13.8));
        }
        return new Vector3(
            (float)(3.2406 * x - 1.5372 * y - 0.4986 * z),
            (float)(-0.9689 * x + 1.8758 * y + 0.0415 * z),
            (float)(0.0557 * x - 0.2040 * y + 1.0570 * z));
    }

    private static double G(double nm, double a, double mu, double s1, double s2)
    {
        double t = (nm - mu) / (nm < mu ? s1 : s2);
        return a * Math.Exp(-0.5 * t * t);
    }
}
