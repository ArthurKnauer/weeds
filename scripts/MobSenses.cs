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
    /// <summary>The playing field in world XZ, or null for free wandering.</summary>
    public PlayingField? Field { get; init; }
    /// <summary>The offset added to scene XZ positions to obtain world XZ for <see cref="Field"/>.</summary>
    public Vector2 WorldOffset { get; init; }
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
    /// <summary>The player's horizontal speed (m/s). No brain reads it since the collapse went (spooky-mobs task 19).</summary>
    public float Speed { get; init; }
    /// <summary>
    /// The player's horizontal velocity (scene XZ, m/s, <see cref="PlayerController.Velocity"/>): a hit
    /// knocks a skeleton back farther by its part towards it (<see cref="MobKindSettings.StunKnockPerSpeed"/>).
    /// </summary>
    public Vector2 PlayerVelocity { get; init; }
    /// <summary>Where the player's view faces, as a mob heading (<see cref="PlayerController.Heading"/>).</summary>
    public float Heading { get; init; }
    /// <summary>The player's body radius (m, <see cref="PlayerController.BodyRadius"/>): the circle of its body (<see cref="PlayerBody"/>).</summary>
    public float PlayerRadius { get; init; }
    /// <summary>The height of the player's feet (scene Y, m): its body (<see cref="PlayerBody"/>) starts there.</summary>
    public float PlayerFeet { get; init; }
    /// <summary>
    /// How tall the player's body is (m): its eye height now (<see cref="PlayerController.CurrentEyeHeight"/>,
    /// lower while crouching). 0 (<c>default</c> senses): a body of no height, which no mob touches.
    /// </summary>
    public float PlayerHeight { get; init; }
    /// <summary>
    /// How far (m) the player's feet came down this frame in the air on foot (<see cref="PlayerController.Fall"/>):
    /// from <see cref="PlayerFeet"/> + this down to <see cref="PlayerFeet"/>. 0 on the ground or flying,
    /// negative while rising. A fall across the top of a skeleton's body within the two radii squashes it
    /// (<see cref="MobBrain.Stomped"/>).
    /// </summary>
    public float PlayerFall { get; init; }

    /// <summary>
    /// The balls the skeletons may play (<see cref="Pumpkins"/>), the first <see cref="BallCount"/> of
    /// <see cref="Balls"/> (null: none), and how fast a rolling one slows (m/s²): what
    /// <see cref="MobUtility.Choose(MobStore, MobKindSettings[], in MobSenses)"/> weighs.
    /// </summary>
    public KickablePumpkin[]? Balls { get; init; }
    public int BallCount { get; init; }
    public float BallDeceleration { get; init; }
    /// <summary>The balls' gravity (m/s²): when a bouncing one comes down low enough to kick (<see cref="PumpkinKicks.LowAt"/>).</summary>
    public float BallGravity { get; init; }
    /// <summary><see cref="Balls"/> up to <see cref="BallCount"/>.</summary>
    public ReadOnlySpan<KickablePumpkin> BallSpan => Balls.AsSpan(0, Balls == null ? 0 : Math.Min(BallCount, Balls.Length));

    /// <summary>
    /// The player's body for the collisions (<see cref="MobCollision"/>): a circle of
    /// <see cref="PlayerRadius"/> about <see cref="Player"/> from <see cref="PlayerFeet"/> up <see cref="PlayerHeight"/>.
    /// </summary>
    public MobBody PlayerBody => new(Player, PlayerRadius, PlayerFeet, PlayerFeet + PlayerHeight);
    /// <summary>The camera in 3D (scene, m): <see cref="Camera"/> with its height.</summary>
    public Vector3 Eye { get; init; }
    /// <summary>Where the camera looks in 3D, pitch included: a unit vector, or zero for no view.</summary>
    public Vector3 Look { get; init; }
    /// <summary>Cosine of the half view angle to the screen's corners (<see cref="DiagonalHalfView"/>).</summary>
    public float CosHalfDiagonal { get; init; }
    /// <summary>The player's recent moves, which the copying skeletons play late; null: nothing to copy (they only turn and crouch).</summary>
    public PlayerEcho? Echo { get; init; }
    /// <summary>Now on the mobs' clock (s), the time the <see cref="Echo"/> was last recorded at.</summary>
    public double Time { get; init; }
    /// <summary>
    /// The player's hit this frame (<see cref="PlayerController.AttackedThisFrame"/>, scene
    /// space): every mob of a kind that can be stunned (<see cref="MobKindSettings.StunSeconds"/>)
    /// whose body it meets is <see cref="MobAction.Stunned"/>. <c>default</c>: no attack.
    /// </summary>
    public AttackSphere Attack { get; init; }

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
    /// True when a sphere at <paramref name="centre"/> (scene, m) with radius
    /// <paramref name="radius"/> may be in view, pitch included: either the level test
    /// (<see cref="IsWatched(in MobSenses, Vector2, float, float)"/> on the centre's XZ, the
    /// plan's definition) or the pitched one says so. The pitched test is a round cone about
    /// <see cref="Look"/> through the screen's corners (<see cref="CosHalfDiagonal"/>), which holds
    /// the whole view frustum, widened by the sphere's angular radius, within
    /// <paramref name="maxDistance"/> of <see cref="Eye"/>: from high up, looking down, it catches
    /// the ground below, which the level test misses when it lies behind the level view. Both err
    /// on the side of watched (the round cone by ~4° at the sides of a 16:9 screen); no occlusion.
    /// </summary>
    public static bool IsWatched(in MobSenses senses, Vector3 centre, float radius, float maxDistance)
    {
        if (IsWatched(senses, new Vector2(centre.X, centre.Z), radius, maxDistance))
            return true;
        if (senses.Look == Vector3.Zero)
            return false;
        Vector3 to = centre - senses.Eye;
        float distanceSquared = to.LengthSquared();
        if (distanceSquared > maxDistance * maxDistance)
            return false;
        radius = MathF.Max(0f, radius);
        if (distanceSquared <= radius * radius)
            return true;
        float distance = MathF.Sqrt(distanceSquared);
        float off = MathF.Acos(Math.Clamp(to.Dot(senses.Look) / distance, -1f, 1f));
        float half = MathF.Acos(Math.Clamp(senses.CosHalfDiagonal, -1f, 1f));
        return off <= half + MathF.Asin(radius / distance);
    }

    /// <summary>
    /// The half view angle (radians) to the screen's corners of a camera with
    /// <paramref name="fovDegrees"/> at <paramref name="aspect"/> (as
    /// <see cref="HorizontalHalfView"/>): atan(√(tan² h + tan² v)), h and v the horizontal and
    /// vertical half angles. A round cone of this half angle holds the whole view.
    /// </summary>
    public static float DiagonalHalfView(float fovDegrees, float aspect, bool fovIsHorizontal)
    {
        float tanHalf = MathF.Tan(Mathf.DegToRad(fovDegrees) / 2f);
        aspect = MathF.Max(1e-6f, aspect);
        float across = fovIsHorizontal ? tanHalf : tanHalf * aspect;
        float up = fovIsHorizontal ? tanHalf / aspect : tanHalf;
        return MathF.Atan(MathF.Sqrt(across * across + up * up));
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
