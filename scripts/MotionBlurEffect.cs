using System;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// The rendering side of <see cref="MotionBlur"/>: a compositor effect run
/// after the transparent pass, so alpha-pass materials blur too (the grass
/// with its near fade as MSAA coverage, the flower cards). It copies the
/// image into a mip chain (<c>shaders/motion_blur_mips.glsl</c>, compute),
/// then <c>shaders/motion_blur.glsl</c> draws a full-screen triangle into the
/// image that smears every pixel along its screen motion since last frame,
/// from the depth buffer and last frame's camera. A raster pass, because with
/// MSAA the resolved image (Godot resolves before this effect) is only a
/// colour attachment, not a storage image.
///
/// <see cref="_RenderCallback"/> runs on the render thread: <see cref="MotionBlur"/>
/// hands it each frame's values through <see cref="SetFrame"/>, under a lock.
/// It does nothing while the camera stands still, so a still view renders
/// exactly as without it.
/// </summary>
public partial class MotionBlurEffect : CompositorEffect
{
    /// <summary>Most mip levels the blur reads: log2(longest blur / 2 taps), with room to spare.</summary>
    private const int MaxMips = 8;
    private const int Group = 8;
    private static readonly StringName Context = "motion_blur", SourceName = "source",
        RenderBuffers = "render_buffers", ColorName = "color", DepthName = "depth";

    /// <summary>One frame's blur, as <see cref="MotionBlur"/> sets it.</summary>
    public readonly record struct Frame(
        Transform3D PreviousCamera, bool Moving, float BlurScale, float MaxBlurPixels, int Samples, float HighlightKnee);

    private readonly object _lock = new();
    private Frame _frame;

    private RenderingDevice? _rd;
    private Rid _blurShader, _blurPipeline, _mipShader, _mipPipeline, _linearSampler, _nearestSampler, _params;
    private long _blurFormat = -1; // framebuffer format _blurPipeline was made for
    private Vector2I _size;
    private int _mips;

    [StructLayout(LayoutKind.Sequential)]
    private struct Params
    {
        public Projection InvProjection, Reproject;
        public Vector4 Size, Settings;
    }

    public MotionBlurEffect()
    {
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedColor = true;
        AccessResolvedDepth = true;
        RenderingServer.CallOnRenderThread(Callable.From(Initialize));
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
        _blurShader = Compile("res://shaders/motion_blur.glsl");
        _mipShader = Compile("res://shaders/motion_blur_mips.glsl");
        _mipPipeline = _rd.ComputePipelineCreate(_mipShader);
        _linearSampler = _rd.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear,
            MipFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });
        _nearestSampler = _rd.SamplerCreate(new RDSamplerState
        {
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });
        _params = _rd.UniformBufferCreate((uint)Marshal.SizeOf<Params>());
    }

    private Rid Compile(string path)
    {
        RDShaderSpirV spirv = GD.Load<RDShaderFile>(path).GetSpirV();
        foreach (string error in new[] { spirv.CompileErrorCompute, spirv.CompileErrorVertex, spirv.CompileErrorFragment })
            if (!string.IsNullOrEmpty(error))
                GD.PushError($"MotionBlurEffect: {path}: {error}");
        return _rd!.ShaderCreateFromSpirV(spirv);
    }

    /// <summary>The blur's pipeline for this framebuffer format (made again if it changes).</summary>
    private Rid BlurPipeline(long format)
    {
        if (format == _blurFormat && _blurPipeline.IsValid)
            return _blurPipeline;
        if (_blurPipeline.IsValid)
            _rd!.FreeRid(_blurPipeline);
        var blend = new RDPipelineColorBlendState();
        blend.Attachments.Add(new RDPipelineColorBlendStateAttachment());
        _blurPipeline = _rd!.RenderPipelineCreate(_blurShader, format, -1, RenderingDevice.RenderPrimitive.Triangles,
            new RDPipelineRasterizationState(), new RDPipelineMultisampleState(), new RDPipelineDepthStencilState(), blend);
        _blurFormat = format;
        return _blurPipeline;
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
        foreach (Rid rid in new[] { _blurShader, _mipShader, _linearSampler, _nearestSampler, _params })
            if (rid.IsValid)
                _rd.FreeRid(rid);
        _rd = null;
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        Frame frame;
        lock (_lock)
            frame = _frame;
        if (!frame.Moving || _rd == null || !_blurShader.IsValid || !_mipPipeline.IsValid
            || effectCallbackType != (int)EffectCallbackTypeEnum.PostTransparent)
            return;
        // Godot wraps native objects in new, finalizable C# objects. The buffers live
        // as long as the viewport: holding their wrapper makes Godot hand back the
        // same one. The scene data and the render data are new every frame:
        // disposing their wrappers at once keeps them off the finalizer queue
        // (R7b in docs/todo.md: finalizable garbage ends in GC hitches).
        _buffers = renderData.GetRenderSceneBuffers();
        RenderSceneData? sceneWrapper = renderData.GetRenderSceneData();
        try
        {
            if (_buffers is RenderSceneBuffersRD buffers && sceneWrapper is RenderSceneDataRD scene)
                Render(frame, buffers, scene);
        }
        finally
        {
            sceneWrapper?.Dispose();
            renderData.Dispose();
        }
    }

    private void Render(Frame frame, RenderSceneBuffersRD buffers, RenderSceneDataRD scene)
    {
        Vector2I size = buffers.GetInternalSize();
        if (size.X <= 0 || size.Y <= 0)
            return;
        EnsureSource(buffers, size);

        // Already as Godot renders with it (reverse Z in [0, 1], its y flip): the
        // inverse rebuilds view positions from the depth buffer.
        Projection projection = scene.GetCamProjection();
        Projection reproject = projection * new Projection(frame.PreviousCamera.AffineInverse() * scene.GetCamTransform());
        var data = new Params
        {
            InvProjection = projection.Inverse(),
            Reproject = reproject,
            Size = new Vector4(size.X, size.Y, 1f / size.X, 1f / size.Y),
            Settings = new Vector4(frame.BlurScale, frame.MaxBlurPixels, frame.Samples, frame.HighlightKnee),
        };
        _rd!.BufferUpdate(_params, 0, (uint)Marshal.SizeOf<Params>(), MemoryMarshal.AsBytes(new ReadOnlySpan<Params>(in data)));

        int views = (int)buffers.GetViewCount();
        if (_views.Length != views)
            _views = new ViewBindings[views];
        for (int view = 0; view < views; view++)
        {
            ViewBindings bindings = Bind(buffers, view, views, size);
            Vector2I levelSize = size;
            for (int mip = 0; mip < _mips; mip++)
            {
                Dispatch(_mipPipeline, bindings.MipSets[mip], levelSize);
                levelSize = new Vector2I(Math.Max(levelSize.X / 2, 1), Math.Max(levelSize.Y / 2, 1));
            }
            long list = _rd!.DrawListBegin(bindings.Framebuffer, RenderingDevice.DrawFlags.DefaultAll);
            _rd.DrawListBindRenderPipeline(list, BlurPipeline(_rd.FramebufferGetFormat(bindings.Framebuffer)));
            _rd.DrawListBindUniformSet(list, bindings.BlurSet, 0);
            _rd.DrawListDraw(list, false, 1, 3);
            _rd.DrawListEnd();
        }
    }

    /// <summary>One view's uniform sets and framebuffer, made when its textures change:
    /// building them every frame would leave finalizable wrappers for the GC.</summary>
    private sealed class ViewBindings
    {
        public Rid Color, Depth, BlurSet, Framebuffer;
        public Vector2I Size;
        public Rid[] MipSets = Array.Empty<Rid>();
    }

    private ViewBindings[] _views = Array.Empty<ViewBindings>();
    private RenderSceneBuffers? _buffers;

    // A loop, not Array.TrueForAll: a method-group delegate would be a new object every frame.
    private bool AllValid(ViewBindings bindings)
    {
        if (!_rd!.UniformSetIsValid(bindings.BlurSet))
            return false;
        foreach (Rid set in bindings.MipSets)
            if (!_rd.UniformSetIsValid(set))
                return false;
        return true;
    }

    private ViewBindings Bind(RenderSceneBuffersRD buffers, int view, int views, Vector2I size)
    {
        // The textures themselves when there is one view: the render graph orders our
        // passes after Godot's MSAA resolve only through the texture it resolves into.
        Rid color = views == 1 ? buffers.GetTexture(RenderBuffers, ColorName) : buffers.GetColorLayer((uint)view);
        Rid depth = views == 1 ? buffers.GetTexture(RenderBuffers, DepthName) : buffers.GetDepthLayer((uint)view);
        ViewBindings? cached = _views[view];
        if (cached != null && cached.Color == color && cached.Depth == depth && cached.Size == size
            && cached.MipSets.Length == _mips && AllValid(cached))
            return cached;

        // The source mip chain: level 0 copied from the image, then each from the last.
        var bindings = new ViewBindings { Color = color, Depth = depth, Size = size, MipSets = new Rid[_mips] };
        for (int mip = 0; mip < _mips; mip++)
        {
            Rid from = mip == 0 ? color : buffers.GetTextureSlice(Context, SourceName, (uint)view, (uint)mip - 1, 1, 1);
            Rid to = buffers.GetTextureSlice(Context, SourceName, (uint)view, (uint)mip, 1, 1);
            bindings.MipSets[mip] = UniformSetCacheRD.GetCache(_mipShader, 0,
                new Godot.Collections.Array<RDUniform> { Sampler(0, _linearSampler, from), Image(1, to) });
        }
        Rid source = buffers.GetTextureSlice(Context, SourceName, (uint)view, 0, 1, (uint)_mips);
        var paramsUniform = new RDUniform { UniformType = RenderingDevice.UniformType.UniformBuffer, Binding = 2 };
        paramsUniform.AddId(_params);
        bindings.BlurSet = UniformSetCacheRD.GetCache(_blurShader, 0, new Godot.Collections.Array<RDUniform>
        {
            Sampler(0, _linearSampler, source), Sampler(1, _nearestSampler, depth), paramsUniform,
        });
        bindings.Framebuffer = FramebufferCacheRD.GetCacheMultipass(
            new Godot.Collections.Array<Rid> { color }, new Godot.Collections.Array<RDFramebufferPass>(), 1);
        _views[view] = bindings;
        return bindings;
    }

    /// <summary>(Re)creates the source mip chain when the render size changes.</summary>
    private void EnsureSource(RenderSceneBuffersRD buffers, Vector2I size)
    {
        if (buffers.HasTexture(Context, SourceName) && size == _size)
            return;
        if (buffers.HasTexture(Context, SourceName))
            buffers.ClearContext(Context);
        _size = size;
        _mips = Math.Min(MaxMips, (int)Math.Floor(Math.Log2(Math.Max(size.X, size.Y))) + 1);
        const uint usage = (uint)(RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit);
        buffers.CreateTexture(Context, SourceName, RenderingDevice.DataFormat.R16G16B16A16Sfloat, usage,
            RenderingDevice.TextureSamples.Samples1, size, buffers.GetViewCount(), (uint)_mips, true, false);
    }

    private void Dispatch(Rid pipeline, Rid set, Vector2I size)
    {
        long list = _rd!.ComputeListBegin();
        _rd.ComputeListBindComputePipeline(list, pipeline);
        _rd.ComputeListBindUniformSet(list, set, 0);
        _rd.ComputeListDispatch(list, (uint)((size.X + Group - 1) / Group), (uint)((size.Y + Group - 1) / Group), 1);
        _rd.ComputeListEnd();
    }

    private static RDUniform Image(int binding, Rid texture)
    {
        var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = binding };
        uniform.AddId(texture);
        return uniform;
    }

    private static RDUniform Sampler(int binding, Rid sampler, Rid texture)
    {
        var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = binding };
        uniform.AddId(sampler);
        uniform.AddId(texture);
        return uniform;
    }
}
