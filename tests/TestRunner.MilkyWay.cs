using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the Milky Way (MilkyWay, assets/milky_way): its place among the stars and its brightness.
public partial class TestRunner
{
    // J2000 (Hipparcos catalogue, vol. 1, 1.5.3): the galactic centre and the north galactic pole.
    private static readonly Vector3 GalacticCentre = EquatorialDeg(266.405, -28.936), GalacticPole = EquatorialDeg(192.859, 27.128);

    private static Vector3 EquatorialDeg(double ra, double dec) => SkyEphemeris.Equatorial(ra * Math.PI / 180.0, dec * Math.PI / 180.0);

    /// <summary>The direction at a galactic longitude and latitude (degrees).</summary>
    private static Vector3 Galactic(float l, float b)
    {
        Vector3 y = GalacticPole.Cross(GalacticCentre).Normalized(), x = y.Cross(GalacticPole);
        float lr = Mathf.DegToRad(l), br = Mathf.DegToRad(b);
        return Mathf.Cos(br) * (Mathf.Cos(lr) * x + Mathf.Sin(lr) * y) + Mathf.Sin(br) * GalacticPole;
    }

    private static Image MilkyWayImage() => GD.Load<Texture2D>(MilkyWay.Path).GetImage();

    /// <summary>The texture's brightness (0..1 of the peak) toward an equatorial direction, bilinear as the shader's.</summary>
    private static float MilkyWayAt(Image image, Vector3 d)
    {
        int w = image.GetWidth(), h = image.GetHeight();
        Vector2 g = MilkyWay.Uv(d) * new Vector2(w, h) - new Vector2(0.5f, 0.5f);
        int x = Mathf.FloorToInt(g.X), y = Mathf.FloorToInt(g.Y);
        float T(int i, int j) => image.GetPixel(Mathf.PosMod(i, w), Mathf.Clamp(j, 0, h - 1)).R;
        float t = Mathf.Lerp(Mathf.Lerp(T(x, y), T(x + 1, y), g.X - x), Mathf.Lerp(T(x, y + 1), T(x + 1, y + 1), g.X - x), g.Y - y);
        return t * t;
    }

    /// <summary>The mean surface brightness (S10) within a radius (degrees) of a direction.</summary>
    private static float MilkyWayS10(Image image, Vector3 d, float radius)
    {
        Vector3 u = d.Cross(Mathf.Abs(d.Z) < 0.9f ? Vector3.Back : Vector3.Right).Normalized(), v = d.Cross(u);
        float sum = 0f;
        int n = 0;
        for (int j = -8; j <= 8; j++)
            for (int i = -8; i <= 8; i++)
                if (i * i + j * j <= 64)
                {
                    float r = Mathf.DegToRad(radius) / 8f;
                    sum += MilkyWayAt(image, (d + (u * i + v * j) * r).Normalized());
                    n++;
                }
        return sum / n * MilkyWay.PeakS10;
    }

    [Test("Milky Way: the texture's band lies on the galactic equator, the pole is dark, the Magellanic Clouds in place")]
    private static void MilkyWayPlace()
    {
        Check(Mathf.Abs(AngleDeg(GalacticCentre, GalacticPole) - 90f) < 0.01f, "the centre is on the equator");
        Image image = MilkyWayImage();
        // Across the band at each longitude, its light's mean latitude (a mirrored or turned map puts it elsewhere).
        for (int l = 0; l < 360; l += 30)
        {
            float sum = 0f, moment = 0f;
            for (float b = -40f; b <= 40f; b += 0.5f)
            {
                float e = MilkyWayAt(image, Galactic(l, b));
                sum += e;
                moment += e * b;
            }
            Check(Mathf.Abs(moment / sum) < 8f, $"at longitude {l}° the band's middle is at latitude {moment / sum:0.0}°");
        }
        float north = MilkyWayS10(image, GalacticPole, 5f), south = MilkyWayS10(image, -GalacticPole, 5f);
        Check(north < 10f && south < 10f, $"the galactic poles are the darkest sky: {north:0}, {south:0} S10 above it");
        float inner = MilkyWayS10(image, GalacticCentre, 8f), outer = MilkyWayS10(image, -GalacticCentre, 8f);
        Check(inner > 2.5f * outer, $"brighter toward the centre than away from it: {inner:0} vs {outer:0} S10");
        foreach (var (name, ra, dec, radius) in new[] { ("Large", 80.89, -69.76, 2f), ("Small", 13.19, -72.83, 1f) })
        {
            float cloud = MilkyWayS10(image, EquatorialDeg(ra, dec), radius);
            float beside = MilkyWayS10(image, EquatorialDeg(ra, dec + 10.0), radius);
            Check(cloud > 3f * beside, $"the {name} Magellanic Cloud: {cloud:0} S10, 10° north of it {beside:0}");
        }
    }

    [Test("Milky Way: the galactic centre and pole stand among their stars, and where the hour puts them")]
    private static void MilkyWayAmongStars()
    {
        var stars = StarCatalogue.Parse(FileAccess.GetFileAsString(StarCatalogue.Path));
        Vector3 Star(double ra, double dec, float v)
        {
            Vector3 near = EquatorialDeg(ra, dec);
            var s = stars.Where(s => Mathf.Abs(s.Magnitude - v) < 0.15f).MinBy(s => AngleDeg(EquatorialDeg(s.RaDeg, s.DecDeg), near));
            Vector3 d = EquatorialDeg(s.RaDeg, s.DecDeg);
            Check(AngleDeg(d, near) < 0.05f, $"the star of V {v} at {ra}, {dec} is in the catalogue");
            return d;
        }
        // The teapot's spout (γ² Sgr) and the scorpion's sting (λ Sco) beside the centre, β Com beside the pole.
        Vector3 spout = Star(271.452, -30.424, 2.99f), sting = Star(263.402, -37.104, 1.63f), betaCom = Star(197.968, 27.878, 4.26f);
        Basis sky = SkyEphemeris.EquatorialToScene(0f, 7f, 40f);
        Vector3 centre = sky * GalacticCentre, pole = sky * GalacticPole;
        Check(Mathf.Abs(AngleDeg(centre, sky * spout) - 4.6f) < 0.1f, $"γ Sgr is 4.6° from the centre: {AngleDeg(centre, sky * spout)}");
        Check(Mathf.Abs(AngleDeg(centre, sky * sting) - 8.5f) < 0.1f, $"λ Sco is 8.5° from the centre: {AngleDeg(centre, sky * sting)}");
        Check(Mathf.Abs(AngleDeg(pole, sky * betaCom) - 4.6f) < 0.1f, $"β Com is 4.6° from the pole: {AngleDeg(pole, sky * betaCom)}");
        // On the meridian the centre stands due south (+Z) at 90° − latitude + declination, the scorpion west (−X) of
        // it and the teapot east.
        foreach (float latitude in new[] { 52f, 0f, -29f })
        {
            const float month = 6f;
            double turn = 266.405 * Math.PI / 180.0 - SkyEphemeris.SiderealTime(0f, month);
            Basis at = SkyEphemeris.EquatorialToScene((float)(Mathf.PosMod(turn, Math.PI * 2) * 12.0 / Math.PI), month, latitude);
            Vector3 c = at * GalacticCentre;
            float height = 90f - Mathf.Abs(latitude + 28.936f);
            Check(Mathf.Abs(Elevation(c) - height) < 0.05f, $"latitude {latitude}: the centre culminates at {Elevation(c)}°, not {height}°");
            Check(latitude < -28.9f || (c.Z > 0f && Mathf.Abs(c.X) < 0.01f), $"latitude {latitude}: due south, {c}");
            Check((at * sting).X < c.X && (at * spout).X > c.X, $"latitude {latitude}: Scorpius west, Sagittarius east of the centre");
        }
    }

    [Test("Milky Way: measured brightness (20 to 22 mag/arcsec², Sagittarius the brightest)")]
    private static void MilkyWayBrightness()
    {
        Check(Math.Abs(MilkyWay.MagnitudePerArcsec2(1.0) - 27.78) < 0.01, $"1 S10 is 27.78 mag/arcsec²: {MilkyWay.MagnitudePerArcsec2(1.0)}");
        // The same scale as the sky shader's NIGHT_GLOW: 21.6 mag/arcsec² is 1.9e-9.
        double glow = MilkyWay.RadianceOverSun(Math.Pow(10.0, 0.4 * (27.78 - 21.6)));
        Check(Math.Abs(glow / 1.9e-9 - 1.0) < 0.05, $"21.6 mag/arcsec² over the sun: {glow}");
        Image image = MilkyWayImage();
        double Mag(float l, float b, float r) => MilkyWay.MagnitudePerArcsec2(MilkyWayS10(image, Galactic(l, b), r));
        double sagittarius = Mag(1f, -4f, 1.5f), cygnus = Mag(70f, 2f, 3f), winter = Mag(180f, 0f, 5f);
        GD.Print($"    mag/arcsec²: Sagittarius cloud {sagittarius:0.00}, Cygnus {cygnus:0.00}, anticentre {winter:0.00}");
        Check(sagittarius > 19.8 && sagittarius < 20.8, $"the Sagittarius star cloud: {sagittarius}");
        Check(cygnus > 20.8 && cygnus < 21.8, $"Cygnus: {cygnus}");
        Check(winter > 21.3 && winter < 22.5, $"the winter Milky Way: {winter}");
        string tool = FileAccess.GetFileAsString("res://tools/build_milky_way.py");
        Check(Regex.Match(tool, @"PEAK_S10 = ([\d.]+)").Groups[1].Value.ToFloat() == MilkyWay.PeakS10, "PEAK_S10 as the tool's");
    }

    [Test("Milky Way: the shader reads the same light as C# over the whole sky")]
    private async Task MilkyWayGpuParity()
    {
        Image image = MilkyWayImage();
        Basis basis = SkyEphemeris.EquatorialToScene(1f, 7f, 40f);
        NightSky.Set(1f, Vector3.Down, Vector3.Down, basis, 180f);
        try
        {
            await GpuFloatGrid("res://tests/milky_way_parity.gdshader", new Action<ShaderMaterial>[] { _ => { } }, (_, values) =>
            {
                float worst = 0f;
                for (int i = 0; i < values.Length; i++)
                {
                    float azimuth = (i % Grid + 0.5f) / Grid * Mathf.Tau, elevation = ((i / Grid + 0.5f) / Grid - 0.5f) * Mathf.Pi;
                    var dir = new Vector3(Mathf.Cos(elevation) * Mathf.Sin(azimuth), Mathf.Sin(elevation), -Mathf.Cos(elevation) * Mathf.Cos(azimuth));
                    worst = Mathf.Max(worst, Mathf.Abs(values[i] - MilkyWayAt(image, basis.Transposed() * dir)));
                }
                Check(values.Max() > 0.3f, $"the band shows: brightest {values.Max()}");
                Check(worst < 0.01f, $"the largest difference is {worst} of the peak");
            });
        }
        finally
        {
            NightSky.Reset();
        }
    }
}
