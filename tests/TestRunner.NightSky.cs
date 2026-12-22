using System.Linq;
using Godot;

namespace Meadow.Tests;

// Tests of the night sky's maths (SkyEphemeris, StarCatalogue); marked [Test], run by TestRunner.
public partial class TestRunner
{
    private static float AngleDeg(Vector3 a, Vector3 b) => Mathf.RadToDeg(a.Normalized().AngleTo(b.Normalized()));

    [Test("Night sky: magnitude to irradiance (the sun 1, 5 magnitudes a factor 100)")]
    private static void NightMagnitudeToFlux()
    {
        Check(Mathf.IsEqualApprox((float)SkyEphemeris.IrradianceOverSun(SkyEphemeris.SunMagnitude), 1f), "the sun's own magnitude is 1");
        double r = SkyEphemeris.IrradianceOverSun(1.0) / SkyEphemeris.IrradianceOverSun(6.0);
        Check(System.Math.Abs(r - 100.0) < 1e-6, $"magnitude 1 is 100 × magnitude 6: {r}");
        double vega = SkyEphemeris.IrradianceOverSun(0.03);
        Check(vega > 1.9e-11 && vega < 2.2e-11, $"Vega ~2·10⁻¹¹ of the sun: {vega}");
    }

    [Test("Night sky: B-V to colour (the sun white, hot stars blue, cool stars red)")]
    private static void NightBvColor()
    {
        float sunT = SkyEphemeris.BvToTemperature(0.65f);
        Check(sunT > 5600f && sunT < 6000f, $"B-V 0.65 is about 5800 K: {sunT}");
        Vector3 sun = SkyEphemeris.BvColor(0.65f);
        Check((sun - Vector3.One).Length() < 1e-3f, $"the sun's colour is white: {sun}");
        Vector3 hot = SkyEphemeris.BvColor(-0.3f), cool = SkyEphemeris.BvColor(1.6f);
        Check(hot.Z > hot.Y && hot.Y > hot.X, $"B-V -0.3 is blue: {hot}");
        Check(cool.X > cool.Y && cool.Y > cool.Z, $"B-V 1.6 is orange-red: {cool}");
        float luminance = 0.2126f * cool.X + 0.7152f * cool.Y + 0.0722f * cool.Z;
        Check(Mathf.Abs(luminance - 1f) < 1e-3f, $"colours keep luminance 1: {luminance}");
        Vector3 moon = SkyEphemeris.MoonTint;
        Check(moon.IsFinite() && moon.X > moon.Z, $"the moonlight is the sun's, slightly reddened: {moon}");
    }

    [Test("Night sky: the full moon is ~1/400 000 of the sun, a quarter ~1/10 of full, new dark")]
    private static void NightMoonIlluminance()
    {
        float full = SkyEphemeris.MoonOverSun(SkyEphemeris.PhaseAngleDeg(SkyEphemeris.FullMoonAge));
        Check(full > 1f / 450000f && full < 1f / 350000f, $"full moon over the sun: 1/{1f / full:0}");
        float quarter = SkyEphemeris.MoonOverSun(90f);
        Check(quarter / full > 0.07f && quarter / full < 0.12f, $"quarter over full: {quarter / full}");
        Check(SkyEphemeris.MoonOverSun(SkyEphemeris.PhaseAngleDeg(0f)) == 0f, "new moon gives no light");
        Check(Mathf.Abs(SkyEphemeris.LommelSeeligerDiskMean(0f) - 1f) < 1e-3f, "Lommel-Seeliger: the full disk's mean is 1");
        Check(SkyEphemeris.LommelSeeligerDiskMean(90f) < 0.6f, "a half moon's disk is under half lit");
    }

    [Test("Night sky: the stars turn with sidereal time around the pole; the sun and moon agree")]
    private static void NightSiderealRotation()
    {
        float month = 6f, lat = 52f;
        // The sun from the star rotation matches SolarPosition.
        foreach (float h in new[] { 6f, 12f, 18f, 22f })
        {
            float a = AngleDeg(SkyEphemeris.SunDirection(h, month, lat), SolarPosition.Direction(h, month, lat));
            Check(a < 1f, $"sun at {h} h within 1° of SolarPosition: {a}");
        }
        // The pole stands at the latitude's height, due north (-Z), at any hour.
        Vector3 pole = SkyEphemeris.EquatorialToScene(3f, month, lat) * new Vector3(0f, 0f, 1f);
        Check(Mathf.Abs(Elevation(pole) - lat) < 0.01f && pole.Z < 0f && Mathf.Abs(pole.X) < 1e-4f, $"pole at {Elevation(pole)}°, {pole}");
        // An hour on, an equatorial star has turned 15° about the pole, westward (-X when it is south).
        Vector3 star = SkyEphemeris.Equatorial(SkyEphemeris.SiderealTime(0f, month), 0.0); // on the meridian at 0 h
        Vector3 at0 = SkyEphemeris.EquatorialToScene(0f, month, lat) * star, at1 = SkyEphemeris.EquatorialToScene(1f, month, lat) * star;
        Check(Mathf.Abs(at0.X) < 1e-4f && at0.Z > 0f, $"on the meridian, south: {at0}");
        Check(Mathf.Abs(AngleDeg(at0, at1) - 15f) < 0.05f && at1.X < 0f, $"turned 15° westward: {AngleDeg(at0, at1)}°, {at1}");
        // The full moon opposite the sun, the new moon with it.
        Vector3 sun = SkyEphemeris.SunDirection(0f, month, lat);
        Check(Mathf.Abs(AngleDeg(SkyEphemeris.MoonDirection(0f, month, lat, SkyEphemeris.FullMoonAge), sun) - 180f) < 0.1f, "full moon opposite the sun");
        Check(AngleDeg(SkyEphemeris.MoonDirection(0f, month, lat, 0f), sun) < 0.1f, "new moon with the sun");
    }

    [Test("Night sky: the star catalogue bakes all stars, keeping their light")]
    private static void NightStarCatalogue()
    {
        var stars = StarCatalogue.Parse(FileAccess.GetFileAsString(StarCatalogue.Path));
        Check(stars.Count > 9000, $"Yale BSC: {stars.Count} stars");
        var brightest = stars.MinBy(s => s.Magnitude);
        Check(Mathf.Abs(brightest.Magnitude + 1.46f) < 0.01f, $"the brightest is Sirius (V -1.46): {brightest}");
        var (texels, merged) = StarCatalogue.Bake(stars);
        // Close doubles (under ~0.35°, about 3.5 %, mostly faint companions) merge into the brighter one.
        Check(merged < stars.Count / 20, $"under 5 % share a cell: {merged}");
        double baked = 0, catalogue = 0;
        for (int i = 0; i < texels.Length; i += 4)
            baked += 0.2126 * texels[i] + 0.7152 * texels[i + 1] + 0.0722 * texels[i + 2];
        foreach (var s in stars)
            catalogue += SkyEphemeris.IrradianceOverSun(s.Magnitude);
        Check(System.Math.Abs(baked / catalogue - 1.0) < 1e-3, $"the baked light is the catalogue's: {baked / catalogue}");
        // Sirius's cell holds it where it is.
        Vector3 d = SkyEphemeris.Equatorial(Mathf.DegToRad(brightest.RaDeg), Mathf.DegToRad(brightest.DecDeg));
        var (face, g) = StarCatalogue.Cell(d, StarCatalogue.CellsPerFace);
        int cx = (int)g.X, cy = (int)g.Y;
        float a = texels[(cy * 6 * StarCatalogue.CellsPerFace + face * StarCatalogue.CellsPerFace + cx) * 4 + 3];
        Vector2 offset = new((a % 256f + 0.5f) / 256f, (Mathf.Floor(a / 256f) + 0.5f) / 256f);
        Check((new Vector2(cx, cy) + offset - g).Length() < 1f / 256f, $"Sirius's place in its cell: {offset} vs {g}");
    }
}
