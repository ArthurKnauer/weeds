using System;
using Godot;

namespace Meadow;

/// <summary>
/// The Milky Way: the light of the stars too faint for <see cref="StarCatalogue"/>, as measured surface
/// brightness (assets/milky_way, tools/build_milky_way.py, docs/visual/2026-12-22-milky-way/notes.md). The
/// texture lies in the stars' equatorial frame, so sky.gdshader's <c>milky_way_light()</c> turns with them by
/// the same <c>star_basis</c>. In S10: stars of V 10 per square degree.
/// </summary>
public static class MilkyWay
{
    public const string Path = "res://assets/milky_way/milky_way.png";
    /// <summary>The brightness of a white texel (tools/build_milky_way.py's PEAK_S10; a texel is its square root).</summary>
    public const float PeakS10 = 1200f;
    /// <summary>The colour index of its light: the Pioneer 10/11 maps' blue over red, 0.69 of the sun's where the
    /// band is bright, is a black body's of this B−V. One colour for all of it: the eye sees none this dark.</summary>
    public const float Bv = 0.98f;

    private static readonly StringName MapGlobal = "milky_way", PeakGlobal = "milky_way_peak";
    private static bool _visible = true;

    /// <summary>Whether it is drawn (the bench hides it).</summary>
    public static bool Visible
    {
        get => _visible;
        set
        {
            _visible = value;
            PublishPeak();
        }
    }

    /// <summary>Radiance over the sun's irradiance (per steradian) of a surface brightness in S10.</summary>
    public static double RadianceOverSun(double s10) => s10 * SkyEphemeris.IrradianceOverSun(10.0) * Math.Pow(180.0 / Math.PI, 2);

    /// <summary>V magnitudes per square arcsecond of a surface brightness in S10.</summary>
    public static double MagnitudePerArcsec2(double s10) => 10.0 - 2.5 * Math.Log10(s10 / (3600.0 * 3600.0));

    /// <summary>The place in the texture (0..1) of an equatorial direction, as the shader's: right ascension 0 in
    /// the middle, growing to the left, north up.</summary>
    public static Vector2 Uv(Vector3 d) =>
        new(Mathf.PosMod(0.5f - Mathf.Atan2(d.Y, d.X) / Mathf.Tau, 1f), Mathf.Acos(Mathf.Clamp(d.Z, -1f, 1f)) / Mathf.Pi);

    /// <summary>Hands the texture and its scale to the shaders (once per run: they never change).</summary>
    public static void Publish()
    {
        RenderingServer.GlobalShaderParameterSet(MapGlobal, GD.Load<Texture2D>(Path));
        PublishPeak();
    }

    private static void PublishPeak() =>
        RenderingServer.GlobalShaderParameterSet(PeakGlobal,
            _visible ? SkyEphemeris.BvColor(Bv) * (float)RadianceOverSun(PeakS10) : Vector3.Zero);
}
