using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Godot;

namespace Meadow;

/// <summary>
/// The GPU-driven grass field: a compute shader
/// (<c>shaders/grass_cull.glsl.gdshaderinc</c>) culls the blades of every
/// chunk once per blade and per frame, works out the survivors once instead
/// of once per vertex, and writes them into indirect MultiMeshes, which
/// the blade shader (grass.gdshader) only has to
/// unpack and bend. Each class is one draw: a segment tier's blades
/// (<see cref="SegmentTiers"/>, by each blade's distance, not its chunk's),
/// with or without shadows, so shadow passes draw only the shadow casters.
///
/// <see cref="GrassField"/> streams the chunks and hands them over each frame
/// through <see cref="Submit"/>; this class owns the GPU side. Its resources
/// live on the render thread (<see cref="RenderingServer.CallOnRenderThread"/>);
/// the main thread only fills frame data, which the render thread takes in order.
/// </summary>
public sealed class GrassGpuField : IDisposable
{
    public const string ShaderPath = "res://shaders/grass_cull.glsl.gdshaderinc";

    /// <summary>
    /// GPU timestamp before the compute passes; the next one ends them. The
    /// viewport's measured GPU time leaves them out (they run before the
    /// viewport renders), so <see cref="PerfPanel"/> adds this span.
    /// </summary>
    public const string TimestampName = "Grass cull (compute)";
    // A group marker ('<'): the perf panel's pass list skips the gap after it.
    private const string TimestampEnd = "<Grass cull";

    /// <summary>Draw classes, as the compute shader numbers them: two per segment tier.</summary>
    public int Classes { get; }
    /// <summary>Most draw classes the compute shader's bindings and Frame block hold.</summary>
    public const int MaxClasses = SegmentTiers.MaxTiers * 2;
    /// <summary>The segment tier a class draws.</summary>
    public static int ClassTier(int c) => c / 2;
    /// <summary>Whether a class casts shadows.</summary>
    public static bool ClassCasts(int c) => c % 2 == 0;

    /// <summary>Bytes per chunk record (struct Chunk in the shader).</summary>
    public const int ChunkStride = 48;
    /// <summary>Bytes of the Frame block.</summary>
    public const int FrameStride = 448;
    private const int PointStride = 16;
    /// <summary>Blades per batch: the compute shader's workgroup size (GROUP).</summary>
    public const int BatchSize = 256;
    // A dispatch has at most this many workgroups along x.
    private const int MaxBatches = 65535;

    /// <summary>One chunk as the compute shader reads it: its blades are the first <paramref name="Count"/> of the layout.</summary>
    public readonly record struct ChunkData(Basis Basis, Vector3 Origin, Vector2I Cell, int Count, bool CastsShadow);

    /// <summary>What the field needs from the frame besides the chunks.</summary>
    public struct FrameInput
    {
        public Vector4 Plane0, Plane1, Plane2, Plane3, Plane4, Plane5;
        public Vector3 Sun;
        /// <summary>The camera in scene space.</summary>
        public Vector3 Eye;
        /// <summary>Where blade distances are measured from instead of player_position (frozen culling).</summary>
        public Vector3? FrozenCentre;
        /// <summary>Debug: blades take their class's colour (class_tint in the compute shader).</summary>
        public bool Tint;
        /// <summary>Debug: blades are drawn as lines as tall as their culling radius (radius view).</summary>
        public bool Radii;
        public bool CastsShadows;
        /// <summary>The world origin offset (<see cref="WorldOrigin.Offset"/>) the scene positions are relative to.</summary>
        public Vector2I Origin;
        public float MaxPlantHeight, MaxReach, MaxShadowLength;
        public SegmentTiers Tiers;
    }

    private sealed class FrameData
    {
        public byte[] Chunks = Array.Empty<byte>();
        public int ChunkCount;
        public byte[] Batches = Array.Empty<byte>();
        public int BatchCount;
        public int ClassEntries;
        public readonly byte[] Frame = new byte[FrameStride];
        public Vector2I Origin;
        public OcclusionMode Occlusion;
        public int OcclusionSinceBuild;
        public byte[] Params = Array.Empty<byte>();
        public Rid[]? Textures;
        public Rid[] MultiMeshes = Array.Empty<Rid>();
        public byte[]? Points;
    }

    private readonly ShaderMaterial _material;
    private readonly Mesh[] _tierMeshes;
    private readonly Rid[] _multiMesh;
    private readonly Rid[] _instance;
    private readonly int[] _capacity;
    private readonly Aabb[] _aabb;
    private readonly ShaderUniformValues _values;
    private readonly string[] _passSources = new string[3];
    private readonly ImageTexture _black, _white;
    private readonly Callable _dispatch;

    // Frame data in flight: filled on the main thread, taken on the render thread.
    private readonly FrameData[] _ring = { new(), new(), new() };
    private readonly Queue<FrameData> _queue = new();
    private readonly object _lock = new();
    private int _next;
    private byte[]? _pendingPoints;
    private bool _texturesStale = true;
    private int _framesSinceTextures;
    private double _time = double.NaN;
    private readonly double _timeRollover;
    private bool _visible = true;
    private bool _disposed;

    // Render thread.
    private RenderingDevice? _rd;
    private bool _gpuReady, _gpuFailed;
    private readonly Rid[] _shader = new Rid[3], _pipeline = new Rid[3];
    private Rid _paramsBuffer, _frameBuffer, _chunkBuffer, _pointsBuffer, _countsBuffer, _classesBuffer, _batchBuffer, _probeBuffer, _cutBuffer;
    /// <summary>Rows of the cut map waiting for the render thread (byte offset, bytes), under <see cref="_lock"/>.</summary>
    private readonly List<(uint Offset, byte[] Bytes)> _pendingCuts = new();
    private Rid _hzbStandIn, _hzbSampler, _set1Hzb;
    private int _chunkBufferBytes, _countsBufferBytes, _classesBufferBytes, _pointsBufferBytes, _batchBufferBytes;
    private Rid[] _samplers = Array.Empty<Rid>();
    private readonly Rid[] _set0 = new Rid[3], _set1 = new Rid[3];
    private Rid[] _set0Textures = Array.Empty<Rid>();
    private readonly Rid[] _set1Buffers;
    private readonly Rid[] _boundBuffers;
    private Rid[] _rsTextures = Array.Empty<Rid>();

    /// <summary>Instances each class's buffer holds (grown by <see cref="EnsureCapacity"/>).</summary>
    public IReadOnlyList<int> Capacity => _capacity;

    /// <summary>Blades drawn per class, read back from the indirect draws every
    /// <see cref="DrawnReadInterval"/> frames (a frame or two late); -1 before the first read.</summary>
    public int DrawnInClass(int c) => Volatile.Read(ref _drawn[c]);

    /// <summary>Blades drawn in all classes (see <see cref="DrawnInClass"/>), or -1 before the first read.</summary>
    public int DrawnBlades
    {
        get
        {
            int sum = 0;
            for (int c = 0; c < Classes; c++)
            {
                int n = DrawnInClass(c);
                if (n < 0)
                    return -1;
                sum += n;
            }
            return sum;
        }
    }

    /// <summary>
    /// Measurement only (`--occlusion-probe`): pass 1 also counts the drawn blades
    /// the terrain hides from the camera (shadow casters left out), by marching each
    /// line of sight. Slow; it culls nothing unless <see cref="OcclusionProbeCulls"/>.
    /// </summary>
    public bool OcclusionProbe { get; } = CommandLine.Has("--occlusion-probe") || OcclusionProbeCulls;

    /// <summary>`--occlusion-probe=cull`: the probe also drops the blades it finds hidden.</summary>
    public static bool OcclusionProbeCulls => CommandLine.Value("--occlusion-probe") == "cull";

    /// <summary>With <see cref="OcclusionProbe"/>: drawn blades behind the terrain, read
    /// back with <see cref="DrawnBlades"/>; -1 before the first read or without the probe.</summary>
    public int BehindTerrain => Volatile.Read(ref _behindTerrain);

    /// <summary>Occlusion culling against last frame's depth pyramid (<see cref="Occlusion"/>).</summary>
    public enum OcclusionMode
    {
        Off,
        /// <summary>Counts the blades the pyramid hides, culls none (measurement, `--hzb-probe`).</summary>
        Count,
        /// <summary>Culls them (the default; O, `--no-occlusion` starts with it off).</summary>
        Cull,
    }

    /// <summary>
    /// Occlusion culling: pass 1 tests each blade's sphere against last frame's depth
    /// pyramid (<see cref="HzbEffect"/>), shadow casters left out. On by default:
    /// it saves 0.03 ms of frame at the spawn and up to 0.32 ms next to a large rock
    /// (docs/perf/2026-10-19-hzb-default-on). After it is switched on it waits for a
    /// pyramid built since.
    /// </summary>
    public OcclusionMode Occlusion
    {
        get => _occlusion;
        set
        {
            if (_occlusion == value)
                return;
            if (_occlusion == OcclusionMode.Off)
                Volatile.Write(ref _occlusionSinceBuild, Hzb.Builds);
            _occlusion = value;
            Hzb.Enabled = _visible && value != OcclusionMode.Off;
        }
    }

    private OcclusionMode _occlusion = CommandLine.Has("--no-occlusion") ? OcclusionMode.Off
        : CommandLine.Has("--hzb-probe") ? OcclusionMode.Count : OcclusionMode.Cull;
    private int _occlusionSinceBuild = -1;

    /// <summary>While <see cref="Occlusion"/> is on: drawn blades behind last frame's depth, read
    /// back with <see cref="DrawnBlades"/>; -1 before the first read.</summary>
    public int BehindHzb => Volatile.Read(ref _behindHzb);

    /// <summary>The effect that builds the pyramid (on the camera after <see cref="AttachHzb"/>), enabled while <see cref="Occlusion"/> is on.</summary>
    public HzbEffect Hzb { get; } = new();


    private int _behindTerrain = -1, _behindHzb = -1;
    private readonly GpuReadback _behindTerrainRead;
    private Camera3D? _hzbCamera;

    private const int DrawnReadInterval = 30;
    private readonly int[] _drawn;
    private readonly GpuReadback[] _drawnRead;
    private int _dispatches;

    /// <param name="tierMeshes">The blade mesh of each segment tier, nearest first.</param>
    public GrassGpuField(ShaderMaterial material, Mesh[] tierMeshes, Rid scenario)
    {
        if (tierMeshes.Length < 1 || tierMeshes.Length > SegmentTiers.MaxTiers)
            throw new ArgumentException($"1 to {SegmentTiers.MaxTiers} segment tiers, got {tierMeshes.Length}", nameof(tierMeshes));
        _material = material;
        _tierMeshes = tierMeshes;
        Classes = tierMeshes.Length * 2;
        _multiMesh = new Rid[Classes];
        _instance = new Rid[Classes];
        _capacity = new int[Classes];
        _aabb = new Aabb[Classes];
        _set1Buffers = new Rid[Classes * 2 + 6];
        _boundBuffers = new Rid[Classes * 2 + 6];
        _drawn = Enumerable.Repeat(-1, Classes).ToArray();
        _drawnRead = new GpuReadback[Classes];
        foreach (FrameData f in _ring)
            f.MultiMeshes = new Rid[Classes];
        _timeRollover = ProjectSettings.GetSetting("rendering/limits/time/time_rollover_secs", 3600.0).AsDouble();

        GdShaderGlsl.Result translated = Translate();
        _values = new ShaderUniformValues(translated.Uniforms);
        for (int pass = 0; pass < 3; pass++)
            _passSources[pass] = PassSource(translated, pass + 1, Classes, OcclusionProbe);
        Hzb.Enabled = _occlusion != OcclusionMode.Off;

        _black = Solid(new Color(0, 0, 0, 0));
        _white = Solid(Colors.White);
        for (int c = 0; c < Classes; c++)
        {
            _instance[c] = RenderingServer.InstanceCreate();
            RenderingServer.InstanceSetScenario(_instance[c], scenario);
            RenderingServer.InstanceSetLayerMask(_instance[c], 1u | Terrain.GroundLightLayer);
            RenderingServer.InstanceSetTransform(_instance[c], Transform3D.Identity);
            RenderingServer.InstanceGeometrySetCastShadowsSetting(_instance[c],
                ClassCasts(c) ? RenderingServer.ShadowCastingSetting.On : RenderingServer.ShadowCastingSetting.Off);
            Allocate(c, 1024);
        }
        _dispatch = Callable.From(Dispatch);
        for (int c = 0; c < Classes; c++)
        {
            int cls = c;
            _drawnRead[c] = new GpuReadback(data =>
            {
                if (data.Length >= 4)
                    Volatile.Write(ref _drawn[cls], BinaryPrimitives.ReadInt32LittleEndian(data));
            });
        }
        // Queued after the class reads, so the drawn counts it prints are the same frame's.
        _behindTerrainRead = new GpuReadback(data =>
        {
            if (data.Length < 8)
                return;
            int drawn = DrawnBlades;
            if (OcclusionProbe)
            {
                int hidden = BinaryPrimitives.ReadInt32LittleEndian(data);
                Volatile.Write(ref _behindTerrain, hidden);
                if (drawn > 0)
                    GD.Print(OcclusionProbeCulls
                        ? $"occlusion probe: {drawn} blades drawn, {hidden} more behind the terrain culled"
                        : $"occlusion probe: {drawn} blades drawn, {hidden} behind the terrain ({100.0 * hidden / drawn:0.0} %)");
            }
            if (_occlusion != OcclusionMode.Off)
            {
                int hidden = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
                Volatile.Write(ref _behindHzb, hidden);
                // Printed only for the measurement (`--hzb-probe`); the bench and BehindHzb have the count.
                if (drawn > 0 && _occlusion == OcclusionMode.Count)
                    GD.Print($"hzb probe: {drawn} blades drawn, {hidden} behind last frame's depth ({100.0 * hidden / drawn:0.0} %)");
            }
        });
    }

    // Godot's TAU and friends, and texture() sampled at level 0 as a vertex shader does.
    private const string Prologue =
        "#define TAU 6.28318530717958647692\n" +
        "#define PI 3.14159265358979323846\n" +
        "#define E 2.71828182845904523536\n" +
        "#define texture(s, uv) textureLod(s, uv, 0.0)\n";

    private static GdShaderGlsl.Result Translate() =>
        GdShaderGlsl.Translate(Godot.FileAccess.GetFileAsString(ShaderPath), Godot.FileAccess.GetFileAsString);

    private static string PassSource(GdShaderGlsl.Result translated, int pass, int classes, bool occlusionProbe = false) =>
        $"#version 450\n#define PASS {pass}\n#define GROUP {BatchSize}\n#define CLASSES {classes}u\n#define TIERS {classes / 2}u\n" +
        string.Create(CultureInfo.InvariantCulture, $"#define TIER_HEIGHT_RANGE {SegmentTiers.HeightRange:0.0###}\n") +
        string.Create(CultureInfo.InvariantCulture,
            $"#define CUT_CELL {GrassCutMap.CellSize:0.0###}\n#define CUT_SIZE {GrassCutMap.Size}\n#define CUT_SHIFT {GrassCutMap.Shift}\n#define CUT_STUBBLE {GrassCutMap.StubbleHeight:0.0###}\n") +
        (occlusionProbe ? "#define OCCLUSION_PROBE\n" : "") + (occlusionProbe && OcclusionProbeCulls ? "#define OCCLUSION_PROBE_CULL\n" : "") +
        $"{Prologue}\n" +
        translated.Code.Replace("#pragma grass_classes", ClassDeclarations(classes))
            .Replace("#pragma godot_uniforms", GdShaderGlsl.Declarations(translated.Uniforms));

    // Binding of class c's MultiMesh buffer, and of its indirect draw command.
    private static int OutBinding(int c) => 16 + c;
    private static int CommandBinding(int c) => 16 + MaxClasses + c;

    // Each class's MultiMesh buffer and indirect draw command as its own binding (a
    // storage buffer binding takes one buffer), and the two functions that pick one by class.
    private static string ClassDeclarations(int classes)
    {
        var s = new StringBuilder();
        for (int c = 0; c < classes; c++)
        {
            s.Append($"layout(set = 1, binding = {OutBinding(c)}, std430) restrict writeonly buffer Out{c} {{ vec4 data[]; }} out{c};\n");
            s.Append($"layout(set = 1, binding = {CommandBinding(c)}, std430) restrict buffer Cmd{c} {{ uint cmd[]; }} cmd{c};\n");
        }
        s.Append("void write_blade(uint cls, uint index, vec4 row0, vec4 row1, vec4 row2, vec4 color, vec4 custom) {\n\tuint at = index * 5u;\n\tswitch (cls) {\n");
        for (int c = 0; c < classes; c++)
            s.Append($"\tcase {c}u: out{c}.data[at] = row0; out{c}.data[at + 1u] = row1; out{c}.data[at + 2u] = row2; out{c}.data[at + 3u] = color; out{c}.data[at + 4u] = custom; break;\n");
        s.Append("\t}\n}\nvoid set_instance_count(uint cls, uint n) {\n\tswitch (cls) {\n");
        for (int c = 0; c < classes; c++)
            s.Append($"\tcase {c}u: cmd{c}.cmd[1] = n; break;\n");
        s.Append("\t}\n}\n");
        return s.ToString();
    }

    /// <summary>The GLSL of one pass (1 count, 2 offsets, 3 write), as the field compiles it with this many classes.</summary>
    public static string BuildPassSource(int pass, int classes = 4) => PassSource(Translate(), pass, classes);

    private static ImageTexture Solid(Color color)
    {
        Image image = Image.CreateEmpty(1, 1, false, Image.Format.Rgbaf);
        image.Fill(color);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>The shared layout every chunk turns and moves (GrassInstances' buffer: 16 floats per blade).</summary>
    public void SetLayout(float[] instances)
    {
        int count = instances.Length / GrassInstances.FloatsPerInstance;
        var points = new byte[count * PointStride];
        for (int i = 0; i < count; i++)
        {
            int o = i * GrassInstances.FloatsPerInstance;
            Span<byte> p = points.AsSpan(i * PointStride);
            BinaryPrimitives.WriteSingleLittleEndian(p, instances[o + 3]);
            BinaryPrimitives.WriteSingleLittleEndian(p[4..], instances[o + 11]);
            BinaryPrimitives.WriteSingleLittleEndian(p[8..], instances[o + 12]);
            BinaryPrimitives.WriteSingleLittleEndian(p[12..], instances[o + 13]);
        }
        _pendingPoints = points;
    }

    /// <summary>Grows each class's buffer to hold at least <paramref name="bounds"/> instances.</summary>
    public void EnsureCapacity(ReadOnlySpan<int> bounds)
    {
        for (int c = 0; c < Classes; c++)
            if (bounds[c] > _capacity[c])
                Allocate(c, bounds[c] + bounds[c] / 4 + 1024);
    }

    // A new MultiMesh rather than a reallocated one: Godot makes the indirect
    // command buffer only when the mesh is set, which it skips for the same mesh.
    private void Allocate(int c, int capacity)
    {
        Rid old = _multiMesh[c];
        Rid mm = RenderingServer.MultimeshCreate();
        RenderingServer.MultimeshAllocateData(mm, capacity, RenderingServer.MultimeshTransformFormat.Transform3D,
            colorFormat: true, customDataFormat: true, useIndirect: true);
        RenderingServer.MultimeshSetMesh(mm, _tierMeshes[ClassTier(c)].GetRid());
        RenderingServer.InstanceSetBase(_instance[c], mm);
        if (old.IsValid)
            FreeMultiMesh(old);
        _multiMesh[c] = mm;
        _capacity[c] = capacity;
    }

    // Godot frees a MultiMesh's buffer but not its indirect command buffer (4.7.2:
    // _multimesh_allocate_data drops the RID), so free that first, on the render thread.
    private static void FreeMultiMesh(Rid mm)
    {
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            Rid command = RenderingServer.MultimeshGetCommandBufferRdRid(mm);
            if (command.IsValid)
                RenderingServer.GetRenderingDevice()?.FreeRid(command);
            RenderingServer.FreeRid(mm);
        }));
    }

    /// <summary>Culling bounds of each class's draw (scene space).</summary>
    public void SetBounds(ReadOnlySpan<Aabb> bounds)
    {
        for (int c = 0; c < Classes; c++)
        {
            if (bounds[c] == _aabb[c])
                continue;
            _aabb[c] = bounds[c];
            RenderingServer.InstanceSetCustomAabb(_instance[c], bounds[c]);
        }
    }

    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value)
                return;
            _visible = value;
            foreach (Rid instance in _instance)
                RenderingServer.InstanceSetVisible(instance, value);
            Hzb.Enabled = value && _occlusion != OcclusionMode.Off;
        }
    }

    /// <summary>Puts the pyramid's effect on this camera's compositor (once).</summary>
    public void AttachHzb(Camera3D camera)
    {
        if (_hzbCamera == camera)
            return;
        DetachHzb();
        camera.Compositor ??= new Compositor();
        camera.Compositor.CompositorEffects = new Godot.Collections.Array<CompositorEffect>(camera.Compositor.CompositorEffects) { Hzb };
        _hzbCamera = camera;
    }

    private void DetachHzb()
    {
        if (_hzbCamera == null || !GodotObject.IsInstanceValid(_hzbCamera) || _hzbCamera.Compositor == null)
            return;
        var effects = _hzbCamera.Compositor.CompositorEffects;
        effects.Remove(Hzb);
        _hzbCamera.Compositor.CompositorEffects = effects;
        _hzbCamera = null;
    }

    /// <summary>Hands the render thread the rows of <paramref name="map"/> cut into since the last call.</summary>
    public void UploadCuts(GrassCutMap map)
    {
        List<(int First, int Count)> runs = map.TakeDirtyRows();
        if (runs.Count == 0)
            return;
        lock (_lock)
            foreach (var (first, count) in runs)
            {
                var bytes = new byte[count * GrassCutMap.Size * 4];
                Buffer.BlockCopy(map.Keys, first * GrassCutMap.Size * 4, bytes, 0, bytes.Length);
                _pendingCuts.Add(((uint)(first * GrassCutMap.Size * 4), bytes));
            }
    }

    /// <summary>Texture uniforms are read again next frame (a material texture changed).</summary>
    public void RefreshTextures() => _texturesStale = true;

    /// <summary>
    /// Queues this frame's culling and build: <paramref name="chunks"/> near to far,
    /// <paramref name="delta"/> the frame's process step (the renderer's TIME advances by it).
    /// </summary>
    public void Submit(ReadOnlySpan<ChunkData> chunks, in FrameInput input, double delta)
    {
        if (_disposed)
            return;
        AdvanceTime(delta);
        FrameData f = _ring[_next];
        _next = (_next + 1) % _ring.Length;

        int bytes = Math.Max(chunks.Length, 1) * ChunkStride;
        if (f.Chunks.Length < bytes)
            f.Chunks = new byte[bytes + bytes / 2];
        int entries = 0;
        for (int i = 0; i < chunks.Length; i++)
        {
            ChunkData c = chunks[i];
            Span<byte> o = f.Chunks.AsSpan(i * ChunkStride);
            // Row-wise, as MODEL_MATRIX * (x, 0, z, 1) places a chunk's instance.
            WriteFloats(o, c.Basis.X.X, c.Basis.Z.X, c.Basis.X.Z, c.Basis.Z.Z);
            WriteFloats(o[16..], c.Origin.X, c.Origin.Y, c.Origin.Z, c.CastsShadow ? 1f : 0f);
            BinaryPrimitives.WriteInt32LittleEndian(o[32..], c.Cell.X);
            BinaryPrimitives.WriteInt32LittleEndian(o[36..], c.Cell.Y);
            BinaryPrimitives.WriteInt32LittleEndian(o[40..], c.Count);
            BinaryPrimitives.WriteInt32LittleEndian(o[44..], entries);
            entries += c.Count;
        }
        f.ChunkCount = chunks.Length;
        f.ClassEntries = entries;

        // Each chunk's blades in batches of BatchSize, one workgroup each.
        int batches = 0;
        foreach (ChunkData c in chunks)
            batches += (c.Count + BatchSize - 1) / BatchSize;
        if (batches > MaxBatches)
        {
            GD.PushError($"GrassGpuField: {batches} batches exceed one dispatch ({MaxBatches}); the farthest blades are dropped.");
            batches = MaxBatches;
        }
        if (f.Batches.Length < Math.Max(batches, 1) * 8)
            f.Batches = new byte[Math.Max(batches, 1) * 12];
        int b = 0;
        for (int i = 0; i < chunks.Length && b < batches; i++)
        {
            for (int first = 0; first < chunks[i].Count && b < batches; first += BatchSize, b++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(f.Batches.AsSpan(b * 8), i);
                BinaryPrimitives.WriteInt32LittleEndian(f.Batches.AsSpan(b * 8 + 4), first);
            }
        }
        f.BatchCount = batches;

        bool textures = _texturesStale || ++_framesSinceTextures >= 120;
        _values.Update(_material, textures);
        if (f.Params.Length != _values.Block.Length)
            f.Params = new byte[_values.Block.Length];
        _values.Block.CopyTo(f.Params, 0);
        f.Textures = null;
        if (textures)
        {
            _texturesStale = false;
            _framesSinceTextures = 0;
            f.Textures = new Rid[_values.Textures.Length];
            for (int i = 0; i < f.Textures.Length; i++)
            {
                Rid rid = _values.Textures[i];
                f.Textures[i] = rid.IsValid ? rid : (GdShaderGlsl.DefaultWhite(_values.Samplers[i].Hints) ? _white : _black).GetRid();
            }
        }

        Span<byte> frame = f.Frame;
        WriteFloats(frame, input.Plane0);
        WriteFloats(frame[16..], input.Plane1);
        WriteFloats(frame[32..], input.Plane2);
        WriteFloats(frame[48..], input.Plane3);
        WriteFloats(frame[64..], input.Plane4);
        WriteFloats(frame[80..], input.Plane5);
        WriteFloats(frame[96..], input.Sun.X, input.Sun.Y, input.Sun.Z, input.CastsShadows ? 1f : 0f);
        WriteFloats(frame[112..], input.Tiers.HeightReference, 0f, 0f, 0f);
        BinaryPrimitives.WriteSingleLittleEndian(frame[128..], (float)_time);
        BinaryPrimitives.WriteInt32LittleEndian(frame[132..], batches);
        BinaryPrimitives.WriteSingleLittleEndian(frame[136..], input.MaxPlantHeight);
        BinaryPrimitives.WriteSingleLittleEndian(frame[140..], input.MaxReach);
        BinaryPrimitives.WriteSingleLittleEndian(frame[144..], input.MaxShadowLength);
        BinaryPrimitives.WriteSingleLittleEndian(frame[148..], input.Tint ? 1f : 0f);
        BinaryPrimitives.WriteSingleLittleEndian(frame[152..], input.Radii ? 1f : 0f);
        frame[352..416].Clear();
        for (int c = 0; c < Classes; c++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(frame[(352 + c * 4)..], _capacity[c]);
            f.MultiMeshes[c] = _multiMesh[c];
        }
        // Each tier's end; past the last end, the last tier.
        for (int t = 0; t < SegmentTiers.MaxTiers; t++)
            BinaryPrimitives.WriteSingleLittleEndian(frame[(416 + t * 4)..], t < input.Tiers.Ends.Length ? input.Tiers.Ends[t] : float.MaxValue);
        WriteFloats(frame[160..], input.Eye.X, input.Eye.Y, input.Eye.Z, 0f);
        Vector3 centre = input.FrozenCentre ?? Vector3.Zero;
        WriteFloats(frame[176..], centre.X, centre.Y, centre.Z, input.FrozenCentre.HasValue ? 1f : 0f);
        // hzb_view_projection and hzb: filled on the render thread, where the pyramid lives.
        f.Origin = input.Origin;
        Hzb.Frozen = input.FrozenCentre.HasValue;
        f.Occlusion = _occlusion;
        f.OcclusionSinceBuild = Volatile.Read(ref _occlusionSinceBuild);

        f.Points = _pendingPoints;
        _pendingPoints = null;
        lock (_lock)
            _queue.Enqueue(f);
        RenderingServer.CallOnRenderThread(_dispatch);
    }

    // The renderer's TIME: the frame steps summed in double from its first frame, wrapped at
    // the rollover. Started from the frames drawn so far, so with --fixed-fps it matches exactly.
    private void AdvanceTime(double delta)
    {
        if (double.IsNaN(_time))
        {
            _time = 0.0;
            for (ulong i = 0; i < (ulong)Engine.GetFramesDrawn(); i++)
                _time = (_time + delta) % _timeRollover;
        }
        _time = (_time + delta) % _timeRollover;
    }

    private static void WriteFloats(Span<byte> at, Vector4 v) => WriteFloats(at, v.X, v.Y, v.Z, v.W);

    private static void WriteFloats(Span<byte> at, float x, float y, float z, float w)
    {
        BinaryPrimitives.WriteSingleLittleEndian(at, x);
        BinaryPrimitives.WriteSingleLittleEndian(at[4..], y);
        BinaryPrimitives.WriteSingleLittleEndian(at[8..], z);
        BinaryPrimitives.WriteSingleLittleEndian(at[12..], w);
    }

    // ---- Render thread ----

    private void Dispatch()
    {
        FrameData? f;
        lock (_lock)
            f = _queue.Count > 0 ? _queue.Dequeue() : null;
        if (f == null || _disposed || !InitializeGpu())
            return;
        RenderingDevice rd = _rd!;

        if (f.Points != null)
        {
            EnsureBuffer(ref _pointsBuffer, ref _pointsBufferBytes, f.Points.Length);
            rd.BufferUpdate(_pointsBuffer, 0, (uint)f.Points.Length, f.Points);
        }
        if (f.BatchCount == 0 || !_pointsBuffer.IsValid)
        {
            ClearCounts(f);
            return;
        }
        EnsureBuffer(ref _chunkBuffer, ref _chunkBufferBytes, f.ChunkCount * ChunkStride);
        EnsureBuffer(ref _batchBuffer, ref _batchBufferBytes, f.BatchCount * 8);
        EnsureBuffer(ref _countsBuffer, ref _countsBufferBytes, f.BatchCount * Classes * 4);
        EnsureBuffer(ref _classesBuffer, ref _classesBufferBytes, Math.Max(f.ClassEntries, 1) * 4);
        rd.BufferUpdate(_chunkBuffer, 0, (uint)(f.ChunkCount * ChunkStride), f.Chunks);
        rd.BufferUpdate(_batchBuffer, 0, (uint)(f.BatchCount * 8), f.Batches);
        WriteHzb(f);
        rd.BufferUpdate(_frameBuffer, 0, FrameStride, f.Frame);
        lock (_lock)
        {
            foreach (var (offset, bytes) in _pendingCuts)
                rd.BufferUpdate(_cutBuffer, offset, (uint)bytes.Length, bytes);
            _pendingCuts.Clear();
        }
        rd.BufferUpdate(_paramsBuffer, 0, (uint)f.Params.Length, f.Params);

        if (f.Textures != null)
            _rsTextures = f.Textures;
        if (!UpdateSets(f))
            return;

        if (OcclusionProbe || f.Occlusion != OcclusionMode.Off)
            rd.BufferClear(_probeBuffer, 0, 8);
        rd.CaptureTimestamp(TimestampName);
        long list = rd.ComputeListBegin();
        for (int pass = 0; pass < 3; pass++)
        {
            rd.ComputeListBindComputePipeline(list, _pipeline[pass]);
            if (pass != 1)
                rd.ComputeListBindUniformSet(list, _set0[pass], 0);
            rd.ComputeListBindUniformSet(list, _set1[pass], 1);
            rd.ComputeListDispatch(list, pass == 1 ? 1u : (uint)f.BatchCount, 1, 1);
            if (pass < 2)
                rd.ComputeListAddBarrier(list);
        }
        rd.ComputeListEnd();
        rd.CaptureTimestamp(TimestampEnd);

        if (++_dispatches % DrawnReadInterval == 1)
        {
            for (int c = 0; c < Classes; c++)
                rd.BufferGetDataAsync(_boundBuffers[Classes + c], _drawnRead[c].Callable, 4, 4);
            if (OcclusionProbe || f.Occlusion != OcclusionMode.Off)
                rd.BufferGetDataAsync(_probeBuffer, _behindTerrainRead.Callable, 0, 8);
        }
    }

    // The depth pyramid the last frame left, its view-projection moved into this frame's scene
    // space (world = scene + offset, so a point here is at p + now - then in the pyramid's).
    private void WriteHzb(FrameData f)
    {
        Span<byte> frame = f.Frame;
        HzbEffect hzb = Hzb;
        hzb.CurrentOffset = f.Origin;
        // Only a pyramid built since occlusion culling was switched on.
        bool ready = f.Occlusion != OcclusionMode.Off && hzb.Ready && hzb.Builds > f.OcclusionSinceBuild;
        Projection m = Projection.Identity, view = Projection.Identity, projection = Projection.Identity;
        if (ready)
        {
            Vector2I d = f.Origin - hzb.Offset;
            var shift = new Projection(new Transform3D(Basis.Identity, new Vector3(d.X, 0f, d.Y)));
            m = hzb.ViewProjection * shift;
            view = hzb.View * shift;
            projection = hzb.CameraProjection;
        }
        WriteFloats(frame[192..], m.X);
        WriteFloats(frame[208..], m.Y);
        WriteFloats(frame[224..], m.Z);
        WriteFloats(frame[240..], m.W);
        WriteFloats(frame[256..], ready ? 1f : 0f, ready ? hzb.Levels : 0f, ready ? hzb.Size0.X : 1f, ready ? hzb.Size0.Y : 1f);
        WriteFloats(frame[272..], view.X);
        WriteFloats(frame[288..], view.Y);
        WriteFloats(frame[304..], view.Z);
        WriteFloats(frame[320..], view.W);
        WriteFloats(frame[336..], projection.X.X, projection.Y.Y, f.Occlusion == OcclusionMode.Cull ? 1f : 0f, 0f);
    }

    // Nothing to draw this frame: zero the instance counts.
    private void ClearCounts(FrameData f)
    {
        var zero = new byte[4];
        foreach (Rid mm in f.MultiMeshes)
        {
            Rid cmd = RenderingServer.MultimeshGetCommandBufferRdRid(mm);
            if (cmd.IsValid)
                _rd!.BufferUpdate(cmd, 4, 4, zero);
        }
    }

    private bool InitializeGpu()
    {
        if (_gpuReady || _gpuFailed)
            return _gpuReady;
        _rd = RenderingServer.GetRenderingDevice();
        if (_rd == null)
        {
            _gpuFailed = true;
            GD.PushError("GrassGpuField: no RenderingDevice (the Compatibility renderer has no compute).");
            return false;
        }
        for (int pass = 0; pass < 3; pass++)
        {
            var source = new RDShaderSource { SourceCompute = _passSources[pass], Language = RenderingDevice.ShaderLanguage.Glsl };
            RDShaderSpirV spirv = _rd.ShaderCompileSpirVFromSource(source);
            if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
            {
                _gpuFailed = true;
                GD.PushError($"GrassGpuField: pass {pass + 1} does not compile:\n{spirv.CompileErrorCompute}");
                return false;
            }
            _shader[pass] = _rd.ShaderCreateFromSpirV(spirv, $"grass_cull_pass{pass + 1}");
            _pipeline[pass] = _rd.ComputePipelineCreate(_shader[pass]);
        }
        _paramsBuffer = _rd.UniformBufferCreate((uint)_values.Block.Length);
        _frameBuffer = _rd.UniformBufferCreate(FrameStride);
        _probeBuffer = _rd.StorageBufferCreate(16);
        // Uncut everywhere (0 is no cell's key); the cuts so far arrive as pending rows.
        _cutBuffer = _rd.StorageBufferCreate(GrassCutMap.Size * GrassCutMap.Size * 4);
        _rd.BufferClear(_cutBuffer, 0, GrassCutMap.Size * GrassCutMap.Size * 4);
        _hzbStandIn = _rd.TextureCreate(new RDTextureFormat
        {
            Width = 1, Height = 1, Format = RenderingDevice.DataFormat.R32Sfloat,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit,
        }, new RDTextureView(), new Godot.Collections.Array<byte[]> { new byte[4] });
        _hzbSampler = _rd.SamplerCreate(new RDSamplerState());
        _samplers = new Rid[_values.Samplers.Count];
        for (int i = 0; i < _samplers.Length; i++)
        {
            var (linear, mipmaps, repeat) = GdShaderGlsl.SamplerState(_values.Samplers[i].Hints);
            RenderingDevice.SamplerFilter filter = linear ? RenderingDevice.SamplerFilter.Linear : RenderingDevice.SamplerFilter.Nearest;
            RenderingDevice.SamplerRepeatMode wrap = repeat ? RenderingDevice.SamplerRepeatMode.Repeat : RenderingDevice.SamplerRepeatMode.ClampToEdge;
            _samplers[i] = _rd.SamplerCreate(new RDSamplerState
            {
                MinFilter = filter, MagFilter = filter, MipFilter = mipmaps ? filter : RenderingDevice.SamplerFilter.Nearest,
                MaxLod = mipmaps ? 1000f : 0f, RepeatU = wrap, RepeatV = wrap, RepeatW = wrap,
            });
        }
        _set0Textures = new Rid[_samplers.Length];
        _gpuReady = true;
        return true;
    }

    // A storage buffer of at least this size, made again (larger) when it is too small.
    private void EnsureBuffer(ref Rid buffer, ref int bytes, int needed)
    {
        if (buffer.IsValid && bytes >= needed)
            return;
        if (buffer.IsValid)
            _rd!.FreeRid(buffer);
        bytes = Math.Max(needed + needed / 2, 256);
        buffer = _rd!.StorageBufferCreate((uint)bytes);
    }

    // The uniform sets, made again when a texture or buffer they hold changed (or died with it).
    private bool UpdateSets(FrameData f)
    {
        RenderingDevice rd = _rd!;
        bool set0Changed = false;
        for (int i = 0; i < _samplers.Length; i++)
        {
            Rid rd_texture = i < _rsTextures.Length && _rsTextures[i].IsValid ? RenderingServer.TextureGetRdTexture(_rsTextures[i]) : default;
            if (!rd_texture.IsValid)
                rd_texture = RenderingServer.TextureGetRdTexture((GdShaderGlsl.DefaultWhite(_values.Samplers[i].Hints) ? _white : _black).GetRid());
            if (rd_texture != _set0Textures[i])
            {
                _set0Textures[i] = rd_texture;
                set0Changed = true;
            }
        }
        if (set0Changed || !rd.UniformSetIsValid(_set0[0]) || !rd.UniformSetIsValid(_set0[2]))
        {
            var uniforms = new Godot.Collections.Array<RDUniform> { Uniform(RenderingDevice.UniformType.UniformBuffer, 0, _paramsBuffer) };
            for (int i = 0; i < _samplers.Length; i++)
            {
                var u = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = GdShaderGlsl.FirstSamplerBinding + i };
                u.AddId(_samplers[i]);
                u.AddId(_set0Textures[i]);
                uniforms.Add(u);
            }
            foreach (int pass in new[] { 0, 2 })
            {
                FreeSet(_set0[pass]);
                _set0[pass] = rd.UniformSetCreate(uniforms, _shader[pass], 0);
            }
        }

        for (int c = 0; c < Classes; c++)
        {
            _boundBuffers[c] = RenderingServer.MultimeshGetBufferRdRid(f.MultiMeshes[c]);
            _boundBuffers[Classes + c] = RenderingServer.MultimeshGetCommandBufferRdRid(f.MultiMeshes[c]);
            if (!_boundBuffers[c].IsValid || !_boundBuffers[Classes + c].IsValid)
                return false;
        }
        _boundBuffers[Classes * 2] = _chunkBuffer;
        _boundBuffers[Classes * 2 + 1] = _pointsBuffer;
        _boundBuffers[Classes * 2 + 2] = _countsBuffer;
        _boundBuffers[Classes * 2 + 3] = _classesBuffer;
        _boundBuffers[Classes * 2 + 4] = _batchBuffer;
        _boundBuffers[Classes * 2 + 5] = _probeBuffer;
        Rid hzbTexture = Hzb.Ready ? Hzb.Pyramid : _hzbStandIn;
        bool set1Changed = hzbTexture != _set1Hzb;
        _set1Hzb = hzbTexture;
        for (int i = 0; i < _boundBuffers.Length; i++)
        {
            if (_boundBuffers[i] != _set1Buffers[i])
            {
                _set1Buffers[i] = _boundBuffers[i];
                set1Changed = true;
            }
        }
        if (set1Changed || !rd.UniformSetIsValid(_set1[0]) || !rd.UniformSetIsValid(_set1[1]) || !rd.UniformSetIsValid(_set1[2]))
        {
            var uniforms = new Godot.Collections.Array<RDUniform>
            {
                Uniform(RenderingDevice.UniformType.StorageBuffer, 0, _chunkBuffer),
                Uniform(RenderingDevice.UniformType.StorageBuffer, 1, _pointsBuffer),
                Uniform(RenderingDevice.UniformType.StorageBuffer, 2, _countsBuffer),
                Uniform(RenderingDevice.UniformType.StorageBuffer, 3, _classesBuffer),
                Uniform(RenderingDevice.UniformType.StorageBuffer, 4, _cutBuffer),
                Uniform(RenderingDevice.UniformType.UniformBuffer, 12, _frameBuffer),
                Uniform(RenderingDevice.UniformType.StorageBuffer, 13, _batchBuffer),
                Uniform(RenderingDevice.UniformType.StorageBuffer, 14, _probeBuffer),
            };
            var hzbUniform = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = 15 };
            hzbUniform.AddId(_hzbSampler);
            hzbUniform.AddId(hzbTexture);
            uniforms.Add(hzbUniform);
            for (int c = 0; c < Classes; c++)
            {
                uniforms.Add(Uniform(RenderingDevice.UniformType.StorageBuffer, OutBinding(c), _boundBuffers[c]));
                uniforms.Add(Uniform(RenderingDevice.UniformType.StorageBuffer, CommandBinding(c), _boundBuffers[Classes + c]));
            }
            for (int pass = 0; pass < 3; pass++)
            {
                FreeSet(_set1[pass]);
                _set1[pass] = rd.UniformSetCreate(uniforms, _shader[pass], 1);
            }
        }
        return rd.UniformSetIsValid(_set1[0]) && rd.UniformSetIsValid(_set1[1]) && rd.UniformSetIsValid(_set1[2])
            && rd.UniformSetIsValid(_set0[0]) && rd.UniformSetIsValid(_set0[2]);
    }

    private void FreeSet(Rid set)
    {
        if (set.IsValid && _rd!.UniformSetIsValid(set))
            _rd.FreeRid(set);
    }

    private static RDUniform Uniform(RenderingDevice.UniformType type, int binding, Rid id)
    {
        var u = new RDUniform { UniformType = type, Binding = binding };
        u.AddId(id);
        return u;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        DetachHzb();
        Hzb.Release();
        foreach (Rid instance in _instance)
            RenderingServer.FreeRid(instance);
        foreach (Rid mm in _multiMesh)
            if (mm.IsValid)
                FreeMultiMesh(mm);
        RenderingServer.CallOnRenderThread(Callable.From(FreeGpu));
        _black.Dispose();
        _white.Dispose();
    }

    private void FreeGpu()
    {
        // Downloads still in flight (asked for on the last frames) then go nowhere.
        foreach (GpuReadback read in _drawnRead)
            read.Free();
        _behindTerrainRead.Free();
        if (_rd == null)
            return;
        // Freeing a shader frees its pipelines; freeing a buffer, its uniform sets.
        foreach (Rid rid in _shader)
            if (rid.IsValid)
                _rd.FreeRid(rid);
        foreach (Rid rid in new[] { _paramsBuffer, _frameBuffer, _chunkBuffer, _pointsBuffer, _countsBuffer, _classesBuffer, _batchBuffer, _probeBuffer, _cutBuffer, _hzbStandIn, _hzbSampler })
            if (rid.IsValid)
                _rd.FreeRid(rid);
        foreach (Rid rid in _samplers)
            if (rid.IsValid)
                _rd.FreeRid(rid);
        _rd = null;
    }
}
