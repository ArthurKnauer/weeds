using System;
using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// A relightable cloud card baked from six sun directions
/// (<c>docs/six-way-cloud-cards.md</c>): the metadata <c>tools/pack_six_way.py</c>
/// writes beside its two textures, <c>&lt;prefix&gt;_pos.dds</c> and
/// <c>&lt;prefix&gt;_neg.dds</c> (with their own mipmaps, averaged in linear
/// light; Godot loads them without an import step). The channel layout lives in the pack tool and
/// <c>shaders/six_way.gdshaderinc</c>; <see cref="Positive"/> and
/// <see cref="Negative"/> state it once more and <see cref="Load"/> checks
/// each card's JSON against them, so a repacked layout cannot slip through.
/// </summary>
/// <param name="Scale">Lightmap value 1 in radiance per unit sun irradiance.</param>
/// <param name="Extent">Width and height of the card in metres; its bottom edge is the cloud base.</param>
/// <param name="SizePx">Texture size in pixels.</param>
public sealed record SixWayCard(float Scale, Vector2 Extent, Vector2I SizePx)
{
    /// <summary>The lights in the R, G and B channels of the <c>_pos</c> texture.</summary>
    public static readonly string[] Positive = { "right", "top", "back" };
    /// <summary>The lights in the R, G and B channels of the <c>_neg</c> texture.</summary>
    public static readonly string[] Negative = { "left", "bottom", "front" };

    public static string PositivePath(string jsonPath) => Prefix(jsonPath) + "_pos.dds";
    public static string NegativePath(string jsonPath) => Prefix(jsonPath) + "_neg.dds";

    private static string Prefix(string jsonPath) =>
        jsonPath.EndsWith(".json", StringComparison.Ordinal) ? jsonPath[..^5] : jsonPath;

    public static SixWayCard Load(string jsonPath) =>
        Parse(FileAccess.GetFileAsString(jsonPath), jsonPath);

    /// <summary>Reads the pack's JSON; throws when its layout is not the one the shader reads.</summary>
    public static SixWayCard Parse(string json, string source)
    {
        var root = Json.ParseString(json).AsGodotDictionary();
        if (root.Count == 0)
            throw new FormatException($"{source}: not a six-way card's JSON");
        string[] positive = root["positive"].AsStringArray(), negative = root["negative"].AsStringArray();
        if (!positive.SequenceEqual(Positive) || !negative.SequenceEqual(Negative))
            throw new FormatException($"{source}: layout pos [{string.Join(", ", positive)}], neg [{string.Join(", ", negative)}]; "
                + $"the shader reads pos [{string.Join(", ", Positive)}], neg [{string.Join(", ", Negative)}]");
        float[] extent = root["extent_m"].AsFloat32Array();
        int[] size = root["size_px"].AsInt32Array();
        return new SixWayCard((float)root["scale"].AsDouble(), new Vector2(extent[0], extent[1]), new Vector2I(size[0], size[1]));
    }

    /// <summary>Mirror of <c>six_way_sun</c>: the direction towards the sun in the space of a
    /// card seen in direction <paramref name="toCard"/> (x right, y world up, z towards the viewer).</summary>
    public static Vector3 SunInCard(Vector3 toCard, Vector3 sunDir)
    {
        Vector3 right = toCard.Cross(Vector3.Up).Normalized();
        Vector3 front = right.Cross(Vector3.Up);
        return new Vector3(sunDir.Dot(right), sunDir.Y, sunDir.Dot(front));
    }

    /// <summary>Mirror of <c>six_way_light</c>: the lightmaps weighted by the squared
    /// components of <paramref name="sun"/> (card space), each from the map on the sun's side.</summary>
    public static float Light(Vector4 pos, Vector4 neg, Vector3 sun) =>
        sun.X * sun.X * (sun.X >= 0f ? pos.X : neg.X)
        + sun.Y * sun.Y * (sun.Y >= 0f ? pos.Y : neg.Y)
        + sun.Z * sun.Z * (sun.Z <= 0f ? pos.Z : neg.Z); // pos's third map is back (-z)

    /// <summary>Mirror of <c>SIX_WAY_SKY_SOLID_ANGLE</c>: each of the six lights stands for a sixth of the sphere.</summary>
    public const float SkySolidAngle = Mathf.Tau / 3f;

    /// <summary>Mirror of <c>six_way_sky</c> for one colour channel: the card's radiance (in units of
    /// the pack's scale) under a sky of radiance <paramref name="sky"/> above the horizon and
    /// <paramref name="ground"/> below, the sky as six lights, one per lightmap.</summary>
    public static float Sky(Vector4 pos, Vector4 neg, float sky, float ground) =>
        (pos.Y * sky + neg.Y * ground + (pos.X + neg.X + pos.Z + neg.Z) * 0.5f * (sky + ground)) * SkySolidAngle;
}
