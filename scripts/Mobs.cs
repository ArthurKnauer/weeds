using System;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// Wandering placeholder mobs around <see cref="Target"/> (docs/mobs.md): the
/// data lives in a <see cref="MobStore"/>, <see cref="MobBrain"/> decides what
/// each mob does, <see cref="MobSpawning"/> keeps <see cref="Count"/> of them
/// within the despawn radius, and one MultiMesh per <see cref="MobKind"/> of
/// that kind's <see cref="MobMesh"/> draws them (four draws, one material). <c>-- --no-mobs</c> leaves them out; <c>-- --mob-count=N</c>
/// overrides <see cref="Count"/> (e.g. 5000 to profile the step);
/// <c>-- --mob-kind=NAME</c> spawns only that <see cref="MobKind"/> and
/// <c>-- --mob-near</c> puts the first fill within 5–30 m
/// (<see cref="MobSpawning.ApplyFlags"/>). Each mob is a kind, drawn from the
/// spawn mix, with its own settings (<see cref="MobKindSettings"/>). Changing
/// <see cref="Count"/> or <see cref="Seed"/> (tuning panel, Mobs tab) fills
/// the disc anew next frame, with a store sized to the count (each kind's MultiMesh follows its share).
///
/// Each frame, on the scaled step (time stop freezes them):
/// <list type="number">
/// <item>A jump of the target by more than <see cref="TeleportDistance"/> in
/// world space fills the disc anew (<see cref="MobSpawning.FirstFill"/>), so
/// it isn't empty after a teleport; floating-origin shifts don't count.</item>
/// <item><see cref="Sense"/> makes this frame's <see cref="MobSenses"/> from the
/// target and the viewport's camera, and <see cref="MobBrain.Decide"/> gives
/// every mob its action and wanted step from them. The target coming down on a
/// skeleton's skull squashes it (gone 2 s later, <see cref="MobSpawning.Respawn"/>),
/// and the target bounces off (<see cref="PlayerController.Bounce"/>).</item>
/// <item><see cref="MobMotion"/> moves them (*Near/far movement*): within
/// <see cref="NearRadius"/> a mob slides along the boulders (<see cref="IObstacles"/>)
/// and stands on <see cref="Ground"/> (the boulders' node, so it can climb low ones),
/// and the kinds that collide (the skeleton) push each other apart and out of the
/// player (<see cref="MobCollision"/>). Farther away a mob moves freely and looks up
/// the <see cref="Terrain"/> height only, every <see cref="FarUpdateInterval"/> frames
/// in staggered groups. <see cref="MobBrain.Resolve"/> takes where each one ended up.</item>
/// <item><see cref="MobSpawning.Respawn"/> replaces the mobs that left the
/// radius; the near colliding mobs' bodies are kept for the player, which slides
/// round them next frame (this node is its <see cref="IBodies"/>). Then each kind's
/// MultiMesh buffer is written in one call, its mobs
/// packed contiguously in the pose <see cref="MobPose.Of"/> gives them, with a
/// custom AABB around them as they stand, so culling never drops a visible one.</item>
/// </list>
/// Positions are scene space and move with <see cref="WorldOrigin.Shifted"/>,
/// so the mobs keep their place in the world when the origin moves.
/// </summary>
public partial class Mobs : Node3D, IBodies
{
    /// <summary>The player the mobs wander around and sense (<see cref="MobSenses"/>).</summary>
    [Export] public PlayerController Target { get; set; } = null!;
    /// <summary>What near mobs walk on and slide along: an <see cref="IGround"/> and <see cref="IObstacles"/> (the boulders' node).</summary>
    [Export] public Node Ground { get; set; } = null!;
    /// <summary>What far mobs stand on: the <see cref="IGround"/> without the boulders (the terrain).</summary>
    [Export] public Node Terrain { get; set; } = null!;
    /// <summary>
    /// The goals, whose field (<see cref="Goals.Field"/>) the mobs live in: none spawn until it is placed, then
    /// <see cref="SkeletonCount"/> skeletons and <see cref="ZombieCount"/> zombies fill it in teams
    /// (<see cref="MobSpawning.FillField"/>), one of each a goalie (<see cref="MobGoalie"/>). None: the disc around the player as before.
    /// </summary>
    [Export] public Goals? Goals { get; set; }
    [Export(PropertyHint.Range, "0,500,1")] public int SkeletonCount { get => _spawn.FieldCounts[(int)MobKind.Skeleton]; set => Respawning(_spawn.FieldCounts[(int)MobKind.Skeleton], value, v => _spawn.FieldCounts[(int)MobKind.Skeleton] = Math.Max(0, v)); }
    [Export(PropertyHint.Range, "0,500,1")] public int ZombieCount { get => _spawn.FieldCounts[(int)MobKind.Zombie]; set => Respawning(_spawn.FieldCounts[(int)MobKind.Zombie], value, v => _spawn.FieldCounts[(int)MobKind.Zombie] = Math.Max(0, v)); }

    /// <summary>How many mobs there are; a change fills the disc anew next frame.</summary>
    [Export(PropertyHint.Range, "0,20000,1")] public int Count { get => _spawn.Count; set => Respawning(_spawn.Count, value, v => _spawn.Count = v); }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnNearRadius { get => _spawn.SpawnNearRadius; set => _spawn.SpawnNearRadius = value; }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnMinRadius { get => _spawn.SpawnMinRadius; set => _spawn.SpawnMinRadius = value; }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnMaxRadius { get => _spawn.SpawnMaxRadius; set => _spawn.SpawnMaxRadius = value; }
    /// <summary>Mobs spawn in teams of this many (<see cref="MobSpawnSettings.TeamSizeMin"/>), this far apart; a change fills the disc anew.</summary>
    [Export(PropertyHint.Range, "1,50,1")] public int TeamSizeMin { get => _spawn.TeamSizeMin; set => Respawning(_spawn.TeamSizeMin, value, v => _spawn.TeamSizeMin = v); }
    [Export(PropertyHint.Range, "1,50,1")] public int TeamSizeMax { get => _spawn.TeamSizeMax; set => Respawning(_spawn.TeamSizeMax, value, v => _spawn.TeamSizeMax = v); }
    [Export(PropertyHint.Range, "0,20,0.1")] public float TeamSpacing { get => _spawn.TeamSpacing; set => Respawning(_spawn.TeamSpacing, value, v => _spawn.TeamSpacing = v); }
    [Export(PropertyHint.Range, "0,600,0.1")] public float DespawnRadius { get => _spawn.DespawnRadius; set => _spawn.DespawnRadius = value; }
    /// <summary>Mobs closer than this (m) collide with boulders, each other and the player, and update their height every frame.</summary>
    [Export(PropertyHint.Range, "0,500,0.1")] public float NearRadius { get => _moving.NearRadius; set => _moving.NearRadius = value; }
    /// <summary>Far mobs look up their ground height every this many frames, in staggered groups.</summary>
    [Export(PropertyHint.Range, "1,60,1")] public int FarUpdateInterval { get => _moving.FarUpdateInterval; set => _moving.FarUpdateInterval = value; }
    /// <summary>Highest ledge (m) a near mob walks (or is pushed) up onto; higher boulders block it.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float StepHeight { get => _moving.StepHeight; set => _moving.StepHeight = value; }
    /// <summary>
    /// A target jump (world m, in one frame) beyond this fills the disc anew
    /// instead of respawning in the ring. Above the 100 m of the player's
    /// side-step (G), which turns around to look back: a respawn keeps the mobs
    /// it looks at, and the ring still covers the inner disc but for a sliver.
    /// </summary>
    [Export(PropertyHint.Range, "1,10000,1")] public float TeleportDistance { get; set; } = 150f;
    /// <summary>Seeds the mobs' random streams; a change fills the disc anew next frame.</summary>
    [Export] public int Seed { get => _seed; set => Respawning(_seed, value, v => _seed = v); }

    /// <summary>
    /// The settings of <paramref name="kind"/> (wander brain, radius, behaviour): the
    /// brain and the step read them every frame, so a change (tuning panel, Mobs tab,
    /// a page per kind) acts at once. Their defaults are <see cref="MobKindSettings.Defaults"/>.
    /// </summary>
    public MobKindSettings KindSettings(MobKind kind) => _kinds[(int)kind];

    /// <summary>Every kind's settings, indexed by <see cref="MobKind"/> (<see cref="KindSettings"/>): what the brain and the kick planner read.</summary>
    public MobKindSettings[] Kinds => _kinds;

    /// <summary>The spawn mix: <paramref name="kind"/>'s weight (<see cref="MobSpawnSettings.KindWeights"/>).</summary>
    public float KindWeight(MobKind kind) => _spawn.KindWeights[(int)kind];

    /// <summary>
    /// Sets <paramref name="kind"/>'s spawn weight; a change fills the disc anew next
    /// frame, like <see cref="Count"/>, so the new mix shows at once instead of only as
    /// mobs respawn. A negative or broken weight is stored as 0.
    /// </summary>
    public void SetKindWeight(MobKind kind, float weight)
    {
        weight = weight >= 0f && float.IsFinite(weight) ? weight : 0f;
        if (_spawn.KindWeights[(int)kind] == weight)
            return;
        _spawn.KindWeights[(int)kind] = weight;
        _refill = true;
    }

    /// <summary>The mobs (null with <c>--no-mobs</c> or a broken setup).</summary>
    public MobStore? Store => _store;

    /// <summary>
    /// What happened to the mobs this frame (<see cref="MobEvent"/>: stuns, squashes, and the
    /// footfalls of the rigged mobs within <see cref="RigRadius"/>), told one by one at the end of
    /// <c>_Process</c>: the sounds (<see cref="MobAudio"/>).
    /// </summary>
    public event Action<MobEvent>? Happened;

    /// <summary>The disc (or the field) was filled anew (start, teleport, a count or seed change): every mob is new.</summary>
    public event Action? Refilled;

    /// <summary>Floats per instance in the MultiMesh buffer: a 3×4 transform, then the custom data.</summary>
    public const int InstanceFloats = 16;

    private readonly MobSpawnSettings _spawn = new();
    private readonly MobMotionSettings _moving = new();
    /// <summary>Moves the mobs each step (null until <see cref="_Ready"/> has the world).</summary>
    private MobMotion? _motion;
    /// <summary>
    /// The bodies of the near mobs that collide, as they stand at the end of our frame:
    /// the player slides round them in its next frame (<see cref="Slide"/>). Values, not
    /// store indices, so the respawn reordering the store doesn't matter.
    /// </summary>
    private MobBody[] _bodies = [];
    /// <summary>Whose each of <see cref="_bodies"/> is: the mob's <see cref="MobStore.Id"/>.</summary>
    private int[] _bodyMobs = [];
    private int _bodyCount;
    /// <summary>Each kind's settings (brain, collision radius, height), indexed by <see cref="MobKind"/>.</summary>
    private readonly MobKindSettings[] _kinds = MobKindSettings.Defaults();
    private MobStore? _store;
    private IGround _ground = null!;
    private IGround _terrain = null!;
    /// <summary>Per kind (indexed by <see cref="MobKind"/>): its mesh, MultiMesh, instance and buffer.</summary>
    private readonly MobDraw[] _draws = new MobDraw[MobKinds.Count];
    private int _seed = 4211;
    private Vector2 _lastTargetWorld;
    /// <summary>The player's recent inputs, which the copying skeletons play late, on the mobs' clock (<see cref="_clock"/>).</summary>
    private readonly PlayerEcho _echo = new();
    /// <summary>Seconds the mobs have lived through: the scaled steps, so time stop freezes it too.</summary>
    private double _clock;
    /// <summary>Mobs within this distance (m) of the player animate their rig; farther ones stand at rest (CPU, at thousands of mobs).</summary>
    public const float RigRadius = 60f;
    /// <summary>This frame's events (<see cref="Happened"/>), kept so they don't allocate.</summary>
    private readonly System.Collections.Generic.List<MobEvent> _events = new();
    /// <summary>Fill the disc anew next frame: at the start, and after a count or seed change.</summary>
    private bool _refill = true;

    /// <summary>Sets a value whose change respawns the mobs (<see cref="Count"/>, <see cref="Seed"/>).</summary>
    private void Respawning<T>(T current, T value, Action<T> set)
    {
        if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(current, value))
            return;
        set(value);
        _refill = true;
    }

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        if (Goals != null)
            Goals.FieldPlaced -= OnFieldPlaced;
        foreach (MobDraw? draw in _draws)
            draw?.Free();
        Array.Clear(_draws);
        _store = null;
    }

    // The field is placed: the mobs fill it next frame.
    private void OnFieldPlaced(PlayingField field)
    {
        _spawn.Field = field;
        _refill = true;
    }

    /// <summary>Scene XZ to world XZ: what <see cref="WorldOrigin"/> adds.</summary>
    private static Vector2 WorldOffset => new(WorldOrigin.Offset.X, WorldOrigin.Offset.Y);

    private void OnOriginShifted(Vector3 shift)
    {
        if (_store == null)
            return;
        var delta = new Vector2(shift.X, shift.Z);
        for (int i = 0; i < _store.Count; i++)
            _store.Position[i] -= delta;
        for (int b = 0; b < _bodyCount; b++)
        {
            MobBody body = _bodies[b];
            _bodies[b] = body with { Centre = body.Centre - delta, Bottom = body.Bottom - shift.Y, Top = body.Top - shift.Y };
        }
    }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (Ground is not IGround ground || Ground is not IObstacles obstacles)
        {
            NodeRefs.Fail(this, $"Ground ({Ground.Name}) must implement IGround and IObstacles");
            return;
        }
        if (Terrain is not IGround terrain)
        {
            NodeRefs.Fail(this, $"Terrain ({Terrain.Name}) does not implement IGround");
            return;
        }
        _ground = ground;
        _terrain = terrain;
        _motion = new MobMotion(ground, obstacles, terrain, _moving);
        foreach (MobKindSettings kind in _kinds)
            foreach (string error in kind.Validate())
                GD.PushError("Mobs: " + error);
        if (CommandLine.Has("--no-mobs"))
        {
            SetProcess(false);
            return;
        }
        if (int.TryParse(CommandLine.Value("--mob-count"), out int count))
            Count = count;
        MobSpawning.ApplyFlags(_spawn, OS.GetCmdlineUserArgs());

        _store = new MobStore(Math.Max(0, Count), Seed);
        if (Goals != null)
            Goals.FieldPlaced += OnFieldPlaced;
        StandardMaterial3D material = MobMesh.Material(); // one for all kinds
        Rid scenario = GetWorld3D().Scenario;
        for (int k = 0; k < MobKinds.Count; k++)
            _draws[k] = new MobDraw((MobKind)k, _kinds[k], material, scenario, IsVisibleInTree());
    }

    /// <summary>
    /// Empties every kind's MultiMesh after a refill (a new store, possibly
    /// smaller): the next <see cref="Draw"/> sizes each to its kind's count.
    /// </summary>
    private void Allocate()
    {
        foreach (MobDraw draw in _draws)
            draw.Allocate(0);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationVisibilityChanged)
            return;
        foreach (MobDraw? draw in _draws)
            draw?.SetVisible(IsVisibleInTree());
    }

    public override void _Process(double delta)
    {
        if (_store == null || (Goals != null && _spawn.Field == null))
            return; // with goals, none until their field is placed
        using var _ = FrameProfiler.Measure("Mobs");
        Vector3 target = Target.GlobalPosition;
        var centre = new Vector2(target.X, target.Z);

        // The player's _Ready places it after ours, so the first fill waits for the first frame.
        Vector2 world = WorldOrigin.ToWorld(target);
        // In the field the mobs stay put wherever the player goes.
        bool teleported = _spawn.Field == null && world.DistanceSquaredTo(_lastTargetWorld) > TeleportDistance * TeleportDistance;
        bool refilledNow = _refill || teleported;
        if (refilledNow)
        {
            MobStore refilled = MobSpawning.Refill(_store, _spawn, centre, Seed, WorldOffset);
            if (refilled != _store)
            {
                _store = refilled;
                Allocate();
            }
            PlaceOnGround(refilled, 0, centre);
            _refill = false;
            _echo.Clear();
        }
        MobStore store = _store;

        // Scaled: time stop (T, the bench) freezes the mobs. Capped like the player's step.
        float dt = Mathf.Min((float)delta, 0.1f);
        _events.Clear();
        if (dt > 0f)
        {
            _clock += dt;
            _echo.Record(_clock, new EchoSample(Target.MoveInput.X, Target.JumpPressedThisFrame, Target.Crouching));
            // Landed on a skeleton (or several): broken apart, and the player bounces off on its next
            // frame, as high as the bounciest one stomped says.
            if (_motion!.Step(store, _kinds, Sense(centre), dt, _events) > 0)
            {
                float bounce = 0f;
                foreach (MobEvent happened in _events)
                {
                    if (happened.What == MobEventKind.Squashed)
                        bounce = MathF.Max(bounce, _kinds[(int)happened.Kind].StompBounce);
                }
                Target.Bounce(bounce);
            }
        }
        _lastTargetWorld = world;

        int added = MobSpawning.Respawn(store, _spawn, centre, WorldOffset);
        if (added > 0)
            PlaceOnGround(store, store.Count - added, centre);
        KeepBodies(store, centre);
        Draw(store, centre, dt);
        foreach (MobEvent happened in _events)
            Happened?.Invoke(happened);
        if (refilledNow)
            Refilled?.Invoke();
    }

    /// <summary>
    /// Keeps the bodies of the mobs within <see cref="NearRadius"/> that have one
    /// (<see cref="MobBody.Has"/>: their kind collides and they aren't squashed), as
    /// <see cref="MobMotion"/> collides them (<see cref="MobBody.Of"/>), and the goalies' wherever they
    /// are, so a shot bounces off a goalie however far from the player.
    /// </summary>
    private void KeepBodies(MobStore store, Vector2 centre)
    {
        float nearSquared = NearRadius * NearRadius;
        _bodyCount = 0;
        for (int i = 0; i < store.Count; i++)
        {
            MobKindSettings kind = _kinds[(int)store.Kind[i]];
            if (!MobBody.Has(store, i, kind) || (store.Goal[i] < 0 && store.Position[i].DistanceSquaredTo(centre) >= nearSquared))
                continue;
            if (_bodyCount == _bodies.Length)
            {
                Array.Resize(ref _bodies, Math.Max(16, 2 * _bodies.Length));
                Array.Resize(ref _bodyMobs, _bodies.Length);
            }
            _bodyMobs[_bodyCount] = store.Id[i];
            _bodies[_bodyCount++] = MobBody.Of(store, i, kind, store.Position[i]);
        }
    }

    /// <summary>
    /// The bodies of the near mobs that collide, as they stood at the end of the last frame (the
    /// pumpkins bounce off them, <see cref="Pumpkins"/>), and whose each is (<see cref="MobStore.Id"/>).
    /// </summary>
    public ReadOnlySpan<MobBody> NearBodies => _bodies.AsSpan(0, _bodyCount);
    public ReadOnlySpan<int> NearBodyMobs => _bodyMobs.AsSpan(0, _bodyCount);

    /// <summary>
    /// A pumpkin flew into mob <paramref name="id"/> (<see cref="MobStore.Id"/>) at <paramref name="velocity"/>
    /// (XZ, m/s) from <paramref name="from"/> (scene XZ) hard enough: it is stunned and knocked back
    /// (<see cref="MobBrain.StunFrom"/>), told at once (<see cref="Happened"/>: the rattle). Returns whether
    /// it was, and where its feet are (<paramref name="at"/>, scene space); a mob gone since, or one that
    /// can't be stunned, false.
    /// </summary>
    public bool Stun(int id, Vector2 from, Vector2 velocity, out Vector3 at)
    {
        at = default;
        if (_store == null)
            return false;
        for (int i = 0; i < _store.Count; i++)
        {
            if (_store.Id[i] != id)
                continue;
            if (!MobBrain.StunFrom(_store, i, _kinds[(int)_store.Kind[i]], from, velocity))
                return false;
            MobEvent stunned = MobEvent.Of(_store, i, MobEventKind.Stunned);
            at = stunned.Position;
            Happened?.Invoke(stunned);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The balls the skeletons may play this frame (<see cref="Pumpkins"/>, before our step): the first
    /// <paramref name="count"/> of <paramref name="balls"/>, kept by reference, and how fast a rolling one
    /// slows and gravity (m/s²). They go into the senses (<see cref="MobSenses.Balls"/>).
    /// </summary>
    public void SetBalls(KickablePumpkin[] balls, int count, float deceleration, float gravity)
    {
        _balls = balls;
        _ballCount = count;
        _ballDeceleration = deceleration;
        _ballGravity = gravity;
    }

    private KickablePumpkin[]? _balls;
    private int _ballCount;
    private float _ballDeceleration, _ballGravity;

    /// <summary>
    /// The player's side of the collisions (<see cref="IBodies"/>): it slides round the near
    /// mobs that collide, as they stood at the end of the last frame (<see cref="MobCollision.SlideAround"/>).
    /// No mobs (<c>--no-mobs</c>), no bodies.
    /// </summary>
    public Vector3 Slide(Vector3 from, Vector3 to, float radius, float height) =>
        MobCollision.SlideAround(_bodies.AsSpan(0, _bodyCount), from, to, radius, height);

    /// <summary>
    /// What the mobs know of the player this frame: its feet (<paramref name="player"/>,
    /// scene XZ, and their height and how far they came down in the air), crouch, jump, attack, speed, heading and body (radius, eye
    /// height; <see cref="MobSenses.PlayerBody"/>) (the player processes before
    /// us, so this frame's), and the camera that draws the frame: its place,
    /// level view direction and horizontal half view angle, and in 3D its place, view
    /// direction and half view angle to the corners. Without a camera
    /// the senses have no view, so nothing is watched.
    /// </summary>
    private MobSenses Sense(Vector2 player)
    {
        var senses = new MobSenses
        {
            Player = player,
            Field = _spawn.Field,
            WorldOffset = WorldOffset,
            Crouching = Target.Crouching,
            Jumped = Target.JumpedThisFrame,
            Speed = Target.Speed,
            PlayerVelocity = Target.Velocity,
            Heading = Target.Heading,
            PlayerRadius = Target.BodyRadius,
            PlayerFeet = Target.GlobalPosition.Y,
            PlayerHeight = Target.CurrentEyeHeight,
            PlayerFall = Target.Fall,
            Echo = _echo,
            Time = _clock,
            Attack = Target.AttackedThisFrame ? Target.AttackSphere : default,
            Balls = _balls,
            BallCount = _ballCount,
            BallDeceleration = _ballDeceleration,
            BallGravity = _ballGravity,
        };
        Viewport viewport = GetViewport();
        if (viewport.GetCamera3D() is not Camera3D camera)
            return senses;
        Transform3D view = camera.GlobalTransform;
        var look = new Vector2(-view.Basis.Z.X, -view.Basis.Z.Z);
        // Straight down (flying) the level direction vanishes: fall back to the body's heading.
        look = look.LengthSquared() > 1e-8f ? look.Normalized() : MobBrain.Forward(senses.Heading);
        Vector2 size = viewport.GetVisibleRect().Size;
        float aspect = size.Y > 0f ? size.X / size.Y : 1f;
        bool fovIsHorizontal = camera.KeepAspect == Camera3D.KeepAspectEnum.Width;
        float half = MobSenses.HorizontalHalfView(camera.Fov, aspect, fovIsHorizontal);
        return senses with
        {
            Camera = new Vector2(view.Origin.X, view.Origin.Z),
            View = look,
            CosHalfView = MathF.Cos(half),
            Eye = view.Origin,
            Look = (-view.Basis.Z).Normalized(),
            CosHalfDiagonal = MathF.Cos(MobSenses.DiagonalHalfView(camera.Fov, aspect, fovIsHorizontal)),
        };
    }

    /// <summary>Sets the ground height of mobs <paramref name="start"/> … Count − 1, just spawned.</summary>
    private void PlaceOnGround(MobStore store, int start, Vector2 centre)
    {
        float nearSquared = NearRadius * NearRadius;
        for (int i = start; i < store.Count; i++)
        {
            Vector2 p = store.Position[i];
            var probe = new Vector3(p.X, 0f, p.Y);
            float height = _terrain.TryGetHeight(probe, out float terrainHeight) ? terrainHeight : 0f;
            if (p.DistanceSquaredTo(centre) < nearSquared && _ground.TryGetHeight(probe with { Y = height + StepHeight }, out float ground))
                height = ground;
            store.GroundHeight[i] = height;
        }
    }

    /// <summary>
    /// Writes every mob's transform into its kind's MultiMesh, the kind's mobs
    /// in a row, and gives each kind a custom AABB around its mobs.
    /// </summary>
    private void Draw(MobStore store, Vector2 centre, float dt)
    {
        int count = store.Count;
        Vector2[] position = store.Position;
        float[] groundHeight = store.GroundHeight, heading = store.Heading;
        MobKind[] kind = store.Kind;
        Span<int> slots = stackalloc int[MobKinds.Count];
        for (int i = 0; i < count; i++)
            slots[(int)kind[i]]++;
        Span<Vector3> low = stackalloc Vector3[MobKinds.Count], high = stackalloc Vector3[MobKinds.Count];
        Span<Transform3D> bones = stackalloc Transform3D[MobRig.BoneCount], standing = stackalloc Transform3D[MobRig.BoneCount];
        float rigSquared = RigRadius * RigRadius;
        for (int k = 0; k < MobKinds.Count; k++)
        {
            _draws[k].EnsureCapacity(slots[k]);
            slots[k] = 0;
            low[k] = Vector3.Inf;
            high[k] = -Vector3.Inf;
        }
        for (int i = 0; i < count; i++)
        {
            int k = (int)kind[i];
            MobDraw draw = _draws[k];
            float x = position[i].X, y = groundHeight[i], z = position[i].Y;
            MobPose pose = MobPose.Of(store, i, _kinds[k]);
            bool broken = store.Action[i] == MobAction.Squashed;
            if (draw.Pivots != null)
            {
                // Near ones animate their rig; farther ones stand at rest.
                Span<float> rig = draw.Bones.Slice(slots[k] * MobRig.Floats, MobRig.Floats);
                if (broken && position[i].DistanceSquaredTo(centre) < rigSquared)
                {
                    // Stomped: its pieces fly from the pose it had (its rig no longer animates), seeded by
                    // its echo draw, a fixed number per mob.
                    MobRig.Pose(store.Rig[i], 0f, _kinds[k], draw.Pivots, standing);
                    float left = store.Left[i];
                    MobRig.Shatter(standing, draw.Pivots, _kinds[k].SquashedSeconds - left, left, store.EchoDelay[i], _kinds[k], bones);
                    MobRig.Pack(bones, rig, 0);
                }
                else if (position[i].DistanceSquaredTo(centre) < rigSquared)
                {
                    // The shock's clock starts at the mob's echo draw: any fixed number per mob does.
                    var drive = new RigDrive(store.Velocity[i], heading[i], pose.Hop, store.Anticipation[i],
                        MobPose.ShockOf(store, i, _kinds[k]), store.EchoDelay[i], store.Act[i], MobActs.TimeIn(store, i), store.ActLength[i]);
                    float phase = store.Rig[i].Phase;
                    MobRig.Animate(ref store.Rig[i], drive, _kinds[k], dt);
                    if (MobRig.Stepped(phase, store.Rig[i].Phase, store.Rig[i].Gait))
                        _events.Add(MobEvent.Of(store, i, MobEventKind.Step));
                    MobRig.Pose(store.Rig[i], store.Anticipation[i], _kinds[k], draw.Pivots, bones);
                    MobRig.Pack(bones, rig, 0);
                }
                else
                    draw.RestBones.CopyTo(rig);
            }
            // Custom data x: 1 broken apart (the rig shader moves each vertex with its main bone only, so
            // the pieces come apart whole), else 0.
            float size = store.Scale[i];
            PackInstance(draw.Buffer, slots[k]++ * InstanceFloats, x, y, z, heading[i], pose, broken ? 1f : 0f, size);
            Vector3 lo, hi;
            if (broken)
            {
                // The pieces land up to ShatterReach beyond the mesh's own reach.
                float r = draw.Sphere * size + MobRig.ShatterReach(_kinds[k]);
                lo = new Vector3(x - r, y + draw.Bottom * size, z - r);
                hi = new Vector3(x + r, y + r, z + r);
            }
            else if (pose.IsZero)
            {
                float reach = draw.Reach * size;
                lo = new Vector3(x - reach, y + draw.Bottom * size, z - reach);
                hi = new Vector3(x + reach, y + draw.Top * size, z + reach);
            }
            else
            {
                // Tilted, any point stays within the mesh's sphere about the feet, scaled by the squash.
                (float up, float across) = pose.Scale();
                float r = draw.Sphere * size * MathF.Max(up, across);
                var feet = new Vector3(x, y + pose.Hop, z);
                lo = feet - new Vector3(r, r, r);
                hi = feet + new Vector3(r, r, r);
            }
            low[k] = low[k].Min(lo);
            high[k] = high[k].Max(hi);
        }
        for (int k = 0; k < MobKinds.Count; k++)
            _draws[k].Upload(slots[k], new Aabb(low[k], high[k] - low[k]));
    }

    /// <summary>
    /// The entries of an instance that <see cref="PackInstance"/> leaves alone:
    /// the unused custom data (y, z, w). Zero, as in a new buffer; for a reused one.
    /// </summary>
    public static void InitInstance(float[] buffer, int offset)
    {
        buffer[offset + 13] = 0f; buffer[offset + 14] = 0f; buffer[offset + 15] = 0f;
    }

    /// <summary>
    /// One instance in Godot's MultiMesh buffer layout (Transform3D with custom
    /// data: the basis rows, each followed by that origin component, then the
    /// custom data), after <see cref="InitInstance"/>. The basis is
    /// <c>new Basis(Vector3.Up, heading + pose.Yaw)</c> × pitch × roll × squash
    /// (<see cref="MobPose"/>), about the feet at (x, y + hop, z); the yaw turns
    /// the mesh's front (+Z) to <see cref="MobBrain.Forward"/>. The upright pose
    /// writes the plain yaw, the same floats bit for bit as before poses (the
    /// general product would leave −0 in some zero entries), and is the cheap path.
    /// <paramref name="custom"/> goes to the custom data's x (the rig shader: 1 broken apart). The whole
    /// basis is scaled by <paramref name="size"/> (<see cref="MobStore.Scale"/>: a goalie is larger).
    /// </summary>
    public static void PackInstance(float[] buffer, int offset, float x, float y, float z, float heading, in MobPose pose, float custom,
        float size = 1f)
    {
        if (pose.IsZero)
        {
            (float sin, float cos) = MathF.SinCos(heading);
            sin *= size;
            cos *= size;
            buffer[offset] = cos; buffer[offset + 1] = 0f; buffer[offset + 2] = sin; buffer[offset + 3] = x;
            buffer[offset + 4] = 0f; buffer[offset + 5] = size; buffer[offset + 6] = 0f; buffer[offset + 7] = y;
            buffer[offset + 8] = -sin; buffer[offset + 9] = 0f; buffer[offset + 10] = cos; buffer[offset + 11] = z;
            buffer[offset + 12] = custom;
            return;
        }
        (float sy, float cy) = MathF.SinCos(heading + pose.Yaw);
        (float sp, float cp) = MathF.SinCos(pose.Pitch);
        (float sr, float cr) = MathF.SinCos(pose.Roll);
        (float up, float across) = pose.Scale();
        up *= size;
        across *= size;
        // Rx(pitch)·Rz(roll), then Ry(yaw) on the left and the squash's columns on the right.
        float a00 = cr, a01 = -sr;                     // a02 = 0
        float a10 = cp * sr, a11 = cp * cr, a12 = -sp;
        float a20 = sp * sr, a21 = sp * cr, a22 = cp;
        buffer[offset] = (cy * a00 + sy * a20) * across;
        buffer[offset + 1] = (cy * a01 + sy * a21) * up;
        buffer[offset + 2] = sy * a22 * across;
        buffer[offset + 3] = x;
        buffer[offset + 4] = a10 * across;
        buffer[offset + 5] = a11 * up;
        buffer[offset + 6] = a12 * across;
        buffer[offset + 7] = y + pose.Hop;
        buffer[offset + 8] = (cy * a20 - sy * a00) * across;
        buffer[offset + 9] = (cy * a21 - sy * a01) * up;
        buffer[offset + 10] = cy * a22 * across;
        buffer[offset + 11] = z;
        buffer[offset + 12] = custom;
    }
}
