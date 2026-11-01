using System;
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
/// every mob its action and wanted step from them.</item>
/// <item>Ground work (*Near/far movement*): within <see cref="NearRadius"/> a
/// mob slides along the boulders (<see cref="IObstacles"/>) and stands on
/// <see cref="Ground"/> (the boulders' node, so it can climb low ones). Farther
/// away it moves freely and looks up the <see cref="Terrain"/> height only,
/// every <see cref="FarUpdateInterval"/> frames in staggered groups.
/// <see cref="MobBrain.Resolve"/> takes where each one ended up.</item>
/// <item><see cref="MobSpawning.Respawn"/> replaces the mobs that left the
/// radius, then each kind's MultiMesh buffer is written in one call, its mobs
/// packed contiguously in the pose <see cref="MobPose.Of"/> gives them, with a
/// custom AABB around them as they stand, so culling never drops a visible one.</item>
/// </list>
/// Positions are scene space and move with <see cref="WorldOrigin.Shifted"/>,
/// so the mobs keep their place in the world when the origin moves.
/// </summary>
public partial class Mobs : Node3D
{
    /// <summary>The player the mobs wander around and sense (<see cref="MobSenses"/>).</summary>
    [Export] public PlayerController Target { get; set; } = null!;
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
    /// <summary>Per kind (indexed by <see cref="MobKind"/>): its mesh, MultiMesh, instance and buffer.</summary>
    private readonly KindDraw[] _draws = new KindDraw[MobKinds.Count];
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
        foreach (KindDraw? draw in _draws)
            draw?.Free();
        Array.Clear(_draws);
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
        StandardMaterial3D material = MobMesh.Material(); // one for all kinds
        Rid scenario = GetWorld3D().Scenario;
        for (int k = 0; k < MobKinds.Count; k++)
            _draws[k] = new KindDraw((MobKind)k, material, scenario, IsVisibleInTree());
    }

    /// <summary>
    /// Empties every kind's MultiMesh after a refill (a new store, possibly
    /// smaller): the next <see cref="Draw"/> sizes each to its kind's count.
    /// </summary>
    private void Allocate()
    {
        foreach (KindDraw draw in _draws)
            draw.Allocate(0);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationVisibilityChanged)
            return;
        foreach (KindDraw? draw in _draws)
            draw?.SetVisible(IsVisibleInTree());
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
                Allocate();
            }
            PlaceOnGround(refilled, 0, centre);
            _refill = false;
        }
        _lastTargetWorld = world;
        MobStore store = _store;

        // Scaled: time stop (T, the bench) freezes the mobs. Capped like the player's step.
        float dt = Mathf.Min((float)delta, 0.1f);
        if (dt > 0f)
            Step(store, centre, Sense(centre), dt);

        int added = MobSpawning.Respawn(store, _spawn, centre);
        if (added > 0)
            PlaceOnGround(store, store.Count - added, centre);
        Draw(store);
    }

    /// <summary>
    /// What the mobs know of the player this frame: its feet (<paramref name="player"/>,
    /// scene XZ), crouch, jump, speed, heading and body radius (the player processes before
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
            Crouching = Target.Crouching,
            Jumped = Target.JumpedThisFrame,
            Speed = Target.Speed,
            Heading = Target.Heading,
            PlayerRadius = Target.BodyRadius,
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

    /// <summary>Moves every mob by its wanted step as far as the world lets it, per *Near/far movement*.</summary>
    private void Step(MobStore store, Vector2 centre, in MobSenses senses, float dt)
    {
        MobBrain.Decide(store, _kinds, senses, dt);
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
                MobBrain.Resolve(store, i, new Vector2(moved.X, moved.Z), settings);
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

    /// <summary>
    /// Writes every mob's transform into its kind's MultiMesh, the kind's mobs
    /// in a row, and gives each kind a custom AABB around its mobs.
    /// </summary>
    private void Draw(MobStore store)
    {
        int count = store.Count;
        Vector2[] position = store.Position;
        float[] groundHeight = store.GroundHeight, heading = store.Heading;
        MobKind[] kind = store.Kind;
        Span<int> slots = stackalloc int[MobKinds.Count];
        for (int i = 0; i < count; i++)
            slots[(int)kind[i]]++;
        Span<Vector3> low = stackalloc Vector3[MobKinds.Count], high = stackalloc Vector3[MobKinds.Count];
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
            KindDraw draw = _draws[k];
            float x = position[i].X, y = groundHeight[i], z = position[i].Y;
            MobPose pose = MobPose.Of(store, i, _kinds[k]);
            // Custom data x: the animation phase, for vertex animation textures later (0 for now).
            PackInstance(draw.Buffer, slots[k]++ * InstanceFloats, x, y, z, heading[i], pose, 0f);
            Vector3 lo, hi;
            if (pose.IsZero)
            {
                lo = new Vector3(x - draw.Reach, y + draw.Bottom, z - draw.Reach);
                hi = new Vector3(x + draw.Reach, y + draw.Top, z + draw.Reach);
            }
            else
            {
                // Tilted, any point stays within the mesh's sphere about the feet, scaled by the squash.
                (float up, float across) = pose.Scale();
                float r = draw.Sphere * MathF.Max(up, across);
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
    /// One kind's drawing: its mesh (with the shared material), a MultiMesh and
    /// its RenderingServer instance, and the buffer its mobs are packed into.
    /// The buffer grows with the kind's count (with headroom, so the mix
    /// drifting doesn't reallocate every frame) and is uploaded whole, so it
    /// stays near the count rather than the store's capacity.
    /// </summary>
    private sealed class KindDraw
    {
        private readonly ArrayMesh _mesh;
        private readonly Rid _multimesh, _instance;
        /// <summary>Packed instances, <see cref="InstanceFloats"/> each; its length is the allocated count.</summary>
        public float[] Buffer { get; private set; } = [];
        /// <summary>The mesh's reach about the feet at any yaw (XZ), its lowest and highest point, and its sphere.</summary>
        public float Reach { get; }
        public float Bottom { get; }
        public float Top { get; }
        public float Sphere { get; }

        public KindDraw(MobKind kind, Material material, Rid scenario, bool visible)
        {
            _mesh = MobMesh.CreateMesh(kind);
            _mesh.SurfaceSetMaterial(0, material);
            Aabb bounds = _mesh.GetAabb();
            Bottom = bounds.Position.Y;
            Top = bounds.End.Y;
            float x = Mathf.Max(Mathf.Abs(bounds.Position.X), Mathf.Abs(bounds.End.X));
            float y = Mathf.Max(Mathf.Abs(bounds.Position.Y), Mathf.Abs(bounds.End.Y));
            float z = Mathf.Max(Mathf.Abs(bounds.Position.Z), Mathf.Abs(bounds.End.Z));
            Reach = Mathf.Sqrt(x * x + z * z); // any yaw stays within this of the feet
            Sphere = Mathf.Sqrt(x * x + y * y + z * z); // any rotation about the feet does

            _multimesh = RenderingServer.MultimeshCreate();
            Allocate(0);
            RenderingServer.MultimeshSetMesh(_multimesh, _mesh.GetRid());
            _instance = RenderingServer.InstanceCreate2(_multimesh, scenario);
            RenderingServer.InstanceSetVisible(_instance, visible);
        }

        /// <summary>
        /// Sizes the MultiMesh and its buffer to <paramref name="capacity"/>
        /// instances: <c>MultimeshSetBuffer</c> takes exactly that many. A new
        /// buffer is all zero, which <see cref="InitInstance"/> would write.
        /// </summary>
        public void Allocate(int capacity)
        {
            Buffer = new float[capacity * InstanceFloats];
            RenderingServer.MultimeshAllocateData(_multimesh, capacity, RenderingServer.MultimeshTransformFormat.Transform3D,
                colorFormat: false, customDataFormat: true);
            RenderingServer.MultimeshSetVisibleInstances(_multimesh, 0);
        }

        /// <summary>Grows the buffer to hold <paramref name="count"/> mobs, with a quarter (at least 16) to spare.</summary>
        public void EnsureCapacity(int count)
        {
            if (count > Buffer.Length / InstanceFloats)
                Allocate(count + Math.Max(16, count / 4));
        }

        /// <summary>Shows the first <paramref name="count"/> packed mobs within <paramref name="aabb"/>; none draws nothing.</summary>
        public void Upload(int count, Aabb aabb)
        {
            if (count > 0)
            {
                RenderingServer.MultimeshSetCustomAabb(_multimesh, aabb);
                RenderingServer.MultimeshSetBuffer(_multimesh, Buffer);
            }
            RenderingServer.MultimeshSetVisibleInstances(_multimesh, count);
        }

        public void SetVisible(bool visible) => RenderingServer.InstanceSetVisible(_instance, visible);

        public void Free()
        {
            RenderingServer.FreeRid(_instance);
            RenderingServer.FreeRid(_multimesh);
        }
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
    /// </summary>
    public static void PackInstance(float[] buffer, int offset, float x, float y, float z, float heading, in MobPose pose, float phase)
    {
        if (pose.IsZero)
        {
            (float sin, float cos) = MathF.SinCos(heading);
            buffer[offset] = cos; buffer[offset + 1] = 0f; buffer[offset + 2] = sin; buffer[offset + 3] = x;
            buffer[offset + 4] = 0f; buffer[offset + 5] = 1f; buffer[offset + 6] = 0f; buffer[offset + 7] = y;
            buffer[offset + 8] = -sin; buffer[offset + 9] = 0f; buffer[offset + 10] = cos; buffer[offset + 11] = z;
            buffer[offset + 12] = phase;
            return;
        }
        (float sy, float cy) = MathF.SinCos(heading + pose.Yaw);
        (float sp, float cp) = MathF.SinCos(pose.Pitch);
        (float sr, float cr) = MathF.SinCos(pose.Roll);
        (float up, float across) = pose.Scale();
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
        buffer[offset + 12] = phase;
    }
}
