using System;

namespace Meadow;

/// <summary>
/// The dash (right mouse button): a press flies the player forward, where the view looks, for
/// <c>seconds</c>; after it ends another press waits out <c>cooldown</c> seconds. Plain state, stepped
/// once a frame by <see cref="PlayerController"/>, so it is unit tested.
/// </summary>
public sealed class PlayerDash
{
    /// <summary>The seconds the dash has left (0: not dashing) and those until the next may start.</summary>
    public float Left { get; private set; }
    public float Cooldown { get; private set; }
    public bool Active => Left > 0f;
    // A dash with less than this left (s) is over: float steps of 1/60 s don't sum to exactly 1 s.
    private const float EndSlack = 1e-4f;

    /// <summary>
    /// Advances by <paramref name="dt"/>: a dash runs down, and the one ending starts the
    /// <paramref name="cooldown"/>; otherwise the cooldown runs down, and a <paramref name="pressed"/>
    /// press once it is over starts a dash of <paramref name="seconds"/>. Returns whether one ended this step.
    /// </summary>
    public bool Step(float dt, bool pressed, float seconds, float cooldown)
    {
        if (Active)
        {
            Left -= dt;
            if (Left > EndSlack)
                return false;
            Left = 0f;
            Cooldown = MathF.Max(0f, cooldown);
            return true;
        }
        Cooldown = MathF.Max(0f, Cooldown - dt);
        if (pressed && Cooldown <= 0f && seconds > 0f)
            Left = seconds;
        return false;
    }
}
