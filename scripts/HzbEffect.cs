using System;
using System.Threading;
using Godot;

namespace Meadow;

/// <summary>
/// Occlusion culling (O, <see cref="GrassGpuField.Occlusion"/>): a compositor effect after the transparent pass
/// that reduces the depth buffer to a farthest-depth mip chain (a Hi-Z / HZB
/// pyramid, <c>shaders/hzb_reduce.glsl</c>) and keeps it with the view-projection
/// it was rendered with. The next frame's grass culling
/// (<see cref="GrassGpuField"/>, pass 1) tests each plant's sphere against it.
/// The depth then holds everything the depth prepass drew: the terrain, the
/// boulders and the grass itself (its <c>depth_prepass_alpha</c>), so grass can
/// hide grass.
///
/// Everything here runs on the render thread: <see cref="_RenderCallback"/>
/// builds the pyramid, and <see cref="GrassGpuField"/> reads it in its dispatch,
/// which the render thread runs before the next frame draws.
///
/// The HZB view (Shift+H, <see cref="HzbOverlay"/>) shows one level of the
/// pyramid: <c>shaders/hzb_view.glsl</c> draws it into <see cref="ViewTexture"/>
/// each frame while <see cref="ViewLevel"/> is set, frozen or not.
/// </summary>
public partial class HzbEffect : CompositorEffect
{
    /// <summary>GPU timestamp before the reduction; the next one ends it.</summary>
    public const string TimestampName = "HZB build";
    private const string TimestampEnd = "<HZB build";
    private const int Group = 8;
    /// <summary>Tile and levels per dispatch of <c>hzb_reduce.glsl</c> (its TILE and LEVELS).</summary>
    private const int ReduceTile = 16, LevelsPerDispatch = 5;

    /// <summary>Main thread: the pyramid stops updating (frozen culling keeps the view it was built for).</summary>
    public volatile bool Frozen;

    /// <summary>Main thread: the pyramid level the HZB view shows, or -1 for none.</summary>
    public volatile int ViewLevel = -1;

    /// <summary>Size of <see cref="ViewTexture"/> (16:9; other aspects are stretched).</summary>
    public static readonly Vector2I ViewSize = new(480, 270);

    /// <summary>The HZB view's image (RGBA8, <see cref="ViewSize"/>), made on the render thread;
    /// invalid until then. Lives as long as the effect.</summary>
    public Rid ViewTexture
    {
        get { lock (_viewLock) return _viewTexture; }
        private set { lock (_viewLock) _viewTexture = value; }
    }
    private Rid _viewTexture;
    private readonly object _viewLock = new();

    /// <summary>Render thread: the world origin offset of the frame about to render
    /// (<see cref="GrassGpuField"/> sets it in its dispatch, which runs first).</summary>
    public Vector2I CurrentOffset;

    /// <summary>Render thread: the pyramid (all levels), or an invalid RID before the first build.</summary>
    public Rid Pyramid { get; private set; }
    /// <summary>Render thread: mip levels of <see cref="Pyramid"/>.</summary>
    public int Levels { get; private set; }
    /// <summary>Render thread: size of level 0 (half the render size, rounded up).</summary>
    public Vector2I Size0 { get; private set; }
    /// <summary>Render thread: the view-projection (scene space, as Godot renders: reverse Z, y flip) of the build.</summary>
    public Projection ViewProjection { get; private set; }
    /// <summary>Render thread: the view matrix alone of the build (scene space).</summary>
    public Projection View { get; private set; }
    /// <summary>Render thread: the projection alone of the build (reverse Z, y flip).</summary>
    public Projection CameraProjection { get; private set; }
    /// <summary>Render thread: the world origin offset the pyramid's scene space had.</summary>
    public Vector2I Offset { get; private set; }
    /// <summary>Render thread: whether <see cref="Pyramid"/> holds a finished build.</summary>
    public bool Ready { get; private set; }

    /// <summary>Pyramids built so far (written on the render thread, read anywhere).</summary>
    public int Builds => Volatile.Read(ref _builds);
    private int _builds;

    private RenderingDevice? _rd;
    private Rid _shader, _pipeline, _sampler, _viewShader, _viewPipeline, _viewSet;
    private Projection _inverseProjection;
    private readonly byte[] _push = new byte[80];
    private Rid _depth;
    private RenderSceneBuffers? _buffers;
    private Vector2I _renderSize;
    private Rid[] _slices = Array.Empty<Rid>();
    private Rid[] _sets = Array.Empty<Rid>(); // one per reduce dispatch
    private readonly byte[] _reducePush = new byte[16];
    private Vector2I[] _levelSizes = Array.Empty<Vector2I>();

    public HzbEffect()
    {
        // After the transparent pass: with MSAA, Godot's forward renderer
        // resolves the depth there for every frame anyway. Earlier callbacks
        // that read resolved depth add their own resolves (PostOpaque: two,
        // ~0.10 ms; docs/perf/2026-10-19-hzb-post-transparent). Reading the
        // MSAA depth here instead (every sample) cost 0.28 ms.
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedDepth = true;
        RenderingServer.CallOnRenderThread(Callable.From(Initialize));
    }

    private void Initialize()
    {
        _rd = RenderingServer.GetRenderingDevice();
        if (_rd == null)
            return;
        if (!Compile("res://shaders/hzb_reduce.glsl", out _shader, out _pipeline))
            return;
        _sampler = _rd.SamplerCreate(new RDSamplerState
        {
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });

        RDShaderSpirV view = GD.Load<RDShaderFile>("res://shaders/hzb_view.glsl").GetSpirV();
        if (!string.IsNullOrEmpty(view.CompileErrorCompute))
        {
            GD.PushError($"HzbEffect: hzb_view.glsl: {view.CompileErrorCompute}");
            return;
        }
        _viewShader = _rd.ShaderCreateFromSpirV(view);
        _viewPipeline = _rd.ComputePipelineCreate(_viewShader);
        Rid texture = _rd.TextureCreate(new RDTextureFormat
        {
            Width = (uint)ViewSize.X, Height = (uint)ViewSize.Y, Format = RenderingDevice.DataFormat.R8G8B8A8Unorm,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit,
        }, new RDTextureView());
        ViewTexture = texture;
    }

    private bool Compile(string path, out Rid shader, out Rid pipeline)
    {
        shader = pipeline = default;
        RDShaderSpirV spirv = GD.Load<RDShaderFile>(path).GetSpirV();
        if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
        {
            GD.PushError($"HzbEffect: {path}: {spirv.CompileErrorCompute}");
            return false;
        }
        shader = _rd!.ShaderCreateFromSpirV(spirv);
        pipeline = _rd.ComputePipelineCreate(shader);
        return true;
    }

    /// <summary>Frees the GPU resources (on the render thread); the effect does nothing after.</summary>
    public void Release()
    {
        Enabled = false;
        RenderingServer.CallOnRenderThread(Callable.From(FreeResources));
    }

    private void FreeResources()
    {
        _buffers = null;
        if (_rd == null)
            return;
        FreePyramid();
        // Freeing a shader frees its pipelines too.
        foreach (Rid rid in new[] { _shader, _viewShader, _sampler, ViewTexture })
            if (rid.IsValid)
                _rd.FreeRid(rid);
        _rd = null;
    }

    // Freeing the pyramid frees its slices and the uniform sets that use them.
    private void FreePyramid()
    {
        Ready = false;
        if (Pyramid.IsValid)
            _rd!.FreeRid(Pyramid);
        Pyramid = default;
        _viewSet = default;
        _slices = Array.Empty<Rid>();
        _sets = Array.Empty<Rid>();
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        // As in MotionBlurEffect: holding the buffers' wrapper makes Godot hand back the
        // same one; the scene and render data are new every frame and disposed at once.
        _buffers = renderData.GetRenderSceneBuffers();
        RenderSceneData? sceneWrapper = renderData.GetRenderSceneData();
        try
        {
            if (_rd != null && _pipeline.IsValid && effectCallbackType == (int)EffectCallbackTypeEnum.PostTransparent
                && _buffers is RenderSceneBuffersRD buffers && sceneWrapper is RenderSceneDataRD scene && buffers.GetViewCount() == 1)
            {
                if (!Frozen)
                    Build(buffers, scene);
                if (ViewLevel >= 0 && Ready && _viewPipeline.IsValid)
                    DrawView();
            }
        }
        finally
        {
            sceneWrapper?.Dispose();
            renderData.Dispose();
        }
    }

    private void Build(RenderSceneBuffersRD buffers, RenderSceneDataRD scene)
    {
        Vector2I size = buffers.GetInternalSize();
        if (size.X <= 0 || size.Y <= 0)
            return;
        // The resolved depth (AccessResolvedDepth), or the depth buffer itself without MSAA.
        Rid depth = buffers.GetDepthTexture(false);
        if (size != _renderSize || depth != _depth || !AllSetsValid())
            Bind(size, depth);

        _rd!.CaptureTimestamp(TimestampName);
        // Each dispatch writes up to LevelsPerDispatch levels (the first from the depth or
        // the level above it, the rest through shared memory): 2 dispatches at 1080p, not 10.
        for (int d = 0; d < _sets.Length; d++)
        {
            int first = d * LevelsPerDispatch;
            Vector2I s = _levelSizes[first];
            BitConverter.TryWriteBytes(_reducePush.AsSpan(0), Math.Min(LevelsPerDispatch, Levels - first));
            BitConverter.TryWriteBytes(_reducePush.AsSpan(4), d == 0 ? 1 : 0);
            long list = _rd.ComputeListBegin();
            _rd.ComputeListBindComputePipeline(list, _pipeline);
            _rd.ComputeListBindUniformSet(list, _sets[d], 0);
            _rd.ComputeListSetPushConstant(list, _reducePush, (uint)_reducePush.Length);
            _rd.ComputeListDispatch(list, (uint)((s.X + ReduceTile - 1) / ReduceTile), (uint)((s.Y + ReduceTile - 1) / ReduceTile), 1);
            _rd.ComputeListEnd();
        }
        _rd.CaptureTimestamp(TimestampEnd);

        Projection projection = scene.GetCamProjection();
        View = new Projection(scene.GetCamTransform().AffineInverse());
        CameraProjection = projection;
        ViewProjection = projection * View;
        _inverseProjection = projection.Inverse();
        Offset = CurrentOffset;
        Ready = true;
        Interlocked.Increment(ref _builds);
    }

    private void DrawView()
    {
        RenderingDevice rd = _rd!;
        if (!rd.UniformSetIsValid(_viewSet))
        {
            var source = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = 0 };
            source.AddId(_sampler);
            source.AddId(Pyramid);
            var destination = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 1 };
            destination.AddId(ViewTexture);
            _viewSet = rd.UniformSetCreate(new Godot.Collections.Array<RDUniform> { source, destination }, _viewShader, 0);
        }
        // Push constant: the inverse projection (column-major), then the level.
        Span<float> push = stackalloc float[20];
        for (int c = 0; c < 4; c++)
            for (int r = 0; r < 4; r++)
                push[c * 4 + r] = _inverseProjection[c][r];
        byte[] bytes = _push;
        System.Runtime.InteropServices.MemoryMarshal.AsBytes(push).CopyTo(bytes);
        BitConverter.TryWriteBytes(bytes.AsSpan(64), Math.Min(ViewLevel, Levels - 1));
        long list = rd.ComputeListBegin();
        rd.ComputeListBindComputePipeline(list, _viewPipeline);
        rd.ComputeListBindUniformSet(list, _viewSet, 0);
        rd.ComputeListSetPushConstant(list, bytes, (uint)bytes.Length);
        rd.ComputeListDispatch(list, (uint)((ViewSize.X + Group - 1) / Group), (uint)((ViewSize.Y + Group - 1) / Group), 1);
        rd.ComputeListEnd();
    }

    private bool AllSetsValid()
    {
        foreach (Rid set in _sets)
            if (!_rd!.UniformSetIsValid(set))
                return false;
        return _sets.Length > 0;
    }

    /// <summary>(Re)creates the pyramid and its per-dispatch sets for this render size and depth texture.</summary>
    private void Bind(Vector2I size, Rid depth)
    {
        FreePyramid();
        _renderSize = size;
        _depth = depth;
        Size0 = new Vector2I((size.X + 1) / 2, (size.Y + 1) / 2);
        Levels = (int)Math.Floor(Math.Log2(Math.Max(Size0.X, Size0.Y))) + 1;
        _levelSizes = new Vector2I[Levels];
        Vector2I s = Size0;
        for (int level = 0; level < Levels; level++)
        {
            _levelSizes[level] = s;
            s = new Vector2I(Math.Max((s.X + 1) / 2, 1), Math.Max((s.Y + 1) / 2, 1));
        }

        var format = new RDTextureFormat
        {
            Width = (uint)Size0.X, Height = (uint)Size0.Y, Mipmaps = (uint)Levels,
            Format = RenderingDevice.DataFormat.R32Sfloat,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit,
        };
        Pyramid = _rd!.TextureCreate(format, new RDTextureView());
        _slices = new Rid[Levels];
        for (int level = 0; level < Levels; level++)
            _slices[level] = _rd.TextureCreateSharedFromSlice(new RDTextureView(), Pyramid, 0, (uint)level, 1, RenderingDevice.TextureSliceType.Slice2D);
        _sets = new Rid[(Levels + LevelsPerDispatch - 1) / LevelsPerDispatch];
        for (int d = 0; d < _sets.Length; d++)
        {
            int first = d * LevelsPerDispatch;
            var source = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = 0 };
            source.AddId(_sampler);
            source.AddId(first == 0 ? depth : _slices[first - 1]);
            // The shader's image array always has LevelsPerDispatch entries: past the last
            // level the last one repeats (the shader writes only `levels` of them).
            var destination = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 1 };
            for (int k = 0; k < LevelsPerDispatch; k++)
                destination.AddId(_slices[Math.Min(first + k, Levels - 1)]);
            _sets[d] = _rd.UniformSetCreate(new Godot.Collections.Array<RDUniform> { source, destination }, _shader, 0);
        }
    }
}
