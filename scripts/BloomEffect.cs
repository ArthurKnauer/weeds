using System;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// The rendering side of <see cref="Bloom"/>: a compositor effect run after the transparent
/// pass, last in the camera's list (after the motion blur, as Godot's glow was), on the HDR
/// image before tonemapping. <c>shaders/bloom_prefilter.glsl</c> keeps what is brighter than
/// the threshold at half resolution; <c>bloom_down.glsl</c> halves it <see cref="Levels"/> − 1
/// times; <c>bloom_up.glsl</c> adds the levels back up, each weighed and blurred (round, or wider across);
/// <c>bloom_composite.glsl</c> adds the sum to the image (a raster pass, as in
/// <see cref="SunShaftsEffect"/>: with MSAA the resolved image is only a colour attachment).
///
/// <see cref="_RenderCallback"/> runs on the render thread: <see cref="Bloom"/> hands it each
/// frame's values through <see cref="SetFrame"/>, under a lock.
/// </summary>
public partial class BloomEffect : CompositorEffect
{
    /// <summary>Levels from half resolution down: the last is 1/64 of the image's width.</summary>
    public const int Levels = 6;
    /// <summary>The levels <see cref="Bloom.Tight"/> weighs, from the finest: their glow stays within some 20 pixels.</summary>
    public const int TightLevels = 3;
    private const int Group = 8;
    private static readonly StringName Context = "bloom", RenderBuffers = "render_buffers", ColorName = "color";
    private static readonly StringName[] DownNames = Names("down", Levels), UpNames = Names("up", Levels - 1);

    /// <summary>One frame's bloom, as <see cref="Bloom"/> sets it.</summary>
    public readonly record struct Frame(float Threshold, float Knee, float Clamp, float Intensity, float Spread, float Tight);

    [StructLayout(LayoutKind.Sequential)]
    private struct PrefilterPush
    {
        public Vector2 InvSourceSize;
        public float Threshold, Knee, Clamp, Pad0, Pad1, Pad2;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DownPush
    {
        public Vector2 InvSourceSize, Pad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UpPush
    {
        public Vector2 InvCoarseSize;
        public float Spread, Weight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositePush
    {
        public Vector2 InvSize;
        public float Intensity, Pad;
    }

    private readonly object _lock = new();
    private Frame _frame;

    private RenderingDevice? _rd;
    private Rid _prefilterShader, _prefilterPipeline, _downShader, _downPipeline, _upShader, _upPipeline,
        _compositeShader, _compositePipeline, _linearSampler;
    private long _compositeFormat = -1; // framebuffer format _compositePipeline was made for
    private Vector2I _size;
    private readonly Vector2I[] _levelSizes = new Vector2I[Levels];
    // Reused every frame: a new array would be garbage each time.
    private readonly byte[] _prefilterPush = new byte[Marshal.SizeOf<PrefilterPush>()],
        _compositePush = new byte[Marshal.SizeOf<CompositePush>()];
    private readonly byte[][] _downPush = new byte[Levels][], _upPushes = new byte[Levels][];

    public BloomEffect()
    {
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedColor = true;
        for (int i = 0; i < Levels; i++)
        {
            _downPush[i] = new byte[Marshal.SizeOf<DownPush>()];
            _upPushes[i] = new byte[Marshal.SizeOf<UpPush>()];
        }
        RenderingServer.CallOnRenderThread(Callable.From(Initialize));
    }

    private static StringName[] Names(string prefix, int count)
    {
        var names = new StringName[count];
        for (int i = 0; i < count; i++)
            names[i] = $"{prefix}{i}";
        return names;
    }

    /// <summary>Called on the main thread once a frame; the next render uses these values.</summary>
    public void SetFrame(Frame frame)
    {
        lock (_lock)
            _frame = frame;
    }

    private void Initialize()
    {
        _rd = RenderingServer.GetRenderingDevice();
        if (_rd == null)
            return; // Compatibility renderer: no compute
        _prefilterShader = Compile("res://shaders/bloom_prefilter.glsl");
        _downShader = Compile("res://shaders/bloom_down.glsl");
        _upShader = Compile("res://shaders/bloom_up.glsl");
        _compositeShader = Compile("res://shaders/bloom_composite.glsl");
        _prefilterPipeline = _rd.ComputePipelineCreate(_prefilterShader);
        _downPipeline = _rd.ComputePipelineCreate(_downShader);
        _upPipeline = _rd.ComputePipelineCreate(_upShader);
        _linearSampler = _rd.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });
    }

    private Rid Compile(string path)
    {
        RDShaderSpirV spirv = GD.Load<RDShaderFile>(path).GetSpirV();
        foreach (string error in new[] { spirv.CompileErrorCompute, spirv.CompileErrorVertex, spirv.CompileErrorFragment })
            if (!string.IsNullOrEmpty(error))
                GD.PushError($"BloomEffect: {path}: {error}");
        return _rd!.ShaderCreateFromSpirV(spirv);
    }

    /// <summary>The composite's pipeline for this framebuffer format (made again if it changes):
    /// it adds its colour to the image and keeps the image's alpha.</summary>
    private Rid CompositePipeline(long format)
    {
        if (format == _compositeFormat && _compositePipeline.IsValid)
            return _compositePipeline;
        if (_compositePipeline.IsValid)
            _rd!.FreeRid(_compositePipeline);
        var blend = new RDPipelineColorBlendState();
        blend.Attachments.Add(new RDPipelineColorBlendStateAttachment
        {
            EnableBlend = true,
            SrcColorBlendFactor = RenderingDevice.BlendFactor.One, DstColorBlendFactor = RenderingDevice.BlendFactor.One,
            ColorBlendOp = RenderingDevice.BlendOperation.Add,
            SrcAlphaBlendFactor = RenderingDevice.BlendFactor.Zero, DstAlphaBlendFactor = RenderingDevice.BlendFactor.One,
            AlphaBlendOp = RenderingDevice.BlendOperation.Add,
        });
        _compositePipeline = _rd!.RenderPipelineCreate(_compositeShader, format, -1, RenderingDevice.RenderPrimitive.Triangles,
            new RDPipelineRasterizationState(), new RDPipelineMultisampleState(), new RDPipelineDepthStencilState(), blend);
        _compositeFormat = format;
        return _compositePipeline;
    }

    /// <summary>Frees the GPU resources (on the render thread); the effect draws nothing after.</summary>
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
        // Freeing a shader frees its pipelines too.
        foreach (Rid rid in new[] { _prefilterShader, _downShader, _upShader, _compositeShader, _linearSampler })
            if (rid.IsValid)
                _rd.FreeRid(rid);
        _rd = null;
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        Frame frame;
        lock (_lock)
            frame = _frame;
        if (frame.Intensity <= 0f || _rd == null || !_compositeShader.IsValid || !_prefilterPipeline.IsValid
            || !_downPipeline.IsValid || !_upPipeline.IsValid || effectCallbackType != (int)EffectCallbackTypeEnum.PostTransparent)
            return;
        // As in MotionBlurEffect: holding the buffers' wrapper makes Godot hand back the
        // same one; the per-frame render data wrapper is disposed at once.
        _buffers = renderData.GetRenderSceneBuffers();
        try
        {
            if (_buffers is RenderSceneBuffersRD buffers)
                Render(frame, buffers);
        }
        finally
        {
            renderData.Dispose();
        }
    }

    private void Render(Frame frame, RenderSceneBuffersRD buffers)
    {
        Vector2I size = buffers.GetInternalSize();
        if (size.X <= 0 || size.Y <= 0)
            return;
        EnsureTextures(buffers, size);

        Write(_prefilterPush, new PrefilterPush
        {
            InvSourceSize = new Vector2(1f / size.X, 1f / size.Y), Threshold = frame.Threshold, Knee = frame.Knee, Clamp = frame.Clamp,
        });
        for (int i = 1; i < Levels; i++)
        {
            Vector2I source = _levelSizes[i - 1];
            Write(_downPush[i], new DownPush { InvSourceSize = new Vector2(1f / source.X, 1f / source.Y) });
        }
        for (int i = 0; i + 1 < Levels; i++)
        {
            Vector2I coarse = _levelSizes[i + 1];
            Write(_upPushes[i], new UpPush { InvCoarseSize = new Vector2(1f / coarse.X, 1f / coarse.Y), Spread = frame.Spread, Weight = i < TightLevels ? frame.Tight : 1f });
        }
        // The up chain sums every level: divided by their number, the intensity is the share of
        // a bright texel's excess that glows (at Tight 1; more or less with the small levels' weight).
        Write(_compositePush, new CompositePush { InvSize = new Vector2(1f / size.X, 1f / size.Y), Intensity = frame.Intensity / Levels });

        int views = (int)buffers.GetViewCount();
        if (_views.Length != views)
            _views = new ViewBindings[views];
        for (int view = 0; view < views; view++)
        {
            ViewBindings b = Bind(buffers, view, views, size);
            Dispatch(_prefilterPipeline, b.PrefilterSet, _prefilterPush, _levelSizes[0]);
            for (int i = 1; i < Levels; i++)
                Dispatch(_downPipeline, b.DownSets[i], _downPush[i], _levelSizes[i]);
            for (int i = Levels - 2; i >= 0; i--)
                Dispatch(_upPipeline, b.UpSets[i], _upPushes[i], _levelSizes[i]);
            long list = _rd!.DrawListBegin(b.Framebuffer, RenderingDevice.DrawFlags.DefaultAll);
            _rd.DrawListBindRenderPipeline(list, CompositePipeline(_rd.FramebufferGetFormat(b.Framebuffer)));
            _rd.DrawListBindUniformSet(list, b.CompositeSet, 0);
            _rd.DrawListSetPushConstant(list, _compositePush, (uint)_compositePush.Length);
            _rd.DrawListDraw(list, false, 1, 3);
            _rd.DrawListEnd();
        }
    }

    private static void Write<T>(byte[] bytes, T value) where T : struct => MemoryMarshal.Write(bytes, in value);

    /// <summary>One view's uniform sets and framebuffer, made when its textures change:
    /// building them every frame would leave finalizable wrappers for the GC.</summary>
    private sealed class ViewBindings
    {
        public Rid Color, PrefilterSet, CompositeSet, Framebuffer;
        public readonly Rid[] DownSets = new Rid[Levels], UpSets = new Rid[Levels - 1];
        public Vector2I Size;
    }

    private ViewBindings[] _views = Array.Empty<ViewBindings>();
    private RenderSceneBuffers? _buffers;

    private ViewBindings Bind(RenderSceneBuffersRD buffers, int view, int views, Vector2I size)
    {
        // The texture itself when there is one view: the render graph orders our passes after
        // Godot's MSAA resolve only through the texture it resolves into.
        Rid color = views == 1 ? buffers.GetTexture(RenderBuffers, ColorName) : buffers.GetColorLayer((uint)view);
        ViewBindings? cached = _views[view];
        if (cached != null && cached.Color == color && cached.Size == size && Valid(cached))
            return cached;

        Rid Down(int i) => buffers.GetTextureSlice(Context, DownNames[i], (uint)view, 0, 1, 1);
        // The up chain's coarsest sum is the coarsest level itself.
        Rid Up(int i) => i == Levels - 1 ? Down(i) : buffers.GetTextureSlice(Context, UpNames[i], (uint)view, 0, 1, 1);
        var bindings = new ViewBindings { Color = color, Size = size };
        bindings.PrefilterSet = UniformSetCacheRD.GetCache(_prefilterShader, 0, new Godot.Collections.Array<RDUniform>
        {
            Sampler(0, color), Image(1, Down(0)),
        });
        for (int i = 1; i < Levels; i++)
            bindings.DownSets[i] = UniformSetCacheRD.GetCache(_downShader, 0, new Godot.Collections.Array<RDUniform>
            {
                Sampler(0, Down(i - 1)), Image(1, Down(i)),
            });
        for (int i = 0; i + 1 < Levels; i++)
            bindings.UpSets[i] = UniformSetCacheRD.GetCache(_upShader, 0, new Godot.Collections.Array<RDUniform>
            {
                Sampler(0, Up(i + 1)), Sampler(1, Down(i)), Image(2, Up(i)),
            });
        bindings.CompositeSet = UniformSetCacheRD.GetCache(_compositeShader, 0, new Godot.Collections.Array<RDUniform> { Sampler(0, Up(0)) });
        bindings.Framebuffer = FramebufferCacheRD.GetCacheMultipass(
            new Godot.Collections.Array<Rid> { color }, new Godot.Collections.Array<RDFramebufferPass>(), 1);
        _views[view] = bindings;
        return bindings;
    }

    private bool Valid(ViewBindings b)
    {
        if (!_rd!.UniformSetIsValid(b.PrefilterSet) || !_rd.UniformSetIsValid(b.CompositeSet))
            return false;
        for (int i = 1; i < Levels; i++)
            if (!_rd.UniformSetIsValid(b.DownSets[i]))
                return false;
        foreach (Rid set in b.UpSets)
            if (!_rd.UniformSetIsValid(set))
                return false;
        return true;
    }

    /// <summary>(Re)creates the level textures (half resolution, then halving) when the render size changes.</summary>
    private void EnsureTextures(RenderSceneBuffersRD buffers, Vector2I size)
    {
        if (buffers.HasTexture(Context, DownNames[0]) && size == _size)
            return;
        if (buffers.HasTexture(Context, DownNames[0]))
            buffers.ClearContext(Context);
        _size = size;
        const uint usage = (uint)(RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit);
        var level = size;
        for (int i = 0; i < Levels; i++)
        {
            level = new Vector2I(Math.Max(1, (level.X + 1) / 2), Math.Max(1, (level.Y + 1) / 2));
            _levelSizes[i] = level;
            buffers.CreateTexture(Context, DownNames[i], RenderingDevice.DataFormat.R16G16B16A16Sfloat, usage,
                RenderingDevice.TextureSamples.Samples1, level, buffers.GetViewCount(), 1, true, false);
            if (i < Levels - 1)
                buffers.CreateTexture(Context, UpNames[i], RenderingDevice.DataFormat.R16G16B16A16Sfloat, usage,
                    RenderingDevice.TextureSamples.Samples1, level, buffers.GetViewCount(), 1, true, false);
        }
    }

    private void Dispatch(Rid pipeline, Rid set, byte[] push, Vector2I size)
    {
        long list = _rd!.ComputeListBegin();
        _rd.ComputeListBindComputePipeline(list, pipeline);
        _rd.ComputeListBindUniformSet(list, set, 0);
        _rd.ComputeListSetPushConstant(list, push, (uint)push.Length);
        _rd.ComputeListDispatch(list, (uint)((size.X + Group - 1) / Group), (uint)((size.Y + Group - 1) / Group), 1);
        _rd.ComputeListEnd();
    }

    private static RDUniform Image(int binding, Rid texture)
    {
        var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = binding };
        uniform.AddId(texture);
        return uniform;
    }

    private RDUniform Sampler(int binding, Rid texture)
    {
        var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = binding };
        uniform.AddId(_linearSampler);
        uniform.AddId(texture);
        return uniform;
    }
}
