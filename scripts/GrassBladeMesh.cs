using Godot;

namespace Meadow;

/// <summary>
/// Builds the single grass blade mesh shared by every grass instance.
/// The shader derives the actual shape from UV (x: across, y: root to tip),
/// so vertex positions here only matter for bounds.
/// </summary>
public static class GrassBladeMesh
{
    public static ArrayMesh Create(int segments)
    {
        var vertices = new Vector3[(segments + 1) * 2];
        var normals = new Vector3[vertices.Length];
        var uvs = new Vector2[vertices.Length];
        var indices = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            // Denser segments near the tip, where the bend curvature is highest.
            float t = 1f - Mathf.Pow(1f - (float)i / segments, 1.4f);
            for (int s = 0; s < 2; s++)
            {
                int v = i * 2 + s;
                vertices[v] = new Vector3((s - 0.5f) * 0.05f, t, 0f);
                normals[v] = Vector3.Back;
                uvs[v] = new Vector2(s, t);
            }
        }

        for (int i = 0; i < segments; i++)
        {
            int v = i * 2;
            int k = i * 6;
            indices[k + 0] = v;
            indices[k + 1] = v + 2;
            indices[k + 2] = v + 1;
            indices[k + 3] = v + 1;
            indices[k + 4] = v + 2;
            indices[k + 5] = v + 3;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
