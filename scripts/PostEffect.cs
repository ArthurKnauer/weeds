using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// What the camera's full-screen effects share (<see cref="SunShaftsEffect"/>, <see cref="MotionBlurEffect"/>,
/// <see cref="BloomEffect"/>, <see cref="PurkinjeEffect"/>): compositor effects run after the transparent pass, on the
/// HDR image before tonemapping. Each makes compute passes of its own and ends with a full-screen triangle drawn into
/// the image: a raster pass, because with MSAA the resolved image (Godot resolves before these effects) is only a
/// colour attachment, not a storage image.
///
/// <see cref="_RenderCallback"/> and everything it calls run on the render thread; the nodes hand over each frame's
/// values from the main thread through a <see cref="Handover{T}"/>.
/// </summary>
public abstract partial class PostEffect : CompositorEffect
{
    private const int Group = 8; // the compute shaders' local size
    private static readonly StringName RenderBuffers = "render_buffers", ColorName = "color", DepthName = "depth";

    /// <summary>A value the main thread sets and the render thread reads.</summary>
    protected sealed class Handover<T> where T : struct
    {
        private readonly object _lock = new();
        private T _value;

        public void Set(T value)
        {
            lock (_lock)
                _value = value;
        }

        public T Get()
        {
            lock (_lock)
                return _value;
        }
    }

    /// <summary>One view's uniform sets and framebuffer, made when its textures change:
    /// building them every frame would leave finalizable wrappers for the GC.</summary>
    protected sealed class ViewBindings
    {
        public Rid Color, Depth, Framebuffer;
        public Vector2I Size;
        public Rid[] Sets = Array.Empty<Rid>();
    }

    /// <summary>The rendering device; null before <see cref="Create"/>, after <see cref="Release"/> and with the
    /// Compatibility renderer (no compute).</summary>
    protected RenderingDevice? Rd { get; private set; }
    /// <summary>Clamped to the edge, without filtering between mip levels.</summary>
    protected Rid LinearSampler { get; private set; }
    protected Rid NearestSampler { get; private set; }

    private readonly List<Rid> _owned = new();
    private bool _complete;
    private Rid _drawShader, _drawPipeline;
    private bool _drawAdds;
    private long _drawFormat = -1; // framebuffer format _drawPipeline was made for
    private Vector2I _size;
    private ViewBindings[] _views = Array.Empty<ViewBindings>();
    private RenderSceneBuffers? _buffers;

    protected PostEffect()
    {
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedColor = true;
        AccessResolvedDepth = ReadsDepth;
        RenderingServer.CallOnRenderThread(Callable.From(Initialize));
    }

    /// <summary>Whether the effect reads the depth buffer and the camera; constant.</summary>
    protected virtual bool ReadsDepth => true;

    /// <summary>Makes the shaders and pipelines, through <see cref="Compute"/>, <see cref="DrawWith"/> and <see cref="Own"/>.</summary>
    protected abstract void Create();

    /// <summary>Fetches the frame's values; false when there is nothing to draw.</summary>
    protected abstract bool TakeFrame();

    /// <summary>Draws the effect. <paramref name="scene"/> is null only without <see cref="ReadsDepth"/>.</summary>
    protected abstract void Render(RenderSceneBuffersRD buffers, RenderSceneData? scene, Vector2I size);

    /// <summary>One view's uniform sets, in the effect's own order.</summary>
    protected abstract Rid[] MakeSets(RenderSceneBuffersRD buffers, uint view, Rid color, Rid depth);

    /// <summary>Adds the effect to the camera's list: last, or <paramref name="first"/>.</summary>
    public void AddTo(Camera3D camera, bool first = false)
    {
        camera.Compositor ??= new Compositor();
        var effects = new Godot.Collections.Array<CompositorEffect>(camera.Compositor.CompositorEffects);
        effects.Insert(first ? 0 : effects.Count, this);
        camera.Compositor.CompositorEffects = effects;
    }

    /// <summary>Takes the effect out of the camera's list and frees its GPU resources. The compositor
    /// outlives the effect's node only if the camera does; either way the effect ends here.</summary>
    public void RemoveFrom(Camera3D camera)
    {
        if (camera.Compositor is { } compositor)
        {
            var effects = compositor.CompositorEffects;
            effects.Remove(this);
            compositor.CompositorEffects = effects;
        }
        Release();
    }

    /// <summary>Frees the GPU resources (on the render thread); the effect draws nothing after.</summary>
    private void Release()
    {
        Enabled = false;
        RenderingServer.CallOnRenderThread(Callable.From(FreeResources));
    }

    private void Initialize()
    {
        Rd = RenderingServer.GetRenderingDevice();
        if (Rd == null)
            return;
        LinearSampler = Own(Rd.SamplerCreate(ClampedSampler(RenderingDevice.SamplerFilter.Linear)));
        NearestSampler = Own(Rd.SamplerCreate(ClampedSampler(RenderingDevice.SamplerFilter.Nearest)));
        _complete = true;
        Create();
    }

    protected static RDSamplerState ClampedSampler(RenderingDevice.SamplerFilter filter) => new()
    {
        MinFilter = filter, MagFilter = filter,
        RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
    };

    private void FreeResources()
    {
        _buffers = null;
        if (Rd == null)
            return;
        // Freeing a shader frees its pipelines too.
        foreach (Rid rid in _owned)
            Rd.FreeRid(rid);
        _owned.Clear();
        Rd = null;
    }

    /// <summary>Frees <paramref name="rid"/> with the effect; without a valid one the effect draws nothing.</summary>
    protected Rid Own(Rid rid)
    {
        if (rid.IsValid)
            _owned.Add(rid);
        else
            _complete = false;
        return rid;
    }

    private Rid Compile(string path)
    {
        RDShaderSpirV spirv = GD.Load<RDShaderFile>(path).GetSpirV();
        foreach (string error in new[] { spirv.CompileErrorCompute, spirv.CompileErrorVertex, spirv.CompileErrorFragment })
            if (!string.IsNullOrEmpty(error))
                GD.PushError($"{GetType().Name}: {path}: {error}");
        return Own(Rd!.ShaderCreateFromSpirV(spirv));
    }

    /// <summary>A compute shader and its pipeline.</summary>
    protected (Rid Shader, Rid Pipeline) Compute(string path)
    {
        Rid shader = Compile(path);
        Rid pipeline = shader.IsValid ? Rd!.ComputePipelineCreate(shader) : default;
        _complete &= pipeline.IsValid;
        return (shader, pipeline);
    }

    /// <summary>The shader <see cref="Draw"/> draws the image with: it replaces the image, or
    /// <paramref name="adds"/> its colour to it and keeps the image's alpha.</summary>
    protected Rid DrawWith(string path, bool adds)
    {
        _drawAdds = adds;
        return _drawShader = Compile(path);
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        // Godot wraps native objects in new, finalizable C# objects. The buffers live
        // as long as the viewport: holding their wrapper makes Godot hand back the
        // same one. The scene data and the render data are new every frame:
        // disposing their wrappers at once keeps them off the finalizer queue
        // (R7b in docs/done.md: finalizable garbage ends in GC hitches).
        RenderSceneData? scene = null;
        try
        {
            if (Rd == null || !_complete || effectCallbackType != (int)EffectCallbackTypeEnum.PostTransparent || !TakeFrame())
                return;
            _buffers = renderData.GetRenderSceneBuffers();
            if (ReadsDepth)
                scene = renderData.GetRenderSceneData();
            if (_buffers is not RenderSceneBuffersRD buffers || (ReadsDepth && scene == null))
                return;
            Vector2I size = buffers.GetInternalSize();
            if (size.X > 0 && size.Y > 0)
                Render(buffers, scene, size);
        }
        finally
        {
            scene?.Dispose();
            renderData.Dispose();
        }
    }

    /// <summary>Whether the effect's own textures have to be made (again), as the render size changed; the old ones
    /// are gone then. <paramref name="name"/> is one of them.</summary>
    protected bool NeedsTextures(RenderSceneBuffersRD buffers, StringName context, StringName name, Vector2I size)
    {
        bool has = buffers.HasTexture(context, name);
        if (has && size == _size)
            return false;
        if (has)
            buffers.ClearContext(context);
        _size = size;
        return true;
    }

    /// <summary>An HDR texture of the effect's own, for every view.</summary>
    protected static void MakeTexture(RenderSceneBuffersRD buffers, StringName context, StringName name, Vector2I size, int mips = 1)
    {
        const uint usage = (uint)(RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit);
        buffers.CreateTexture(context, name, RenderingDevice.DataFormat.R16G16B16A16Sfloat, usage,
            RenderingDevice.TextureSamples.Samples1, size, buffers.GetViewCount(), (uint)mips, true, false);
    }

    /// <summary>How many views to draw; call before <see cref="Bind"/>.</summary>
    protected int PrepareViews(RenderSceneBuffersRD buffers)
    {
        int views = (int)buffers.GetViewCount();
        if (_views.Length != views)
            _views = new ViewBindings[views];
        return views;
    }

    protected ViewBindings Bind(RenderSceneBuffersRD buffers, int view, Vector2I size)
    {
        // The textures themselves when there is one view: the render graph orders our
        // passes after Godot's MSAA resolve only through the texture it resolves into.
        bool single = _views.Length == 1;
        Rid color = single ? buffers.GetTexture(RenderBuffers, ColorName) : buffers.GetColorLayer((uint)view);
        Rid depth = !ReadsDepth ? default : single ? buffers.GetTexture(RenderBuffers, DepthName) : buffers.GetDepthLayer((uint)view);
        ViewBindings? cached = _views[view];
        if (cached != null && cached.Color == color && cached.Depth == depth && cached.Size == size && AllValid(cached.Sets))
            return cached;
        return _views[view] = new ViewBindings
        {
            Color = color, Depth = depth, Size = size,
            Sets = MakeSets(buffers, (uint)view, color, depth),
            Framebuffer = FramebufferCacheRD.GetCacheMultipass(
                new Godot.Collections.Array<Rid> { color }, new Godot.Collections.Array<RDFramebufferPass>(), 1),
        };
    }

    // A loop, not Array.TrueForAll: a method-group delegate would be a new object every frame.
    private bool AllValid(Rid[] sets)
    {
        foreach (Rid set in sets)
            if (!Rd!.UniformSetIsValid(set))
                return false;
        return true;
    }

    /// <summary>Runs a compute pass over <paramref name="size"/> texels.</summary>
    protected void Dispatch(Rid pipeline, Rid set, byte[]? push, Vector2I size)
    {
        long list = Rd!.ComputeListBegin();
        Rd.ComputeListBindComputePipeline(list, pipeline);
        Rd.ComputeListBindUniformSet(list, set, 0);
        if (push != null)
            Rd.ComputeListSetPushConstant(list, push, (uint)push.Length);
        Rd.ComputeListDispatch(list, (uint)((size.X + Group - 1) / Group), (uint)((size.Y + Group - 1) / Group), 1);
        Rd.ComputeListEnd();
    }

    /// <summary>Draws a full-screen triangle into the view's image, with the shader of <see cref="DrawWith"/>.</summary>
    protected void Draw(ViewBindings view, Rid set, byte[]? push)
    {
        long list = Rd!.DrawListBegin(view.Framebuffer, RenderingDevice.DrawFlags.DefaultAll);
        Rd.DrawListBindRenderPipeline(list, DrawPipeline(Rd.FramebufferGetFormat(view.Framebuffer)));
        Rd.DrawListBindUniformSet(list, set, 0);
        if (push != null)
            Rd.DrawListSetPushConstant(list, push, (uint)push.Length);
        Rd.DrawListDraw(list, false, 1, 3);
        Rd.DrawListEnd();
    }

    /// <summary>The draw's pipeline for this framebuffer format (made again if it changes).</summary>
    private Rid DrawPipeline(long format)
    {
        if (format == _drawFormat && _drawPipeline.IsValid)
            return _drawPipeline;
        if (_drawPipeline.IsValid)
            Rd!.FreeRid(_drawPipeline);
        var blend = new RDPipelineColorBlendState();
        var attachment = new RDPipelineColorBlendStateAttachment();
        if (_drawAdds)
        {
            attachment.EnableBlend = true;
            attachment.SrcColorBlendFactor = attachment.DstColorBlendFactor = RenderingDevice.BlendFactor.One;
            attachment.ColorBlendOp = RenderingDevice.BlendOperation.Add;
            attachment.SrcAlphaBlendFactor = RenderingDevice.BlendFactor.Zero;
            attachment.DstAlphaBlendFactor = RenderingDevice.BlendFactor.One;
            attachment.AlphaBlendOp = RenderingDevice.BlendOperation.Add;
        }
        blend.Attachments.Add(attachment);
        _drawPipeline = Rd!.RenderPipelineCreate(_drawShader, format, -1, RenderingDevice.RenderPrimitive.Triangles,
            new RDPipelineRasterizationState(), new RDPipelineMultisampleState(), new RDPipelineDepthStencilState(), blend);
        _drawFormat = format;
        return _drawPipeline;
    }

    protected static void Write<T>(byte[] bytes, T value) where T : struct => MemoryMarshal.Write(bytes, in value);

    protected static Rid MakeSet(Rid shader, params RDUniform[] uniforms) =>
        UniformSetCacheRD.GetCache(shader, 0, new Godot.Collections.Array<RDUniform>(uniforms));

    protected static RDUniform Image(int binding, Rid texture) => Uniform(RenderingDevice.UniformType.Image, binding, texture);

    protected static RDUniform Buffer(int binding, Rid buffer) => Uniform(RenderingDevice.UniformType.UniformBuffer, binding, buffer);

    protected static RDUniform Sampler(int binding, Rid sampler, Rid texture)
    {
        RDUniform uniform = Uniform(RenderingDevice.UniformType.SamplerWithTexture, binding, sampler);
        uniform.AddId(texture);
        return uniform;
    }

    private static RDUniform Uniform(RenderingDevice.UniformType type, int binding, Rid id)
    {
        var uniform = new RDUniform { UniformType = type, Binding = binding };
        uniform.AddId(id);
        return uniform;
    }
}
