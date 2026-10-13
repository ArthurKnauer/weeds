using System;
using Godot;

namespace Meadow;

/// <summary>
/// Endless ground: a fixed grid mesh that follows the target, snapped to the
/// grid spacing in world space so vertices never swim, not even when the
/// <see cref="WorldOrigin"/> shifts. Height is applied in terrain.gdshader;
/// <see cref="WorldNoise"/> mirrors it on the CPU so the terrain can serve as
/// the player's <see cref="IGround"/>.
/// </summary>
public partial class Terrain : MeshInstance3D, IGround
{
    [Export] public Node3D? Target { get; set; }
    [Export] public ShaderMaterial? TerrainMaterial { get; set; }
    [Export] public float Size { get; set; } = 1200f;
    [Export] public int Subdivisions { get; set; } = 400;

    private float _step;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree() => WorldOrigin.Shifted -= OnOriginShifted;

    private void OnOriginShifted(Vector3 shift) => GlobalPosition -= shift;

    public override void _Ready()
    {
        Mesh = new PlaneMesh
        {
            Size = new Vector2(Size, Size),
            SubdivideWidth = Subdivisions - 1,
            SubdivideDepth = Subdivisions - 1,
            Material = TerrainMaterial,
        };
        _step = Size / Subdivisions;

        // Vertices are displaced on the GPU; give culling generous vertical bounds.
        CustomAabb = new Aabb(new Vector3(-Size * 0.5f, -100f, -Size * 0.5f), new Vector3(Size, 200f, Size));
        CastShadow = ShadowCastingSetting.On;
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Terrain follow");

        if (Target == null)
            return;

        var (x, z) = WorldOrigin.ToWorldPrecise(Target.GlobalPosition);
        GlobalPosition = WorldOrigin.ToScene(Math.Round(x / _step) * _step, 0f, Math.Round(z / _step) * _step);
    }

    public bool TryGetHeight(Vector3 position, out float height)
    {
        Vector2 world = WorldOrigin.ToWorld(position);
        height = WorldNoise.Height(world.X, world.Y);
        return true;
    }
}
