using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Meadow;

/// <summary>
/// The stars: the Yale Bright Star Catalogue (assets/stars/bsc5.txt, 9096 stars to about V 7) baked into a
/// cell texture the sky shader looks each pixel up in (sky.gdshader's <c>stars()</c>). The cells tile the
/// six faces of a cube in equatorial coordinates (<see cref="CellsPerFace"/>² each, about 0.35° near a
/// face's centre); a texel holds its star's irradiance over the sun's times its colour (rgb, <see
/// cref="SkyEphemeris.BvColor"/>) and its place in the cell (a, 8 bits per axis). Stars sharing a cell
/// (close doubles, ~1 %) are merged into the brighter one's place, keeping their light.
/// </summary>
public static class StarCatalogue
{
    public const string Path = "res://assets/stars/bsc5.txt";
    public const int CellsPerFace = 256;

    public readonly record struct Star(float RaDeg, float DecDeg, float Magnitude, float Bv);

    public static List<Star> Parse(string text)
    {
        var stars = new List<Star>();
        foreach (string line in text.Split('\n'))
        {
            if (line.Length == 0 || line[0] == '#')
                continue;
            string[] p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 4)
                continue;
            stars.Add(new Star(F(p[0]), F(p[1]), F(p[2]), F(p[3])));
        }
        return stars;
    }

    private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>The cube face (0..5) and the cell coordinates (0..cells) of an equatorial direction, as the shader's.</summary>
    public static (int Face, Vector2 G) Cell(Vector3 d, int cells)
    {
        Vector3 a = d.Abs();
        Vector2 uv;
        int face;
        if (a.X >= a.Y && a.X >= a.Z)
        {
            uv = new Vector2(d.Y, d.Z) / a.X;
            face = d.X > 0f ? 0 : 1;
        }
        else if (a.Y >= a.Z)
        {
            uv = new Vector2(d.X, d.Z) / a.Y;
            face = d.Y > 0f ? 2 : 3;
        }
        else
        {
            uv = new Vector2(d.X, d.Y) / a.Z;
            face = d.Z > 0f ? 4 : 5;
        }
        return (face, (uv * 0.5f + new Vector2(0.5f, 0.5f)) * cells);
    }

    /// <summary>The cell texture's texels (RGBA float, 6·cells × cells) and how many stars were merged.</summary>
    public static (float[] Texels, int Merged) Bake(IReadOnlyList<Star> stars, int cells = CellsPerFace)
    {
        int width = 6 * cells;
        var texels = new float[width * cells * 4];
        var brightest = new float[width * cells];
        int merged = 0;
        foreach (Star s in stars)
        {
            Vector3 d = SkyEphemeris.Equatorial(Mathf.DegToRad(s.RaDeg), Mathf.DegToRad(s.DecDeg));
            var (face, g) = Cell(d, cells);
            int cx = Math.Clamp((int)MathF.Floor(g.X), 0, cells - 1), cy = Math.Clamp((int)MathF.Floor(g.Y), 0, cells - 1);
            int texel = cy * width + face * cells + cx;
            float e = (float)SkyEphemeris.IrradianceOverSun(s.Magnitude);
            Vector3 rgb = SkyEphemeris.BvColor(s.Bv) * e;
            int i = texel * 4;
            if (brightest[texel] > 0f)
                merged++;
            texels[i] += rgb.X;
            texels[i + 1] += rgb.Y;
            texels[i + 2] += rgb.Z;
            if (e > brightest[texel])
            {
                brightest[texel] = e;
                int ox = Math.Clamp((int)((g.X - cx) * 256f), 0, 255), oy = Math.Clamp((int)((g.Y - cy) * 256f), 0, 255);
                texels[i + 3] = ox + 256 * oy;
            }
        }
        return (texels, merged);
    }

    private static ImageTexture? _texture;

    /// <summary>The baked catalogue (once per run).</summary>
    public static ImageTexture Texture()
    {
        if (_texture != null)
            return _texture;
        List<Star> stars = Parse(FileAccess.GetFileAsString(Path));
        var (texels, _) = Bake(stars);
        var bytes = new byte[texels.Length * 4];
        Buffer.BlockCopy(texels, 0, bytes, 0, bytes.Length);
        _texture = ImageTexture.CreateFromImage(Image.CreateFromData(6 * CellsPerFace, CellsPerFace, false, Image.Format.Rgbaf, bytes));
        return _texture;
    }
}
