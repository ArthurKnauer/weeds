using System;
using Godot;

namespace Meadow;

/// <summary>
/// A puff of smoke: the 4 × 4 frames of assets/puff/puff.png (from the user's puff.png, resampled to 256 px frames)
/// played once on a camera-facing quad over <see cref="Seconds"/>, growing a little as it rises, then gone. Unshaded,
/// so it reads by day and by night. Time stop freezes it; it moves with <see cref="WorldOrigin.Shifted"/>.
/// <see cref="Spawn"/> starts one.
/// </summary>
public partial class Puff : MeshInstance3D
{
    public const string TexturePath = "res://assets/puff/puff.png";
    /// <summary>How long the puff plays (s), its frames (columns × rows), and how much it grows and rises over that.</summary>
    public const float Seconds = 0.8f, Growth = 0.35f, Rise = 0.4f;
    public const int Columns = 4, Rows = 4;

    private static Texture2D? _texture;
    private StandardMaterial3D _material = null!;
    private float _age, _size, _seconds = Seconds;
    private Vector3 _at;

    /// <summary>
    /// A puff <paramref name="size"/> m across centred at <paramref name="at"/> (scene), a child of <paramref name="parent"/>,
    /// playing its frames over <paramref name="seconds"/> (<see cref="Seconds"/> when 0; a trail's puffs are quicker).
    /// </summary>
    public static Puff Spawn(Node parent, Vector3 at, float size, float seconds = 0f)
    {
        _texture ??= GD.Load<Texture2D>(TexturePath);
        var puff = new Puff { _at = at, _size = size, _seconds = seconds > 0f ? seconds : Seconds };
        puff._material = new StandardMaterial3D
        {
            AlbedoTexture = _texture, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, Uv1Scale = new Vector3(1f / Columns, 1f / Rows, 1f),
        };
        puff.Mesh = new QuadMesh { Size = Vector2.One };
        puff.MaterialOverride = puff._material;
        puff.CastShadow = ShadowCastingSetting.Off;
        puff.TopLevel = true;
        parent.AddChild(puff);
        puff.Pose(0f);
        return puff;
    }

    public override void _EnterTree() => WorldOrigin.Shifted += Shift;
    public override void _ExitTree() => WorldOrigin.Shifted -= Shift;
    private void Shift(Vector3 shift) => _at -= shift;

    public override void _Process(double delta)
    {
        _age += MathF.Min((float)delta, 0.1f); // scaled: time stop freezes it
        if (_age >= _seconds)
        {
            QueueFree();
            return;
        }
        Pose(_age / _seconds);
    }

    // The frame and size at `t` (0 … 1 of its life).
    private void Pose(float t)
    {
        int frame = Math.Min(Columns * Rows - 1, (int)(t * Columns * Rows));
        _material.Uv1Offset = new Vector3((float)(frame % Columns) / Columns, (float)(frame / Columns) / Rows, 0f);
        float size = _size * (1f + Growth * t);
        GlobalTransform = new Transform3D(Basis.FromScale(new Vector3(size, size, size)), _at + Vector3.Up * (Rise * t));
    }
}
