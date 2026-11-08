using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The ball the skeletons and zombies play: <see cref="BallCount"/> pumpkins (one, docs/soccer.md) lying in the
/// field between the goals (<see cref="Goals.Field"/>) once it is placed, the first on the centre spot, any more
/// Poisson-disk scattered at least <see cref="BallSpacing"/> m apart (<see cref="PlayingField.Scatter"/>). A
/// pumpkin is a <see cref="RigidBody3D"/> with a sphere collider 1.2 m across (<see cref="PumpkinKicks.Radius"/>) and the mesh of
/// assets/pumpkin/pumpkin.glb (tools/export_pumpkin.py: albedo and emissive) scaled by
/// <see cref="PumpkinKicks.MeshScale"/>; its whole skin glows faintly in its own colour (<see cref="SkinGlow"/>, an
/// additive overlay) and a yellow omni light without shadows sits at its centre (<see cref="LightColor"/>). It rolls on a
/// small height-field patch of the ground under it (<see cref="Ground"/>, boulders' tops
/// included), rebuilt as it moves, and bounces off the player's body (a capsule following the
/// player) and the skeletons' near it (<see cref="PlaceMobBodies"/>); flying into a skeleton at
/// <see cref="StunSpeed"/> or faster stuns it. It is always simulated: it never sleeps (a sleeping body is shoved along by the
/// bodies at no speed, floating) and freezes while carried or pinned on a restart spot.
/// A scored ball stays visible until the ghost carries it to the centre spot (<see cref="PlaceForRestart"/>).
/// Outside balls summon <see cref="Ghosts"/> through <see cref="OutsideField"/>; while carried they have
/// no collisions and are excluded from hits, scoring, kicks and ordinary physics until <see cref="Drop"/>.
///
/// Before the mobs' step, it publishes kickable balls to <see cref="Mobs.SetBalls"/>. Shared soccer
/// logic plans touches, passes and shots; physical reach, cone and restart authorization are checked
/// again at contact. The human occupies a normal team slot and uses those same events. Legacy
/// spectator attacks can still strike pumpkins. Positions are scene space and move with
/// <see cref="WorldOrigin.Shifted"/>. Nothing happens with <c>--no-mobs</c> (no store).
/// </summary>
public partial class Pumpkins : Node3D
{
    [Export] public Mobs Mobs { get; set; } = null!;
    [Export] public PlayerController Target { get; set; } = null!;
    /// <summary>What the pumpkins roll on: an <see cref="IGround"/> (the boulders' node: the terrain and the boulders' tops).</summary>
    [Export] public Node Ground { get; set; } = null!;
    /// <summary>The goals a pumpkin scores through (<see cref="Goals.TryScore"/>); none: no scoring.</summary>
    [Export] public Goals? Goals { get; set; }
    /// <summary>
    /// How many balls lie in the field: the first on the centre spot, the others at least this far (m) apart, this
    /// far (m) inside its edges. One (2026-11-05; three before): soccer has one ball.
    /// </summary>
    [Export(PropertyHint.Range, "0,50,1")] public int BallCount { get; set; } = 1;
    [Export(PropertyHint.Range, "0,50,0.5")] public float BallSpacing { get; set; } = 15f;
    [Export(PropertyHint.Range, "0,30,0.5")] public float BallMargin { get; set; } = 5f;
    /// <summary>
    /// The player's hit sends a pumpkin the way the camera looks (tilted <see cref="HitUpDegrees"/> up: none), at
    /// this speed (m/s; 1.5 times the 12 m arc it flew before), <see cref="AirHitFactor"/> times that with the
    /// player in the air (jumping, falling or flying).
    /// </summary>
    [Export(PropertyHint.Range, "0,80,0.25")] public float HitSpeed { get; set; } = 17.25f;
    [Export(PropertyHint.Range, "0,89,1")] public float HitUpDegrees { get; set; } = 0f;
    [Export(PropertyHint.Range, "1,5,0.1")] public float AirHitFactor { get; set; } = 2f;
    /// <summary>How far (m) beyond the hit sphere the player's attack still meets a pumpkin (the scythe sweeps low too).</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float HitSlack { get; set; } = 0.25f;
    /// <summary>The kicked pumpkin's spin (rad/s), tumbling forward.</summary>
    [Export(PropertyHint.Range, "0,50,0.5")] public float KickSpin { get; set; } = 8f;
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float Mass { get; set; } = 3f;
    /// <summary>
    /// How bouncy it is, like a soccer ball: the share of its speed into the ground (or the player, or
    /// another pumpkin) it keeps bouncing off. The ground and the player's body have no bounce of their
    /// own, so this is the bounce whether the physics engine adds the two or takes the larger.
    /// </summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float Bounce { get; set; } = 0.75f;
    /// <summary>
    /// Rolling resistance on the ground (of gravity): rolling on grass it slows by this · g, so it
    /// comes to rest on slopes up to about asin(1.4 · this) (10° at 0.12) instead of rolling downhill.
    /// </summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float RollResistance { get; set; } = 0.12f;
    /// <summary>A pumpkin flying into a skeleton at this speed (m/s) or faster stuns it (<see cref="Mobs.Stun"/>), knocked back away from it.</summary>
    [Export(PropertyHint.Range, "0,30,0.5")] public float StunSpeed { get; set; } = 6f;
    /// <summary>How brightly the whole skin glows in its own colour (an additive overlay of its albedo); read at start.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float SkinGlow { get; set; } = 0.2f;
    /// <summary>The omni light at each ball's centre (no shadows); read at start.</summary>
    [Export] public Color LightColor { get; set; } = new(1f, 0.82f, 0.3f);
    [Export(PropertyHint.Range, "0,16,0.05")] public float LightEnergy { get; set; } = 1.5f;
    /// <summary>How far (m) the ball's light reaches (set for the 1.2 m ball).</summary>
    [Export(PropertyHint.Range, "0.5,30,0.5")] public float LightRange { get; set; } = 5f;

    /// <summary>The pumpkin rests (may be kicked) once slower than this (m/s) for <see cref="RestSeconds"/>, and <see cref="KickCooldownSeconds"/> after its last flight began.</summary>
    public const float RestSpeed = 0.25f, RestSeconds = 0.5f, KickCooldownSeconds = 1.5f;
    /// <summary>The ground patch under a pumpkin: <see cref="PatchSize"/> × <see cref="PatchSize"/> heights, 1 m apart, on whole metres of the scene.</summary>
    public const int PatchSize = 9;

    /// <summary>A scored pumpkin keeps this emission until its ghost delivery finishes.</summary>
    public const float GlowEnergy = 8f;

    /// <summary>A bounce off the ground (or a boulder's top) counts this close (m) to it, at most this often (s).</summary>
    public const float BounceHeight = 0.15f, BounceGapSeconds = 0.08f;
    /// <summary>The near skeletons within this distance (m, beyond the two radii) of an active pumpkin get a body it bounces off.</summary>
    public const float MobBodyReach = 4f;
    /// <summary>A skeleton isn't stunned by the pumpkin it kicked for this long (s) after the kick: its own foot.</summary>
    public const float OwnKickSeconds = 0.5f;
    /// <summary>
    /// The fastest a pumpkin flies (m/s): above a skeleton's kick (about 15), below what a body pushing out
    /// of it gives. A throw faster than that (the player's hit) may fly at its own speed until it lands.
    /// </summary>
    public const float MaxSpeed = 25f;
    /// <summary>A bounce slower than this (m/s) isn't told: a resting pumpkin's jitter on the ground.</summary>
    public const float BounceMinSpeed = 0.3f;

    /// <summary>A skeleton's kick or the player's hit sent a pumpkin flying, from here (scene space): the sound (<see cref="PumpkinAudio"/>).</summary>
    public event Action<Vector3>? Kicked;
    /// <summary>A kick's swing reached its contact and met no ball (the kicker's feet, scene): <see cref="PumpkinAudio"/>'s whoosh.</summary>
    public event Action<Vector3>? AirKicked;
    /// <summary>An accepted soccer kick, after the physics reach and cone checks (match diagnostics).</summary>
    public event Action<MobEvent>? SoccerKicked;

    /// <summary>A pumpkin went through a goal (<see cref="Goals"/>) here (scene space), as it starts to glow: the goal sound.</summary>
    public event Action<Vector3>? Scored;

    /// <summary>A ball awaits ghost retrieval (id and scene position), repeated until carried.</summary>
    public event Action<int, Vector3>? OutsideField;

    /// <summary>A pumpkin bounced off a goal's post or crossbar here (scene space) at this speed (m/s, its speed before): the boing.</summary>
    public event Action<Vector3, float>? PostHit;

    /// <summary>A pumpkin flew into a skeleton and stunned it (its feet, scene space): the sound, on top of the stun's rattle.</summary>
    public event Action<Vector3>? SkeletonHit;

    /// <summary>A pumpkin bounced off the ground here (its bottom, scene space) at this impact speed (m/s, down): the sound.</summary>
    public event Action<Vector3, float>? Bounced;

    /// <summary>How many pumpkins there are now.</summary>
    public int Count => _pumpkins.Count;

    private sealed class Pumpkin
    {
        public int Id;
        public RigidBody3D Body = null!;
        public StaticBody3D Patch = null!;
        public HeightMapShape3D Map = null!;
        public Vector2I PatchCentre;
        public bool PatchBuilt;
        /// <summary>How long (s) it has been slower than <see cref="RestSpeed"/>.</summary>
        public float Still;
        /// <summary>Seconds since its last kick or hit.</summary>
        public float SinceFlight = KickCooldownSeconds;
        /// <summary>Its velocity after the last physics step (m/s), and the seconds since its last bounce (<see cref="Bounced"/>).</summary>
        public Vector3 Velocity;
        public float SinceBounce;
        /// <summary>Seconds left of a catch's trap (<see cref="TrapSeconds"/>): its bounces off the ground are cut, so it settles at once.</summary>
        public float Trapped;
        /// <summary>Whether the last physics step lifted it with its jumping dribbler's feet (<see cref="AssistDribbler"/>).</summary>
        public bool Lifted;
        /// <summary>Down on the ground at least once since its last throw (a kick or a hit): loose, not flying.</summary>
        public bool Landed = true;
        /// <summary>Who hit it last (<see cref="KickablePumpkin.LastHitter"/>): a skeleton's id, the player, or nobody yet.</summary>
        public int LastHitter = PumpkinKicks.NoHitter;
        /// <summary>The skeleton the last pass went to (a mob id, else <see cref="PumpkinKicks.NoHitter"/>): the ball doesn't stun it.</summary>
        public int Receiver = PumpkinKicks.NoHitter;
        public bool PassCushioned;
        public int Toucher = PumpkinKicks.NoHitter, Touches;
        /// <summary>The fastest it may fly now (m/s): <see cref="MaxSpeed"/>, or a faster throw's speed until it lands.</summary>
        public float SpeedCap = MaxSpeed;
        /// <summary>Where it was at the last physics step (scene), for the goals; <see cref="Tracked"/> once that is real (not across a teleport or an origin shift).</summary>
        public Vector3 LastPosition;
        public bool Tracked;
        /// <summary>How long it has been over a line, and a restart kick's grace (<see cref="SoccerOutWatch"/>).</summary>
        public SoccerOutWatch Out;
        /// <summary>Its meshes (the glow overrides their material), and the seconds since it scored (−1: it didn't).</summary>
        public GeometryInstance3D[] Meshes = [];
        public StandardMaterial3D? Glow;
        public float Scoring = -1f;
        public bool Carried;
        public bool RestartLocked;
        public uint RestartLayer, RestartMask;
        // Retained until the restart kick enters the pitch; a kick that never enters is forfeited.
        public SoccerRestartState? EntryRestart;
        /// <summary>The goalie holding it (a mob id, <see cref="PumpkinKicks.NoHitter"/>: none), and the goalie whose catch missed it while it is still within its hands (it tries once a ball).</summary>
        public int Keeper = PumpkinKicks.NoHitter, KeeperTried = PumpkinKicks.NoHitter;
        public uint CollisionLayer, CollisionMask;
        /// <summary>Seconds until a loose pumpkin picks its chaser again (<see cref="KickablePumpkin.Repick"/>).</summary>
        public float ToRepick;
    }

    private readonly List<Pumpkin> _pumpkins = new();
    private KickablePumpkin[] _kickable = [];
    private PackedScene? _mesh;
    /// <summary>The skin glow, shared by all balls (made from the first ball's albedo).</summary>
    private StandardMaterial3D? _skinGlow;
    private SphereShape3D? _sphere;
    private PhysicsMaterial? _material, _groundMaterial;
    private IGround _ground = null!;
    private AnimatableBody3D? _playerBody;
    private CapsuleShape3D? _playerShape;
    private uint _rng;
    private int _nextId;
    private float[] _heights = new float[PatchSize * PatchSize];
    /// <summary>
    /// The skeletons' bodies for the pumpkins (capsules from <see cref="Mobs.NearBodies"/>, placed every
    /// physics step): a pool of <see cref="_mobBodyCount"/>, each slot's mob id beside it (<see cref="PumpkinKicks.NoHitter"/>: off).
    /// </summary>
    private readonly List<AnimatableBody3D> _mobBodies = new();
    private readonly List<CollisionShape3D> _mobColliders = new();
    private readonly List<CapsuleShape3D> _mobShapes = new();
    private readonly Dictionary<Node, int> _mobSlots = new();
    private int[] _mobBodyIds = [];
    private int _mobBodyCount;
    /// <summary>Scratch for <see cref="PlaceMobBodies"/>: each near body's slot, and which slots are in use this step.</summary>
    private int[] _nearSlot = [];
    private bool[] _slotTaken = [];
    /// <summary>Pumpkins that flew into a skeleton hard enough since the last frame: the mob's id, where the pumpkin was and its velocity (XZ).</summary>
    private readonly List<(int Mob, Vector2 From, Vector2 Velocity)> _mobHits = new();
    /// <summary>Balls that met a goalie this physics step (<see cref="OnContact"/>), told as bounces in the next frame unless the goalie caught them.</summary>
    private readonly List<(Pumpkin Ball, Vector3 At, float Speed)> _keeperBounces = new();

    /// <summary>The ball's centre in scene space, including during goal celebration and ghost retrieval; null if gone.</summary>
    public Vector3? BallPosition(int id)
    {
        Pumpkin? pumpkin = _pumpkins.Find(p => p.Id == id);
        return pumpkin == null ? null : pumpkin.Body.GlobalPosition;
    }

    /// <summary>Where the ghost is (scene space) while it collects a ball (flies to it, lifts and carries it), else null; <see cref="Ghosts"/> sets it every frame.</summary>
    public Vector3? Collector { get; set; }

    /// <summary>The mob id of the dribbler and its head (scene space) while someone dribbles, else null; <see cref="Mobs"/> sets it every frame.</summary>
    public (int Id, Vector3 Head)? Dribbler { get; set; }

    /// <summary>
    /// What a head watches from <paramref name="from"/> (scene space), decided by <see cref="LookTargets.Choose"/>: the
    /// dribbler's head (the dribbler itself, mob id <paramref name="looker"/>, looks ahead: null), else the ghost while it
    /// collects a ball, else the nearest ball's centre; null with none. Death passes no <paramref name="looker"/>.
    /// </summary>
    public Vector3? LookTarget(Vector3 from, int looker = PumpkinKicks.NoHitter) =>
        LookTargets.Choose(Dribbler is { } d && d.Id == looker, Dribbler?.Head, Collector, NearestBall(from));

    /// <summary>
    /// Where the match ball (the first) will be in <paramref name="seconds"/> (scene XZ, <see cref="GhostFlight.Foresee"/>):
    /// slowing as it rolls, not in the air; null with no ball.
    /// </summary>
    public Vector2? Foreseen(float seconds)
    {
        if (_pumpkins.Count == 0)
            return null;
        RigidBody3D body = _pumpkins[0].Body;
        Vector3 p = body.GlobalPosition, v = body.LinearVelocity;
        float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
        float deceleration = AboveGround(p) > TrapHeight ? 0f : RollResistance * gravity;
        return GhostFlight.Foresee(new Vector2(p.X, p.Z), new Vector2(v.X, v.Z), deceleration, seconds);
    }

    /// <summary>The ball nearest <paramref name="from"/> (scene space), its centre; null with no ball.</summary>
    public Vector3? NearestBall(Vector3 from)
    {
        Vector3? best = null;
        float bestDistance = float.MaxValue;
        foreach (Pumpkin pumpkin in _pumpkins)
        {
            Vector3 at = pumpkin.Body.GlobalPosition;
            float d = at.DistanceSquaredTo(from);
            if (d < bestDistance) { bestDistance = d; best = at; }
        }
        return best;
    }

    /// <summary>Grabs a ball for a ghost: freezes it and removes its collisions. False if unavailable.</summary>
    public bool Carry(int id)
    {
        Pumpkin? pumpkin = _pumpkins.Find(p => p.Id == id);
        if (pumpkin == null || pumpkin.Carried)
            return false;
        UnlockRestartBall(pumpkin);
        RigidBody3D body = pumpkin.Body;
        pumpkin.Carried = true;
        pumpkin.CollisionLayer = body.CollisionLayer;
        pumpkin.CollisionMask = body.CollisionMask;
        body.LinearVelocity = Vector3.Zero;
        body.AngularVelocity = Vector3.Zero;
        body.Freeze = true;
        body.CollisionLayer = 0;
        body.CollisionMask = 0;
        pumpkin.Velocity = Vector3.Zero;
        pumpkin.Tracked = false;
        return true;
    }

    /// <summary>Places a carried ball at its ghost's front (scene space); ignored if it is no longer carried.</summary>
    public void MoveCarried(int id, Vector3 position)
    {
        Pumpkin? pumpkin = _pumpkins.Find(p => p.Id == id);
        if (pumpkin is { Carried: true })
            pumpkin.Body.GlobalPosition = position;
    }

    /// <summary>Releases a carried ball at its current position with normal collisions and the given velocity (m/s).</summary>
    public void Drop(int id, Vector3 velocity)
    {
        Pumpkin? pumpkin = _pumpkins.Find(p => p.Id == id);
        if (pumpkin is not { Carried: true })
            return;
        Uncarry(pumpkin);
        pumpkin.LastHitter = PumpkinKicks.NoHitter;
        Launch(pumpkin, velocity);
    }

    // A carried ball gets its collisions back where it is (still frozen until launched).
    private static void Uncarry(Pumpkin pumpkin)
    {
        pumpkin.Carried = false;
        pumpkin.Keeper = PumpkinKicks.NoHitter;
        pumpkin.Body.CollisionLayer = pumpkin.CollisionLayer;
        pumpkin.Body.CollisionMask = pumpkin.CollisionMask;
        pumpkin.Tracked = false;
        pumpkin.PatchBuilt = false;
    }

    // A delivered restart ball is a visible, non-colliding fixture until the taker kicks or passes it.
    private static void LockRestartBall(Pumpkin pumpkin)
    {
        RigidBody3D body = pumpkin.Body;
        if (!pumpkin.RestartLocked)
        {
            pumpkin.RestartLayer = body.CollisionLayer;
            pumpkin.RestartMask = body.CollisionMask;
            pumpkin.RestartLocked = true;
        }
        body.LinearVelocity = body.AngularVelocity = Vector3.Zero;
        body.Freeze = true;
        body.CollisionLayer = body.CollisionMask = 0;
    }

    private static void UnlockRestartBall(Pumpkin pumpkin)
    {
        if (!pumpkin.RestartLocked) return;
        pumpkin.Body.CollisionLayer = pumpkin.RestartLayer;
        pumpkin.Body.CollisionMask = pumpkin.RestartMask;
        pumpkin.RestartLocked = false;
        if (!pumpkin.Carried) pumpkin.Body.Freeze = false;
    }

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        if (Goals != null)
            Goals.FieldPlaced -= OnFieldPlaced;
        if (Mobs != null)
        {
            Mobs.Happened -= OnHappened;
        }
    }

    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.Pumpkins;
        DebugView = CommandLine.Has("--ball-debug");
        if (!NodeRefs.Validate(this))
            return;
        if (Ground is not IGround ground)
        {
            NodeRefs.Fail(this, $"Ground ({Ground.Name}) does not implement IGround");
            return;
        }
        _ground = ground;
        _mesh = GD.Load<PackedScene>("res://assets/pumpkin/pumpkin.glb");
        _sphere = new SphereShape3D { Radius = PumpkinKicks.Radius };
        _material = new PhysicsMaterial { Friction = 0.8f, Bounce = Bounce, Rough = true };
        _groundMaterial = new PhysicsMaterial { Friction = 0.8f, Bounce = 0f };
        _rng = MobRandom.Seed(Mobs.Seed, -2);
        _playerShape = new CapsuleShape3D { Radius = Target.BodyRadius, Height = Mathf.Max(2f * Target.BodyRadius, Target.CurrentEyeHeight) };
        _playerBody = new AnimatableBody3D { Name = "PlayerBody", SyncToPhysics = false, TopLevel = true, PhysicsMaterialOverride = _groundMaterial };
        _playerBody.AddChild(new CollisionShape3D { Shape = _playerShape });
        AddChild(_playerBody);
        Mobs.Happened += OnHappened;
        if (Goals != null)
            Goals.FieldPlaced += OnFieldPlaced;
    }

    private void OnOriginShifted(Vector3 shift)
    {
        ShiftDebug(shift);
        if (Collector is Vector3 collector)
            Collector = collector - shift;
        _flightFrom -= shift;
        _flightTo -= shift;
        _takerFrom -= shift;
        _takerTo -= shift;
        foreach (Pumpkin pumpkin in _pumpkins)
        {
            pumpkin.Body.GlobalPosition -= shift;
            pumpkin.Patch.GlobalPosition -= shift;
            pumpkin.PatchBuilt = false; // rebuilt on the new whole metres next physics step
            pumpkin.Tracked = false; // its last position is in the old frame
        }
        if (_playerBody != null)
            _playerBody.GlobalPosition -= shift;
    }

    // The field is placed: the first ball on the centre spot, any more Poisson-disk scattered in it, each turned any way.
    private void OnFieldPlaced(PlayingField field)
    {
        if (_mesh == null || BallCount <= 0)
            return;
        Span<Vector2> spots = stackalloc Vector2[BallCount];
        field.Scatter(ref _rng, spots[1..], BallSpacing, BallMargin);
        spots[0] = field.Centre;
        Vector2 offset = new(WorldOrigin.Offset.X, WorldOrigin.Offset.Y);
        foreach (Vector2 world in spots)
        {
            Vector2 at = world - offset;
            Add(new Vector3(at.X, GroundHeight(at.X, at.Y) + PumpkinKicks.Radius, at.Y), MobRandom.Range(ref _rng, -Mathf.Pi, Mathf.Pi));
        }
    }

    private void Add(Vector3 position, float yaw)
    {
        var body = new RigidBody3D
        {
            Name = $"Pumpkin{_nextId}",
            Mass = Mass,
            PhysicsMaterialOverride = _material,
            ContinuousCd = true,
            CanSleep = false, // asleep, the bodies would push it without speed: it would float along (see the summary)
            LinearDampMode = RigidBody3D.DampMode.Replace,
            LinearDamp = 0.05f,
            AngularDampMode = RigidBody3D.DampMode.Replace,
            AngularDamp = 0.5f,
            FreezeMode = RigidBody3D.FreezeModeEnum.Static,
            ContactMonitor = true,
            MaxContactsReported = 4,
        };
        body.AddChild(new CollisionShape3D { Shape = _sphere });
        Node3D mesh = _mesh!.Instantiate<Node3D>();
        mesh.Scale = Vector3.One * PumpkinKicks.MeshScale;
        body.AddChild(mesh);
        var meshes = new List<GeometryInstance3D>();
        foreach (Node node in mesh.FindChildren("*", nameof(GeometryInstance3D), true, false))
            meshes.Add((GeometryInstance3D)node);
        if (mesh is GeometryInstance3D root)
            meshes.Add(root);
        _skinGlow ??= SkinGlowMaterial(meshes);
        foreach (GeometryInstance3D instance in meshes)
            instance.MaterialOverlay = _skinGlow;
        body.AddChild(new OmniLight3D
        {
            LightColor = LightColor, LightEnergy = LightEnergy, OmniRange = LightRange, ShadowEnabled = false,
        });
        var map = new HeightMapShape3D { MapWidth = PatchSize, MapDepth = PatchSize };
        var patch = new StaticBody3D { Name = $"PumpkinGround{_nextId}", PhysicsMaterialOverride = _groundMaterial };
        patch.AddChild(new CollisionShape3D { Shape = map });
        AddChild(patch);
        AddChild(body);
        body.GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), position);
        // The pumpkins pick their chasers again in turn, not all in one frame.
        var pumpkin = new Pumpkin
        {
            Id = _nextId, Body = body, Patch = patch, Map = map, Meshes = meshes.ToArray(),
            ToRepick = _nextId * 0.37f % PumpkinKicks.RepickSeconds,
        };
        pumpkin.Glow = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = Colors.White,
        };
        foreach (GeometryInstance3D instance in pumpkin.Meshes)
            if (instance is MeshInstance3D visibleMesh) Firework.PrepareGlow(visibleMesh, pumpkin.Glow);
        _nextId++;
        body.BodyEntered += other => OnContact(pumpkin, other);
        BuildPatch(pumpkin);
        _pumpkins.Add(pumpkin);
    }

    /// <summary>The ground's height (m) at scene XZ, boulders' tops included.</summary>
    private float GroundHeight(float x, float z) =>
        _ground.TryGetHeight(new Vector3(x, 1e6f, z), out float height) ? height : 0f;

    // Moves the pumpkin's ground patch under it, on whole metres of the scene, when it has left the
    // patch's middle metre, so the heights it samples are the same wherever the patches overlap.
    private void BuildPatch(Pumpkin pumpkin)
    {
        Vector3 p = pumpkin.Body.GlobalPosition;
        var centre = new Vector2I(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Z));
        if (pumpkin.PatchBuilt && centre == pumpkin.PatchCentre)
            return;
        int half = PatchSize / 2;
        for (int z = 0; z < PatchSize; z++)
            for (int x = 0; x < PatchSize; x++)
                _heights[z * PatchSize + x] = GroundHeight(centre.X + x - half, centre.Y + z - half);
        pumpkin.Map.MapData = _heights;
        pumpkin.Patch.GlobalPosition = new Vector3(centre.X, 0f, centre.Y);
        pumpkin.PatchCentre = centre;
        pumpkin.PatchBuilt = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_playerBody == null)
            return;
        // The player's body, for the pumpkins to bounce off (and be pushed by).
        float height = Mathf.Max(2f * Target.BodyRadius, Target.CurrentEyeHeight);
        if (_playerShape!.Height != height)
            _playerShape.Height = height;
        Vector3 playerAt = Target.GlobalPosition + new Vector3(0f, 0.5f * height, 0f);
        uint playerLayer = Target.SoccerActive || Jumps(_playerBody.GlobalPosition, playerAt, (float)delta) ? 0u : 1u; // a teleport touches nothing (PlaceMobBodies)
        _playerBody.GlobalPosition = playerAt;
        _playerBody.CollisionLayer = _playerBody.CollisionMask = playerLayer;
        PlaceMobBodies((float)delta);
        if (Mobs.Store is MobStore demo)
            PoofFreezeDemo(demo, (float)delta);
        foreach (Pumpkin pumpkin in _pumpkins)
        {
            SoccerRestartState? restart = Mobs.Store?.Soccer.Restart is { Active: true } r && r.Ball == pumpkin.Id ? r : null;
            if (restart != null && Mobs.Store is MobStore restarting)
                TeleportForRestart(restarting, pumpkin, (float)delta);
            if (restart is { Delivered: true, Flying: false, Kind: not SoccerRestartKind.Centre } && !pumpkin.Carried)
            {
                if (RestartDestination(pumpkin.Id) is Vector3 spot && pumpkin.Body.GlobalPosition.DistanceSquaredTo(spot) > 0.001f)
                    PlaceForRestart(pumpkin.Id);
                LockRestartBall(pumpkin);
                continue;
            }
            if (!pumpkin.Carried) UnlockRestartBall(pumpkin);
            if (Mobs.Store is MobStore keeping)
                KeeperCatch(keeping, pumpkin);
            if (pumpkin.Carried)
                continue;
            BuildPatch(pumpkin);
            Vector3 p = pumpkin.Body.GlobalPosition;
            if (AboveGround(p) < -FallDepth)
            {
                if (pumpkin.Scoring >= 0f)
                    SetDown(pumpkin, p with { Y = GroundHeight(p.X, p.Z) + PumpkinKicks.Radius });
                else FellThrough(pumpkin, p);
                continue;
            }
            // A body moved into it (the skeletons' and the player's jump to where they are) can shoot it
            // out much faster than any kick: capped.
            if (pumpkin.Body.LinearVelocity.LengthSquared() > pumpkin.SpeedCap * pumpkin.SpeedCap)
                pumpkin.Body.LinearVelocity = pumpkin.Body.LinearVelocity.Normalized() * pumpkin.SpeedCap;
            float spinCap = pumpkin.SpeedCap / PumpkinKicks.Radius; // rolling at its fastest
            if (pumpkin.Body.AngularVelocity.LengthSquared() > spinCap * spinCap)
                pumpkin.Body.AngularVelocity = pumpkin.Body.AngularVelocity.Normalized() * spinCap;
            Vector3 last = pumpkin.LastPosition;
            pumpkin.LastPosition = p;
            // Scoring changes the match, not the rigid body's motion. Keep ground, bounces and rolling alive
            // until the ghost actually grabs it; it can no longer score again, go out or take part in play.
            if (pumpkin.Scoring >= 0f)
            {
                TellBounce(pumpkin, p, (float)delta);
                Roll(pumpkin.Body, (float)delta);
                pumpkin.Velocity = pumpkin.Body.LinearVelocity;
                continue;
            }
            if (pumpkin.EntryRestart != null && Goals?.Field is PlayingField entryField
                && entryField.Contains(WorldOrigin.ToWorld(p), PumpkinKicks.Radius))
                pumpkin.EntryRestart = null;
            // Out of play it rolls on (no goals, no lines) until it is collected.
            if (restart == null && Goals != null && pumpkin.Tracked && Goals.TryScore(last, p, out Vector3 left, out Vector3 right))
            {
                Score(pumpkin, p, left, right);
                continue;
            }
            if (!pumpkin.Tracked)
                pumpkin.Out.Outside = 0f;
            else if (restart == null && Goals?.Field is PlayingField pitch
                && pumpkin.Out.Step(pitch, WorldOrigin.ToWorld(last), WorldOrigin.ToWorld(p), PumpkinKicks.Radius, (float)delta))
                OutOfPlay(pumpkin, pumpkin.Out.From, pumpkin.Out.To);
            // A weak or glancing restart can stop astride the line without ever becoming wholly outside.
            // It must enter within the restart grace too, rather than leaving play stalled there.
            if (restart == null && pumpkin.EntryRestart != null && pumpkin.Out.Grace <= 0f)
                OutOfPlay(pumpkin, pumpkin.EntryRestart.Spot, WorldOrigin.ToWorld(p));
            pumpkin.Tracked = true;
            TellBounce(pumpkin, p, (float)delta);
            CushionPass(pumpkin);
            AssistDribbler(pumpkin, (float)delta);
            Roll(pumpkin.Body, (float)delta);
            // Bouncing up at a field player's feet, slow enough to control: its first touch traps it, as a catch does.
            if (!(pumpkin.Trapped > 0f) && pumpkin.Body.LinearVelocity.Y > 0f && AboveGround(pumpkin.Body.GlobalPosition) < TrapHeight
                && Mobs.Store is MobStore cushion && Target.SoccerActive
                && SoccerDribble.Cushions(cushion, new Vector2(p.X, p.Z), pumpkin.Body.LinearVelocity, cushion.Soccer.Settings))
                pumpkin.Trapped = TrapSeconds;
            if (pumpkin.Trapped > 0f)
            {
                // A caught ball: its bounce off the ground is cut, so it lies still at the catcher's feet at once.
                pumpkin.Trapped -= (float)delta;
                Vector3 lv = pumpkin.Body.LinearVelocity;
                if (lv.Y > 0f && AboveGround(pumpkin.Body.GlobalPosition) < TrapHeight)
                    pumpkin.Body.LinearVelocity = lv with { Y = 0f };
            }
            pumpkin.Velocity = pumpkin.Body.LinearVelocity;
        }
    }

    /// <summary>Light the still-simulated scored ball, celebrate, then ask the ghost to return it for kick-off.</summary>
    private void Score(Pumpkin pumpkin, Vector3 at, Vector3 left, Vector3 right)
    {
        pumpkin.Scoring = 0f;
        Glow(pumpkin);
        foreach (GeometryInstance3D mesh in pumpkin.Meshes)
        {
            mesh.MaterialOverride = pumpkin.Glow;
            mesh.MaterialOverlay = null; // replace the faint skin glow during the celebration
        }
        Goals?.Celebrate(at, left, right);
        Mobs.GoalScored(at, pumpkin.Toucher, pumpkin.LastHitter); // the team that conceded kicks off
        RetrieveGoal(pumpkin);
        Scored?.Invoke(at);
    }

    // The skin's albedo, unshaded and added on top at SkinGlow: the ball glows faintly in its own colour.
    private StandardMaterial3D? SkinGlowMaterial(List<GeometryInstance3D> meshes)
    {
        if (!(SkinGlow > 0f))
            return null;
        Texture2D? albedo = null;
        foreach (GeometryInstance3D instance in meshes)
            if (instance is MeshInstance3D { Mesh: not null } meshInstance && meshInstance.GetActiveMaterial(0) is BaseMaterial3D skin)
                albedo ??= skin.AlbedoTexture;
        return new StandardMaterial3D
        {
            AlbedoTexture = albedo,
            AlbedoColor = new Color(SkinGlow, SkinGlow, SkinGlow).LinearToSrgb(),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        };
    }

    // Keep the scored ball fully visible through the entire ghost journey.
    private static void Glow(Pumpkin pumpkin)
    {
        pumpkin.Glow!.AlbedoColor = Colors.White;
        pumpkin.Glow.EmissionEnergyMultiplier = GlowEnergy;
    }

    /// <summary>
    /// Gives the near skeletons within <see cref="MobBodyReach"/> of an unfrozen pumpkin a capsule (their
    /// <see cref="MobBody"/>, feet to skull) for the pumpkins to bounce off; the pool's other bodies are off. A mob keeps
    /// the body it had last step, and a body that jumps (<see cref="Jumps"/>: handed to a mob elsewhere, or its mob
    /// teleported) touches nothing for that step: Godot gives a kinematic body the velocity of its move, and a jump
    /// into the ball shot it off (3 m in a step: 74 m/s, spinning at 219 rad/s).
    /// </summary>
    private void PlaceMobBodies(float dt)
    {
        ReadOnlySpan<MobBody> bodies = Mobs.NearBodies;
        ReadOnlySpan<int> mobs = Mobs.NearBodyMobs;
        if (_nearSlot.Length < bodies.Length)
            Array.Resize(ref _nearSlot, bodies.Length);
        Array.Clear(_slotTaken);
        // The near ones keep their bodies; the rest (-1) take free ones below. -2: not near a pumpkin.
        for (int b = 0; b < bodies.Length; b++)
        {
            _nearSlot[b] = -2;
            if (!NearPumpkin(bodies[b]))
                continue;
            _nearSlot[b] = Array.IndexOf(_mobBodyIds, mobs[b], 0, _mobBodyCount);
            if (_nearSlot[b] >= 0)
                _slotTaken[_nearSlot[b]] = true;
        }
        for (int b = 0; b < bodies.Length; b++)
        {
            if (_nearSlot[b] != -1)
                continue;
            int slot = Array.IndexOf(_slotTaken, false, 0, _mobBodies.Count);
            if (slot < 0)
            {
                slot = _mobBodies.Count;
                AddMobBody();
            }
            _nearSlot[b] = slot;
            _slotTaken[slot] = true;
        }
        _mobBodyCount = _mobBodies.Count;
        for (int s = 0; s < _mobBodyCount; s++)
            if (!_slotTaken[s])
            {
                _mobColliders[s].Disabled = true;
                _mobBodyIds[s] = PumpkinKicks.NoHitter;
            }
        for (int b = 0; b < bodies.Length; b++)
        {
            int slot = _nearSlot[b];
            if (slot < 0)
                continue;
            MobBody mob = bodies[b];
            float height = Mathf.Max(2f * mob.Radius, mob.Top - mob.Bottom);
            CapsuleShape3D shape = _mobShapes[slot];
            if (shape.Radius != mob.Radius)
                shape.Radius = mob.Radius;
            if (shape.Height != height)
                shape.Height = height;
            var at = new Vector3(mob.Centre.X, mob.Bottom + 0.5f * height, mob.Centre.Y);
            AnimatableBody3D body = _mobBodies[slot];
            bool jumps = Jumps(body.GlobalPosition, at, dt);
            if (_mobColliders[slot].Disabled != jumps)
                _mobColliders[slot].Disabled = jumps;
            body.GlobalPosition = at;
            _mobBodyIds[slot] = mobs[b];
        }
    }

    /// <summary>The fastest (m/s) a body by the ball moves on its own: above the human's slide (24 m/s); faster is a jump.</summary>
    public const float BodyJumpSpeed = 30f;

    /// <summary>Whether a body moved from <paramref name="from"/> to <paramref name="to"/> in a physics step of <paramref name="dt"/> s jumps (<see cref="BodyJumpSpeed"/>).</summary>
    public static bool Jumps(Vector3 from, Vector3 to, float dt) => from.DistanceSquaredTo(to) > BodyJumpSpeed * BodyJumpSpeed * dt * dt;

    // Whether a mob's body is within reach of an unfrozen pumpkin (MobBodyReach).
    private bool NearPumpkin(MobBody mob)
    {
        float reach = mob.Radius + PumpkinKicks.Radius + MobBodyReach;
        foreach (Pumpkin pumpkin in _pumpkins)
        {
            Vector3 p = pumpkin.Body.GlobalPosition;
            if (!pumpkin.Body.Freeze && new Vector2(p.X, p.Z).DistanceSquaredTo(mob.Centre) < reach * reach)
                return true;
        }
        return false;
    }

    private void AddMobBody()
    {
        var shape = new CapsuleShape3D();
        var collider = new CollisionShape3D { Shape = shape };
        var body = new AnimatableBody3D { Name = $"SkeletonBody{_mobBodies.Count}", SyncToPhysics = false, TopLevel = true, PhysicsMaterialOverride = _groundMaterial };
        body.AddChild(collider);
        AddChild(body);
        _mobSlots[body] = _mobBodies.Count;
        Array.Resize(ref _mobBodyIds, _mobBodies.Count + 1);
        _mobBodyIds[^1] = PumpkinKicks.NoHitter;
        Array.Resize(ref _slotTaken, _mobBodies.Count + 1);
        _mobBodies.Add(body);
        _mobColliders.Add(collider);
        _mobShapes.Add(shape);
    }

    // A pumpkin touched another body: a goal's (PostHit, the sound), or a skeleton's, met at StunSpeed or faster (its velocity before the
    // contact), stuns it next frame; not the skeleton whose kick it was, just after the kick.
    private void OnContact(Pumpkin pumpkin, Node other)
    {
        if (pumpkin.Carried || pumpkin.RestartLocked)
            return;
        if (Goals != null && Goals.IsGoal(other))
        {
            PostHit?.Invoke(pumpkin.Body.GlobalPosition, pumpkin.Velocity.Length());
            return;
        }
        if (pumpkin.Scoring >= 0f)
            return; // a celebrating ball can bounce physically, but never stun or change last-touch attribution
        if (!_mobSlots.TryGetValue(other, out int slot) || slot >= _mobBodyCount)
            return;
        int mob = _mobBodyIds[slot];
        if (mob == PumpkinKicks.NoHitter)
            return; // an idle body
        pumpkin.Toucher = mob;
        pumpkin.Touches++;
        if (mob == pumpkin.LastHitter && pumpkin.SinceFlight < OwnKickSeconds)
            return; // its own kick
        if (mob == pumpkin.Receiver)
        {
            pumpkin.Trapped = TrapSeconds;
            return; // the intended receiver is cushioned by CushionPass before the next senses snapshot
        }
        if (Mobs.Store is MobStore touchedStore && SoccerTeams.TeamOfMob(touchedStore, mob) != SoccerTeams.TeamOfMob(touchedStore, pumpkin.LastHitter))
            pumpkin.Receiver = PumpkinKicks.NoHitter; // an interception ends all assistance to the original receiver
        Vector3 v = pumpkin.Velocity;
        if (Mobs.Store is MobStore keepers && SoccerDribble.IndexOf(keepers, mob) is int k && k >= 0 && keepers.Goal[k] >= 0)
        {
            // A goalie is never stunned (no SkeletonHit): its block is a bounce, told next frame unless it caught the ball.
            _keeperBounces.Add((pumpkin, pumpkin.Body.GlobalPosition, v.Length()));
            return;
        }
        bool caught = Catches(mob, pumpkin.Body.GlobalPosition, v, out bool trap);
        if (trap)
            pumpkin.Trapped = TrapSeconds; // cushioned: it settles at the catcher's feet and goes into its dribble
        if (v.LengthSquared() < StunSpeed * StunSpeed || caught)
            return;
        Vector3 p = pumpkin.Body.GlobalPosition;
        _mobHits.Add((mob, new Vector2(p.X, p.Z), new Vector2(v.X, v.Z)));
    }

    /// <summary>
    /// Whether field player <paramref name="mob"/> (an id) meets a ball at <paramref name="at"/> moving at
    /// <paramref name="velocity"/> (scene) unharmed: in a jump (a header, <see cref="SoccerHeader"/>), or catching it, the
    /// ball in its front half and no faster against it than <see cref="SoccerSettings.ControlSpeed"/>. A caught ball is
    /// its toucher's, which takes it into its dribble once it controls it (<see cref="SoccerDribble.Update"/>): the spring
    /// pulls it in front, no snap.
    /// </summary>
    // `trap`: caught standing (not a header), the ball's bounces are cut for a moment (Trapped).
    private bool Catches(int mob, Vector3 at, Vector3 velocity, out bool trap)
    {
        trap = false;
        if (Mobs.Store is not MobStore store)
            return false;
        int i = SoccerDribble.IndexOf(store, mob);
        if (i < 0 || store.Role[i] < 0 || store.Goal[i] >= 0)
            return false;
        if (SoccerHeader.Jumping(store, i))
            return true;
        Vector2 off = new Vector2(at.X, at.Z) - store.Position[i];
        Vector3 relative = velocity - new Vector3(store.Velocity[i].X, 0f, store.Velocity[i].Y);
        float control = store.Soccer.Settings.ControlSpeed;
        trap = off.Dot(MobBrain.Forward(store.Heading[i])) > 0f && relative.LengthSquared() <= control * control;
        return trap;
    }

    /// <summary>
    /// The impact speed (m/s) a ball's bounce off a goalie's body tells (<see cref="Bounced"/>, the sound's volume), or
    /// null for none: a ball the goalie caught (<paramref name="held"/>) bounces no more, a roll against its feet tells nothing.
    /// </summary>
    public static float? KeeperBounceSpeed(bool held, float speed) => held || !(speed > BounceMinSpeed) ? null : speed;

    /// <summary>How long (s) a caught ball's bounces are cut, and below what height of its bottom (m) a rise counts as a bounce.</summary>
    public const float TrapSeconds = 1.5f, TrapHeight = 0.3f;

    /// <summary>
    /// Tells a bounce off the ground (<see cref="Bounced"/>): near the ground, the pumpkin's vertical
    /// velocity jumped up since the last physics step by more than half its fall then (gravity alone
    /// only lowers it). The fall (m/s) is the impact speed; a roll, a fall under
    /// <see cref="BounceMinSpeed"/>, or a bounce within
    /// <see cref="BounceGapSeconds"/> of the last, tells nothing.
    /// </summary>
    private void TellBounce(Pumpkin pumpkin, Vector3 p, float dt)
    {
        pumpkin.SinceBounce += dt;
        float fall = -pumpkin.Velocity.Y;
        if (!(fall > BounceMinSpeed) || pumpkin.Body.LinearVelocity.Y - pumpkin.Velocity.Y < 0.5f * fall
            || pumpkin.SinceBounce < BounceGapSeconds || AboveGround(p) > BounceHeight)
            return;
        pumpkin.SinceBounce = 0f;
        pumpkin.Landed = true;
        pumpkin.SpeedCap = MaxSpeed;
        Bounced?.Invoke(p - new Vector3(0f, PumpkinKicks.Radius, 0f), fall);
    }

    /// <summary>How far (m) the bottom of a pumpkin at <paramref name="p"/> is above the ground.</summary>
    /// <summary>A ball whose bottom is this far (m) under the ground fell through it (<see cref="FellThrough"/>).</summary>
    public const float FallDepth = 1f;

    private float AboveGround(Vector3 p) => p.Y - PumpkinKicks.Radius - GroundHeight(p.X, p.Z);

    /// <summary>On the ground (within a few cm), the pumpkin's horizontal speed and its spin drop by the rolling resistance.</summary>
    private void Roll(RigidBody3D body, float dt)
    {
        Vector3 p = body.GlobalPosition;
        if (body.Sleeping || AboveGround(p) > 0.05f)
            return;
        Vector3 v = body.LinearVelocity;
        float speed = new Vector2(v.X, v.Z).Length();
        if (!(speed > 0f))
            return;
        float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
        float slower = Mathf.Max(0f, speed - RollResistance * gravity * dt) / speed;
        body.LinearVelocity = new Vector3(v.X * slower, v.Y, v.Z * slower);
        body.AngularVelocity *= slower;
    }

    public override void _Process(double delta)
    {
        MobStore? store = Mobs.Store;
        if (_playerBody == null || store == null)
            return;
        DrawDebug(); // the ball debug view (B), also with time stopped
        float dt = (float)delta;
        Vector3 player = Target.GlobalPosition;
        var centre = new Vector2(player.X, player.Z);

        if (dt <= 0f)
            return; // time stopped: no rest, kicks or hits

        foreach ((int mob, Vector2 from, Vector2 velocity) in _mobHits)
            if (Mobs.Stun(mob, from, velocity, out Vector3 at))
                SkeletonHit?.Invoke(at);
        _mobHits.Clear();
        foreach ((Pumpkin ball, Vector3 at, float speed) in _keeperBounces)
            if (KeeperBounceSpeed(ball.Carried || ball.Keeper != PumpkinKicks.NoHitter, speed) is float fall)
                Bounced?.Invoke(at, fall);
        _keeperBounces.Clear();

        if (Target.AttackedThisFrame)
            Hit(Target.AttackSphere, player.Y);

        if (_kickable.Length < _pumpkins.Count)
            _kickable = new KickablePumpkin[Math.Max(16, 2 * _pumpkins.Count)];
        int kickableCount = 0;
        for (int p = 0; p < _pumpkins.Count; p++)
        {
            Pumpkin pumpkin = _pumpkins[p];
            if (pumpkin.Carried)
                continue;
            RigidBody3D body = pumpkin.Body;
            CushionPass(pumpkin);
            // Out of play the ball stays kickable until it is teleported to its spot (TeleportForRestart).
            pumpkin.SinceFlight += dt;
            bool slow = body.Freeze || body.Sleeping || body.LinearVelocity.LengthSquared() < RestSpeed * RestSpeed;
            pumpkin.Still = slow ? pumpkin.Still + dt : 0f;
            Vector3 at = body.GlobalPosition;

            PumpkinState state = pumpkin.Scoring >= 0f ? PumpkinState.Flying
                : pumpkin.Still >= RestSeconds && pumpkin.SinceFlight >= KickCooldownSeconds ? PumpkinState.Resting
                : pumpkin.Landed ? PumpkinState.Loose : PumpkinState.Flying;
            Vector3 v = body.LinearVelocity;
            pumpkin.ToRepick -= dt;
            bool repick = pumpkin.ToRepick <= 0f;
            if (repick)
                pumpkin.ToRepick += PumpkinKicks.RepickSeconds * MathF.Max(1f, MathF.Ceiling(-pumpkin.ToRepick / PumpkinKicks.RepickSeconds));
            _kickable[kickableCount++] = new KickablePumpkin(pumpkin.Id, new Vector2(at.X, at.Z), state,
                state == PumpkinState.Resting ? Vector2.Zero : new Vector2(v.X, v.Z), pumpkin.LastHitter, repick)
            {
                Height = state == PumpkinState.Resting ? 0f : Mathf.Max(0f, AboveGround(at)),
                RiseSpeed = state == PumpkinState.Resting ? 0f : v.Y,
                Receiver = pumpkin.Receiver, Toucher = pumpkin.Toucher, Touches = pumpkin.Touches, SinceLaunch = pumpkin.SinceFlight,
            };
        }
        // The mobs' step plays them (the team brain, SoccerTeams): who goes for the ball, dribbles and kicks it.
        float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
        Mobs.SetBalls(_kickable, kickableCount, RollResistance * gravity, gravity);
    }

    // The player's attack: every pumpkin within the hit sphere (plus HitSlack) flies off the way the
    // player faces; also one on the ground in front, down to the feet (the sphere is at chest height).
    private void Hit(in AttackSphere sphere, float feet)
    {
        float reach = sphere.Radius + PumpkinKicks.Radius + HitSlack;
        Camera3D? camera = GetViewport().GetCamera3D();
        Vector3 look = camera != null ? -camera.GlobalBasis.Z : Vector3.Zero;
        float speed = HitSpeed * (Target.Grounded && !Target.Flying ? 1f : AirHitFactor);
        Vector3 velocity = PumpkinKicks.HitDirection(look, Target.Heading, HitUpDegrees) * speed;
        foreach (Pumpkin pumpkin in _pumpkins)
        {
            if (pumpkin.Carried || pumpkin.RestartLocked || pumpkin.Scoring >= 0f)
                continue;
            Vector3 p = pumpkin.Body.GlobalPosition;
            bool inside = p.DistanceSquaredTo(sphere.Centre) < reach * reach;
            bool low = new Vector2(p.X - sphere.Centre.X, p.Z - sphere.Centre.Z).LengthSquared() < reach * reach
                && p.Y > feet - reach && p.Y < sphere.Centre.Y;
            if (!inside && !low)
                continue;
            Launch(pumpkin, velocity);
            pumpkin.LastHitter = PumpkinKicks.PlayerHitter;
            Kicked?.Invoke(p);
        }
    }

    // Set by the two launches of a kick: whether the kick being handled met the ball.
    private bool _kickLanded;

    private void OnHappened(MobEvent happened)
    {
        _kickLanded = false;
        Happen(happened);
        if (happened.What == MobEventKind.Kicked && !_kickLanded)
            AirKicked?.Invoke(happened.Position);
    }

    private void Happen(MobEvent happened)
    {
        if (happened.What is not (MobEventKind.Kicked or MobEventKind.TackledBall or MobEventKind.Headed))
            return;
        Pumpkin? pumpkin = _pumpkins.Find(p => p.Id == happened.Pumpkin);
        if (pumpkin == null || pumpkin.Scoring >= 0f)
            return;
        // A held ball is nobody's to kick, tackle or head but its goalie's punt, which lets go of it on the foot.
        if (pumpkin.Carried && !(happened.What == MobEventKind.Kicked && pumpkin.Keeper == happened.Mob && ReleaseForPunt(pumpkin)))
            return;
        Vector3 p = pumpkin.Body.GlobalPosition;
        SoccerSettings settings = Mobs.Soccer;
        if (Mobs.Store is not MobStore matchStore) return;
        // A delivered restart accepts only its taker's kick/pass (both are Kicked events).
        if (pumpkin.RestartLocked && (happened.What != MobEventKind.Kicked
            || !SoccerRestart.MayPlay(matchStore.Soccer, happened.Mob))) return;
        bool outOfPlay = matchStore.Soccer.Restart.Active && !SoccerRestart.MayPlay(matchStore.Soccer, happened.Mob);
        if (happened.What == MobEventKind.Headed)
        {
            // The header cheats: the ball arcs to its aim (SoccerHeader.Aim), however the head met it.
            var target = new Vector3(happened.Aim.X, GroundHeight(happened.Aim.X, happened.Aim.Y) + PumpkinKicks.Radius, happened.Aim.Y);
            Launch(pumpkin, PumpkinKicks.Launch(p, target, (float)ProjectSettings.GetSetting("physics/3d/default_gravity"),
                settings.LobBaseSeconds, settings.LobSecondsPerMetre), LaunchKind.Header, target);
            if (outOfPlay)
            {
                MovedOutOfPlay(matchStore, pumpkin);
                Kicked?.Invoke(p);
                return;
            }
            pumpkin.LastHitter = pumpkin.Toucher = happened.Mob;
            pumpkin.Touches++;
            pumpkin.Receiver = happened.Target;
            Kicked?.Invoke(p);
            return;
        }
        if (happened.What == MobEventKind.TackledBall)
        {
            Vector2 at = new(p.X, p.Z), end = new(happened.Position.X, happened.Position.Z);
            float radius = MathF.Max(0f, settings.SlideRadius) * happened.Scale + PumpkinKicks.Radius;
            if (AboveGround(p) > settings.SlideHeight
                || !SoccerSlide.SweptHit(happened.Aim, end, at, at, radius))
                return;
            Launch(pumpkin, new Vector3(happened.Velocity.X, 0.6f, happened.Velocity.Y), LaunchKind.Tackle);
            pumpkin.Landed = true;
            if (outOfPlay)
            {
                MovedOutOfPlay(matchStore, pumpkin);
                return;
            }
            pumpkin.LastHitter = pumpkin.Toucher = happened.Mob;
            pumpkin.Touches++;
            Mobs.Store!.Soccer.SlideBallHits++;
            Kicked?.Invoke(p);
            return;
        }
        // The leg's contact meets the ball a little farther out than a kick is planned in (KickReach).
        float reach = MathF.Max(settings.ControlReach, settings.KickReach) * happened.Scale;
        float distance = new Vector2(p.X - happened.Position.X, p.Z - happened.Position.Z).Length();
        if (distance > reach || AboveGround(p) > PumpkinKicks.KickHeight)
        {
            if (happened.What == MobEventKind.Kicked)
                RecordMiss(happened.Position, distance > reach ? $"miss: ball {distance:0.0} m away, reach {reach:0.0} m"
                    : $"miss: ball {AboveGround(p):0.0} m up, kick height {PumpkinKicks.KickHeight:0.0} m");
            return;
        }
        MobStore? store = Mobs.Store;
        int kicker = store != null ? SoccerDribble.IndexOf(store, happened.Mob) : -1;
        int receiver = store != null ? SoccerDribble.IndexOf(store, happened.Target) : -1;
        // The J command was possession- and trajectory-checked by PlayImmediate. Its heading is cosmetic;
        // ordinary kicks still need the physical cone, and all launches keep the reach/height/restart checks above.
        bool immediatePass = happened.AssistedPass && kicker >= 0 && happened.Mob == store!.Soccer.HumanId
            && ((receiver >= 0 && receiver != kicker && SoccerTeams.TeamOf(store.Kind[receiver]) == SoccerTeams.TeamOf(store.Kind[kicker]))
                || (happened.Target == PumpkinKicks.NoHitter && SoccerHuman.RestartAiming(store, kicker)));
        if (kicker < 0 || (!immediatePass && !SoccerPlay.MayKick(new Vector2(happened.Position.X, happened.Position.Z), store!.Heading[kicker],
            new Vector2(p.X, p.Z), happened.Aim, reach, settings.ConeDegrees)))
        {
            RecordMiss(happened.Position, $"miss: ball or target outside the ±{settings.ConeDegrees:0}° cone");
            return;
        }
        var to = new Vector3(happened.Aim.X, GroundHeight(happened.Aim.X, happened.Aim.Y) + PumpkinKicks.Radius, happened.Aim.Y);
        float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
        Vector3 launch = SoccerKick.Velocity(p, to, happened.Kick, happened.Speed, gravity, settings);
        if (happened.LoftDegrees >= 0f)
        {
            launch = SoccerKick.ManualVelocity(happened.Aim - new Vector2(p.X, p.Z), happened.LoftDegrees, happened.Speed);
        }
        else if (happened.TargetHeight is float targetHeight)
        {
            to.Y = targetHeight;
            launch = SoccerAssist.ShotVelocity(p, to, gravity, happened.Speed, pumpkin.Body.LinearDamp,
                1f / Engine.PhysicsTicksPerSecond);
        }
        if (outOfPlay)
        {
            Launch(pumpkin, launch, LaunchKind.Kick, to);
            _kickLanded = true;
            MovedOutOfPlay(matchStore, pumpkin);
            Kicked?.Invoke(p);
            return;
        }
        if (matchStore.Soccer.Restart.Active && new Vector2(launch.X, launch.Z).Dot(matchStore.Soccer.Restart.Inward) <= 0f)
        {
            SoccerRestartState failed = SoccerRestart.Forfeit(matchStore.Soccer.Restart);
            Launch(pumpkin, launch, LaunchKind.Kick, to);
            _kickLanded = true;
            SoccerRestart.Start(matchStore, failed, (Vector2)WorldOrigin.Offset);
            Kicked?.Invoke(p);
            return;
        }
        Launch(pumpkin, launch, LaunchKind.Kick, to);
        _kickLanded = true;
        if (matchStore.Soccer.Restart.Active)
        {
            pumpkin.EntryRestart = matchStore.Soccer.Restart;
            SoccerRestart.Played(matchStore);
            pumpkin.Out.Restarted();
        }
        pumpkin.LastHitter = pumpkin.Toucher = happened.Mob;
        pumpkin.Touches++;
        pumpkin.Receiver = happened.Target;
        if (happened.Target >= 0)
            matchStore.Soccer.Passes.Kicked(happened.Mob, SoccerTeams.TeamOfMob(matchStore, happened.Mob), pumpkin.Touches);
        SoccerKicked?.Invoke(happened);
        Kicked?.Invoke(p);
    }

    // A ball kicked out of play by someone other than its taker on the spot: if it lay on the spot, it is teleported
    // back again after the delay. Nobody's touch counts.
    private void MovedOutOfPlay(MobStore store, Pumpkin pumpkin)
    {
        SoccerRestartState restart = store.Soccer.Restart;
        if (restart.Ball != pumpkin.Id || !restart.Delivered)
            return;
        restart.Delivered = false;
        restart.Walking = false;
        restart.Waited = 0f;
    }

    // The dribble's spring (SoccerDribble.Assist), and in a jump the lift: the held ball rises and falls with the
    // dribbler's feet (SoccerDribble.LiftSpeed). Landed with its dribbler, its bounce is cut (Trapped), so it stays at the
    // feet. A ball let go in the air (kicked, stolen, the dribbler stunned) flies on as it was sent.
    private void CushionPass(Pumpkin pumpkin)
    {
        if (pumpkin.Carried || pumpkin.Scoring >= 0f || pumpkin.Receiver < 0 || pumpkin.PassCushioned || Mobs.Store is not MobStore store
            || store.Soccer.Restart.Active) return;
        int receiver = SoccerDribble.IndexOf(store, pumpkin.Receiver);
        Vector3 at = pumpkin.Body.GlobalPosition;
        var ball = new KickablePumpkin(pumpkin.Id, new Vector2(at.X, at.Z), PumpkinState.Loose)
        {
            Height = MathF.Max(0f, AboveGround(at)), Receiver = pumpkin.Receiver, LastHitter = pumpkin.LastHitter,
            Toucher = pumpkin.Toucher, SinceLaunch = pumpkin.SinceFlight,
        };
        if (!SoccerPassing.CanReceive(store, receiver, ball)) return;
        Vector2 velocity = store.Velocity[receiver];
        pumpkin.Body.LinearVelocity = new Vector3(velocity.X, 0f, velocity.Y);
        pumpkin.Body.AngularVelocity = Vector3.Zero;
        pumpkin.Body.Sleeping = false;
        pumpkin.Trapped = TrapSeconds;
        pumpkin.PassCushioned = true;
        pumpkin.Landed = true;
        if (pumpkin.Toucher != pumpkin.Receiver)
        {
            pumpkin.Toucher = pumpkin.Receiver;
            pumpkin.Touches++;
        }
    }

    private void AssistDribbler(Pumpkin pumpkin, float dt)
    {
        bool wasLifted = pumpkin.Lifted;
        pumpkin.Lifted = false;
        MobStore? store = Mobs.Store;
        if (pumpkin.RestartLocked || store == null || store.Soccer.DribbleBall != pumpkin.Id || Engine.TimeScale <= 0.0)
            return;
        int i = SoccerDribble.IndexOf(store, store.Soccer.Dribbler);
        if (i < 0 || store.Action[i] != MobAction.Dribble)
            return;
        RigidBody3D body = pumpkin.Body;
        float gravity = (float)ProjectSettings.GetSetting("physics/3d/default_gravity");
        Vector3 p = body.GlobalPosition;
        float height = AboveGround(p);
        bool jumping = SoccerHeader.Jumping(store, i);
        float lift = jumping ? SoccerHeader.Lift(store, i) : 0f;
        // The spring is this player's continuous touch, even when its body never collides with the ball.
        // Record it on the ball so a dribble over a line belongs to the opponent of this player.
        if (SoccerDribble.Holds(new Vector2(p.X, p.Z), height, store.Position[i], lift, Mobs.Soccer)
            && pumpkin.Toucher != store.Id[i])
        {
            pumpkin.Toucher = store.Id[i];
            pumpkin.Touches++;
        }
        Vector3 force = SoccerDribble.Assist(p, body.LinearVelocity, height, store.Position[i], store.Soccer.DribbleDir, store.Velocity[i],
            body.Mass, gravity, Mobs.Soccer, jumping, lift);
        if (force != Vector3.Zero)
            body.ApplyCentralForce(force);
        if (jumping && SoccerDribble.Holds(new Vector2(p.X, p.Z), height, store.Position[i], lift, Mobs.Soccer))
        {
            body.Sleeping = false;
            body.LinearVelocity = body.LinearVelocity with { Y = SoccerDribble.LiftSpeed(height, lift, gravity, dt) };
            pumpkin.Lifted = true;
            pumpkin.Trapped = 0f; // a trap would cut the rise near the ground
        }
        else if (wasLifted && !jumping)
        {
            // Landed: it drops the last few centimetres from rest, and its bounce is cut.
            body.LinearVelocity = body.LinearVelocity with { Y = 0f };
            pumpkin.Trapped = TrapSeconds;
        }
    }

    // Sends the pumpkin off at `velocity`, tumbling forward; until it lands it may fly that fast (SpeedCap).
    // `kind` and `aim` (scene, where it was meant to go) only label it in the debug view (RecordLaunch).
    private void Launch(Pumpkin pumpkin, Vector3 velocity, LaunchKind kind = LaunchKind.Other, Vector3? aim = null)
    {
        UnlockRestartBall(pumpkin);
        RecordLaunch(pumpkin.Body.GlobalPosition, velocity, kind, aim);
        RigidBody3D body = pumpkin.Body;
        pumpkin.SpeedCap = Mathf.Max(MaxSpeed, 1.05f * velocity.Length());
        body.Freeze = false;
        body.Sleeping = false;
        body.LinearVelocity = velocity;
        pumpkin.Velocity = velocity; // the throw's jump up isn't a bounce
        pumpkin.Landed = false;
        pumpkin.Receiver = PumpkinKicks.NoHitter; // a pass sets it after the throw
        pumpkin.PassCushioned = false;
        var level = new Vector3(velocity.X, 0f, velocity.Z);
        body.AngularVelocity = level.LengthSquared() > 1e-6f ? Vector3.Up.Cross(level.Normalized()) * KickSpin : Vector3.Zero;
        pumpkin.SinceFlight = 0f;
        pumpkin.Still = 0f;
        pumpkin.Trapped = 0f; // a kick out of a trap flies as kicked
    }
}
