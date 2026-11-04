using System;

namespace Meadow;

/// <summary>
/// The dash (right mouse button, held): a press flies the player forward, where the view looks, for as
/// long as the button is held, at most <c>seconds</c>; after it ends another press waits as long as the
/// dash lasted (a full one a whole <c>seconds</c>, a 0.2 s tap 0.2 s). Plain state, stepped once a frame
/// by <see cref="PlayerController"/>, so it is unit tested.
/// </summary>
public sealed class PlayerDash
{
    /// <summary>The seconds the dash has left (0: not dashing) and those until the next may start.</summary>
    public float Left { get; private set; }
    public float Cooldown { get; private set; }
    public bool Active => Left > 0f;

    // How long the running dash has lasted (s): its cooldown when it ends.
    private float _used;
    // A dash with less than this left (s) is over: float steps of 1/60 s don't sum to exactly 1 s.
    private const float EndSlack = 1e-4f;

    /// <summary>
    /// Advances by <paramref name="dt"/>: a dash runs down while <paramref name="held"/> and ends when
    /// released or out of time, starting a cooldown as long as it lasted; otherwise the cooldown runs down,
    /// and a <paramref name="pressed"/> press once it is over starts a dash of at most <paramref name="seconds"/>.
    /// Returns whether one ended this step.
    /// </summary>
    public bool Step(float dt, bool pressed, bool held, float seconds)
    {
        if (Active)
        {
            if (held)
            {
                Left -= dt;
                _used += dt;
                if (Left > EndSlack)
                    return false;
            }
            Left = 0f;
            Cooldown = MathF.Min(_used, seconds);
            return true;
        }
        Cooldown = MathF.Max(0f, Cooldown - dt);
        if (pressed && Cooldown <= EndSlack && seconds > 0f)
        {
            // The frame it starts on flies too: it counts toward the length.
            Left = MathF.Max(seconds - dt, 2f * EndSlack);
            _used = dt;
        }
        return false;
    }
}
