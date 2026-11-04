using System;
using Godot;

namespace Meadow;

/// <summary>
/// A rigged kind's mesh, ready for shaders/mob_rig.gdshader: <c>CUSTOM0</c> holds each
/// vertex's two strongest bones (<see cref="RigBone"/>, as floats) and the first one's
/// share of the two, and <see cref="Pivots"/> the bone heads, both at the kind's scale.
/// </summary>
public sealed record RigModel(ArrayMesh Mesh, Vector3[] Pivots);

/// <summary>
/// The mobs' look: one model per <see cref="MobKind"/> (<see cref="Path"/>) from
/// "Stylized Halloween Characters" by WillowBoxArt (CC BY 4.0, see
/// assets/mobs/LICENSE.md), exported by tools/export_spooky_mobs.py: OBJs, not
/// rigged, but for the skeleton's GLB with its six-bone rig (<see cref="LoadRig"/>), all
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

    /// <summary>The kind's model: assets/mobs/&lt;name&gt;.glb for a rigged kind (<see cref="IsRigged"/>), else &lt;name&gt;.obj.</summary>
    public static string Path(MobKind kind) => $"res://assets/mobs/{MobKinds.Name(kind)}.{(IsRigged(kind) ? "glb" : "obj")}";

    /// <summary>The kinds with a rig (tools/export_spooky_mobs.py): the skeleton and the zombie, on the same six bones.</summary>
    public static bool IsRigged(MobKind kind) => MobKinds.IsSkeletal(kind);

    /// <summary>The rigged kinds' shader (<see cref="RigMaterial"/>).</summary>
    public const string RigShaderPath = "res://shaders/mob_rig.gdshader";

    /// <summary>
    /// How much bigger than its OBJ the kind is drawn: the skeleton 1.5 (2026-11-02), the zombie as tall as
    /// the skeleton (its mesh 1.581 m to the skeleton's 1.432), the others 1.
    /// </summary>
    public static float Scale(MobKind kind) => kind switch
    {
        MobKind.Skeleton => 1.5f,
        MobKind.Zombie => 1.5f * 1.432f / 1.581f,
        _ => 1f,
    };

    /// <summary>
    /// A copy of the kind's mesh at its <see cref="Scale"/> (about the feet), so
    /// setting its material leaves the cached resource alone.
    /// </summary>
    public static ArrayMesh CreateMesh(MobKind kind)
    {
        if (IsRigged(kind))
            return LoadRig(kind).Mesh;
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
    /// A rigged kind's mesh and pivots from its GLB (<see cref="Path"/>), scaled by
    /// <see cref="Scale"/>: the skin's weights become two bones per vertex in
    /// <c>CUSTOM0</c> (the rig weights at most two per vertex, so nothing is lost),
    /// matched to <see cref="RigBone"/> by name (<see cref="MobRig.BoneNames"/>), and
    /// the pivots are the bones' heads at rest. Throws when the file lacks a bone.
    /// </summary>
    public static RigModel LoadRig(MobKind kind)
    {
        Node root = GD.Load<PackedScene>(Path(kind)).Instantiate();
        try
        {
            Skeleton3D skeleton = Find<Skeleton3D>(root) ?? throw new InvalidOperationException($"{Path(kind)}: no Skeleton3D");
            MeshInstance3D body = Find<MeshInstance3D>(root) ?? throw new InvalidOperationException($"{Path(kind)}: no mesh");
            float scale = Scale(kind);

            // Skeleton bone -> RigBone, by name (Godot may write the '.' of "arm.L" as '_').
            var rigOf = new int[skeleton.GetBoneCount()];
            var pivots = new Vector3[MobRig.BoneCount];
            var found = new bool[MobRig.BoneCount];
            for (int b = 0; b < rigOf.Length; b++)
            {
                rigOf[b] = Array.FindIndex(MobRig.BoneNames, n => n.Replace('.', '_') == skeleton.GetBoneName(b).Replace('.', '_'));
                if (rigOf[b] < 0)
                    continue;
                pivots[rigOf[b]] = skeleton.GetBoneGlobalRest(b).Origin * scale;
                found[rigOf[b]] = true;
            }
            int missing = Array.IndexOf(found, false);
            if (missing >= 0)
                throw new InvalidOperationException($"{Path(kind)}: no bone \"{MobRig.BoneNames[missing]}\"");

            // The mesh's bone indices count the skin's binds; each bind names its skeleton bone.
            Skin skin = body.Skin;
            var bindRig = new int[skin.GetBindCount()];
            for (int j = 0; j < bindRig.Length; j++)
            {
                int bone = skin.GetBindBone(j);
                if (bone < 0)
                    bone = skeleton.FindBone(skin.GetBindName(j));
                bindRig[j] = bone >= 0 ? rigOf[bone] : -1;
            }

            Godot.Collections.Array arrays = body.Mesh.SurfaceGetArrays(0);
            Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
            float[] weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            int per = bones.Length / vertices.Length; // 4 or 8 influences
            var custom = new float[vertices.Length * 4];
            for (int v = 0; v < vertices.Length; v++)
            {
                vertices[v] *= scale; // uniform: the normals stay
                int a = -1, b = -1;
                float wa = 0f, wb = 0f;
                for (int n = 0; n < per; n++)
                {
                    float w = weights[v * per + n];
                    int bone = bindRig[bones[v * per + n]];
                    if (w <= 0f || bone < 0)
                        continue;
                    if (w > wa)
                    {
                        (b, wb) = (a, wa);
                        (a, wa) = (bone, w);
                    }
                    else if (w > wb)
                        (b, wb) = (bone, w);
                }
                if (a < 0)
                    a = (int)RigBone.Torso;
                custom[v * 4] = a;
                custom[v * 4 + 1] = b < 0 ? a : b;
                custom[v * 4 + 2] = wa + wb > 0f ? wa / (wa + wb) : 1f;
            }
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.Bones] = default;
            arrays[(int)Mesh.ArrayType.Weights] = default;
            arrays[(int)Mesh.ArrayType.Custom0] = custom;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays,
                flags: (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift));
            return new RigModel(mesh, pivots);
        }
        finally
        {
            root.Free();
        }
    }

    private static T? Find<T>(Node node) where T : Node
    {
        if (node is T found)
            return found;
        foreach (Node child in node.GetChildren())
            if (Find<T>(child) is T inner)
                return inner;
        return null;
    }

    /// <summary>
    /// A rigged kind's material: <see cref="Material"/>'s look (the atlas, matte) on
    /// shaders/mob_rig.gdshader, which turns each vertex by its instance's bones from
    /// the bone texture (<see cref="Mobs"/> sets <c>bones</c> and <c>bone_row_mobs</c>).
    /// </summary>
    public static ShaderMaterial RigMaterial()
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>(RigShaderPath) };
        material.SetShaderParameter("atlas", GD.Load<Texture2D>(AtlasPath));
        material.SetShaderParameter("roughness", 0.85f);
        return material;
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
