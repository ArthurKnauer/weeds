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
/// grass: the <see cref="CanopyParameters"/> are copied from the grass
/// material whenever they change (live tuning included).
/// </summary>
public partial class Terrain : MeshInstance3D, IGround
{
    [Export] public Node3D? Target { get; set; }
    [Export] public ShaderMaterial? TerrainMaterial { get; set; }
    /// <summary>Its material is the source of the canopy shading.</summary>
    [Export] public GrassField? Grass { get; set; }
    [Export] public float Size { get; set; } = 1200f;
    [Export] public int Subdivisions { get; set; } = 400;

    /// <summary>Uniforms of grass_canopy.gdshaderinc, which terrain.gdshader shares with the plants.</summary>
    public static readonly string[] CanopyParameters =
    {
        "fuzz_color", "fuzz_strength", "fuzz_power", "fuzz_sun", "root_occlusion", "occlusion_top",
        "filter_start", "filter_end", "far_normal_blend", "far_roughness", "occlusion_depth", "blade_height",
        "height_noise_size", "height_spread", "dry_growth",
    };

    /// <summary>Spacing of the grid nodes; nodes sit on its multiples in world space.</summary>
    public float GridStep => Size / Subdivisions;

    private float _step;
    private readonly Variant[] _copied = new Variant[CanopyParameters.Length];

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree() => WorldOrigin.Shifted -= OnOriginShifted;

    private void OnOriginShifted(Vector3 shift) => GlobalPosition -= shift;

    public override void _Ready()
    {
        Mesh = CreateMesh(Size, Subdivisions);
        ((PlaneMesh)Mesh).Material = TerrainMaterial;
        _step = GridStep;

        // Vertices are displaced on the GPU; give culling generous vertical bounds.
        CustomAabb = new Aabb(new Vector3(-Size * 0.5f, -100f, -Size * 0.5f), new Vector3(Size, 200f, Size));
        CastShadow = ShadowCastingSetting.On;
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Terrain follow");

        if (TerrainMaterial != null && Grass?.GrassMaterial is ShaderMaterial grass)
        {
            // Setting a uniform re-uploads the material, so only copy changes.
            for (int i = 0; i < CanopyParameters.Length; i++)
            {
                Variant value = MaterialValues.Value(grass, CanopyParameters[i]);
                if (SameValue(value, _copied[i]))
                    continue;
                TerrainMaterial.SetShaderParameter(CanopyParameters[i], value);
                _copied[i] = value;
            }
        }

        if (Target == null)
            return;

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

    /// <summary>Equal canopy uniform values (floats and colours); anything else counts as changed.</summary>
    public static bool SameValue(Variant a, Variant b) => a.VariantType == b.VariantType && a.VariantType switch
    {
        Variant.Type.Float => a.AsDouble() == b.AsDouble(),
        Variant.Type.Color => a.AsColor() == b.AsColor(),
        Variant.Type.Bool => a.AsBool() == b.AsBool(),
        Variant.Type.Int => a.AsInt64() == b.AsInt64(),
        _ => false,
    };

    public bool TryGetHeight(Vector3 position, out float height)
    {
        Vector2 world = WorldOrigin.ToWorld(position);
        height = WorldNoise.Height(world.X, world.Y);
        return true;
    }
}
