using System;
using Godot;

namespace Meadow;

/// <summary>Death walks round the outside of the pitch and never collides with play, its songs playing from it (<see cref="DeathSongs"/>).</summary>
public partial class DeathWalker : Node3D
{
    public Goals Goals { get; set; } = null!;
    public Node Ground { get; set; } = null!;
    private PlayerAvatar? _avatar;
    private Pumpkins? _pumpkins;
    private float _angle, _heading;
    private bool _placed;
    public override void _EnterTree() => WorldOrigin.Shifted += Shift;
    public override void _ExitTree() { WorldOrigin.Shifted -= Shift; _avatar?.Dispose(); }
    private void Shift(Vector3 shift) => GlobalPosition -= shift;
    public override void _Ready()
    {
        _avatar = new PlayerAvatar(this, true) { GroundedStyle = true, Size = 2f }; // twice the player's Death (2026-11-05)
        AddChild(new DeathSongs()); // its music, from where it walks
    }
    public override void _Process(double delta)
    {
        if (Goals.Field is not PlayingField field || Ground is not IGround ground || _avatar == null) return;
        float dt = MathF.Min((float)delta, 0.1f);
        // Godot can deliver a tiny scaled delta at time stop; dividing a height change by it corrupts the rig.
        if (GameTime.Frozen || !(dt > 1e-6f)) return;
        _angle += dt * 3.2f / MathF.Max(1f, 0.5f * (field.Length + field.Width));
        // An ellipse circumscribed around the corners keeps the entire route outside the pitch.
        float a = (0.5f * field.Length + 6f) * MathF.Sqrt(2f), b = (0.5f * field.Width + 6f) * MathF.Sqrt(2f);
        Vector2 off = field.Along * (a * MathF.Cos(_angle)) + field.Across * (b * MathF.Sin(_angle));
        Vector2 at = field.Centre + off;
        Vector3 desired = WorldOrigin.ToScene(at.X, 0f, at.Y);
        if (ground.TryGetHeight(desired + Vector3.Up * 1e4f, out float y)) desired.Y = y;
        Vector3 before = GlobalPosition;
        GlobalPosition = desired;
        Vector3 velocity = _placed ? (desired - before) / dt : Vector3.Zero;
        _placed = true;
        _heading = MobBrain.TurnToward(_heading, MobBrain.HeadingTo(new Vector2(velocity.X, velocity.Z), _heading), 3f * dt);
        _pumpkins ??= GetParent()?.GetNodeOrNull<Pumpkins>("Pumpkins");
        _avatar.Update(desired, _heading, velocity, false, false, false, dt, _pumpkins?.LookTarget(desired));
    }
}
