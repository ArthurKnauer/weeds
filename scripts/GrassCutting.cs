using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The scythe cuts the grass: while it sweeps through a slash (<see cref="PlayerAvatar.Sweeping"/>,
/// in first person too, the body posed unseen), the strip its cutting part (<see cref="PlayerAvatar.BladeInner"/>
/// to <see cref="PlayerAvatar.BladeTip"/>) passed over since the last frame, seen from above and
/// <see cref="Thickness"/> wider, is cut into the <see cref="GrassCutMap"/>: the blades there stand
/// as stubble from the next frame. Each newly cut cell throws <see cref="ClippingsPerCell"/> pieces
/// up and away from the player (<see cref="GrassClippings"/>). The heights are ignored: a 2D test,
/// as the grass is short under the swing.
/// </summary>
public partial class GrassCutting : Node
{
    [Export] public PlayerController Player { get; set; } = null!;
    [Export] public GrassField Grass { get; set; } = null!;
    /// <summary>Node implementing <see cref="IGround"/>: where the pieces land.</summary>
    [Export] public Node Ground { get; set; } = null!;
    /// <summary>How far (m) to either side of the blade's path the grass is cut: the scythe's thickness.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float Thickness { get; set; } = 0.15f;
    /// <summary>Pieces thrown per newly cut 0.25 m cell, on average.</summary>
    [Export(PropertyHint.Range, "0,4,0.05")] public float ClippingsPerCell { get; set; } = 0.6f;
    [Export] public int MaxClippings { get; set; } = 600;
    /// <summary>The pieces' colour; each varies a little around it.</summary>
    [Export] public Color ClippingColor { get; set; } = new(0.33f, 0.47f, 0.14f);

    private readonly GrassCutMap _map = new();
    private readonly List<Vector2I> _newlyCut = new();
    private GrassClippings? _clippings;
    private GrassGpuField? _field;
    private bool _wasSweeping;
    private Vector2 _lastInner, _lastTip;

    public GrassCutMap Map => _map;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _clippings = new GrassClippings(this, Ground as IGround, MaxClippings);
    }

    public override void _ExitTree()
    {
        _clippings?.Dispose();
        _clippings = null;
    }

    public override void _Process(double delta)
    {
        // Unscaled, as the player's attack: it cuts with time stopped too.
        float dt = Mathf.Min((float)GameTime.Unscaled(delta), 0.1f);
        _clippings?.Step(dt);
        if (Player.Avatar is { } avatar)
        {
            Vector2 inner = WorldOrigin.ToWorld(avatar.BladeInner), tip = WorldOrigin.ToWorld(avatar.BladeTip);
            if (avatar.Sweeping)
            {
                _newlyCut.Clear();
                // From where the blade was last frame to where it is (just its span on the first frame).
                if (_wasSweeping)
                    _map.CutQuad(_lastInner, _lastTip, tip, inner, Thickness, _newlyCut);
                else
                    _map.CutQuad(inner, tip, tip, inner, Thickness, _newlyCut);
                Throw(tip - _lastTip, dt);
            }
            _wasSweeping = avatar.Sweeping;
            (_lastInner, _lastTip) = (inner, tip);
        }

        // A new field (the grass rebuilt) starts with no cuts on the GPU: hand it all of them.
        if (Grass.GpuField != _field)
        {
            _field = Grass.GpuField;
            _map.MarkAllDirty();
        }
        _field?.UploadCuts(_map);
    }

    /// <summary>Pieces from the cells just cut, away from the player and up, pushed along the swing.</summary>
    private void Throw(Vector2 tipMoved, float dt)
    {
        if (_clippings == null || _newlyCut.Count == 0)
            return;
        Vector2 player = WorldOrigin.ToWorld(Player.GlobalPosition);
        Vector2 swing = dt > 0f ? (tipMoved / dt).LimitLength(12f) * 0.25f : Vector2.Zero;
        foreach (Vector2I cell in _newlyCut)
        {
            float count = ClippingsPerCell;
            for (; count > 0f; count -= 1f)
            {
                if (count < 1f && _clippings.Random01() >= count)
                    break;
                var world = new Vector2((cell.X + _clippings.Random01()) * GrassCutMap.CellSize, (cell.Y + _clippings.Random01()) * GrassCutMap.CellSize);
                Vector2 away = (world - player).Normalized() * Mathf.Lerp(1.5f, 3.5f, _clippings.Random01()) + swing;
                Vector3 scene = WorldOrigin.ToScene(world.X, 0f, world.Y);
                float ground = Ground is IGround g && g.TryGetHeight(scene + Vector3.Up * 10f, out float h) ? h : Player.GlobalPosition.Y;
                scene.Y = ground + Mathf.Lerp(0.1f, 0.4f, _clippings.Random01());
                var velocity = new Vector3(away.X, Mathf.Lerp(2f, 4.5f, _clippings.Random01()), away.Y);
                float shade = Mathf.Lerp(0.8f, 1.2f, _clippings.Random01());
                Color color = new(ClippingColor.R * shade, ClippingColor.G * shade, ClippingColor.B * shade * 0.9f);
                _clippings.Emit(scene, velocity, Mathf.Lerp(0.08f, 0.25f, _clippings.Random01()), color);
            }
        }
    }
}
