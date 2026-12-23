using System;
using Godot;

namespace Meadow;

/// <summary>
/// Endless ground: a fixed grid mesh that follows the target, snapped to the
/// grid spacing in world space so vertices never swim, not even when the
/// <see cref="WorldOrigin"/> shifts. Height is applied in terrain.gdshader;
/// <see cref="WorldNoise"/> mirrors it on the CPU so the terrain can serve as
/// the player's <see cref="IGround"/>.
///
/// Far away the ground stands in for the grass, so it is shaded like the
/// grass: terrain.gdshader shares the canopy uniforms of
/// grass_canopy.gdshaderinc with the plants as global shader parameters.
///
/// Beyond the fine grid a coarser ring (<see cref="FarSize"/>, <see cref="FarStep"/>)
/// carries the ground out to where the haze hides it. Both follow the target on
/// the ring's step, so the ring's inner edge meets the grid's outer edge node for
/// node, and the grid's edge vertices between two ring nodes take the straight
/// line between them (terrain.gdshader's terrain_stitch): no cracks.
/// </summary>
public partial class Terrain : MeshInstance3D, IGround
{
    [Export] public Node3D Target { get; set; } = null!;
    [Export] public ShaderMaterial TerrainMaterial { get; set; } = null!;
    [Export] public float Size { get; set; } = 1200f;
    [Export] public int Subdivisions { get; set; } = 400;
    /// <summary>Side (m) of the coarse ring around the grid; at most <see cref="Size"/> for none.</summary>
    [Export] public float FarSize { get; set; } = 4800f;
    /// <summary>Spacing (m) of the ring's nodes: a multiple of <see cref="GridStep"/> that divides half of
    /// <see cref="Size"/>.</summary>
    [Export] public float FarStep { get; set; } = 24f;

    /// <summary>Spacing of the grid nodes; nodes sit on its multiples in world space.</summary>
    public float GridStep => Size / Subdivisions;

    /// <summary>The step (m) the mesh follows the target on: the ring's (the grid's without a ring), so the
    /// target is up to half of it off the centre on each axis.</summary>
    public float FollowStep { get; private set; }
    /// <summary>The far ring's node name (GrassBench's `ring` step finds it by it).</summary>
    public const string FarRingName = "FarRing";
    private static readonly StringName StitchParam = "terrain_stitch";

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree() => WorldOrigin.Shifted -= OnOriginShifted;

    private void OnOriginShifted(Vector3 shift) => GlobalPosition -= shift;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        Mesh = CreateMesh(Size, Subdivisions);
        ((PlaneMesh)Mesh).Material = TerrainMaterial;
        // The far relief samples the meadow noise through its own, anisotropic sampler.
        TerrainMaterial.SetShaderParameter("far_relief_noise", TerrainMaterial.GetShaderParameter("meadow_noise"));
        FollowStep = GridStep;

        // Vertices are displaced on the GPU; give culling generous vertical bounds.
        CustomAabb = new Aabb(new Vector3(-Size * 0.5f, -100f, -Size * 0.5f), new Vector3(Size, 200f, Size));
        CastShadow = ShadowCastingSetting.On;

        if (FarSize > Size)
        {
            float half = Size * 0.5f;
            if (!(FarStep >= GridStep) || !IsMultiple(FarStep, GridStep) || !IsMultiple(half, FarStep) || !IsMultiple(FarSize * 0.5f, FarStep))
            {
                GD.PushError($"Terrain: FarStep {FarStep} must be a multiple of the grid step {GridStep} dividing Size/2 and FarSize/2; no far ring.");
                return;
            }
            FollowStep = FarStep;
            SetInstanceShaderParameter(StitchParam, new Vector2(half, FarStep));
            var ring = new MeshInstance3D
            {
                Name = FarRingName,
                Mesh = CreateRingMesh(FarSize, Size, FarStep),
                MaterialOverride = TerrainMaterial,
                CastShadow = ShadowCastingSetting.Off,
                CustomAabb = new Aabb(new Vector3(-FarSize * 0.5f, -100f, -FarSize * 0.5f), new Vector3(FarSize, 200f, FarSize)),
            };
            ring.SetInstanceShaderParameter("far_ring", true);
            AddChild(ring);
        }
    }

    private static bool IsMultiple(float value, float step) => Mathf.Abs(value / step - Mathf.Round(value / step)) < 1e-4f;

    /// <summary>A flat square ring centred on the node, nodes every <paramref name="step"/> m: outer side
    /// <paramref name="size"/>, a hole of side <paramref name="hole"/> (both multiples of 2 × step).
    /// Wound as PlaneMesh is (Godot culls the other side), facing up; cells split along b-c as the grid.</summary>
    public static ArrayMesh CreateRingMesh(float size, float hole, float step)
    {
        int n = Mathf.RoundToInt(size / step);
        int holeFrom = Mathf.RoundToInt((size - hole) * 0.5f / step), holeTo = n - holeFrom;
        var vertices = new Vector3[(n + 1) * (n + 1)];
        var normals = new Vector3[vertices.Length];
        for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
            {
                vertices[z * (n + 1) + x] = new Vector3(x * step - size * 0.5f, 0f, z * step - size * 0.5f);
                normals[z * (n + 1) + x] = Vector3.Up;
            }
        var indices = new System.Collections.Generic.List<int>(n * n * 6);
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                if (x >= holeFrom && x < holeTo && z >= holeFrom && z < holeTo)
                    continue;
                int a = z * (n + 1) + x, b = a + 1, c = a + n + 1, d = c + 1;
                indices.AddRange(new[] { a, b, c, b, d, c });
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private Vector2 _farTone = new(float.NaN, float.NaN), _farSheen = new(float.NaN, float.NaN);

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Terrain follow");

        // The sky's ground past the far ring takes the far ground's tone (shaders/far_meadow.gdshaderinc).
        var tone = new Vector2(TerrainMaterial.GetShaderParameter("far_brightness").AsSingle(),
            TerrainMaterial.GetShaderParameter("far_saturation").AsSingle());
        if (tone != _farTone)
        {
            _farTone = tone;
            RenderingServer.GlobalShaderParameterSet("far_meadow_tone", tone);
        }

        var sheen = new Vector2(TerrainMaterial.GetShaderParameter("ground_fuzz").AsSingle(),
            TerrainMaterial.GetShaderParameter("far_translucency").AsSingle());
        if (sheen != _farSheen)
        {
            _farSheen = sheen;
            RenderingServer.GlobalShaderParameterSet("far_meadow_sheen", sheen);
        }

        var (x, z) = WorldOrigin.ToWorldPrecise(Target.GlobalPosition);
        GlobalPosition = WorldOrigin.ToScene(Math.Round(x / FollowStep) * FollowStep, 0f, Math.Round(z / FollowStep) * FollowStep);
    }

    /// <summary>The flat grid, centred on the node: <paramref name="subdivisions"/> cells per side.</summary>
    public static PlaneMesh CreateMesh(float size, int subdivisions) => new()
    {
        Size = new Vector2(size, size),
        SubdivideWidth = subdivisions - 1,
        SubdivideDepth = subdivisions - 1,
    };

    public bool TryGetHeight(Vector3 position, out float height)
    {
        Vector2 world = WorldOrigin.ToWorld(position);
        height = WorldNoise.Height(world.X, world.Y);
        return true;
    }
}
