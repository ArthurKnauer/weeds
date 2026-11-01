using Godot;

namespace Meadow;

/// <summary>
/// The mob's look: the skeleton in <see cref="Path"/> ("Stylized Halloween
/// Characters" by WillowBoxArt, CC BY 4.0, see assets/mobs/LICENSE.md), not
/// rigged, in a T-pose, UV-mapped to assets/mobs/halloween_atlas.png
/// (exported by tools/export_spooky_mobs.py). The OBJ keeps the model's native
/// scale: the origin sits at the feet with the hips centred on the Y axis,
/// <see cref="Height"/> tall, and the front (face, toes) is +Z, the mob's walking direction (heading h is
/// <c>new Basis(Vector3.Up, h)</c> applied to +Z, see <see cref="MobBrain.Forward"/>).
/// One surface, so all the mobs are one MultiMesh draw.
/// </summary>
public static class MobMesh
{
    public const string Path = "res://assets/mobs/skeleton.obj";

    /// <summary>Top of the head above the feet (m): the model's native height.</summary>
    public const float Height = 1.432f;

    /// <summary>Collision radius of the body (m); the T-posed arms reach far beyond it at the sides.</summary>
    public const float Radius = 0.35f;

    /// <summary>A bone grey until the atlas material replaces it (spooky mobs task 3).</summary>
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
