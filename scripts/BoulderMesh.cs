using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Procedural boulder shapes: an icosphere cut by a dozen random planes (the
/// flat faces and edges of broken stone), with noise lumps on top, squashed
/// to a seeded height. Each mesh spans 1 m across its widest horizontal
/// extent, centred on the node, with its lowest point at y = 0, so a boulder
/// of size s is the mesh scaled uniformly by s (no non-uniform scale, which
/// would bend the normals). Vertex colours carry the stone's mottling and
/// darker crevices; <see cref="Material"/> adds the grain.
/// </summary>
public static class BoulderMesh
{
    /// <summary>Icosphere subdivisions: 3 gives 642 vertices, 1280 triangles (LODs are generated below it).</summary>
    public const int Subdivisions = 3;

    /// <summary>Cells per side of <see cref="Shape.Top"/>.</summary>
    public const int TopResolution = 32;

    /// <summary>One shape: the mesh, its height over its width, and its top surface for collision.</summary>
    public readonly record struct Shape(ArrayMesh Mesh, float Height, TopMap Top);

    /// <summary>
    /// The highest surface of a shape over its 1 × 1 m footprint (x and z in
    /// −0.5..0.5, mesh units): one height per cell, taken at the cell centre,
    /// <see cref="float.NegativeInfinity"/> where the mesh does not cover it.
    /// </summary>
    public sealed class TopMap(float[] heights, int resolution)
    {
        public int Resolution => resolution;

        /// <summary>Height at local (x, z), nearest cell; −∞ off the footprint.</summary>
        public float At(float x, float z)
        {
            int i = (int)Mathf.Floor((x + 0.5f) * resolution), k = (int)Mathf.Floor((z + 0.5f) * resolution);
            return i < 0 || k < 0 || i >= resolution || k >= resolution ? float.NegativeInfinity : heights[k * resolution + i];
        }

        public static TopMap Bake(Vector3[] positions, int[] indices, int resolution)
        {
            var heights = new float[resolution * resolution];
            for (int k = 0; k < resolution; k++)
            for (int i = 0; i < resolution; i++)
                heights[k * resolution + i] = TopAt(positions, indices, (i + 0.5f) / resolution - 0.5f, (k + 0.5f) / resolution - 0.5f);
            return new TopMap(heights, resolution);
        }
    }

    /// <summary>The highest point of the mesh straight above or below (x, z): a vertical ray against every triangle; −∞ on a miss.</summary>
    public static float TopAt(Vector3[] positions, int[] indices, float x, float z)
    {
        float top = float.NegativeInfinity;
        for (int t = 0; t < indices.Length; t += 3)
        {
            Vector3 a = positions[indices[t]], b = positions[indices[t + 1]], c = positions[indices[t + 2]];
            // Barycentric coordinates of (x, z) in the triangle's XZ projection.
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (Mathf.Abs(d) < 1e-12f)
                continue;
            float wa = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
            float wb = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
            float wc = 1f - wa - wb;
            if (wa >= 0f && wb >= 0f && wc >= 0f)
                top = Mathf.Max(top, wa * a.Y + wb * b.Y + wc * c.Y);
        }
        return top;
    }

    public static Shape Create(int seed)
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(seed * 7919 + 17) };
        var (positions, indices) = Icosphere(Subdivisions);

        // Cutting planes: the stone is the sphere minus everything beyond them.
        int planeCount = rng.RandiRange(11, 16);
        var normals = new Vector3[planeCount];
        var offsets = new float[planeCount];
        for (int i = 0; i < planeCount; i++)
        {
            normals[i] = RandomUnit(rng);
            offsets[i] = rng.RandfRange(0.5f, 0.85f);
        }
        var lumps = new FastNoiseLite { Seed = seed, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 1.3f, FractalOctaves = 3 };
        // Wider than tall, sometimes elongated.
        float flat = rng.RandfRange(0.45f, 0.8f);
        float stretch = rng.RandfRange(1f, 1.45f);

        var mottling = new FastNoiseLite { Seed = seed + 101, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 2.2f, FractalOctaves = 2 };
        var colors = new Color[positions.Length];
        for (int v = 0; v < positions.Length; v++)
        {
            Vector3 d = positions[v];
            float r = 1f;
            for (int i = 0; i < planeCount; i++)
            {
                float facing = d.Dot(normals[i]);
                if (facing > 1e-3f)
                    r = Mathf.Min(r, offsets[i] / facing);
            }
            // Crevices: where planes cut deep, the surface sits lower and darker.
            float cut = 1f - r;
            r *= 1f + 0.07f * lumps.GetNoise3D(d.X, d.Y, d.Z);
            positions[v] = new Vector3(d.X * stretch, d.Y * flat, d.Z) * r;
            float m = 0.5f + 0.5f * mottling.GetNoise3D(d.X, d.Y, d.Z);
            float shade = Mathf.Lerp(0.72f, 1f, m) * (1f - 0.4f * Mathf.Clamp(cut * 1.6f, 0f, 1f));
            colors[v] = new Color(shade, shade, shade);
        }

        // 1 m across the widest horizontal extent, centred, bottom at y = 0.
        var aabb = new Aabb(positions[0], Vector3.Zero);
        foreach (Vector3 p in positions)
            aabb = aabb.Expand(p);
        float width = Mathf.Max(aabb.Size.X, aabb.Size.Z);
        Vector3 centre = aabb.GetCenter();
        for (int v = 0; v < positions.Length; v++)
            positions[v] = new Vector3(positions[v].X - centre.X, positions[v].Y - aabb.Position.Y, positions[v].Z - centre.Z) / width;

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = positions;
        arrays[(int)Mesh.ArrayType.Normal] = SmoothNormals(positions, indices);
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        // Generated LODs keep the far boulders cheap (Godot picks them by screen size).
        var importer = new ImporterMesh();
        importer.AddSurface(Mesh.PrimitiveType.Triangles, arrays);
        importer.GenerateLods(60f, 0f, new Godot.Collections.Array());
        return new Shape(importer.GetMesh(), aabb.Size.Y / width, TopMap.Bake(positions, indices, TopResolution));
    }

    /// <summary>Grey stone with a fine grain (triplanar noise albedo and normals), mottled by the vertex
    /// colours, dimmed in the clouds' shadow (shaders/boulder.gdshader: the StandardMaterial3D it was,
    /// plus cloud_sun() in its light()).</summary>
    public static ShaderMaterial Material()
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/boulder.gdshader") };
        material.SetShaderParameter("albedo", new Color(0.52f, 0.52f, 0.51f));
        material.SetShaderParameter("texture_albedo", Grain(false));
        material.SetShaderParameter("texture_normal", Grain(true));
        material.SetShaderParameter("normal_scale", 0.6f);
        material.SetShaderParameter("roughness", 0.88f);
        material.SetShaderParameter("specular", 0.5f);
        material.SetShaderParameter("uv1_scale", new Vector3(1.7f, 1.7f, 1.7f));
        return material;
    }

    private static NoiseTexture2D Grain(bool normalMap) => new()
    {
        Width = 256,
        Height = 256,
        Seamless = true,
        GenerateMipmaps = true,
        AsNormalMap = normalMap,
        BumpStrength = 6f,
        ColorRamp = normalMap ? null : new Gradient { Colors = new[] { new Color(0.7f, 0.7f, 0.7f), new Color(1f, 1f, 1f) } },
        Noise = new FastNoiseLite { Seed = normalMap ? 7 : 3, NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.045f, FractalOctaves = 3 },
    };

    private static Vector3 RandomUnit(RandomNumberGenerator rng)
    {
        float y = rng.RandfRange(-1f, 1f);
        float a = rng.RandfRange(0f, Mathf.Tau);
        float s = Mathf.Sqrt(1f - y * y);
        return new Vector3(s * Mathf.Cos(a), y, s * Mathf.Sin(a));
    }

    private static Vector3[] SmoothNormals(Vector3[] positions, int[] indices)
    {
        var normals = new Vector3[positions.Length];
        for (int t = 0; t < indices.Length; t += 3)
        {
            Vector3 a = positions[indices[t]], b = positions[indices[t + 1]], c = positions[indices[t + 2]];
            Vector3 n = (c - a).Cross(b - a); // outward for clockwise winding, area-weighted
            normals[indices[t]] += n;
            normals[indices[t + 1]] += n;
            normals[indices[t + 2]] += n;
        }
        for (int v = 0; v < normals.Length; v++)
            normals[v] = normals[v].Normalized();
        return normals;
    }

    /// <summary>Unit icosphere, triangles wound clockwise seen from outside (Godot's front faces).</summary>
    public static (Vector3[] Positions, int[] Indices) Icosphere(int subdivisions)
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var positions = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (int i = 0; i < positions.Count; i++)
            positions[i] = positions[i].Normalized();
        var faces = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
            1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
            4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (int s = 0; s < subdivisions; s++)
        {
            var midpoints = new Dictionary<(int, int), int>();
            int Mid(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (!midpoints.TryGetValue(key, out int m))
                {
                    m = positions.Count;
                    positions.Add(((positions[a] + positions[b]) * 0.5f).Normalized());
                    midpoints[key] = m;
                }
                return m;
            }
            var next = new List<int>(faces.Count * 4);
            for (int f = 0; f < faces.Count; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            faces = next;
        }
        // The table above winds counter-clockwise from outside; Godot culls those.
        for (int f = 0; f < faces.Count; f += 3)
            (faces[f + 1], faces[f + 2]) = (faces[f + 2], faces[f + 1]);
        return (positions.ToArray(), faces.ToArray());
    }
}
