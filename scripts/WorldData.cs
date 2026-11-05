using System;
using System.Buffers.Binary;
using System.Threading.Tasks;
using Godot;

namespace Meadow;

/// <summary>
/// Bakes what the plants need from the world functions into two textures
/// around the target, read by shaders/world_data.gdshaderinc: the terrain
/// height at every node of the <see cref="Terrain"/> grid, and per metre the
/// slope, meadow dryness and tip colour clumps. A plant vertex then fetches
/// instead of hashing 32 lattice points, and roots follow the terrain mesh
/// exactly (see <see cref="TerrainHeight"/>).
///
/// The first bake runs in <c>_Ready</c>; later ones run on a worker thread
/// once the target is <see cref="RebakeDistance"/> from the centre, and swap
/// in when done. The baked square reaches past the farthest grass even then,
/// and shaders fall back to the analytic functions outside it.
/// </summary>
public partial class WorldData : Node
{
    [Export] public Node3D Target { get; set; } = null!;
    /// <summary>Its grid sets the height nodes; plants sit on its triangles.</summary>
    [Export] public Terrain Terrain { get; set; } = null!;
    /// <summary>Height nodes per side (the field texture has a texel per metre over the same square).</summary>
    [Export(PropertyHint.Range, "2,1024")] public int Nodes { get; set; } = 201;
    [Export(PropertyHint.Range, "1,200,or_greater")] public float RebakeDistance { get; set; } = 32f;

    public const string HeightsGlobal = "world_data_heights";
    public const string FieldGlobal = "world_data_field";
    public const string OriginGlobal = "world_data_origin";
    public const string StepGlobal = "world_data_step";
    public const string NodesGlobal = "world_data_nodes";

    /// <summary>One bake: <see cref="Nodes"/>² heights from world <see cref="Origin"/> in
    /// <see cref="Step"/> metre steps, as little-endian 32-bit floats (the texture's bytes);
    /// the field, (Nodes - 1) * Step + 1 texels per side, as RGBA half floats.
    /// <see cref="WorldData"/> reuses the arrays for the bake after next.</summary>
    public sealed record Bake(Vector2I Origin, int Step, int Nodes, byte[] Heights, byte[] Field)
    {
        public int FieldSize => (Nodes - 1) * Step + 1;
        /// <summary>World xz of the centre.</summary>
        public Vector2 Center => Origin + Vector2.One * ((Nodes - 1) * Step * 0.5f);
    }

    private Bake? _current;
    /// <summary>The bake shown before <see cref="_current"/>: the textures hold copies, so its
    /// arrays are free for the next bake. Null while the worker fills them.</summary>
    private Bake? _spare;
    private Task<Bake>? _pending;
    private Image? _heightsImage, _fieldImage;
    private ImageTexture? _heights, _field;
    private int _step, _surfaceVersion;

    /// <summary>Distance from the target the baked square reaches in every direction, even just before a rebake.</summary>
    public float Reach(float step) => (Nodes - 1) * step * 0.5f - RebakeDistance;

    /// <summary>The bake the shaders read now, null before the first.</summary>
    public Bake? Current => _current;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        _pending?.Wait();
        ShaderGlobals.Reset(NodesGlobal); // nothing baked: plants use the analytic functions
    }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        float step = Terrain.GridStep;
        // Nodes sit on multiples of the step only with an even cell count (the mesh is centred).
        if (!(step >= 1f) || step != Mathf.Round(step) || Terrain.Subdivisions % 2 != 0 || Nodes < 2)
        {
            NodeRefs.Fail(this, $"needs a Terrain with an even cell count and a grid step of whole metres (is {step}), and at least 2 nodes");
            return;
        }
        _step = (int)step;
        _surfaceVersion = PitchSurface.Version;
        Use(Compute(OriginFor(WorldOrigin.ToWorld(Target.GlobalPosition), _step, Nodes), _step, Nodes));
    }

    public override void _Process(double delta)
    {
        if (_surfaceVersion != PitchSurface.Version && _step > 0)
        {
            _pending?.Wait();
            _pending = null;
            _surfaceVersion = PitchSurface.Version;
            Use(Compute(OriginFor(WorldOrigin.ToWorld(Target.GlobalPosition), _step, Nodes), _step, Nodes));
        }
        if (_pending != null)
        {
            if (!_pending.IsCompleted)
                return;
            Use(_pending.Result);
            _pending = null;
        }
        if (_current == null)
            return;
        Vector2 target = WorldOrigin.ToWorld(Target.GlobalPosition);
        if (target.DistanceTo(_current.Center) < RebakeDistance)
            return;
        Bake? reuse = _spare;
        _spare = null;
        _pending = StartBake(OriginFor(target, _step, Nodes), _step, Nodes, reuse);
    }

    // Its own method: the lambda's captures would otherwise allocate a closure on every _Process call.
    private static Task<Bake> StartBake(Vector2I origin, int step, int nodes, Bake? reuse) =>
        Task.Run(() => Compute(origin, step, nodes, reuse));

    /// <summary>World origin (node 0) of a bake centred on <paramref name="center"/>: on the terrain grid.</summary>
    public static Vector2I OriginFor(Vector2 center, int step, int nodes)
    {
        int half = (nodes - 1) / 2;
        return new Vector2I(Mathf.RoundToInt(center.X / step) - half, Mathf.RoundToInt(center.Y / step) - half) * step;
    }

    /// <summary>
    /// Height of the terrain mesh at a world position: <see cref="WorldNoise.Height"/>
    /// at the grid nodes (multiples of <paramref name="step"/>), linear over the
    /// mesh's triangles, which split each cell from (0, 1) to (1, 0).
    /// Mirrors <c>world_data_terrain_height</c>.
    /// </summary>
    public static float TerrainHeight(float x, float z, int step)
    {
        float px = x / step, pz = z / step;
        float cx = Mathf.Floor(px), cz = Mathf.Floor(pz);
        float fx = px - cx, fz = pz - cz;
        float X(float i) => (cx + i) * step;
        float Z(float j) => (cz + j) * step;
        float h01 = PitchSurface.Height(X(0), Z(1));
        float h10 = PitchSurface.Height(X(1), Z(0));
        if (fx + fz <= 1f)
        {
            float h00 = PitchSurface.Height(X(0), Z(0));
            return h00 + fx * (h10 - h00) + fz * (h01 - h00);
        }
        float h11 = PitchSurface.Height(X(1), Z(1));
        return h11 + (1f - fx) * (h01 - h11) + (1f - fz) * (h10 - h11);
    }

    /// <summary>Bakes both textures' data, into <paramref name="reuse"/>'s arrays when they
    /// fit (nothing else may read them meanwhile); safe on any thread.</summary>
    public static Bake Compute(Vector2I origin, int step, int nodes, Bake? reuse = null)
    {
        PitchSurface.Surface? surface = PitchSurface.Current;
        bool fits = reuse != null && reuse.Nodes == nodes && reuse.Step == step;
        byte[] heights = fits ? reuse!.Heights : new byte[nodes * nodes * 4];
        Parallel.For(0, nodes, j =>
        {
            for (int i = 0; i < nodes; i++)
                BinaryPrimitives.WriteSingleLittleEndian(heights.AsSpan((j * nodes + i) * 4), PitchSurface.Height(origin.X + i * step, origin.Y + j * step, surface));
        });

        int size = (nodes - 1) * step + 1;
        byte[] field = fits ? reuse!.Field : new byte[size * size * 8];
        Parallel.For(0, size, j =>
        {
            float z = origin.Y + j;
            for (int i = 0; i < size; i++)
            {
                float x = origin.X + i;
                Vector2 slope = PitchSurface.Slope(x, z, surface);
                int o = (j * size + i) * 8;
                Half(field, o, slope.X);
                Half(field, o + 2, slope.Y);
                Half(field, o + 4, WorldNoise.DrynessNoise(x, z));
                Half(field, o + 6, WorldNoise.Clump(x, z));
            }
        });
        return new Bake(origin, step, nodes, heights, field);
    }

    private static void Half(byte[] data, int offset, float value)
    {
        ushort bits = BitConverter.HalfToUInt16Bits((System.Half)value);
        data[offset] = (byte)bits;
        data[offset + 1] = (byte)(bits >> 8);
    }

    /// <summary>Shows a bake to the shaders (the node need not be in the tree).</summary>
    public void Use(Bake bake)
    {
        using var _ = FrameProfiler.Measure("World data upload");
        if (_heights == null || _current?.Nodes != bake.Nodes || _current.Step != bake.Step)
        {
            _heightsImage = Image.CreateFromData(bake.Nodes, bake.Nodes, false, Image.Format.Rf, bake.Heights);
            _fieldImage = Image.CreateFromData(bake.FieldSize, bake.FieldSize, false, Image.Format.Rgbah, bake.Field);
            _heights = ImageTexture.CreateFromImage(_heightsImage);
            _field = ImageTexture.CreateFromImage(_fieldImage);
            ShaderGlobals.Set(HeightsGlobal, _heights);
            ShaderGlobals.Set(FieldGlobal, _field);
        }
        else
        {
            _heightsImage!.SetData(bake.Nodes, bake.Nodes, false, Image.Format.Rf, bake.Heights);
            _fieldImage!.SetData(bake.FieldSize, bake.FieldSize, false, Image.Format.Rgbah, bake.Field);
            _heights.Update(_heightsImage);
            _field!.Update(_fieldImage);
        }
        if (!ReferenceEquals(bake, _current))
            _spare = _current;
        _current = bake;
        ShaderGlobals.Set(StepGlobal, (float)bake.Step);
        ShaderGlobals.Set(NodesGlobal, bake.Nodes);
        PublishOrigin();
    }

    private void OnOriginShifted(Vector3 shift) => PublishOrigin();

    /// <summary>Scene position of the bake's origin: whole metres, exact as floats.</summary>
    private void PublishOrigin()
    {
        if (_current != null)
            ShaderGlobals.Set(OriginGlobal, new Vector2(_current.Origin.X - WorldOrigin.Offset.X, _current.Origin.Y - WorldOrigin.Offset.Y));
    }
}
