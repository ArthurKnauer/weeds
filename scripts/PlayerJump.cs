using System;

namespace Meadow;

/// <summary>
/// The jump's shape, platformer style (snappy rather than realistic): a jump rises
/// <see cref="Height"/> in <see cref="RiseSeconds"/>, which sets the take-off speed and the
/// gravity on the way up; it falls <see cref="FallGravityScale"/> times faster, at most at
/// <see cref="MaxFallSpeed"/>. Letting go of jump while rising cuts the jump short
/// (<see cref="CutGravityScale"/>); holding it through the apex (vertical speed within
/// <see cref="ApexSpeed"/>) floats it a little (<see cref="ApexGravityScale"/>, a few cm higher).
/// A press up to <see cref="CoyoteSeconds"/> after walking off a ledge still jumps, and one up to
/// <see cref="BufferSeconds"/> before landing jumps on landing.
/// </summary>
public readonly record struct JumpTuning(
    float Height = 3.33f,
    float RiseSeconds = 0.42f,
    float FallGravityScale = 1.6f,
    float CutGravityScale = 3f,
    float ApexSpeed = 2.5f,
    float ApexGravityScale = 0.5f,
    float MaxFallSpeed = 30f,
    float CoyoteSeconds = 0.1f,
    float BufferSeconds = 0.12f)
{
    public JumpTuning() : this(3.33f) { }

    /// <summary>The take-off speed (m/s) that rises <see cref="Height"/> in <see cref="RiseSeconds"/>.</summary>
    public float TakeoffSpeed => 2f * Height / Math.Max(RiseSeconds, 1e-3f);

    /// <summary>The gravity (m/s²) on the way up, jump held.</summary>
    public float RiseGravity => 2f * Height / MathF.Pow(Math.Max(RiseSeconds, 1e-3f), 2f);
}

/// <summary>
/// The player's jump on foot from frame to frame (<see cref="JumpTuning"/>): coyote time, the
/// buffered press, the cut when jump is let go and the gravity of each phase.
/// <see cref="PlayerController"/> calls <see cref="Step"/> once per walking frame.
/// </summary>
public sealed class PlayerJump
{
    private float _sinceGround = float.PositiveInfinity;
    private float _sincePress = float.PositiveInfinity;
    /// <summary>Rising from a jump press: letting go of jump cuts it. Not after a bounce.</summary>
    private bool _cuttable;

    /// <summary>
    /// Advances by <paramref name="dt"/> and changes <paramref name="vy"/> (m/s, up): takes off when
    /// a press still counts (<paramref name="pressed"/> this frame or buffered) and the feet are or
    /// just were on the ground, then applies this phase's gravity. True when it took off.
    /// </summary>
    public bool Step(in JumpTuning tuning, float dt, bool grounded, bool pressed, bool held, ref float vy)
    {
        _sinceGround = grounded ? 0f : _sinceGround + dt;
        _sincePress = pressed ? 0f : _sincePress + dt;
        bool tookOff = false;
        if (_sincePress <= tuning.BufferSeconds && _sinceGround <= tuning.CoyoteSeconds)
        {
            vy = tuning.TakeoffSpeed;
            _sincePress = _sinceGround = float.PositiveInfinity; // one jump per press, none more until it lands
            _cuttable = true;
            tookOff = true;
        }
        if (vy <= 0f)
            _cuttable = false;

        float gravity = tuning.RiseGravity;
        if (vy > 0f && _cuttable && !held)
            gravity *= tuning.CutGravityScale;
        else if (held && !grounded && Math.Abs(vy) < tuning.ApexSpeed)
            gravity *= tuning.ApexGravityScale;
        else if (vy < 0f)
            gravity *= tuning.FallGravityScale;
        vy = Math.Max(vy - gravity * dt, -tuning.MaxFallSpeed);
        return tookOff;
    }

    /// <summary>Thrown up by something else (a stomp's bounce): letting go of jump doesn't cut it, and it isn't a ledge to coyote-jump from.</summary>
    public void Launched()
    {
        _cuttable = false;
        _sinceGround = float.PositiveInfinity;
    }
}
