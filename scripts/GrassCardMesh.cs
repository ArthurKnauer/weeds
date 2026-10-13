using System.Collections.Generic;
using Godot;

namespace Meadow;

public enum GrassCardLayout
{
    /// <summary>Three quads crossing at the centre, 60 degrees apart.</summary>
    Star,
    /// <summary>Three quads along the edges of an equilateral triangle.</summary>
    Triangle,
}

/// <summary>One grass strip in the card atlas (see <c>tools/build_grass_cards.py</c>).</summary>
/// <param name="Rect">Atlas UV rect x0, y0, x1, y1 (v points down; the bottom edge is the root line).</param>
/// <param name="Aspect">Width / height of the strip.</param>
public readonly record struct GrassStrip(Vector4 Rect, float Aspect);

/// <summary>
/// Builds the classic alpha-card grass clump: three textured quads, each
/// showing a whole grass strip. Quads are subdivided so the shader can bend
/// them in the wind and drape them over the terrain column by column.
///
/// Vertex layout read by <c>shaders/grass_cards.gdshader</c>:
/// VERTEX = root position (y = t * height), UV = atlas UV,
/// UV2 = (t, card height), NORMAL = horizontal quad normal.
/// </summary>
public static class GrassCardMesh
{
    public const int QuadCount = 3;
    public const int Columns = 6;
    public const int Rows = 4;

    /// <param name="stretch">Vertical texture stretch: the card is <paramref name="height"/> tall
    /// and <c>aspect * height / stretch</c> wide (1 keeps the strip's proportions).</param>
    public static ArrayMesh Create(IReadOnlyList<GrassStrip> strips, GrassCardLayout layout, float height, float stretch = 1f)
    {
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var uv2s = new List<Vector2>();
        var indices = new List<int>();

        float side = float.MaxValue; // triangle edge: fits the narrowest strip
        foreach (GrassStrip s in strips)
            side = Mathf.Min(side, s.Aspect * height / stretch);

        for (int q = 0; q < QuadCount; q++)
        {
            GrassStrip strip = strips[q % strips.Count];
            bool mirror = q / strips.Count % 2 == 1; // a repeated strip shows its mirror image
            float width = strip.Aspect * height / stretch;

            Vector3 along, centre;
            if (layout == GrassCardLayout.Star)
            {
                float angle = q * Mathf.Pi / QuadCount;
                along = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                centre = Vector3.Zero;
            }
            else
            {
                // Edge q of a triangle centred on the origin, at the inradius.
                float angle = q * Mathf.Tau / QuadCount;
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                along = new Vector3(-outward.Z, 0f, outward.X);
                centre = outward * side / (2f * Mathf.Sqrt(3f));
            }
            Vector3 normal = along.Cross(Vector3.Up).Normalized();

            int first = vertices.Count;
            for (int r = 0; r <= Rows; r++)
            {
                float t = (float)r / Rows;
                for (int c = 0; c <= Columns; c++)
                {
                    float u = (float)c / Columns;
                    vertices.Add(centre + along * (u - 0.5f) * width + Vector3.Up * t * height);
                    normals.Add(normal);
                    float tu = mirror ? 1f - u : u;
                    uvs.Add(new Vector2(Mathf.Lerp(strip.Rect.X, strip.Rect.Z, tu), Mathf.Lerp(strip.Rect.W, strip.Rect.Y, t)));
                    uv2s.Add(new Vector2(t, height));
                }
            }

            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Columns; c++)
                {
                    int i = first + r * (Columns + 1) + c;
                    int up = i + Columns + 1;
                    indices.AddRange(new[] { i, up, i + 1, i + 1, up, up + 1 });
                }
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = uv2s.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    public static List<GrassStrip> LoadStrips(string path)
    {
        var strips = new List<GrassStrip>();
        var root = Json.ParseString(FileAccess.GetFileAsString(path)).AsGodotDictionary();
        foreach (var entry in root["strips"].AsGodotArray())
        {
            var strip = entry.AsGodotDictionary();
            float[] r = strip["rect"].AsFloat32Array();
            strips.Add(new GrassStrip(new Vector4(r[0], r[1], r[2], r[3]), (float)strip["aspect"].AsDouble()));
        }
        return strips;
    }
}
