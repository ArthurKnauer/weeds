using Godot;

namespace Meadow;

/// <summary>
/// The mobs' look: one OBJ per <see cref="MobKind"/> (<see cref="Path"/>) from
/// "Stylized Halloween Characters" by WillowBoxArt (CC BY 4.0, see
/// assets/mobs/LICENSE.md), exported by tools/export_spooky_mobs.py: not rigged,
/// in a T-pose, UV-mapped to the one shared atlas (<see cref="AtlasPath"/>). The
/// OBJs keep the models' native scale, which <see cref="Scale"/> enlarges per kind
/// (the scaled heights are <see cref="MobKindSettings.Height"/>); each origin sits at the feet with the
/// hips (the tree's trunk) centred on the Y axis, and the front (face, toes) is
/// +Z, the mob's walking direction (heading h is <c>new Basis(Vector3.Up, h)</c>
/// applied to +Z, see <see cref="MobBrain.Forward"/>). One surface each, so a
/// kind is one MultiMesh draw, and all kinds share <see cref="Material"/>.
/// </summary>
public static class MobMesh
{
    /// <summary>The packed gradient atlas every kind's UVs point into (imported with mipmaps, so far mobs don't shimmer).</summary>
    public const string AtlasPath = "res://assets/mobs/halloween_atlas.png";

    /// <summary>The kind's OBJ: assets/mobs/&lt;name&gt;.obj.</summary>
    public static string Path(MobKind kind) => $"res://assets/mobs/{MobKinds.Name(kind)}.obj";

    /// <summary>How much bigger than its OBJ the kind is drawn: the skeleton 1.5 (2026-11-02), the others 1.</summary>
    public static float Scale(MobKind kind) => kind == MobKind.Skeleton ? 1.5f : 1f;

    /// <summary>
    /// A copy of the kind's mesh at its <see cref="Scale"/> (about the feet), so
    /// setting its material leaves the cached resource alone.
    /// </summary>
    public static ArrayMesh CreateMesh(MobKind kind)
    {
        var mesh = (ArrayMesh)GD.Load<ArrayMesh>(Path(kind)).Duplicate();
        float scale = Scale(kind);
        if (scale == 1f)
            return mesh;
        // Uniform, so the normals and tangents stay as they are.
        Godot.Collections.Array arrays = mesh.SurfaceGetArrays(0);
        Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        for (int v = 0; v < vertices.Length; v++)
            vertices[v] *= scale;
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        var scaled = new ArrayMesh();
        scaled.AddSurfaceFromArrays(mesh.SurfaceGetPrimitiveType(0), arrays);
        return scaled;
    }

    /// <summary>
    /// The one material of all kinds: the atlas as albedo, matte. Shadows come
    /// from the instance's <c>CastShadow</c>, which is on by default.
    /// </summary>
    public static StandardMaterial3D Material() => new()
    {
        AlbedoTexture = GD.Load<Texture2D>(AtlasPath),
        Roughness = 0.85f,
    };
}
