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

    /// <summary>How many mobs there are; a change fills the disc anew next frame.</summary>
    [Export(PropertyHint.Range, "0,20000,1")] public int Count { get => _spawn.Count; set => Respawning(_spawn.Count, value, v => _spawn.Count = v); }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnNearRadius { get => _spawn.SpawnNearRadius; set => _spawn.SpawnNearRadius = value; }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnMinRadius { get => _spawn.SpawnMinRadius; set => _spawn.SpawnMinRadius = value; }
    [Export(PropertyHint.Range, "0,500,0.1")] public float SpawnMaxRadius { get => _spawn.SpawnMaxRadius; set => _spawn.SpawnMaxRadius = value; }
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
    private int _bodyCount;
    /// <summary>Each kind's settings (brain, collision radius, height), indexed by <see cref="MobKind"/>.</summary>
    private readonly MobKindSettings[] _kinds = MobKindSettings.Defaults();
    private MobStore? _store;
    private IGround _ground = null!;
    private IGround _terrain = null!;
    /// <summary>Per kind (indexed by <see cref="MobKind"/>): its mesh, MultiMesh, instance and buffer.</summary>
    private readonly KindDraw[] _draws = new KindDraw[MobKinds.Count];
    private int _seed = 4211;
    private Vector2 _lastTargetWorld;
    /// <summary>The player's recent moves, which the copying skeletons play late, on the mobs' clock (<see cref="_clock"/>).</summary>
    private readonly PlayerEcho _echo = new();
    /// <summary>Seconds the mobs have lived through: the scaled steps, so time stop freezes it too.</summary>
    private double _clock;
    /// <summary>The player's feet height (scene Y) when it last stood on the ground: a jump's lift counts from there.</summary>
    private float _takeoffY;
    /// <summary>Mobs within this distance (m) of the player animate their rig; farther ones stand at rest (CPU, at thousands of mobs).</summary>
    public const float RigRadius = 60f;
    /// <summary>The highest lift (m) the echo copies: a fall from a cliff or a fly isn't a jump.</summary>
    public const float MaxEchoLift = 4f;
    /// <summary>This frame's events (<see cref="Happened"/>), kept so they don't allocate.</summary>
    private readonly System.Collections.Generic.List<MobEvent> _events = new();
    /// <summary>Fill the disc anew next frame: at the start, and after a count or seed change.</summary>
    private bool _refill = true;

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
        _takeoffY -= shift.Y;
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
        StandardMaterial3D material = MobMesh.Material(); // one for all kinds
        Rid scenario = GetWorld3D().Scenario;
        for (int k = 0; k < MobKinds.Count; k++)
            _draws[k] = new KindDraw((MobKind)k, _kinds[k], material, scenario, IsVisibleInTree());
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
        bool teleported = world.DistanceSquaredTo(_lastTargetWorld) > TeleportDistance * TeleportDistance;
        if (_refill || teleported)
        {
            MobStore refilled = MobSpawning.Refill(_store, _spawn, centre, Seed);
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
            RecordEcho(target, teleported ? Vector2.Zero : (world - _lastTargetWorld) / dt);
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

        int added = MobSpawning.Respawn(store, _spawn, centre);
        if (added > 0)
            PlaceOnGround(store, store.Count - added, centre);
        KeepBodies(store, centre);
        Draw(store, centre, dt);
        foreach (MobEvent happened in _events)
            Happened?.Invoke(happened);
    }

    /// <summary>
    /// Keeps the bodies of the mobs within <see cref="NearRadius"/> that have one
    /// (<see cref="MobBody.Has"/>: their kind collides and they aren't squashed), as
    /// <see cref="MobMotion"/> collides them (<see cref="MobBody.Of"/>).
    /// </summary>
    private void KeepBodies(MobStore store, Vector2 centre)
    {
        float nearSquared = NearRadius * NearRadius;
        _bodyCount = 0;
        for (int i = 0; i < store.Count; i++)
        {
            MobKindSettings kind = _kinds[(int)store.Kind[i]];
            if (!MobBody.Has(store, i, kind) || store.Position[i].DistanceSquaredTo(centre) >= nearSquared)
                continue;
            if (_bodyCount == _bodies.Length)
                Array.Resize(ref _bodies, Math.Max(16, 2 * _bodies.Length));
            _bodies[_bodyCount++] = MobBody.Of(store, i, kind, store.Position[i]);
        }
    }

    /// <summary>
    /// The player's side of the collisions (<see cref="IBodies"/>): it slides round the near
    /// mobs that collide, as they stood at the end of the last frame (<see cref="MobCollision.SlideAround"/>).
    /// No mobs (<c>--no-mobs</c>), no bodies.
    /// </summary>
    public Vector3 Slide(Vector3 from, Vector3 to, float radius, float height) =>
        MobCollision.SlideAround(_bodies.AsSpan(0, _bodyCount), from, to, radius, height);

    /// <summary>
    /// Adds this frame's player to the echo: its horizontal <paramref name="velocity"/> (world
    /// XZ, m/s, from its feet <paramref name="feet"/> moving), its lift above the ground it jumped
    /// from (0 on the ground and flying, at most <see cref="MaxEchoLift"/>) and its crouch.
    /// </summary>
    private void RecordEcho(Vector3 feet, Vector2 velocity)
    {
        bool airborne = !Target.Grounded && !Target.Flying;
        if (!airborne)
            _takeoffY = feet.Y;
        float lift = airborne ? Math.Clamp(feet.Y - _takeoffY, 0f, MaxEchoLift) : 0f;
        _echo.Record(_clock, new EchoSample(velocity, lift, airborne, Target.Crouching));
    }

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
            Crouching = Target.Crouching,
            Jumped = Target.JumpedThisFrame,
            Speed = Target.Speed,
            Heading = Target.Heading,
            PlayerRadius = Target.BodyRadius,
            PlayerFeet = Target.GlobalPosition.Y,
            PlayerHeight = Target.CurrentEyeHeight,
            PlayerFall = Target.Fall,
            Echo = _echo,
            Time = _clock,
            Attack = Target.AttackedThisFrame ? Target.AttackSphere : default,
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
            KindDraw draw = _draws[k];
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
            PackInstance(draw.Buffer, slots[k]++ * InstanceFloats, x, y, z, heading[i], pose, broken ? 1f : 0f);
            Vector3 lo, hi;
            if (broken)
            {
                // The pieces land up to ShatterReach beyond the mesh's own reach.
                float r = draw.Sphere + MobRig.ShatterReach(_kinds[k]);
                lo = new Vector3(x - r, y + draw.Bottom, z - r);
                hi = new Vector3(x + r, y + r, z + r);
            }
            else if (pose.IsZero)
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
    /// One kind's drawing: its mesh (with the shared material, or a rigged kind's
    /// own, <see cref="MobMesh.RigMaterial"/>), a MultiMesh and its
    /// RenderingServer instance, the buffer its mobs are packed into and, rigged,
    /// the bone texture (<see cref="MobRig"/>, a row per <see cref="BoneRowMobs"/> mobs).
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

        /// <summary>Mobs per row of the bone texture: the shader's <c>bone_row_mobs</c>.</summary>
        public const int BoneRowMobs = 64;
        /// <summary>A rigged kind's bone pivots (<see cref="RigModel"/>); null for the others.</summary>
        public Vector3[]? Pivots { get; }
        /// <summary>The rest pose's packed bones (<see cref="MobRig.Floats"/>), for the mobs that don't animate.</summary>
        public float[] RestBones { get; } = [];
        /// <summary>Packed bones per mob slot, <see cref="MobRig.Floats"/> each (a view of the texture's bytes).</summary>
        public Span<float> Bones => MemoryMarshal.Cast<byte, float>(_boneBytes.AsSpan());
        private byte[] _boneBytes = [];
        private Image? _boneImage;
        private ImageTexture? _boneTexture;
        private readonly ShaderMaterial? _rigMaterial;

        public KindDraw(MobKind kind, MobKindSettings settings, Material material, Rid scenario, bool visible)
        {
            if (MobMesh.IsRigged(kind))
            {
                RigModel model = MobMesh.LoadRig(kind);
                _mesh = model.Mesh;
                Pivots = model.Pivots;
                _rigMaterial = MobMesh.RigMaterial();
                _rigMaterial.SetShaderParameter("bone_row_mobs", BoneRowMobs);
                material = _rigMaterial;
                Span<Transform3D> rest = stackalloc Transform3D[MobRig.BoneCount];
                MobRig.Pose(default, 0f, settings, Pivots, rest);
                RestBones = new float[MobRig.Floats];
                MobRig.Pack(rest, RestBones, 0);
            }
            else
                _mesh = MobMesh.CreateMesh(kind);
            _mesh.SurfaceSetMaterial(0, material);
            Aabb bounds = _mesh.GetAabb();
            // A rig moves points farther from the feet than the rest pose has them.
            float grow = Pivots != null ? MobRig.ReachFactor : 1f;
            Bottom = bounds.Position.Y * grow;
            Top = bounds.End.Y * grow;
            float x = Mathf.Max(Mathf.Abs(bounds.Position.X), Mathf.Abs(bounds.End.X));
            float y = Mathf.Max(Mathf.Abs(bounds.Position.Y), Mathf.Abs(bounds.End.Y));
            float z = Mathf.Max(Mathf.Abs(bounds.Position.Z), Mathf.Abs(bounds.End.Z));
            Reach = Mathf.Sqrt(x * x + z * z) * grow; // any yaw stays within this of the feet
            Sphere = Mathf.Sqrt(x * x + y * y + z * z) * grow; // any rotation about the feet does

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
            if (_rigMaterial != null)
            {
                // Whole rows, at least one, so the texture is never empty.
                int rows = Math.Max(1, (capacity + BoneRowMobs - 1) / BoneRowMobs);
                _boneBytes = new byte[rows * BoneRowMobs * MobRig.Floats * sizeof(float)];
                _boneImage = Image.CreateFromData(BoneTextureWidth, rows, false, Image.Format.Rgbaf, _boneBytes);
                _boneTexture = ImageTexture.CreateFromImage(_boneImage);
                _rigMaterial.SetShaderParameter("bones", _boneTexture);
            }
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
                if (_boneImage != null)
                {
                    _boneImage.SetData(BoneTextureWidth, _boneImage.GetHeight(), false, Image.Format.Rgbaf, _boneBytes);
                    _boneTexture!.Update(_boneImage);
                }
            }
            RenderingServer.MultimeshSetVisibleInstances(_multimesh, count);
        }

        // Texels per row: four floats each.
        private const int BoneTextureWidth = BoneRowMobs * MobRig.Floats / 4;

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
    /// <paramref name="custom"/> goes to the custom data's x (the rig shader: 1 broken apart).
    /// </summary>
    public static void PackInstance(float[] buffer, int offset, float x, float y, float z, float heading, in MobPose pose, float custom)
    {
        if (pose.IsZero)
        {
            (float sin, float cos) = MathF.SinCos(heading);
            buffer[offset] = cos; buffer[offset + 1] = 0f; buffer[offset + 2] = sin; buffer[offset + 3] = x;
            buffer[offset + 4] = 0f; buffer[offset + 5] = 1f; buffer[offset + 6] = 0f; buffer[offset + 7] = y;
            buffer[offset + 8] = -sin; buffer[offset + 9] = 0f; buffer[offset + 10] = cos; buffer[offset + 11] = z;
            buffer[offset + 12] = custom;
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
        buffer[offset + 12] = custom;
    }
}
