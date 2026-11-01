using System;
using Godot;

namespace Meadow;

/// <summary>
/// Wandering placeholder mobs around <see cref="Target"/> (docs/mobs.md): the
/// data lives in a <see cref="MobStore"/>, <see cref="MobBrain"/> decides what
/// each mob does, <see cref="MobSpawning"/> keeps <see cref="Count"/> of them
/// within the despawn radius, and one MultiMesh of <see cref="MobMesh"/> draws
/// them all. <c>-- --no-mobs</c> leaves them out; <c>-- --mob-count=N</c>
/// overrides <see cref="Count"/> (e.g. 5000 to profile the step);
/// <c>-- --mob-kind=NAME</c> spawns only that <see cref="MobKind"/> and
/// <c>-- --mob-near</c> puts the first fill within 5–30 m
/// (<see cref="MobSpawning.ApplyFlags"/>). Each mob is a kind, drawn from the
/// spawn mix, with its own settings (<see cref="MobKindSettings"/>). Changing
/// <see cref="Count"/> or <see cref="Seed"/> (tuning panel, Mobs tab) fills
/// the disc anew next frame, with a store and MultiMesh sized to the count.
///
/// Each frame, on the scaled step (time stop freezes them):
/// <list type="number">
/// <item>A jump of the target by more than <see cref="TeleportDistance"/> in
/// world space fills the disc anew (<see cref="MobSpawning.FirstFill"/>), so
/// it isn't empty after a teleport; floating-origin shifts don't count.</item>
/// <item><see cref="MobBrain.Decide"/> gives every mob its wanted step.</item>
/// <item>Ground work (*Near/far movement*): within <see cref="NearRadius"/> a
/// mob slides along the boulders (<see cref="IObstacles"/>) and stands on
/// <see cref="Ground"/> (the boulders' node, so it can climb low ones). Farther
/// away it moves freely and looks up the <see cref="Terrain"/> height only,
/// every <see cref="FarUpdateInterval"/> frames in staggered groups.
/// <see cref="MobBrain.Resolve"/> takes where each one ended up.</item>
/// <item><see cref="MobSpawning.Respawn"/> replaces the mobs that left the
/// radius, then the MultiMesh buffer is written in one call, with a custom
/// AABB around the mobs as they stand, so culling never drops a visible one.</item>
/// </list>
/// Positions are scene space and move with <see cref="WorldOrigin.Shifted"/>,
/// so the mobs keep their place in the world when the origin moves.
/// </summary>
public partial class Mobs : Node3D
{
    [Export] public Node3D Target { get; set; } = null!;
    /// <summary>What near mobs walk on and slide along: an <see cref="IGround"/> and <see cref="IObstacles"/> (the boulders' node).</summary>
    [Export] public Node Ground { get; set; } = null!;
    /// <summary>What far mobs stand on: the <see cref="IGround"/> without the boulders (the terrain).</summary>
    [Export] public Node Terrain { get; set; } = null!;

    /// <summary>How many mobs there are; a change fills the disc anew next frame.</summary>
    [Export(PropertyHint.Range, "0,20000,1")] public int Count { get => _spawn.Count; set => Respawning(_spawn.Count, value, v => _spawn.Count = v); }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnNearRadius { get => _spawn.SpawnNearRadius; set => _spawn.SpawnNearRadius = value; }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnMinRadius { get => _spawn.SpawnMinRadius; set => _spawn.SpawnMinRadius = value; }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnMaxRadius { get => _spawn.SpawnMaxRadius; set => _spawn.SpawnMaxRadius = value; }
    [Export(PropertyHint.Range, "0,600,0.1")] public float DespawnRadius { get => _spawn.DespawnRadius; set => _spawn.DespawnRadius = value; }
    /// <summary>Mobs closer than this (m) collide with boulders and update their height every frame.</summary>
    [Export(PropertyHint.Range, "0,500,0.1")] public float NearRadius { get; set; } = 40f;
    /// <summary>Far mobs look up their ground height every this many frames, in staggered groups.</summary>
    [Export(PropertyHint.Range, "1,60,1")] public int FarUpdateInterval { get; set; } = 4;
    /// <summary>Highest ledge (m) a near mob walks up onto; higher boulders block it.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float StepHeight { get; set; } = 0.3f;
    /// <summary>
    /// A target jump (world m, in one frame) beyond this fills the disc anew
    /// instead of respawning in the ring. Above the 100 m of the player's
    /// side-step (G), which turns around to look back: a respawn keeps the mobs
    /// it looks at, and the ring still covers the inner disc but for a sliver.
    /// </summary>
    [Export(PropertyHint.Range, "1,10000,1")] public float TeleportDistance { get; set; } = 150f;
    /// <summary>Seeds the mobs' random streams; a change fills the disc anew next frame.</summary>
    [Export] public int Seed { get => _seed; set => Respawning(_seed, value, v => _seed = v); }

    // The skeleton's brain, as before the kinds came (the tuning panel's Mobs tab
    // and saved values bind these); the other kinds keep their defaults until
    // the panel gets a section per kind (spooky-mobs task 9).
    [ExportGroup("Brain")]
    [Export(PropertyHint.Range, "0,10,0.01")] public float WalkSpeed { get => SkeletonBrain.WalkSpeed; set => SkeletonBrain.WalkSpeed = value; }
    [Export(PropertyHint.Range, "0,10,0.01")] public float WalkWeight { get => SkeletonBrain.WalkWeight; set => SkeletonBrain.WalkWeight = value; }
    [Export(PropertyHint.Range, "0,10,0.01")] public float TurnWeight { get => SkeletonBrain.TurnWeight; set => SkeletonBrain.TurnWeight = value; }
    [Export(PropertyHint.Range, "0,10,0.01")] public float WaitWeight { get => SkeletonBrain.WaitWeight; set => SkeletonBrain.WaitWeight = value; }
    [Export(PropertyHint.Range, "0,100,0.1")] public float WalkMin { get => SkeletonBrain.WalkMin; set => SkeletonBrain.WalkMin = value; }
    [Export(PropertyHint.Range, "0,100,0.1")] public float WalkMax { get => SkeletonBrain.WalkMax; set => SkeletonBrain.WalkMax = value; }
    [Export(PropertyHint.Range, "0,60,0.1")] public float WaitMin { get => SkeletonBrain.WaitMin; set => SkeletonBrain.WaitMin = value; }
    [Export(PropertyHint.Range, "0,60,0.1")] public float WaitMax { get => SkeletonBrain.WaitMax; set => SkeletonBrain.WaitMax = value; }
    [Export(PropertyHint.Range, "1,20,1")] public int TurnBetaA { get => SkeletonBrain.TurnBetaA; set => SkeletonBrain.TurnBetaA = value; }
    [Export(PropertyHint.Range, "1,20,1")] public int TurnBetaB { get => SkeletonBrain.TurnBetaB; set => SkeletonBrain.TurnBetaB = value; }
    [Export(PropertyHint.Range, "1,720,1")] public float TurnRateDegrees { get => SkeletonBrain.TurnRateDegrees; set => SkeletonBrain.TurnRateDegrees = value; }

    /// <summary>The mobs (null with <c>--no-mobs</c> or a broken setup).</summary>
    public MobStore? Store => _store;

    /// <summary>Floats per instance in the MultiMesh buffer: a 3×4 transform, then the custom data.</summary>
    public const int InstanceFloats = 16;

    private readonly MobSpawnSettings _spawn = new();
    /// <summary>Each kind's settings (brain, collision radius, height), indexed by <see cref="MobKind"/>.</summary>
    private readonly MobKindSettings[] _kinds = MobKindSettings.Defaults();
    private MobBrainSettings SkeletonBrain => _kinds[(int)MobKind.Skeleton].Brain;
    private MobStore? _store;
    private IGround _ground = null!;
    private IObstacles _obstacles = null!;
    private IGround _terrain = null!;
    private ArrayMesh? _mesh;
    private Rid _multimesh, _instance;
    private float[] _buffer = [];
    private float _meshReach, _meshBottom, _meshTop;
    private int _seed = 4211;
    private Vector2 _lastTargetWorld;
    /// <summary>Fill the disc anew next frame: at the start, and after a count or seed change.</summary>
    private bool _refill = true;
    private ulong _frame;

    /// <summary>Sets a value whose change respawns the mobs (<see cref="Count"/>, <see cref="Seed"/>).</summary>
    private void Respawning(int current, int value, Action<int> set)
    {
        if (current == value)
            return;
        set(value);
        _refill = true;
    }

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        if (_instance.IsValid)
            RenderingServer.FreeRid(_instance);
        if (_multimesh.IsValid)
            RenderingServer.FreeRid(_multimesh);
        _instance = _multimesh = default;
        _store = null;
    }

    private void OnOriginShifted(Vector3 shift)
    {
        if (_store == null)
            return;
        var delta = new Vector2(shift.X, shift.Z);
        for (int i = 0; i < _store.Count; i++)
            _store.Position[i] -= delta;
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
        _obstacles = obstacles;
        _terrain = terrain;
        if (CommandLine.Has("--no-mobs"))
        {
            SetProcess(false);
            return;
        }
        if (int.TryParse(CommandLine.Value("--mob-count"), out int count))
            Count = count;
        MobSpawning.ApplyFlags(_spawn, OS.GetCmdlineUserArgs());

        _store = new MobStore(Math.Max(0, Count), Seed);
        _mesh = MobMesh.CreateMesh();
        _mesh.SurfaceSetMaterial(0, MobMesh.Material());
        Aabb bounds = _mesh.GetAabb();
        _meshBottom = bounds.Position.Y;
        _meshTop = bounds.End.Y;
        float x = Mathf.Max(Mathf.Abs(bounds.Position.X), Mathf.Abs(bounds.End.X));
        float z = Mathf.Max(Mathf.Abs(bounds.Position.Z), Mathf.Abs(bounds.End.Z));
        _meshReach = Mathf.Sqrt(x * x + z * z); // any yaw stays within this of the feet

        _multimesh = RenderingServer.MultimeshCreate();
        Allocate(_store.Capacity);
        RenderingServer.MultimeshSetMesh(_multimesh, _mesh.GetRid());
        _instance = RenderingServer.InstanceCreate2(_multimesh, GetWorld3D().Scenario);
        RenderingServer.InstanceSetVisible(_instance, IsVisibleInTree());
    }

    /// <summary>
    /// Sizes the MultiMesh and its buffer to <paramref name="capacity"/> instances
    /// (the store's): <c>MultimeshSetBuffer</c> takes exactly that many.
    /// </summary>
    private void Allocate(int capacity)
    {
        _buffer = new float[capacity * InstanceFloats];
        for (int i = 0; i < capacity; i++)
            InitInstance(_buffer, i * InstanceFloats);
        RenderingServer.MultimeshAllocateData(_multimesh, capacity, RenderingServer.MultimeshTransformFormat.Transform3D,
            colorFormat: false, customDataFormat: true);
        RenderingServer.MultimeshSetVisibleInstances(_multimesh, 0);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged && _instance.IsValid)
            RenderingServer.InstanceSetVisible(_instance, IsVisibleInTree());
    }

    public override void _Process(double delta)
    {
        if (_store == null)
            return;
        using var _ = FrameProfiler.Measure("Mobs");
        Vector3 target = Target.GlobalPosition;
        var centre = new Vector2(target.X, target.Z);

        // The player's _Ready places it after ours, so the first fill waits for the first frame.
        Vector2 world = WorldOrigin.ToWorld(target);
        if (_refill || world.DistanceSquaredTo(_lastTargetWorld) > TeleportDistance * TeleportDistance)
        {
            MobStore refilled = MobSpawning.Refill(_store, _spawn, centre, Seed);
            if (refilled != _store)
            {
                _store = refilled;
                Allocate(refilled.Capacity);
            }
            PlaceOnGround(refilled, 0, centre);
            _refill = false;
        }
        _lastTargetWorld = world;
        MobStore store = _store;

        // Scaled: time stop (T, the bench) freezes the mobs. Capped like the player's step.
        float dt = Mathf.Min((float)delta, 0.1f);
        if (dt > 0f)
            Step(store, centre, dt);

        int added = MobSpawning.Respawn(store, _spawn, centre);
        if (added > 0)
            PlaceOnGround(store, store.Count - added, centre);
        Draw(store);
    }

    /// <summary>Moves every mob by its wanted step as far as the world lets it, per *Near/far movement*.</summary>
    private void Step(MobStore store, Vector2 centre, float dt)
    {
        MobBrain.Decide(store, _kinds, dt);
        float nearSquared = NearRadius * NearRadius;
        int interval = Math.Max(1, FarUpdateInterval);
        int phase = (int)(_frame++ % (ulong)interval);
        Vector2[] position = store.Position, desired = store.Desired;
        float[] groundHeight = store.GroundHeight;
        MobKind[] kind = store.Kind;
        for (int i = 0; i < store.Count; i++)
        {
            // A mob that stands still or moves its whole wanted step can't be
            // blocked, so MobBrain.Resolve would only store the position: done
            // here directly, it saves a third of the step at thousands of mobs.
            Vector2 from = position[i], step = desired[i];
            if (from.DistanceSquaredTo(centre) < nearSquared)
            {
                // Standing still, it keeps the ground under its feet.
                if (step == Vector2.Zero)
                    continue;
                var feet = new Vector3(from.X, groundHeight[i], from.Y);
                MobKindSettings settings = _kinds[(int)kind[i]];
                Vector3 moved = _obstacles.Slide(feet, feet + new Vector3(step.X, 0f, step.Y), settings.Radius, StepHeight);
                // Asked from a step above the feet, so a low boulder is ground to stand on.
                if (_ground.TryGetHeight(moved + Vector3.Up * StepHeight, out float height))
                    groundHeight[i] = height;
                MobBrain.Resolve(store, i, new Vector2(moved.X, moved.Z), settings.Brain);
            }
            else
            {
                // Free of boulders; the height (a few cm off between lookups) in staggered groups.
                Vector2 actual = from + step;
                if ((phase + i) % interval == 0 && _terrain.TryGetHeight(new Vector3(actual.X, groundHeight[i], actual.Y), out float height))
                    groundHeight[i] = height;
                position[i] = actual;
            }
        }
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

    /// <summary>Writes every mob's transform into the MultiMesh, with a custom AABB around them all.</summary>
    private void Draw(MobStore store)
    {
        int count = store.Count;
        Vector2[] position = store.Position;
        float[] groundHeight = store.GroundHeight, heading = store.Heading, buffer = _buffer;
        float minX = float.PositiveInfinity, minY = float.PositiveInfinity, minZ = float.PositiveInfinity;
        float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity, maxZ = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            float x = position[i].X, y = groundHeight[i], z = position[i].Y;
            // Custom data x: the animation phase, for vertex animation textures later (0 for now).
            PackInstance(buffer, i * InstanceFloats, x, y, z, heading[i], 0f);
            minX = MathF.Min(minX, x); maxX = MathF.Max(maxX, x);
            minY = MathF.Min(minY, y); maxY = MathF.Max(maxY, y);
            minZ = MathF.Min(minZ, z); maxZ = MathF.Max(maxZ, z);
        }
        var aabb = count == 0
            ? new Aabb(Target.GlobalPosition, Vector3.Zero)
            : new Aabb(new Vector3(minX - _meshReach, minY + _meshBottom, minZ - _meshReach),
                new Vector3(maxX - minX + 2f * _meshReach, maxY - minY + _meshTop - _meshBottom, maxZ - minZ + 2f * _meshReach));
        RenderingServer.MultimeshSetCustomAabb(_multimesh, aabb);
        if (buffer.Length > 0)
            RenderingServer.MultimeshSetBuffer(_multimesh, buffer);
        RenderingServer.MultimeshSetVisibleInstances(_multimesh, count);
    }

    /// <summary>
    /// The entries of an instance that are the same for every mob: the basis
    /// row entries a yaw leaves alone, and the unused custom data. Written once
    /// per slot, so <see cref="PackInstance"/> only writes what changes.
    /// </summary>
    public static void InitInstance(float[] buffer, int offset)
    {
        buffer[offset + 1] = 0f; buffer[offset + 4] = 0f; buffer[offset + 5] = 1f; buffer[offset + 6] = 0f; buffer[offset + 9] = 0f;
        buffer[offset + 13] = 0f; buffer[offset + 14] = 0f; buffer[offset + 15] = 0f;
    }

    /// <summary>
    /// One instance in Godot's MultiMesh buffer layout (Transform3D with custom
    /// data: the basis rows, each followed by that origin component, then the
    /// custom data), after <see cref="InitInstance"/>. The yaw is
    /// <c>new Basis(Vector3.Up, heading)</c>, which turns the mesh's front (+Z)
    /// to <see cref="MobBrain.Forward"/>.
    /// </summary>
    public static void PackInstance(float[] buffer, int offset, float x, float y, float z, float heading, float phase)
    {
        (float sin, float cos) = MathF.SinCos(heading);
        buffer[offset] = cos; buffer[offset + 2] = sin; buffer[offset + 3] = x;
        buffer[offset + 7] = y;
        buffer[offset + 8] = -sin; buffer[offset + 10] = cos; buffer[offset + 11] = z;
        buffer[offset + 12] = phase;
    }
}
