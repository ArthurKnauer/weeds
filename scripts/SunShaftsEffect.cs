using System;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// The rendering side of <see cref="SunShafts"/>: a compositor effect run
/// after the transparent pass, before <see cref="MotionBlurEffect"/>, on the
/// HDR image (before glow and tonemapping). Three passes, the first two at
/// half resolution: <c>shaders/sun_shafts_emission.glsl</c> keeps the bright
/// sky (the depth decides what is sky, so only the sky emits),
/// <c>shaders/sun_shafts_gather.glsl</c> gathers it along each texel's line
/// toward the sun, and <c>shaders/sun_shafts_composite.glsl</c> adds the rays
/// to the image (a raster pass, as in <see cref="MotionBlurEffect"/>: with
/// MSAA the resolved image is only a colour attachment).
///
/// <see cref="_RenderCallback"/> runs on the render thread: <see cref="SunShafts"/>
/// hands it each frame's values through <see cref="SetFrame"/>, under a lock.
/// The sun is projected here, with the camera Godot renders this frame with.
/// </summary>
public partial class SunShaftsEffect : CompositorEffect
{
    private const int Group = 8;
    private static readonly StringName Context = "sun_shafts", EmissionName = "emission", ShaftsName = "shafts",
        RenderBuffers = "render_buffers", ColorName = "color", DepthName = "depth";

    /// <summary>One frame's shafts, as <see cref="SunShafts"/> sets them.</summary>
    /// <param name="SunDirection">Unit vector toward the sun, world space.</param>
    /// <param name="Strength">Ray brightness, already faded by the sun's elevation.</param>
    /// <param name="OffScreenFade">How far off the screen (in screen widths) the sun may be before
    /// the rays are gone: they fade out on the way, so they don't pop.</param>
    public readonly record struct Frame(
        Vector3 SunDirection, float Strength, float Threshold, float MaxEmission, float Focus,
        int Samples, float Reach, float Decay, float OffScreenFade);

    [StructLayout(LayoutKind.Sequential)]
    private struct EmissionPush
    {
        public Vector2 FullSize;
        public float Threshold, MaxEmission;
        public Vector3 SunView;
        public float Focus;
        public Projection InvProjection;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GatherPush
    {
        public Vector2 SunUv;
        public float Strength, Samples, Reach, Decay;
        public Vector2 Pad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CompositePush
    {
        public Vector2 InvSize, Pad;
    }

    private readonly object _lock = new();
    private Frame _frame;

    private RenderingDevice? _rd;
    private Rid _emissionShader, _emissionPipeline, _gatherShader, _gatherPipeline, _compositeShader, _compositePipeline,
        _linearSampler, _nearestSampler;
    private long _compositeFormat = -1; // framebuffer format _compositePipeline was made for
    private Vector2I _size;
    // Reused every frame: a new array would be garbage each time.
    private readonly byte[] _emissionPush = new byte[Marshal.SizeOf<EmissionPush>()],
        _gatherPush = new byte[Marshal.SizeOf<GatherPush>()], _compositePush = new byte[Marshal.SizeOf<CompositePush>()];

    public SunShaftsEffect()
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
        _emissionShader = Compile("res://shaders/sun_shafts_emission.glsl");
        _gatherShader = Compile("res://shaders/sun_shafts_gather.glsl");
        _compositeShader = Compile("res://shaders/sun_shafts_composite.glsl");
        _emissionPipeline = _rd.ComputePipelineCreate(_emissionShader);
        _gatherPipeline = _rd.ComputePipelineCreate(_gatherShader);
        _linearSampler = _rd.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });
        _nearestSampler = _rd.SamplerCreate(new RDSamplerState
        {
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });
    }

    private Rid Compile(string path)
    {
        RDShaderSpirV spirv = GD.Load<RDShaderFile>(path).GetSpirV();
        foreach (string error in new[] { spirv.CompileErrorCompute, spirv.CompileErrorVertex, spirv.CompileErrorFragment })
            if (!string.IsNullOrEmpty(error))
                GD.PushError($"SunShaftsEffect: {path}: {error}");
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
        foreach (Rid rid in new[] { _emissionShader, _gatherShader, _compositeShader, _linearSampler, _nearestSampler })
            if (rid.IsValid)
                _rd.FreeRid(rid);
        _rd = null;
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        Frame frame;
        lock (_lock)
            frame = _frame;
        if (frame.Strength <= 0f || _rd == null || !_compositeShader.IsValid || !_emissionPipeline.IsValid || !_gatherPipeline.IsValid
            || effectCallbackType != (int)EffectCallbackTypeEnum.PostTransparent)
            return;
        // As in MotionBlurEffect: holding the buffers' wrapper makes Godot hand back the
        // same one; the per-frame scene and render data wrappers are disposed at once.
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

    /// <summary>
    /// The sun's screen position (uv, as the shaders address the image), from its
    /// view-space direction, and the fade as it leaves the screen; null when it is
    /// behind the camera. Godot's
    /// projection already includes its y flip, as in <see cref="MotionBlurEffect"/>.
    /// </summary>
    public static (Vector2 Uv, float Fade)? SunOnScreen(Projection projection, Vector3 view, float offScreenFade)
    {
        Vector4 clip = projection * new Vector4(view.X, view.Y, view.Z, 0f);
        if (clip.W <= 1e-4f)
            return null;
        var uv = new Vector2(clip.X / clip.W * 0.5f + 0.5f, clip.Y / clip.W * 0.5f + 0.5f);
        // Distance outside the screen, in screen widths and heights.
        float outside = Mathf.Max(Mathf.Max(-uv.X, uv.X - 1f), Mathf.Max(-uv.Y, uv.Y - 1f));
        float fade = offScreenFade > 0f ? 1f - Mathf.SmoothStep(0f, offScreenFade, outside) : (outside <= 0f ? 1f : 0f);
        return (uv, fade);
    }

    private void Render(Frame frame, RenderSceneBuffersRD buffers, RenderSceneDataRD scene)
    {
        Vector2I size = buffers.GetInternalSize();
        if (size.X <= 0 || size.Y <= 0)
            return;
        Projection projection = scene.GetCamProjection();
        Vector3 sunView = (scene.GetCamTransform().Basis.Inverse() * frame.SunDirection).Normalized();
        if (SunOnScreen(projection, sunView, frame.OffScreenFade) is not var (sunUv, fade) || fade <= 0f)
            return;
        Vector2I half = EnsureTextures(buffers, size);

        var emission = new EmissionPush
        {
            FullSize = new Vector2(size.X, size.Y), Threshold = frame.Threshold, MaxEmission = frame.MaxEmission,
            SunView = sunView, Focus = frame.Focus, InvProjection = projection.Inverse(),
        };
        MemoryMarshal.Write(_emissionPush, in emission);
        var gather = new GatherPush
        {
            SunUv = sunUv, Strength = frame.Strength * fade, Samples = frame.Samples, Reach = frame.Reach, Decay = frame.Decay,
        };
        MemoryMarshal.Write(_gatherPush, in gather);
        var composite = new CompositePush { InvSize = new Vector2(1f / size.X, 1f / size.Y) };
        MemoryMarshal.Write(_compositePush, in composite);

        int views = (int)buffers.GetViewCount();
        if (_views.Length != views)
            _views = new ViewBindings[views];
        for (int view = 0; view < views; view++)
        {
            ViewBindings bindings = Bind(buffers, view, views, size);
            Dispatch(_emissionPipeline, bindings.EmissionSet, _emissionPush, half);
            Dispatch(_gatherPipeline, bindings.GatherSet, _gatherPush, half);
            long list = _rd!.DrawListBegin(bindings.Framebuffer, RenderingDevice.DrawFlags.DefaultAll);
            _rd.DrawListBindRenderPipeline(list, CompositePipeline(_rd.FramebufferGetFormat(bindings.Framebuffer)));
            _rd.DrawListBindUniformSet(list, bindings.CompositeSet, 0);
            _rd.DrawListSetPushConstant(list, _compositePush, (uint)_compositePush.Length);
            _rd.DrawListDraw(list, false, 1, 3);
            _rd.DrawListEnd();
        }
    }

    /// <summary>One view's uniform sets and framebuffer, made when its textures change:
    /// building them every frame would leave finalizable wrappers for the GC.</summary>
    private sealed class ViewBindings
    {
        public Rid Color, Depth, EmissionSet, GatherSet, CompositeSet, Framebuffer;
        public Vector2I Size;
    }

    private ViewBindings[] _views = Array.Empty<ViewBindings>();
    private RenderSceneBuffers? _buffers;

    private ViewBindings Bind(RenderSceneBuffersRD buffers, int view, int views, Vector2I size)
    {
        // The textures themselves when there is one view: the render graph orders our
        // passes after Godot's MSAA resolve only through the texture it resolves into.
        Rid color = views == 1 ? buffers.GetTexture(RenderBuffers, ColorName) : buffers.GetColorLayer((uint)view);
        Rid depth = views == 1 ? buffers.GetTexture(RenderBuffers, DepthName) : buffers.GetDepthLayer((uint)view);
        ViewBindings? cached = _views[view];
        if (cached != null && cached.Color == color && cached.Depth == depth && cached.Size == size
            && _rd!.UniformSetIsValid(cached.EmissionSet) && _rd.UniformSetIsValid(cached.GatherSet)
            && _rd.UniformSetIsValid(cached.CompositeSet))
            return cached;

        Rid emission = buffers.GetTextureSlice(Context, EmissionName, (uint)view, 0, 1, 1);
        Rid shafts = buffers.GetTextureSlice(Context, ShaftsName, (uint)view, 0, 1, 1);
        var bindings = new ViewBindings
        {
            Color = color, Depth = depth, Size = size,
            EmissionSet = UniformSetCacheRD.GetCache(_emissionShader, 0, new Godot.Collections.Array<RDUniform>
            {
                Sampler(0, _nearestSampler, color), Sampler(1, _nearestSampler, depth), Image(2, emission),
            }),
            GatherSet = UniformSetCacheRD.GetCache(_gatherShader, 0, new Godot.Collections.Array<RDUniform>
            {
                Sampler(0, _linearSampler, emission), Image(1, shafts),
            }),
            CompositeSet = UniformSetCacheRD.GetCache(_compositeShader, 0, new Godot.Collections.Array<RDUniform>
            {
                Sampler(0, _linearSampler, shafts),
            }),
            Framebuffer = FramebufferCacheRD.GetCacheMultipass(
                new Godot.Collections.Array<Rid> { color }, new Godot.Collections.Array<RDFramebufferPass>(), 1),
        };
        _views[view] = bindings;
        return bindings;
    }

    /// <summary>(Re)creates the half-resolution emission and ray textures when the render size changes.</summary>
    private Vector2I EnsureTextures(RenderSceneBuffersRD buffers, Vector2I size)
    {
        var half = new Vector2I((size.X + 1) / 2, (size.Y + 1) / 2);
        if (buffers.HasTexture(Context, EmissionName) && size == _size)
            return half;
        if (buffers.HasTexture(Context, EmissionName))
            buffers.ClearContext(Context);
        _size = size;
        const uint usage = (uint)(RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit);
        foreach (StringName name in new[] { EmissionName, ShaftsName })
            buffers.CreateTexture(Context, name, RenderingDevice.DataFormat.R16G16B16A16Sfloat, usage,
                RenderingDevice.TextureSamples.Samples1, half, buffers.GetViewCount(), 1, true, false);
        return half;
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

    private static RDUniform Sampler(int binding, Rid sampler, Rid texture)
    {
        var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = binding };
        uniform.AddId(sampler);
        uniform.AddId(texture);
        return uniform;
    }
}
