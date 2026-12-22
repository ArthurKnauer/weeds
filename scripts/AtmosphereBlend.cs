using Godot;

namespace Meadow;

/// <summary>
/// The physical sky's weather changing at run time (docs/hillaire-sky-plan.md step 9): a new
/// target look is reached over <see cref="Seconds"/> with a smoothstep, from wherever the air is
/// (also mid-blend), so the air never jumps. Pure logic, no Node.
/// </summary>
public sealed class AtmosphereBlend
{
    /// <summary>How long a change of weather or lighting preset takes.</summary>
    public const float Seconds = 3f;

    private AtmosphereLook _from;
    private float _t = 1f;

    public AtmosphereBlend(AtmosphereLook look) => (Current, Target, _from) = (look, look, look);

    /// <summary>The air now.</summary>
    public AtmosphereLook Current { get; private set; }
    /// <summary>The air it is going to.</summary>
    public AtmosphereLook Target { get; private set; }
    public bool Blending => _t < 1f;

    /// <summary>Goes to <paramref name="look"/>: over <see cref="Seconds"/> when <paramref name="blend"/>, else at once.</summary>
    public void SetTarget(AtmosphereLook look, bool blend)
    {
        if (look == Target && (blend || !Blending))
            return;
        Target = look;
        if (blend)
        {
            _from = Current;
            _t = 0f;
        }
        else
        {
            Current = look;
            _t = 1f;
        }
    }

    /// <summary>Moves the blend on by <paramref name="seconds"/>; true when the air changed.</summary>
    public bool Advance(float seconds)
    {
        if (!Blending)
            return false;
        _t = Mathf.Min(1f, _t + Mathf.Max(seconds, 0f) / Seconds);
        Current = _t >= 1f ? Target : AtmosphereLook.Lerp(_from, Target, Mathf.SmoothStep(0f, 1f, _t));
        return true;
    }
}
