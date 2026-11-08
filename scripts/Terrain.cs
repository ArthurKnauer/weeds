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
/// </summary>
public partial class Terrain : MeshInstance3D, IGround
{
    /// <summary>Render layer 18: ground and vegetation receiving the human player's light.</summary>
    public const uint GroundLightLayer = 1u << 17;
    [Export] public Node3D Target { get; set; } = null!;
    [Export] public ShaderMaterial TerrainMaterial { get; set; } = null!;
    [Export] public float Size { get; set; } = 1200f;
    [Export] public int Subdivisions { get; set; } = 400;

    /// <summary>Spacing of the grid nodes; nodes sit on its multiples in world space.</summary>
    public float GridStep => Size / Subdivisions;

    private float _step;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree() => WorldOrigin.Shifted -= OnOriginShifted;

    private void OnOriginShifted(Vector3 shift) => GlobalPosition -= shift;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        Layers |= GroundLightLayer;
        Mesh = CreateMesh(Size, Subdivisions);
        ((PlaneMesh)Mesh).Material = TerrainMaterial;
        // The far relief samples the meadow noise through its own, anisotropic sampler.
        TerrainMaterial.SetShaderParameter("far_relief_noise", TerrainMaterial.GetShaderParameter("meadow_noise"));
        _step = GridStep;

        // Vertices are displaced on the GPU; give culling generous vertical bounds.
        CustomAabb = new Aabb(new Vector3(-Size * 0.5f, -100f, -Size * 0.5f), new Vector3(Size, 200f, Size));
        CastShadow = ShadowCastingSetting.On;
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Terrain follow");

        var (x, z) = WorldOrigin.ToWorldPrecise(Target.GlobalPosition);
        GlobalPosition = WorldOrigin.ToScene(Math.Round(x / _step) * _step, 0f, Math.Round(z / _step) * _step);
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
        height = PitchSurface.Height(world.X, world.Y);
        return true;
    }
}
