using System;
using Godot;

namespace Meadow;

/// <summary>
/// What the mobs know of the player and the world this frame (docs/spooky-mobs.md,
/// *Senses*): made once per frame by <see cref="Mobs"/> from the player, the field and the
/// balls and handed to <see cref="MobBrain.Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>,
/// so the brain needs no nodes and the tests can make senses by hand. Plain
/// data in the store's frame: scene XZ (<see cref="Vector2.Y"/> is Z), headings
/// as <see cref="MobStore.Heading"/> (0 faces +Z, h faces <see cref="MobBrain.Forward"/>(h)).
/// The camera's view went with the tree and the acts (2026-11-05, docs/soccer.md).
///
/// <c>default</c> senses nothing: no jump, no attack, no field, no balls, the
/// player standing at the origin with a body of no height.
/// </summary>
public readonly record struct MobSenses
{
    /// <summary>The player's feet (scene XZ, m).</summary>
    public Vector2 Player { get; init; }
    /// <summary>The playing field in world XZ, or null for free wandering.</summary>
    public PlayingField? Field { get; init; }
    /// <summary>The offset added to scene XZ positions to obtain world XZ for <see cref="Field"/>.</summary>
    public Vector2 WorldOffset { get; init; }
    /// <summary>The player jumped off the ground this frame (<see cref="PlayerController.JumpedThisFrame"/>): the mummies hop.</summary>
    public bool Jumped { get; init; }
    /// <summary>
    /// The player's horizontal velocity (scene XZ, m/s, <see cref="PlayerController.Velocity"/>): a hit
    /// knocks a skeleton back farther by its part towards it (<see cref="MobKindSettings.StunKnockPerSpeed"/>).
    /// </summary>
    public Vector2 PlayerVelocity { get; init; }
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
    /// The balls the skeletons may play (<see cref="Pumpkins"/>), the first <see cref="BallCount"/> of
    /// <see cref="Balls"/> (null: none), and how fast a rolling one slows (m/s²): what the team brain
    /// (<see cref="SoccerTeams"/>), the dribble, the goalies and the human's kicks play.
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
    /// <summary>
    /// The player's hit this frame (<see cref="PlayerController.AttackedThisFrame"/>, scene
    /// space): every mob of a kind that can be stunned (<see cref="MobKindSettings.StunSeconds"/>)
    /// whose body it meets is <see cref="MobAction.Stunned"/>. <c>default</c>: no attack.
    /// </summary>
    public AttackSphere Attack { get; init; }
}
