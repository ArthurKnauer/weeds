using System;
using Godot;

namespace Meadow;

/// <summary>
/// What the mobs know of the player this frame (docs/spooky-mobs.md,
/// *Senses*): made once per frame by <see cref="Mobs"/> from the player and its
/// camera and handed to <see cref="MobBrain.Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>,
/// so the brain needs no nodes and the tests can make senses by hand. Plain
/// data in the store's frame: scene XZ (<see cref="Vector2.Y"/> is Z), headings
/// as <see cref="MobStore.Heading"/> (0 faces +Z, h faces <see cref="MobBrain.Forward"/>(h)).
///
/// <c>default</c> senses nothing: no jump, no view (nothing is watched), the
/// player standing at the origin.
/// </summary>
public readonly record struct MobSenses
{
    /// <summary>The player's feet (scene XZ, m).</summary>
    public Vector2 Player { get; init; }
    /// <summary>The camera (scene XZ, m).</summary>
    public Vector2 Camera { get; init; }
    /// <summary>Where the camera looks, level: a unit XZ vector, or zero for no view.</summary>
    public Vector2 View { get; init; }
    /// <summary>Cosine of the horizontal half view angle (<see cref="HorizontalHalfView"/>).</summary>
    public float CosHalfView { get; init; }
    /// <summary>The player crouches (<see cref="PlayerController.Crouching"/>).</summary>
    public bool Crouching { get; init; }
    /// <summary>The player jumped off the ground this frame (<see cref="PlayerController.JumpedThisFrame"/>).</summary>
    public bool Jumped { get; init; }
    /// <summary>The player's horizontal speed (m/s).</summary>
    public float Speed { get; init; }
    /// <summary>Where the player's body faces, as a mob heading (<see cref="PlayerController.Heading"/>).</summary>
    public float Heading { get; init; }
    /// <summary>The player's body radius (m, <see cref="PlayerController.BodyRadius"/>): a bump is closer than this plus the mob's.</summary>
    public float PlayerRadius { get; init; }

    /// <summary>
    /// True when a mob at <paramref name="position"/> with radius
    /// <paramref name="radius"/> may be in view: within <paramref name="maxDistance"/>
    /// of the camera and inside the horizontal view cone widened by the mob's
    /// angular radius, asin(radius / distance), so a mob whose side shows at the
    /// screen's edge counts. A camera inside the radius always watches. Terrain
    /// and grass don't hide anything: a hidden mob counts as watched (the safe
    /// side for a mob that freezes while watched). No view (<see cref="View"/>
    /// zero) watches nothing. Level only: the camera's pitch is ignored.
    /// </summary>
    public static bool IsWatched(in MobSenses senses, Vector2 position, float radius, float maxDistance)
    {
        if (senses.View == Vector2.Zero)
            return false;
        Vector2 to = position - senses.Camera;
        float distanceSquared = to.LengthSquared();
        if (distanceSquared > maxDistance * maxDistance)
            return false;
        radius = MathF.Max(0f, radius);
        if (distanceSquared <= radius * radius)
            return true;
        float distance = MathF.Sqrt(distanceSquared);
        float off = MathF.Acos(Math.Clamp(to.Dot(senses.View) / distance, -1f, 1f));
        float half = MathF.Acos(Math.Clamp(senses.CosHalfView, -1f, 1f));
        return off <= half + MathF.Asin(radius / distance);
    }

    /// <summary>
    /// The horizontal half view angle (radians) of a camera with
    /// <paramref name="fovDegrees"/> (Godot's <c>Camera3D.Fov</c>) at
    /// <paramref name="aspect"/> (width / height): the FOV itself when it is
    /// horizontal (<c>KeepWidth</c>), else atan(tan(fov / 2) · aspect).
    /// </summary>
    public static float HorizontalHalfView(float fovDegrees, float aspect, bool fovIsHorizontal)
    {
        float half = Mathf.DegToRad(fovDegrees) / 2f;
        return fovIsHorizontal ? half : MathF.Atan(MathF.Tan(half) * aspect);
    }
}
