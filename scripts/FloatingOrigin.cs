using Godot;

namespace Meadow;

/// <summary>
/// Shifts the <see cref="WorldOrigin"/> once the target strays more than
/// <see cref="RebaseDistance"/> from it, by a whole number of
/// <see cref="Quantum"/>s, which brings the target back near the scene origin.
/// Each system moves its own nodes (see <see cref="WorldOrigin.Shifted"/>);
/// GPU particles cannot be moved, so the listed ones restart (pre-warmed).
/// </summary>
public partial class FloatingOrigin : Node
{
    [Export] public Node3D Target { get; set; } = null!;
    [Export(PropertyHint.Range, "16,100000,or_greater")] public float RebaseDistance { get; set; } = 1024f;
    /// <summary>Shifts are multiples of this many metres.</summary>
    [Export(PropertyHint.Range, "1,4096,or_greater")] public int Quantum { get; set; } = 256;
    [Export] public Godot.Collections.Array<GpuParticles3D> RestartOnShift { get; set; } = new();

    public int ShiftCount { get; private set; }

    public override void _EnterTree() => WorldOrigin.Reset();

    // Right after the player moves, before its followers (see ProcessOrder).
    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.FloatingOrigin;
        NodeRefs.Validate(this);
    }

    public override void _ExitTree() => WorldOrigin.Reset();

    public override void _Process(double delta)
    {
        Vector3 p = Target.GlobalPosition;
        Vector2I shift = ShiftFor(new Vector2(p.X, p.Z), RebaseDistance, Quantum);
        if (shift == Vector2I.Zero)
            return;

        WorldOrigin.Shift(shift);
        ShiftCount++;
        foreach (GpuParticles3D particles in RestartOnShift)
            particles.Restart();
    }

    /// <summary>
    /// Shift for a target at scene XZ <paramref name="scene"/>: zero while it is
    /// within <paramref name="rebaseDistance"/> of the origin (per axis), else the
    /// position rounded to multiples of <paramref name="quantum"/>.
    /// </summary>
    public static Vector2I ShiftFor(Vector2 scene, float rebaseDistance, int quantum)
    {
        if (Mathf.Abs(scene.X) <= rebaseDistance && Mathf.Abs(scene.Y) <= rebaseDistance)
            return Vector2I.Zero;
        return new Vector2I(
            Mathf.RoundToInt(scene.X / quantum) * quantum,
            Mathf.RoundToInt(scene.Y / quantum) * quantum);
    }
}
