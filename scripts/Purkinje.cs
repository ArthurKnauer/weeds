using Godot;

namespace Meadow;

/// <summary>
/// The night's colour vision (Jensen et al. 2001, "A physically-based night sky model", section 7, after Ferwerda
/// et al. 1996): below a few cd/m² the rods take over from the cones, colours fade and what is left shifts
/// toward blue (the Purkinje shift). Per pixel, on the HDR image before tonemapping
/// (<see cref="PurkinjeEffect"/>, <c>shaders/purkinje.glsl</c>, which mirrors <see cref="Apply"/>): the pixel's
/// absolute luminance (cd/m², from <see cref="CdPerUnit"/>) gives the rods' share <see cref="ScotopicShare"/>
/// (0 above 10^0.6 ≈ 4 cd/m², 1 below 0.01, smooth in log luminance between: the mesopic range); the rods see
/// the scotopic luminance (<see cref="ScotopicLuminance"/>, Larson et al. 1997), shown as <see cref="NightBlue"/>
/// (chromaticity x = y = 0.25, Jensen's), scaled so a white surface keeps its brightness.
/// </summary>
public static class Purkinje
{
    /// <summary>The reference sun's illuminance on a surface facing it (lux): with <see cref="Atmosphere.ReferenceSunEnergy"/>
    /// it ties the HDR image to cd/m².</summary>
    public const float SunIlluminanceLux = 100000f;
    /// <summary>log10 cd/m²: below, the rods alone (scotopic); above <see cref="PhotopicAboveLog"/>, the cones alone.</summary>
    public const float ScotopicBelowLog = -2f, PhotopicAboveLog = 0.6f;
    /// <summary>Jensen's night hue, chromaticity (0.25, 0.25) in linear sRGB at luminance 1.</summary>
    public static readonly Vector3 NightBlue = BlueOfChromaticity(0.25f, 0.25f);
    /// <summary>The scotopic over the photopic luminance of white (D65, linear sRGB 1, 1, 1).</summary>
    public static readonly float WhiteScotopicRatio = ScotopicLuminance(Vector3.One);

    /// <summary>cd/m² per unit of the HDR image at <paramref name="preExposure"/> (<see cref="AtmosphereLuts.PreExposure"/>):
    /// a white Lambertian surface lit square-on by a light of energy e shows radiance e (Godot's units), and the
    /// reference sun (energy <see cref="Atmosphere.ReferenceSunEnergy"/>) brings <see cref="SunIlluminanceLux"/>,
    /// which such a surface returns as lux / π cd/m² (checked: the noon meadow reads roughly 160–1600 cd/m², a coarse bracket).
    /// Godot multiplies the scene by the camera attributes' exposure multiplier as it renders (checked: the HDR image
    /// before tonemapping scales with it), so it is divided out too (<paramref name="exposureMultiplier"/>).</summary>
    public static float CdPerUnit(float preExposure, float exposureMultiplier = 1f) =>
        SunIlluminanceLux / Mathf.Pi / Atmosphere.ReferenceSunEnergy / Mathf.Max(preExposure * exposureMultiplier, 1e-9f);

    /// <summary>The rods' share of vision at luminance <paramref name="cd"/> (cd/m²): 1 scotopic, 0 photopic.</summary>
    public static float ScotopicShare(float cd)
    {
        float t = Mathf.Clamp((Mathf.Log(Mathf.Max(cd, 1e-12f)) / Mathf.Log(10f) - ScotopicBelowLog) / (PhotopicAboveLog - ScotopicBelowLog), 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }

    /// <summary>Scotopic luminance of linear sRGB (Larson, Rushmeier and Piatko 1997, as Jensen 2001):
    /// V = Y (1.33 (1 + (Y + Z) / X) − 1.68), never below 0.</summary>
    public static float ScotopicLuminance(Vector3 rgb)
    {
        Vector3 xyz = ToXyz(rgb);
        if (xyz.X <= 1e-9f)
            return 0f;
        return Mathf.Max(xyz.Y * (1.33f * (1f + (xyz.Y + xyz.Z) / xyz.X) - 1.68f), 0f);
    }

    /// <summary>Albedo the torch's share is reckoned with: about the meadow's, a little over so its light counts in full.</summary>
    public const float TorchAlbedo = 0.2f;
    /// <summary>How much of a pixel's light is the torch's (0 to 1): its light on a surface at <paramref name="distance"/> (Godot's omni falloff),
    /// over the pixel's own <paramref name="luminance"/>. Where a torch lights things the eye sees colours, so the shift stays out there
    /// (by <see cref="CdPerUnit"/> it would be starlight, as the torch is not at the day's pre-exposure).</summary>
    /// <param name="torch">Radiance of a white surface 1 m from the torch, in the image's units.</param>
    public static float TorchShare(float torch, float distance, float reach, float luminance)
    {
        float window = Mathf.Max(1f - Mathf.Pow(distance / reach, 4f), 0f);
        float light = torch * TorchAlbedo * window * window / Mathf.Max(distance * distance, 1e-4f);
        return Mathf.Min(light / Mathf.Max(luminance, 1e-9f), 1f);
    }

    /// <summary>The colour the eye sees for HDR <paramref name="rgb"/> (linear sRGB) at <paramref name="cdPerUnit"/>
    /// (<see cref="CdPerUnit"/>): photopic colour and scotopic blue mixed by the rods' share, times
    /// <paramref name="strength"/> (0 leaves the colours as they are).</summary>
    public static Vector3 Apply(Vector3 rgb, float cdPerUnit, float strength = 1f)
    {
        float s = ScotopicShare(Atmosphere.Luminance(rgb) * cdPerUnit) * strength;
        if (s <= 0f)
            return rgb;
        Vector3 rods = NightBlue * (ScotopicLuminance(rgb) / WhiteScotopicRatio);
        return rgb.Lerp(rods, s);
    }

    private static Vector3 ToXyz(Vector3 c) => new(
        0.4124f * c.X + 0.3576f * c.Y + 0.1805f * c.Z,
        0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z,
        0.0193f * c.X + 0.1192f * c.Y + 0.9505f * c.Z);

    private static Vector3 BlueOfChromaticity(float x, float y)
    {
        // XYZ at Y = 1, to linear sRGB.
        float X = x / y, Z = (1f - x - y) / y;
        return new Vector3(
            3.2406f * X - 1.5372f - 0.4986f * Z,
            -0.9689f * X + 1.8758f + 0.0415f * Z,
            0.0557f * X - 0.2040f + 1.0570f * Z);
    }
}
