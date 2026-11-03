using System;
using Godot;

namespace Meadow;

/// <summary>
/// The player's hit (docs/spooky-mobs.md, task 20): a sphere in front of the player
/// (<see cref="InFront"/>), handed to the mobs as <see cref="MobSenses.Attack"/> in the
/// frame the player attacks. Every skeleton whose body (<see cref="MobBody"/>) it meets
/// is stunned (<see cref="MobAction.Stunned"/>). <c>default</c> (radius 0) hits nothing:
/// no attack this frame.
/// </summary>
public readonly record struct AttackSphere(Vector3 Centre, float Radius)
{
    /// <summary>
    /// The sphere of <paramref name="radius"/> <paramref name="reach"/> m ahead of the feet
    /// (<paramref name="feet"/>, scene) along <paramref name="heading"/> (a mob heading, level:
    /// <see cref="MobBrain.Forward"/>) and <paramref name="height"/> m above them (the chest).
    /// </summary>
    public static AttackSphere InFront(Vector3 feet, float heading, float reach, float height, float radius)
    {
        Vector2 ahead = MobBrain.Forward(heading) * reach;
        return new AttackSphere(feet + new Vector3(ahead.X, height, ahead.Y), radius);
    }

    /// <summary>
    /// True when the sphere meets <paramref name="body"/>: the body's nearest point to the
    /// centre (the circle about its <see cref="MobBody.Centre"/>, between its
    /// <see cref="MobBody.Bottom"/> and <see cref="MobBody.Top"/>, as the collisions take it) lies
    /// closer than <see cref="Radius"/>. Touching isn't meeting; no radius hits nothing.
    /// </summary>
    public bool Hits(in MobBody body)
    {
        if (!(Radius > 0f))
            return false;
        var across = new Vector2(Centre.X - body.Centre.X, Centre.Z - body.Centre.Y);
        float outside = MathF.Max(0f, across.Length() - MathF.Max(0f, body.Radius));
        float above = Centre.Y > body.Top ? Centre.Y - body.Top : Centre.Y < body.Bottom ? body.Bottom - Centre.Y : 0f;
        return outside * outside + above * above < Radius * Radius;
    }
}

/// <summary>
/// When a click becomes an attack (<see cref="PlayerController.AttackedThisFrame"/>): only a
/// click made while the mouse is captured counts, so the click that captures the mouse (back
/// to mouse look) or one on an open menu or panel (the cursor is free then) doesn't attack;
/// and at most one attack per <c>cooldown</c> seconds: a click during the cooldown is
/// dropped, not kept for later. A counted click held down attacks again each time the
/// cooldown runs out, until it is released. Plain data, so the player node only feeds it.
/// </summary>
public struct PlayerAttack
{
    private float _cooldownLeft;
    private bool _pressed;
    private bool _held;

    /// <summary>A click of the attack button; <paramref name="mouseCaptured"/>: the mouse was captured (mouse look) when it came.</summary>
    public void Press(bool mouseCaptured)
    {
        if (mouseCaptured)
        {
            _pressed = true;
            _held = true;
        }
    }

    /// <summary>
    /// Advances the cooldown by <paramref name="dt"/> s and returns whether a click since the
    /// last step attacks now, or a counted click still <paramref name="held"/> down (the
    /// button pressed and the mouse captured: once not, the hold is over until the next
    /// counted click); if so, the next one can't for <paramref name="cooldown"/> s.
    /// </summary>
    public bool Step(float dt, float cooldown, bool held = false)
    {
        _cooldownLeft = MathF.Max(0f, _cooldownLeft - MathF.Max(0f, dt));
        _held &= held;
        bool attacks = (_pressed || _held) && _cooldownLeft <= 0f;
        _pressed = false;
        if (attacks)
            _cooldownLeft = MathF.Max(0f, cooldown);
        return attacks;
    }
}
