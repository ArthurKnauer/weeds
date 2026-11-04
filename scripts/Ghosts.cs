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
/// Outside balls summon a free ghost (or a new one): it grabs the ball, carries it at its face back
/// toward the field centre, drops it just before arriving, then climbs and leaves.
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
    /// <summary>The additive material's maximum alpha, after fading in.</summary>
    public const float Opacity = 0.5f;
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
        /// <summary>The ball reserved for this retrieval, or -1 for a normal ghost.</summary>
        public int Ball = -1;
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
        if (_mesh != null && GodotObject.IsInstanceValid(Pumpkins))
        {
            Pumpkins.Scored -= OnScored;
            Pumpkins.OutsideField -= OnOutsideField;
            foreach (Ghost ghost in _ghosts)
                Pumpkins.Drop(ghost.Ball, Vector3.Zero);
        }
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
        Pumpkins.OutsideField += OnOutsideField;
    }

    private void OnOriginShifted(Vector3 shift)
    {
        foreach (Ghost ghost in _ghosts)
        {
            ghost.State.Position -= shift;
            ghost.State.RiseTo -= shift.Y;
            ghost.State.ArcStart -= shift;
            ghost.State.ArcControl -= shift;
            ghost.State.ArcEnd -= shift;
            if (ghost.State.LeaveFrom is float leaveFrom)
                ghost.State.LeaveFrom = leaveFrom - shift.Y;
        }
    }

    private void OnScored(Vector3 at) => Spawn(at);

    // Reserve one ghost per outside ball, reusing a free one before spawning another at the field centre.
    private void OnOutsideField(int ball, Vector3 at)
    {
        Ghost? nearest = null;
        float distance = float.PositiveInfinity;
        foreach (Ghost ghost in _ghosts)
        {
            if (ghost.Ball == ball)
                return;
            if (ghost.Ball >= 0 || ghost.State.Phase == GhostPhase.Leave)
                continue;
            float squared = ghost.State.Position.DistanceSquaredTo(at);
            if (squared < distance)
            {
                nearest = ghost;
                distance = squared;
            }
        }
        if (nearest == null && Pumpkins.Goals?.Field is PlayingField field)
        {
            Vector3 centre = WorldOrigin.ToScene(field.Centre.X, 0f, field.Centre.Y);
            centre.Y = GroundHeight(centre) + 1f;
            nearest = Spawn(centre);
        }
        if (nearest == null)
            return;
        nearest.Ball = ball;
        if (nearest.State.Phase != GhostPhase.Rise)
        {
            GhostFlight.FetchBall(ref nearest.State, at);
        }
    }

    private Ghost? Spawn(Vector3 at)
    {
        if (_ghosts.Count >= MaxGhosts)
            return null;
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
        return ghost;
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
            if (ghost.Ball >= 0)
                Retrieve(ghost, dt);
            else
                GhostFlight.Step(ref ghost.State, player, Target.CurrentEyeHeight, GroundHeight(p), dt);
            KeepAboveGround(ghost);
            if (GhostFlight.Gone(ghost.State, player.Y))
            {
                ghost.Node.QueueFree();
                _ghosts.RemoveAt(g);
                continue;
            }
            Place(ghost);
            if (ghost.State.Carrying)
                Pumpkins.MoveCarried(ghost.Ball, ghost.Node.GlobalPosition - ghost.Node.GlobalBasis.X.Normalized() * GhostFlight.CarryOffset);
        }
    }

    // Sweep up and down to the ball, climb 20 m with it, then arc through the delivery and departure.
    private void Retrieve(Ghost ghost, float dt)
    {
        ref GhostState state = ref ghost.State;
        if (Pumpkins.Goals?.Field is not PlayingField field || Pumpkins.BallPosition(ghost.Ball) is not Vector3 ball
            || (!state.Carrying && field.Contains(WorldOrigin.ToWorld(ball))))
        {
            Pumpkins.Drop(ghost.Ball, Vector3.Zero);
            ghost.Ball = -1;
            GhostFlight.Depart(ref state);
            return;
        }
        if (state.Phase == GhostPhase.Rise)
        {
            GhostFlight.Step(ref state, Target.GlobalPosition, Target.CurrentEyeHeight, GroundHeight(state.Position), dt);
            if (state.Phase != GhostPhase.Rise)
                GhostFlight.FetchBall(ref state, ball);
            return;
        }
        if (state.Phase == GhostPhase.Fetch)
        {
            Vector3 pickup = ball + Vector3.Up * (GhostFlight.CarryOffset + 0.2f);
            if (state.FetchDive)
                state.ArcEnd = pickup;
            if (!GhostFlight.StepArc(ref state, dt))
                return;
            if (!state.FetchDive)
            {
                GhostFlight.DiveToBall(ref state, ball);
                return;
            }
            if (state.Position.DistanceTo(pickup) <= GhostFlight.PickupReach && Pumpkins.Carry(ghost.Ball))
                GhostFlight.LiftBall(ref state);
            else
                GhostFlight.DiveToBall(ref state, ball);
            return;
        }
        Vector3 centre = WorldOrigin.ToScene(field.Centre.X, 0f, field.Centre.Y);
        centre.Y = GroundHeight(centre) + GhostFlight.CarryHeight;
        if (state.Phase == GhostPhase.LiftBall)
        {
            if (GhostFlight.StepArc(ref state, dt))
                GhostFlight.ReturnBall(ref state, centre);
            return;
        }
        GhostFlight.StepArc(ref state, dt);
        Vector2 toCentre = field.Centre - WorldOrigin.ToWorld(state.Position);
        if (toCentre.Length() > GhostFlight.DropDistance)
            return;
        Vector2 velocity = toCentre.Normalized() * GhostFlight.DropSpeed;
        Pumpkins.Drop(ghost.Ball, new Vector3(velocity.X, 0f, velocity.Y));
        ghost.Ball = -1;
        GhostFlight.Depart(ref state);
    }

    // A geometric floor, including the visual bob and the attached ball's lowest possible point.
    // Steering alone cannot prevent a descending curve from crossing a steep patch of terrain.
    private void KeepAboveGround(Ghost ghost)
    {
        float clearance = ghost.State.Carrying ? GhostFlight.CarryOffset + PumpkinKicks.Radius : 1.25f;
        float floor = GroundHeight(ghost.State.Position) + clearance + BobMetres;
        ghost.State.Position.Y = MathF.Max(ghost.State.Position.Y, floor);
    }

    private float GroundHeight(Vector3 position) =>
        _ground.TryGetHeight(new Vector3(position.X, 1e6f, position.Z), out float height) ? height : position.Y - 5f;

    // The exported mesh's top is +Y, but its textured face is -X. Keep that face toward the player,
    // perpendicular to the flight, with a spin during the rise; bob and fade in.
    private void Place(Ghost ghost)
    {
        ref GhostState s = ref ghost.State;
        Vector3 head = Target.GlobalPosition + new Vector3(0f, Target.CurrentEyeHeight, 0f);
        if (ghost.Ball >= 0 && Pumpkins.BallPosition(ghost.Ball) is Vector3 ball)
            head = ball;
        Basis orientation = GhostFlight.Orientation(s, head, ghost.Face);
        // Remember the unspun face, so looking along flight doesn't accumulate the rise's spin each frame.
        ghost.Face = -orientation.X;
        orientation = orientation.Rotated(s.Direction, GhostFlight.RiseSpin(s));
        Basis basis = orientation.Scaled(Vector3.One * Size);
        float bob = BobMetres * MathF.Sin(MathF.Tau * BobHz * s.Age);
        Vector3 position = s.Position + new Vector3(0f, bob, 0f);
        if (s.Carrying)
        {
            Vector3 front = position - orientation.X * GhostFlight.CarryOffset;
            float lift = MathF.Max(0f, GroundHeight(front) + PumpkinKicks.Radius - front.Y);
            position.Y += lift;
            s.Position.Y += lift;
        }
        ghost.Node.GlobalTransform = new Transform3D(basis, position);
        ghost.Material.AlbedoColor = new Color(1f, 1f, 1f, Opacity * Mathf.Clamp(s.Age / FadeInSeconds, 0f, 1f));
    }
}
