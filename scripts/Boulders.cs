using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Boulders scattered over the meadow (<see cref="BoulderLayout"/>, shapes from
/// <see cref="BoulderMesh"/>) within <see cref="Range"/> of the target. The set
/// is rebuilt when the target enters another layout cell and after a
/// floating-origin shift; the layout is in world space, so the boulders never
/// move. Each sits on the lowest ground under it, sunk by <see cref="Sink"/> of
/// its height, so slopes leave no gap. They cast shadows and occlude the grass.
/// <c>-- --no-boulders</c> leaves them out.
///
/// The node is also the player's ground: <see cref="Ground"/> (the terrain)
/// with the boulders on it. Their tops (<see cref="BoulderCollision"/>) are
/// ground to stand on, and a boulder rising more than a step above the feet
/// is a wall to slide along (<see cref="IObstacles"/>).
///
/// Each boulder is its own rendering-server instance, not one MultiMesh per
/// shape: Godot culls and picks the LOD per instance, and a MultiMesh spanning
/// the whole range drew every boulder at full detail, behind the camera and in
/// every shadow cascade (0.38 ms against 0.007 ms this way, RX 6800). Small
/// boulders also stop drawing sooner (<see cref="ViewDistancePerMetre"/>).
/// </summary>
public partial class Boulders : Node3D, IGround, IObstacles
{
    [Export] public Node3D Target { get; set; } = null!;
    /// <summary>The ground the boulders lie on (an <see cref="IGround"/>, the terrain).</summary>
    [Export] public Node Ground { get; set; } = null!;
    [Export(PropertyHint.Range, "20,900,1")] public float Range { get; set; } = 300f;
    // Changing the layout (tuning panel, Rocks tab) lays the boulders out again next frame.
    [Export(PropertyHint.Range, "0,500,0.1")] public float PerHectare { get => _perHectare; set => SetLayout(ref _perHectare, value); }
    /// <summary>Half the boulders are smaller (m across); sizes are log-normal (<see cref="BoulderLayout"/>).</summary>
    [Export(PropertyHint.Range, "0.05,10,0.01")] public float MedianSize { get => _medianSize; set => SetLayout(ref _medianSize, value); }
    /// <summary>All but <see cref="PercentAboveMax"/> % of the boulders are smaller (m across); sets the spread (<see cref="BoulderLayout"/>).</summary>
    [Export(PropertyHint.Range, "0.05,20,0.01")] public float MaxSize { get => _maxSize; set => SetLayout(ref _maxSize, value); }
    [Export(PropertyHint.Range, "0.01,49,0.01")] public float PercentAboveMax { get => _percentAboveMax; set => SetLayout(ref _percentAboveMax, value); }
    /// <summary>No boulder is smaller (m across): sizes below are drawn again.</summary>
    [Export(PropertyHint.Range, "0.05,10,0.01")] public float MinSize { get => _minSize; set => SetLayout(ref _minSize, value); }
    /// <summary>Share of each boulder's height below the lowest ground under it.</summary>
    [Export(PropertyHint.Range, "0,0.8,0.01")] public float Sink { get; set; } = 0.15f;
    /// <summary>A boulder draws out to this many metres per metre of its size (at most <see cref="Range"/>).</summary>
    [Export(PropertyHint.Range, "10,1000,1")] public float ViewDistancePerMetre { get; set; } = 160f;
    [Export] public int Seed { get; set; } = 9137;

    /// <summary>Boulders within <see cref="Range"/> after the last rebuild.</summary>
    public int Count { get; private set; }

    /// <summary>The boulders as placed by the last rebuild (scene space).</summary>
    public IReadOnlyList<BoulderCollision.Placed> Placed => _placed;

    /// <summary>The highest boulder surface at scene XZ (<see cref="BoulderCollision.Top"/>); −∞ where there is none.</summary>
    public float TopAt(float x, float z) => _collision?.Top(x, z) ?? float.NegativeInfinity;

    private float _perHectare = 0f, _medianSize = 0.8f, _maxSize = 2f, _percentAboveMax = 1f, _minSize = 0.3f;
    private BoulderLayout _layout = new();
    private BoulderMesh.Shape[] _shapes = [];
    private readonly List<Rid> _instances = new();
    private BoulderCollision? _collision;
    private readonly List<BoulderCollision.Placed> _placed = new();
    private IGround _base = null!;
    private readonly List<BoulderLayout.Boulder> _found = new();
    private Vector2I _cell;
    private bool _built;
    private int _pitchSurfaceVersion = -1;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        foreach (Rid instance in _instances)
            RenderingServer.FreeRid(instance);
        _instances.Clear();
        _built = false;
    }

    private void OnOriginShifted(Vector3 shift) => _built = false;

    private void SetLayout(ref float field, float value)
    {
        if (field == value)
            return;
        field = value;
        _layout = NewLayout();
        _built = false;
    }

    private BoulderLayout NewLayout() => new()
    {
        PerHectare = Mathf.Max(0f, PerHectare),
        MedianSize = MedianSize,
        MaxSize = MaxSize,
        ShareAboveMax = PercentAboveMax / 100f,
        MinSize = MinSize,
        Seed = Seed,
    };

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (Ground is not IGround ground)
        {
            NodeRefs.Fail(this, $"Ground ({Ground.Name}) does not implement IGround");
            return;
        }
        _base = ground;
        if (CommandLine.Has("--no-boulders"))
            return;
        _layout = NewLayout();
        _shapes = new BoulderMesh.Shape[_layout.Variants];
        StandardMaterial3D material = BoulderMesh.Material();
        for (int i = 0; i < _shapes.Length; i++)
        {
            _shapes[i] = BoulderMesh.Create(Seed + i);
            _shapes[i].Mesh.SurfaceSetMaterial(0, material);
        }
        _collision = new BoulderCollision(System.Array.ConvertAll(_shapes, s => s.Top));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationVisibilityChanged)
            foreach (Rid instance in _instances)
                RenderingServer.InstanceSetVisible(instance, IsVisibleInTree());
    }

    public override void _Process(double delta)
    {
        if (_shapes.Length == 0)
            return;
        if (_pitchSurfaceVersion != PitchSurface.Version) { _pitchSurfaceVersion = PitchSurface.Version; _built = false; }
        Vector2 world = WorldOrigin.ToWorld(Target.GlobalPosition);
        var cell = new Vector2I(Mathf.FloorToInt(world.X / _layout.CellSize), Mathf.FloorToInt(world.Y / _layout.CellSize));
        if (_built && cell == _cell)
            return;
        using var _ = FrameProfiler.Measure("Boulders rebuild");
        _cell = cell;
        _built = true;
        Rebuild(world);
    }

    private void Rebuild(Vector2 centre)
    {
        _found.Clear();
        _layout.Around(centre.X, centre.Y, Range, _found);
        Rid scenario = GetWorld3D().Scenario;
        bool visible = IsVisibleInTree();
        _collision!.Clear();
        _placed.Clear();
        Count = 0;
        foreach (BoulderLayout.Boulder b in _found)
        {
            if (PitchSurface.Current?.Field.Contains(new Vector2(b.X, b.Z), -3f) == true) continue;
            if (new Vector2(b.X - centre.X, b.Z - centre.Y).LengthSquared() > Range * Range)
                continue;
            if (Count == _instances.Count)
            {
                Rid created = RenderingServer.InstanceCreate();
                RenderingServer.InstanceSetScenario(created, scenario);
                _instances.Add(created);
            }
            Rid instance = _instances[Count++];
            float height = b.Size * _shapes[b.Variant].Height;
            float ground = LowestGround(b.X, b.Z, b.Size * 0.45f);
            Vector3 origin = WorldOrigin.ToScene(b.X, ground - Sink * height, b.Z);
            var placed = new BoulderCollision.Placed(origin, b.Size, b.Yaw, b.Variant);
            _collision.Add(placed);
            _placed.Add(placed);
            RenderingServer.InstanceSetBase(instance, _shapes[b.Variant].Mesh.GetRid());
            RenderingServer.InstanceSetTransform(instance, new Transform3D(new Basis(Vector3.Up, b.Yaw).Scaled(Vector3.One * b.Size), origin));
            RenderingServer.InstanceGeometrySetVisibilityRange(instance, 0f, Mathf.Min(Range, b.Size * ViewDistancePerMetre), 0f, 0f,
                RenderingServer.VisibilityRangeFadeMode.Disabled);
            RenderingServer.InstanceSetVisible(instance, visible);
        }
        // Spare instances stay for the next rebuild, hidden.
        for (int i = Count; i < _instances.Count; i++)
            RenderingServer.InstanceSetVisible(_instances[i], false);
    }

    /// <summary>The ground's height, or a boulder's top where one lies at or below <paramref name="position"/>.</summary>
    public bool TryGetHeight(Vector3 position, out float height)
    {
        bool found = _base.TryGetHeight(position, out height);
        float top = _collision?.Top(position.X, position.Z) ?? float.NegativeInfinity;
        if (top <= position.Y && (!found || top > height))
        {
            height = top;
            found = true;
        }
        return found;
    }

    public Vector3 Slide(Vector3 from, Vector3 to, float radius, float stepHeight) =>
        _collision?.Slide(from, to, radius, stepHeight) ?? to;

    // The centre and six points on a circle of the given radius.
    private static float LowestGround(float x, float z, float radius)
    {
        float lowest = PitchSurface.Height(x, z);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6f;
            lowest = Mathf.Min(lowest, PitchSurface.Height(x + radius * Mathf.Cos(a), z + radius * Mathf.Sin(a)));
        }
        return lowest;
    }
}
