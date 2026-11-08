using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow;

/// <summary>
/// The ghost: one, from the moment the playing field is placed (<see cref="Goals.Field"/>), for good. It
/// circles the field by <see cref="GhostFlight"/> (<see cref="GhostFlight.Patrol"/>), weaving up and down
/// and side to side, drawn with the mesh of assets/ghost/ghost.glb (tools/export_ghost.py) at three quarters of its size
/// (<see cref="Size"/>), unshaded and additive: a pale glow of its grayscale texture (assets/ghost/ghost.png, opaque
/// on black: the black adds nothing), brightened <see cref="Glow"/> times into HDR, so its bright parts pass the
/// bloom's threshold (<see cref="Bloom"/>) and glow. It floats upright, its top turning along its flight only while it
/// flies to get a ball (<see cref="GhostFlight.UpTarget"/>, eased), and it turns about its top to face the human
/// player, always (the ball it carries hangs at its face); it fades in over <see cref="FadeInSeconds"/> and bobs gently. Time stop freezes it;
/// positions are scene space and move with <see cref="WorldOrigin.Shifted"/>.
/// A scored ball (<see cref="Pumpkins.OutsideField"/>, raised only after a goal: balls out of play are teleported to
/// their restart spot instead, 2026-11-05) it fetches: it grabs the ball, carries it at its face to the centre spot and
/// sets it down there, then fetches the nearest other waiting ball, and with none left goes back to circling. As it grabs
/// a ball (and as it puts one down at the centre) it plays ghost.wav (<see cref="GrabVolumeDb"/>).
/// It is silent: its song (<see cref="GhostVoice"/>, the refrain of "Schni Schna Schnappi" on a loop,
/// <see cref="GhostSynth.Schnappi"/>) is still rendered in the background at start, but switched off at the
/// user's request (<see cref="Sing"/> is not called).
/// </summary>
public partial class Ghosts : Node3D
{
    [Export] public Pumpkins Pumpkins { get; set; } = null!;
    [Export] public PlayerController Target { get; set; } = null!;
    /// <summary>What the ghost keeps above: an <see cref="IGround"/> (the boulders' node).</summary>
    [Export] public Node Ground { get; set; } = null!;
    [Export] public int Seed { get; set; } = 1313;
    /// <summary>The ghost's song at full loudness (dB, at <see cref="SongUnitSize"/>).</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float SongVolumeDb { get; set; } = -4f;
    /// <summary>The distance (m) within which the song plays at its full volume; beyond, it falls off.</summary>
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float SongUnitSize { get; set; } = 4f;
    /// <summary>The song is silent farther away (m) than this.</summary>
    [Export(PropertyHint.Range, "1,200,0.5")] public float SongDistance { get; set; } = 55f;
    /// <summary>ghost.wav as it grabs a ball: loudness (dB, at <see cref="GrabUnitSize"/>), full within this many metres, silent beyond the distance (m).</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float GrabVolumeDb { get; set; } = 3f;
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float GrabUnitSize { get; set; } = 8f;
    [Export(PropertyHint.Range, "1,300,0.5")] public float GrabDistance { get; set; } = 120f;

    public const int SongRate = 22050;

    public const float FadeInSeconds = 0.6f;
    /// <summary>The material's alpha factor on the texture's own alpha, after fading in.</summary>
    public const float Opacity = 0.5f;
    /// <summary>The texture's brightness factor: above 1 it is emissive, in HDR, so the bloom catches it.</summary>
    [Export(PropertyHint.Range, "0,10,0.05")] public float Glow { get; set; } = 2.5f;
    /// <summary>The ghost is drawn this size of its mesh (about 2.8 m): 2.1 m (1.5 times its first size, 2026-11-08).</summary>
    public const float Size = 0.75f;
    public const float BobMetres = 0.15f, BobHz = 0.7f;
    // Grass shares large GPU draw bounds, so alpha distance sorting cannot order each blade against the ghost.
    // Its depth prepass still masks nearer blades; draw our alpha colour after its alpha colour, with depth testing on.
    internal const int AlphaPriority = 1;

    /// <summary>How many ghosts fly: 0 until the field is placed, then 1.</summary>
    public int Count => _ghost == null ? 0 : 1;
    /// <summary>What the ghost does (<see cref="GhostPhase.Patrol"/> before it exists).</summary>
    public GhostPhase Phase => _ghost?.State.Phase ?? GhostPhase.Patrol;
    /// <summary>The ghost's node (null before the field is placed).</summary>
    public Node3D? GhostNode => _ghost?.Node;

    private sealed class Ghost
    {
        public GhostState State;
        public Node3D Node = null!;
        public StandardMaterial3D Material = null!;
        public GhostVoice? Voice;
        /// <summary>Plays ghost.wav as it grabs a ball, following it.</summary>
        public AudioStreamPlayer3D Grab = null!;
        /// <summary>The ball it fetches or carries, or -1.</summary>
        public int Ball = -1;
        /// <summary>Which way its face last looked and its top points (unit, scene space).</summary>
        public Vector3 Face = Vector3.Back, Up = Vector3.Up;
    }

    private Ghost? _ghost;
    private PackedScene? _mesh;
    private Texture2D? _texture;
    private IGround _ground = null!;
    private uint _rng;
    /// <summary>`--ghost-near` ("" plain, "fetch"), or null without it.</summary>
    private readonly string? _ghostNear = CommandLine.Value("--ghost-near") ?? (CommandLine.Has("--ghost-near") ? "" : null);
    /// <summary>Outside balls it couldn't take this frame (<see cref="Pumpkins.OutsideField"/>: busy with another), by id.</summary>
    private readonly Dictionary<int, Vector3> _waiting = new();
    private Task<float[]>? _songRender = null;
    private AudioStreamWav? _song;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        if (_mesh != null && GodotObject.IsInstanceValid(Pumpkins))
        {
            Pumpkins.OutsideField -= OnOutsideField;
            Pumpkins.MatchReset -= OnMatchReset;
            if (_ghost != null)
                Pumpkins.Drop(_ghost.Ball, Vector3.Zero);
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
        int songSeed = Seed;
        // _songRender = Task.Run(() => GhostSynth.Render(SongRate, GhostSynth.Schnappi, songSeed * 31)); // song disabled for soccer
        Pumpkins.OutsideField += OnOutsideField;
        Pumpkins.MatchReset += OnMatchReset;
    }

    private void OnOriginShifted(Vector3 shift)
    {
        if (_ghost == null)
            return;
        _ghost.State.Position -= shift;
        _ghost.State.ArcStart -= shift;
        _ghost.State.ArcControl -= shift;
        _ghost.State.ArcEnd -= shift;
    }

    // A new match: the ghost lets go of its ball (the pumpkins have put every ball down) and circles the field again.
    private void OnMatchReset()
    {
        _waiting.Clear();
        if (_ghost == null)
            return;
        _ghost.Ball = -1;
        GhostFlight.BackToPatrol(ref _ghost.State);
    }

    // The ghost takes an outside ball when it has none; else the ball waits for it.
    private void OnOutsideField(int ball, Vector3 at)
    {
        if (_ghost == null || _ghost.Ball == ball)
            return;
        if (_ghost.Ball >= 0)
        {
            _waiting[ball] = at;
            return;
        }
        _ghost.Ball = ball;
        GhostFlight.FetchBall(ref _ghost.State, at);
    }

    // The ghost, on its loop round the field, beside the field's first long side, flying round it.
    private Ghost Create(PlayingField field)
    {
        var material = CreateMaterial(_texture, Tint(0f));
        Node3D node = _mesh!.Instantiate<Node3D>();
        foreach (Node child in node.FindChildren("*", nameof(GeometryInstance3D), true, false))
            ((GeometryInstance3D)child).MaterialOverride = material;
        AddChild(node);
        // Not under the scaled mesh: its distances in metres.
        var grab = new AudioStreamPlayer3D
        {
            Name = "GhostGrab", Stream = GD.Load<AudioStream>(SoundFiles.Folder + "ghost.wav"),
            VolumeDb = GrabVolumeDb, UnitSize = GrabUnitSize, MaxDistance = GrabDistance,
        };
        AddChild(grab);
        PatrolLoop loop = PatrolLoop.Around(field, (Vector2)WorldOrigin.Offset);
        const float angle = -Mathf.Pi / 2f;
        Vector2 at = loop.At(angle), ahead = loop.At(angle + 0.01f) - at;
        var position = new Vector3(at.X, 0f, at.Y);
        position.Y = GroundHeight(position) + GhostFlight.PatrolHeight;
        var ghost = new Ghost
        {
            State = GhostFlight.Spawn(position, MobBrain.HeadingTo(ahead, 0f), MobRandom.Next(ref _rng)), Node = node, Material = material, Grab = grab,
        };
        Place(ghost, 0f);
        return ghost;
    }

    internal static StandardMaterial3D CreateMaterial(Texture2D? texture, Color tint) => new()
    {
        AlbedoTexture = texture,
        AlbedoColor = tint,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        RenderPriority = AlphaPriority,
    };

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.1f); // scaled: time stop freezes it
        if (_ghostNear != null && _mesh != null && Pumpkins.Goals?.Field is PlayingField shown)
        {
            _ghost ??= Create(shown);
            HoldInView(_ghost, _ghostNear == "fetch"); // also with time stopped, as in a screenshot
            Place(_ghost, 0f);
            return;
        }
        if (_mesh == null || !(dt > 0f) || Pumpkins.Goals?.Field is not PlayingField field)
        {
            _waiting.Clear();
            if (_ghost == null || _ghost.Ball < 0)
                Pumpkins.Collector = null; // time stopped, the ghost collecting: everyone keeps watching it
            return;
        }
        _ghost ??= Create(field);
        Ghost ghost = _ghost;
        if (ghost.Ball >= 0)
            Retrieve(ghost, field, dt);
        else
            GhostFlight.Patrol(ref ghost.State, PatrolLoop.Around(field, (Vector2)WorldOrigin.Offset), GroundHeight(ghost.State.Position), dt,
                Pumpkins.Foreseen(GhostFlight.WatchSeconds)); // waits off the field where the ball is going
        KeepAboveGround(ghost);
        Place(ghost, dt);
        Pumpkins.Collector = ghost.Ball >= 0 ? ghost.Node.GlobalPosition : null; // the players and Death watch it collect
        // Sing(ghost); // song disabled at the user's request
        if (ghost.State.Carrying)
            Pumpkins.MoveCarried(ghost.Ball, ghost.Node.GlobalPosition - ghost.Node.GlobalBasis.X.Normalized() * GhostFlight.CarryOffset);
        _waiting.Clear(); // the pumpkins report them again next frame
    }

    // Give the ghost its voice once the song is rendered, and fade it in with the ghost.
    private void Sing(Ghost ghost)
    {
        if (ghost.Voice == null)
        {
            if (_song == null)
            {
                if (_songRender is not { IsCompletedSuccessfully: true })
                    return;
                _song = SoundFiles.FromSamples(_songRender.Result, SongRate, loop: true);
            }
            ghost.Voice = new GhostVoice
            {
                Stream = _song, UnitSize = SongUnitSize, MaxDistance = SongDistance, SongVolumeDb = SongVolumeDb,
            };
            ghost.Node.AddChild(ghost.Voice);
        }
        ghost.Voice.Loudness = Mathf.Clamp(ghost.State.Age / FadeInSeconds, 0f, 1f);
    }

    // Sweep up and down to the ball, climb 20 m with it, then arc to the centre and drop it there.
    private void Retrieve(Ghost ghost, PlayingField field, float dt)
    {
        ref GhostState state = ref ghost.State;
        if (Pumpkins.BallPosition(ghost.Ball) is not Vector3 ball)
        {
            Pumpkins.Drop(ghost.Ball, Vector3.Zero);
            NextBallOrPatrol(ghost);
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
            {
                GhostFlight.LiftBall(ref state);
                ghost.Grab.Play();
            }
            else
                GhostFlight.DiveToBall(ref state, ball);
            return;
        }
        Vector3 centre = Pumpkins.RestartDestination(ghost.Ball) ?? WorldOrigin.ToScene(field.Centre.X, 0f, field.Centre.Y);
        centre.Y = GroundHeight(centre) + GhostFlight.CarryHeight;
        if (state.Phase == GhostPhase.LiftBall)
        {
            if (GhostFlight.StepArc(ref state, dt))
                GhostFlight.ReturnBall(ref state, centre);
            return;
        }
        GhostFlight.StepArc(ref state, dt);
        if (Pumpkins.RestartDestination(ghost.Ball) is Vector3 destination)
        {
            Vector2 gap = new(destination.X - state.Position.X, destination.Z - state.Position.Z);
            if (gap.Length() <= 2f && Pumpkins.RestartTakerReady)
            {
                Pumpkins.PlaceForRestart(ghost.Ball);
                ghost.Grab.Play();
                NextBallOrPatrol(ghost);
            }
            return;
        }
        Vector2 toCentre = field.Centre - WorldOrigin.ToWorld(state.Position);
        if (toCentre.Length() > GhostFlight.DropDistance)
            return;
        Vector2 velocity = toCentre.Normalized() * GhostFlight.DropSpeed;
        Pumpkins.Drop(ghost.Ball, new Vector3(velocity.X, 0f, velocity.Y));
        ghost.Grab.Play();
        NextBallOrPatrol(ghost);
    }

    // Done with its ball: fetch the nearest waiting one, else back to circling the field.
    private void NextBallOrPatrol(Ghost ghost)
    {
        ghost.Ball = -1;
        int next = -1;
        Vector3 nextAt = default;
        float distance = float.PositiveInfinity;
        foreach ((int ball, Vector3 at) in _waiting)
        {
            float squared = ghost.State.Position.DistanceSquaredTo(at);
            if (squared < distance)
            {
                next = ball;
                nextAt = at;
                distance = squared;
            }
        }
        if (next < 0)
        {
            GhostFlight.BackToPatrol(ref ghost.State);
            return;
        }
        _waiting.Remove(next);
        ghost.Ball = next;
        GhostFlight.FetchBall(ref ghost.State, nextAt);
    }

    // `--ghost-near`: 6 m in front of the camera at its height, upright, or as fetching along a dive (its top at once).
    private void HoldInView(Ghost ghost, bool fetch)
    {
        if (GetViewport().GetCamera3D() is not Camera3D camera)
            return;
        Vector3 ahead = -camera.GlobalBasis.Z with { Y = 0f };
        ghost.State.Position = camera.GlobalPosition + ahead.Normalized() * 6f;
        ghost.State.Phase = fetch ? GhostPhase.Fetch : GhostPhase.Patrol;
        ghost.State.Pitch = fetch ? -0.6f : 0f;
        ghost.State.Yaw = MobBrain.HeadingTo(new Vector2(ahead.Z, -ahead.X), 0f); // flying across the view
        ghost.State.Age = MathF.Max(ghost.State.Age, FadeInSeconds);
        ghost.Up = GhostFlight.UpTarget(ghost.State);
    }

    // A geometric floor, including the visual bob and the attached ball's lowest possible point.
    // Steering alone cannot prevent a descending curve from crossing a steep patch of terrain.
    private void KeepAboveGround(Ghost ghost)
    {
        float clearance = ghost.State.Carrying ? GhostFlight.CarryOffset + PumpkinKicks.Radius : 1.6f; // its bottom 1.07 m under its centre
        float floor = GroundHeight(ghost.State.Position) + clearance + BobMetres;
        ghost.State.Position.Y = MathF.Max(ghost.State.Position.Y, floor);
    }

    // The albedo colour is sRGB (converted to linear in the shader): encode Glow so it scales linearly.
    private Color Tint(float alpha)
    {
        Color glow = new Color(Glow, Glow, Glow).LinearToSrgb();
        return new Color(glow.R, glow.G, glow.B, alpha);
    }

    private float GroundHeight(Vector3 position) =>
        _ground.TryGetHeight(new Vector3(position.X, 1e6f, position.Z), out float height) ? height : position.Y - 5f;

    // The exported mesh's top is +Y, but its textured face is -X. Keep that face toward the player,
    // perpendicular to its top; bob and fade in.
    private void Place(Ghost ghost, float dt)
    {
        ref GhostState s = ref ghost.State;
        Vector3 head = Target.GlobalPosition + new Vector3(0f, Target.CurrentEyeHeight, 0f);
        ghost.Up = GhostFlight.TurnUp(ghost.Up, GhostFlight.UpTarget(s), dt);
        Basis orientation = GhostFlight.Orientation(ghost.Up, s.Position, head, ghost.Face);
        ghost.Face = -orientation.X;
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
        ghost.Grab.GlobalPosition = position;
        ghost.Material.AlbedoColor = Tint(Opacity * Mathf.Clamp(s.Age / FadeInSeconds, 0f, 1f));
    }
}
