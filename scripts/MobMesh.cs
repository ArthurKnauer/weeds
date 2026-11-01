using Godot;

namespace Meadow;

/// <summary>
/// The mob's look: the low-poly skeleton in <see cref="Path"/> ("Low poly
/// skeleton" by Sandwich, CC-BY 4.0, see assets/mobs/LICENSE.md), not rigged
/// and untextured. The OBJ is exported normalized: the origin sits at the feet
/// with the torso centred on the Y axis, <see cref="Height"/> tall, and the
/// front (face, toes) is +Z, the mob's walking direction (heading h is
/// <c>new Basis(Vector3.Up, h)</c> applied to +Z, see <see cref="MobBrain.Forward"/>).
/// One surface, so all the mobs are one MultiMesh draw.
/// </summary>
public static class MobMesh
{
    public const string Path = "res://assets/mobs/skeleton.obj";

    /// <summary>Top of the head above the feet (m).</summary>
    public const float Height = 1.6f;

    /// <summary>Collision radius of the body (m); the arms reach a little beyond it at the sides, the head and toes to the front.</summary>
    public const float Radius = 0.35f;

    /// <summary>The model's own colour (a grey Diffuse, 0.528 linear), as sRGB.</summary>
    public static readonly Color BoneColor = new(0.755f, 0.755f, 0.755f);

    /// <summary>A copy of the skeleton mesh, so setting its material leaves the cached resource alone.</summary>
    public static ArrayMesh CreateMesh() => (ArrayMesh)GD.Load<ArrayMesh>(Path).Duplicate();

    /// <summary>
    /// Matte, in the model's colour. Shadows come from the instance's
    /// <c>CastShadow</c>, which is on by default.
    /// </summary>
    public static StandardMaterial3D Material() => new()
    {
        AlbedoColor = BoneColor,
        Roughness = 0.75f,
    };
}
