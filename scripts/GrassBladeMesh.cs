using Godot;

namespace Meadow;

/// <summary>
/// Builds the single grass blade mesh shared by every grass instance.
/// The shader derives the actual shape from UV (x: across, y: root to tip),
/// so vertex positions here only matter for bounds. The width tapers to 0 at
/// the tip, so the strip ends in one vertex (UV 0.5, 1): segments - 1 quads
/// and a tip triangle, 2 * segments + 1 vertices.
/// With white set, the vertices are white: the shader's COLOR is
/// then exactly the instance colour (the GPU-driven field packs data into it).
/// </summary>
public static class GrassBladeMesh
{
    public static ArrayMesh Create(int segments, bool white = false)
    {
        int tip = segments * 2;
        var vertices = new Vector3[tip + 1];
        var normals = new Vector3[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        var indices = new int[(segments * 2 - 1) * 3];

        for (int i = 0; i < segments; i++)
        {
            // Denser segments near the tip, where the bend curvature is highest.
            float t = 1f - Mathf.Pow(1f - (float)i / segments, 1.4f);
            for (int s = 0; s < 2; s++)
                SetVertex(i * 2 + s, s, t);
        }
        SetVertex(tip, 0.5f, 1f);

        int k = 0;
        for (int v = 0; v < tip - 2; v += 2)
        {
            indices[k++] = v;
            indices[k++] = v + 2;
            indices[k++] = v + 1;
            indices[k++] = v + 1;
            indices[k++] = v + 2;
            indices[k++] = v + 3;
        }
        indices[k++] = tip - 2;
        indices[k++] = tip;
        indices[k] = tip - 1;

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        if (white)
            arrays[(int)Mesh.ArrayType.Color] = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(Colors.White, vertices.Length));

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;

        void SetVertex(int v, float u, float t)
        {
            vertices[v] = new Vector3((u - 0.5f) * 0.05f, t, 0f);
            normals[v] = Vector3.Back;
            uvs[v] = new Vector2(u, t);
        }
    }
}
