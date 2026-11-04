using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow;

/// <summary>
/// The ghosts: a special mob that appears where a pumpkin scored (<see cref="Pumpkins.Scored"/>) and flies
/// by <see cref="GhostFlight"/> (up, a wander, a close fly-by past the player, off into the sky), drawn
/// with the mesh of assets/ghost/ghost.glb (tools/export_ghost.py) at half its size (<see cref="Size"/>),
/// unshaded and additive: a pale glow of its grayscale texture (assets/ghost/ghost.png), its alpha cutting
/// the holes, brightened <see cref="Glow"/> times into HDR, so its bright parts pass the bloom's threshold
/// (<see cref="Bloom"/>) and glow. Its top points along its flight, and it turns about that to face the player; it fades in
/// over <see cref="FadeInSeconds"/> and bobs gently. At most <see cref="MaxGhosts"/>;
/// gone once high above the player (<see cref="GhostFlight.Gone"/>). Time stop freezes them; positions
/// are scene space and move with <see cref="WorldOrigin.Shifted"/>.
/// Outside balls summon a free ghost, the nearest: it grabs the ball, carries it at its face back
/// toward the field centre and drops it just before arriving. Then it fetches the nearest outside ball no
/// other ghost has, and only with none left climbs and leaves. No ghost appears for an outside ball: with
/// none free, it waits for one done with its last ball or the next goal's.
/// Each ghost sings (<see cref="GhostVoice"/>) one of <see cref="Songs"/> on a loop: the five notes of
/// Close Encounters when it appears with no other ghost about, the Jaws theme when it joins others.
/// They are rendered in the background at start (<see cref="GhostSynth"/>); a ghost appearing before
/// they are ready starts singing once they are.
/// </summary>
public partial class Ghosts : Node3D
{
    [Export] public Pumpkins Pumpkins { get; set; } = null!;
    [Export] public PlayerController Target { get; set; } = null!;
    /// <summary>What the ghosts keep above: an <see cref="IGround"/> (the boulders' node).</summary>
    [Export] public Node Ground { get; set; } = null!;
    [Export] public int Seed { get; set; } = 1313;
    /// <summary>The ghosts' song at full loudness (dB, at <see cref="SongUnitSize"/>).</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float SongVolumeDb { get; set; } = -4f;
    /// <summary>The distance (m) within which the song plays at its full volume; beyond, it falls off.</summary>
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float SongUnitSize { get; set; } = 4f;
    /// <summary>The song is silent farther away (m) than this.</summary>
    [Export(PropertyHint.Range, "1,200,0.5")] public float SongDistance { get; set; } = 55f;

    public const int SongRate = 22050;
    /// <summary>The songs (<see cref="Ghost.Song"/> indexes them): a ghost appearing alone sings the first, one joining others the second.</summary>
    public static readonly GhostSynth.Tune[] Songs = [GhostSynth.CloseEncounters, GhostSynth.Jaws];

    public const int MaxGhosts = 8;
    public const float FadeInSeconds = 0.6f;
    /// <summary>The additive material's maximum alpha, after fading in.</summary>
    public const float Opacity = 0.5f;
    /// <summary>The texture's brightness factor: above 1 it is emissive, in HDR, so the bloom catches it.</summary>
    [Export(PropertyHint.Range, "0,10,0.05")] public float Glow { get; set; } = 2.5f;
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
        public GhostVoice? Voice;
        /// <summary>Which of <see cref="Songs"/> it sings.</summary>
        public int Song;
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
    /// <summary>Outside balls no ghost was free for this frame (<see cref="Pumpkins.OutsideField"/>), by id.</summary>
    private readonly Dictionary<int, Vector3> _waiting = new();
    private Task<float[][]>? _songRender;
    private AudioStreamWav[]? _songs;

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
        int songSeed = Seed;
        _songRender = Task.Run(() =>
        {
            var songs = new float[Songs.Length][];
            for (int v = 0; v < songs.Length; v++)
                songs[v] = GhostSynth.Render(SongRate, Songs[v], songSeed * 31 + v);
            return songs;
        });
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

    private void OnScored(Vector3 at) => Appear(at);

    /// <summary>A ghost appears at <paramref name="at"/>, as where a pumpkin scores (none past <see cref="MaxGhosts"/>).</summary>
    public void Appear(Vector3 at) => Spawn(at);

    // Reserve the nearest free ghost for an outside ball, if there is one.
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
        if (nearest == null)
        {
            _waiting[ball] = at;
            return;
        }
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
            AlbedoColor = Tint(0f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        };
        Node3D node = _mesh!.Instantiate<Node3D>();
        foreach (Node child in node.FindChildren("*", nameof(GeometryInstance3D), true, false))
            ((GeometryInstance3D)child).MaterialOverride = material;
        AddChild(node);
        uint seed = MobRandom.Next(ref _rng);
        var ghost = new Ghost
        {
            State = GhostFlight.Spawn(at, MobRandom.Range(ref _rng, -Mathf.Pi, Mathf.Pi), seed), Node = node, Material = material,
            Song = _ghosts.Count == 0 ? 0 : 1, // alone: Close Encounters; joining others: Jaws
        };
        _ghosts.Add(ghost);
        Spawned++;
        Place(ghost);
        return ghost;
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.1f); // scaled: time stop freezes them
        if (_mesh == null || !(dt > 0f))
        {
            _waiting.Clear();
            return;
        }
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
            Sing(ghost);
            if (ghost.State.Carrying)
                Pumpkins.MoveCarried(ghost.Ball, ghost.Node.GlobalPosition - ghost.Node.GlobalBasis.X.Normalized() * GhostFlight.CarryOffset);
        }
        _waiting.Clear(); // the pumpkins report them again next frame
    }

    // Give the ghost its voice once the songs are rendered, and fade it in with the ghost.
    private void Sing(Ghost ghost)
    {
        if (ghost.Voice == null)
        {
            if (_songs == null)
            {
                if (_songRender is not { IsCompletedSuccessfully: true })
                    return;
                _songs = Array.ConvertAll(_songRender.Result, samples => SoundFiles.FromSamples(samples, SongRate, loop: true));
            }
            ghost.Voice = new GhostVoice
            {
                Stream = _songs[ghost.Song], UnitSize = SongUnitSize, MaxDistance = SongDistance, SongVolumeDb = SongVolumeDb,
            };
            ghost.Node.AddChild(ghost.Voice);
        }
        ghost.Voice.Loudness = Mathf.Clamp(ghost.State.Age / FadeInSeconds, 0f, 1f);
    }

    // Sweep up and down to the ball, climb 20 m with it, then arc through the delivery and departure.
    private void Retrieve(Ghost ghost, float dt)
    {
        ref GhostState state = ref ghost.State;
        if (Pumpkins.Goals?.Field is not PlayingField field || Pumpkins.BallPosition(ghost.Ball) is not Vector3 ball
            || (!state.Carrying && field.Contains(WorldOrigin.ToWorld(ball))))
        {
            Pumpkins.Drop(ghost.Ball, Vector3.Zero);
            NextBallOrDepart(ghost);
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
        NextBallOrDepart(ghost);
    }

    // Done with its ball: fetch the nearest waiting one no other ghost has, else leave.
    private void NextBallOrDepart(Ghost ghost)
    {
        ghost.Ball = -1;
        int next = -1;
        Vector3 nextAt = default;
        float distance = float.PositiveInfinity;
        foreach ((int ball, Vector3 at) in _waiting)
        {
            float squared = ghost.State.Position.DistanceSquaredTo(at);
            if (squared < distance && !_ghosts.Exists(other => other.Ball == ball))
            {
                next = ball;
                nextAt = at;
                distance = squared;
            }
        }
        if (next < 0)
        {
            GhostFlight.Depart(ref ghost.State);
            return;
        }
        _waiting.Remove(next);
        ghost.Ball = next;
        GhostFlight.FetchBall(ref ghost.State, nextAt);
    }

    // A geometric floor, including the visual bob and the attached ball's lowest possible point.
    // Steering alone cannot prevent a descending curve from crossing a steep patch of terrain.
    private void KeepAboveGround(Ghost ghost)
    {
        float clearance = ghost.State.Carrying ? GhostFlight.CarryOffset + PumpkinKicks.Radius : 1.25f;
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
        ghost.Material.AlbedoColor = Tint(Opacity * Mathf.Clamp(s.Age / FadeInSeconds, 0f, 1f));
    }
}
