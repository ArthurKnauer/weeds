using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The scythe cuts the grass: while it sweeps through a slash (<see cref="PlayerAvatar.Sweeping"/>,
/// in first person too, the body posed unseen), the slice of a disc round the player's feet that
/// the blade's tip (<see cref="PlayerAvatar.BladeTip"/>) turned through since the last frame, seen
/// from above and out to <see cref="Reach"/> times the tip's distance, is cut into the
/// <see cref="GrassCutMap"/>: the blades there stand as stubble from the next frame. A whole swing
/// cuts the sector it sweeps, from the feet out. Each newly cut cell throws <see cref="ClippingsPerCell"/> pieces
/// up and away from the player (<see cref="GrassClippings"/>). The heights are ignored: a 2D test,
/// as the grass is short under the swing.
/// </summary>
public partial class GrassCutting : Node
{
    [Export] public PlayerController Player { get; set; } = null!;
    [Export] public GrassField Grass { get; set; } = null!;
    /// <summary>Node implementing <see cref="IGround"/>: where the pieces land.</summary>
    [Export] public Node Ground { get; set; } = null!;
    /// <summary>How far out the sector reaches, in multiples of the blade tip's distance from the feet.</summary>
    [Export(PropertyHint.Range, "0.5,4,0.05")] public float Reach { get; set; } = 2f;
    /// <summary>Pieces thrown per newly cut 0.25 m cell, on average.</summary>
    [Export(PropertyHint.Range, "0,4,0.05")] public float ClippingsPerCell { get; set; } = 1.2f;
    [Export] public int MaxClippings { get; set; } = 2000;
    /// <summary>The pieces' colour; each varies a little around it.</summary>
    [Export] public Color ClippingColor { get; set; } = new(0.42f, 0.56f, 0.18f);

    private readonly GrassCutMap _map = new();
    private readonly List<Vector2I> _newlyCut = new();
    private GrassClippings? _clippings;
    private GrassGpuField? _field;
    private bool _wasSweeping;
    private bool _cutThisSwing;
    /// <summary>The tip last frame, from the feet then (world xz, m).</summary>
    private Vector2 _lastArm;
    /// <summary>Grown by about half a cell: the chord of each frame's slice misses a sliver of its arc.</summary>
    private const float Margin = 0.1f;

    public GrassCutMap Map => _map;

    /// <summary>A swing cut grass: told once per swing, in the frame it first cut a cell.</summary>
    public event Action? Cut;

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
            Vector2 feet = WorldOrigin.ToWorld(Player.GlobalPosition);
            Vector2 arm = WorldOrigin.ToWorld(avatar.BladeTip) - feet;
            Vector2 far = feet + arm * Reach;
            if (avatar.Sweeping)
            {
                _newlyCut.Clear();
                // The slice from where the tip was last frame to where it is (a line on the first frame),
                // the last tip's direction taken about the feet now, as the player walks.
                Vector2 lastFar = _wasSweeping ? feet + _lastArm * Reach : far;
                _map.CutQuad(feet, lastFar, far, feet, Margin, _newlyCut);
                if (!_wasSweeping)
                    _cutThisSwing = false;
                if (_newlyCut.Count > 0 && !_cutThisSwing)
                {
                    _cutThisSwing = true;
                    Cut?.Invoke();
                }
                Throw((arm - _lastArm) * Reach, dt);
            }
            _wasSweeping = avatar.Sweeping;
            _lastArm = arm;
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
                Vector2 away = (world - player).Normalized() * Mathf.Lerp(2f, 4.5f, _clippings.Random01()) + swing;
                Vector3 scene = WorldOrigin.ToScene(world.X, 0f, world.Y);
                float ground = Ground is IGround g && g.TryGetHeight(scene + Vector3.Up * 10f, out float h) ? h : Player.GlobalPosition.Y;
                scene.Y = ground + Mathf.Lerp(0.2f, 0.5f, _clippings.Random01());
                var velocity = new Vector3(away.X, Mathf.Lerp(4f, 7f, _clippings.Random01()), away.Y);
                float shade = Mathf.Lerp(0.8f, 1.2f, _clippings.Random01());
                Color color = new(ClippingColor.R * shade, ClippingColor.G * shade, ClippingColor.B * shade * 0.9f);
                _clippings.Emit(scene, velocity, Mathf.Lerp(0.3f, 0.7f, _clippings.Random01()), color);
            }
        }
    }
}
