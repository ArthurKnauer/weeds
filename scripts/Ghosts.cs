using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The ghosts: a special mob that appears where a pumpkin scored (<see cref="Pumpkins.Scored"/>) and flies
/// by <see cref="GhostFlight"/> (up, a wander, a close fly-by past the player, off into the sky), drawn
/// with the mesh of assets/ghost/ghost.glb (tools/export_ghost.py) at half its size (<see cref="Size"/>),
/// unshaded and additive: a pale glow of its grayscale texture (assets/ghost/ghost.png), its alpha cutting
/// the holes. Its top points along its flight, and it turns about that to face the player; it fades in
/// over <see cref="FadeInSeconds"/> and bobs gently. At most <see cref="MaxGhosts"/>;
/// gone once high above the player (<see cref="GhostFlight.Gone"/>). Time stop freezes them; positions
/// are scene space and move with <see cref="WorldOrigin.Shifted"/>.
/// </summary>
public partial class Ghosts : Node3D
{
    [Export] public Pumpkins Pumpkins { get; set; } = null!;
    [Export] public PlayerController Target { get; set; } = null!;
    /// <summary>What the ghosts keep above: an <see cref="IGround"/> (the boulders' node).</summary>
    [Export] public Node Ground { get; set; } = null!;
    [Export] public int Seed { get; set; } = 1313;

    public const int MaxGhosts = 8;
    public const float FadeInSeconds = 0.6f;
    /// <summary>The ghost is drawn this size of its mesh (about 3 m): 1.5 m.</summary>
    public const float Size = 0.5f;
    public const float BobMetres = 0.15f, BobHz = 0.7f;

    /// <summary>How many ghosts fly now, and how many have appeared since the start.</summary>
    public int Count => _ghosts.Count;
    public int Spawned { get; private set; }

    private sealed class Ghost
    {
        public GhostState State;
        public Node3D Node = null!;
        public StandardMaterial3D Material = null!;
        /// <summary>Which way its face last looked (unit, scene space).</summary>
        public Vector3 Face = Vector3.Back;
    }

    private readonly List<Ghost> _ghosts = new();
    private PackedScene? _mesh;
    private Texture2D? _texture;
    private IGround _ground = null!;
    private uint _rng;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        if (_mesh != null)
            Pumpkins.Scored -= OnScored;
    }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (Ground is not IGround ground)
        {
            NodeRefs.Fail(this, $"Ground ({Ground.Name}) does not implement IGround");
            return;
        }
        _ground = ground;
        _mesh = GD.Load<PackedScene>("res://assets/ghost/ghost.glb");
        _texture = GD.Load<Texture2D>("res://assets/ghost/ghost.png");
        _rng = MobRandom.Seed(Seed, -4);
        Pumpkins.Scored += OnScored;
    }

    private void OnOriginShifted(Vector3 shift)
    {
        foreach (Ghost ghost in _ghosts)
            ghost.State.Position -= shift;
    }

    private void OnScored(Vector3 at)
    {
        if (_ghosts.Count >= MaxGhosts)
            return;
        var material = new StandardMaterial3D
        {
            AlbedoTexture = _texture,
            AlbedoColor = new Color(1f, 1f, 1f, 0f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        };
        Node3D node = _mesh!.Instantiate<Node3D>();
        foreach (Node child in node.FindChildren("*", nameof(GeometryInstance3D), true, false))
            ((GeometryInstance3D)child).MaterialOverride = material;
        AddChild(node);
        uint seed = MobRandom.Next(ref _rng);
        var ghost = new Ghost { State = GhostFlight.Spawn(at, MobRandom.Range(ref _rng, -Mathf.Pi, Mathf.Pi), seed), Node = node, Material = material };
        _ghosts.Add(ghost);
        Spawned++;
        Place(ghost);
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.1f); // scaled: time stop freezes them
        if (_mesh == null || !(dt > 0f))
            return;
        Vector3 player = Target.GlobalPosition;
        for (int g = _ghosts.Count - 1; g >= 0; g--)
        {
            Ghost ghost = _ghosts[g];
            Vector3 p = ghost.State.Position;
            float ground = _ground.TryGetHeight(new Vector3(p.X, 1e6f, p.Z), out float h) ? h : p.Y - 5f;
            GhostFlight.Step(ref ghost.State, player, Target.CurrentEyeHeight, ground, dt);
            if (GhostFlight.Gone(ghost.State, player.Y))
            {
                ghost.Node.QueueFree();
                _ghosts.RemoveAt(g);
                continue;
            }
            Place(ghost);
        }
    }

    // The ghost's node where its flight is: its top (the mesh's +Y) along its flight, turned about that to
    // face the player (its face, +Z, as near the player as the top allows), bobbing; faded in after it
    // appeared. Hovering, its top points up.
    private void Place(Ghost ghost)
    {
        ref GhostState s = ref ghost.State;
        Vector3 up = s.Speed > 0.2f ? s.Direction : Vector3.Up;
        Vector3 toPlayer = Target.GlobalPosition + new Vector3(0f, Target.CurrentEyeHeight, 0f) - s.Position;
        Vector3 face = toPlayer - up * toPlayer.Dot(up);
        if (face.LengthSquared() < 1e-6f)
            face = ghost.Face; // the player straight along its flight: keep the last way it faced
        face = face.Normalized();
        ghost.Face = face;
        Vector3 side = up.Cross(face);
        var basis = new Basis(side, up, face).Scaled(Vector3.One * Size);
        float bob = BobMetres * MathF.Sin(MathF.Tau * BobHz * s.Age);
        ghost.Node.GlobalTransform = new Transform3D(basis, s.Position + new Vector3(0f, bob, 0f));
        ghost.Material.AlbedoColor = new Color(1f, 1f, 1f, Mathf.Clamp(s.Age / FadeInSeconds, 0f, 1f));
    }
}
