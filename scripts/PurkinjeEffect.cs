using System;
using System.Runtime.InteropServices;
using Godot;

namespace Meadow;

/// <summary>
/// The night's Purkinje shift (<see cref="Purkinje"/>) as a compositor effect after the transparent pass, last in
/// the camera's list (after the bloom), on the HDR image before tonemapping: <c>shaders/purkinje.glsl</c> writes
/// the shifted image beside it, <c>shaders/purkinje_copy.glsl</c> draws it back (a raster pass: with MSAA the
/// resolved image is only a colour attachment, as in <see cref="BloomEffect"/>). Off by day
/// (<see cref="PurkinjeShift"/>), so it costs nothing and leaves the day's image as it is.
/// </summary>
public partial class PurkinjeEffect : CompositorEffect
{
    private const int Group = 8;
    private static readonly StringName Context = "purkinje", RenderBuffers = "render_buffers", ColorName = "color", ShiftedName = "shifted";

    [StructLayout(LayoutKind.Sequential)]
    private struct Push
    {
        public Vector4 Blue, Range;
    }

    private readonly object _lock = new();
    private float _cdPerUnit = 1f, _strength = 1f;
    private readonly byte[] _push = new byte[Marshal.SizeOf<Push>()];

    private RenderingDevice? _rd;
    private Rid _shiftShader, _shiftPipeline, _copyShader, _copyPipeline, _sampler;
    private long _copyFormat = -1;
    private Vector2I _size;
    private RenderSceneBuffers? _buffers;
    private ViewBindings[] _views = Array.Empty<ViewBindings>();

    private sealed class ViewBindings
    {
        public Rid Color, ShiftSet, CopySet, Framebuffer;
        public Vector2I Size;
    }

    public PurkinjeEffect()
    {
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedColor = true;
        RenderingServer.CallOnRenderThread(Callable.From(Initialize));
    }

    /// <summary>Main thread, once a frame: cd/m² per unit of the HDR image (<see cref="Purkinje.CdPerUnit"/>), and how much of the shift shows (0 to 1).</summary>
    public void SetFrame(float cdPerUnit, float strength)
    {
        lock (_lock)
            (_cdPerUnit, _strength) = (cdPerUnit, strength);
    }

    private void Initialize()
    {
        _rd = RenderingServer.GetRenderingDevice();
        if (_rd == null)
            return;
        _shiftShader = Compile("res://shaders/purkinje.glsl");
        _copyShader = Compile("res://shaders/purkinje_copy.glsl");
        _shiftPipeline = _rd.ComputePipelineCreate(_shiftShader);
        _sampler = _rd.SamplerCreate(new RDSamplerState());
    }

    private Rid Compile(string path)
    {
        RDShaderSpirV spirv = GD.Load<RDShaderFile>(path).GetSpirV();
        foreach (string error in new[] { spirv.CompileErrorCompute, spirv.CompileErrorVertex, spirv.CompileErrorFragment })
            if (!string.IsNullOrEmpty(error))
                GD.PushError($"PurkinjeEffect: {path}: {error}");
        return _rd!.ShaderCreateFromSpirV(spirv);
    }

    private Rid CopyPipeline(long format)
    {
        if (format == _copyFormat && _copyPipeline.IsValid)
            return _copyPipeline;
        if (_copyPipeline.IsValid)
            _rd!.FreeRid(_copyPipeline);
        var blend = new RDPipelineColorBlendState();
        blend.Attachments.Add(new RDPipelineColorBlendStateAttachment());
        _copyPipeline = _rd!.RenderPipelineCreate(_copyShader, format, -1, RenderingDevice.RenderPrimitive.Triangles,
            new RDPipelineRasterizationState(), new RDPipelineMultisampleState(), new RDPipelineDepthStencilState(), blend);
        _copyFormat = format;
        return _copyPipeline;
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
        foreach (Rid rid in new[] { _shiftShader, _copyShader, _sampler })
            if (rid.IsValid)
                _rd.FreeRid(rid);
        _rd = null;
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        float cdPerUnit, strength;
        lock (_lock)
            (cdPerUnit, strength) = (_cdPerUnit, _strength);
        if (_rd == null || !_shiftPipeline.IsValid || !_copyShader.IsValid || effectCallbackType != (int)EffectCallbackTypeEnum.PostTransparent)
            return;
        // As in BloomEffect: holding the buffers' wrapper makes Godot hand back the same one.
        _buffers = renderData.GetRenderSceneBuffers();
        try
        {
            if (_buffers is RenderSceneBuffersRD buffers)
                Render(cdPerUnit, strength, buffers);
        }
        finally
        {
            renderData.Dispose();
        }
    }

    private void Render(float cdPerUnit, float strength, RenderSceneBuffersRD buffers)
    {
        Vector2I size = buffers.GetInternalSize();
        if (size.X <= 0 || size.Y <= 0)
            return;
        if (!buffers.HasTexture(Context, ShiftedName) || size != _size)
        {
            if (buffers.HasTexture(Context, ShiftedName))
                buffers.ClearContext(Context);
            _size = size;
            const uint usage = (uint)(RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit);
            buffers.CreateTexture(Context, ShiftedName, RenderingDevice.DataFormat.R16G16B16A16Sfloat, usage,
                RenderingDevice.TextureSamples.Samples1, size, buffers.GetViewCount(), 1, true, false);
        }
        Vector3 blue = Purkinje.NightBlue;
        var push = new Push
        {
            Blue = new Vector4(blue.X, blue.Y, blue.Z, Purkinje.WhiteScotopicRatio),
            Range = new Vector4(cdPerUnit, Purkinje.ScotopicBelowLog, Purkinje.PhotopicAboveLog, strength),
        };
        MemoryMarshal.Write(_push, in push);
        int views = (int)buffers.GetViewCount();
        if (_views.Length != views)
            _views = new ViewBindings[views];
        for (int view = 0; view < views; view++)
        {
            ViewBindings b = Bind(buffers, view, views, size);
            long compute = _rd!.ComputeListBegin();
            _rd.ComputeListBindComputePipeline(compute, _shiftPipeline);
            _rd.ComputeListBindUniformSet(compute, b.ShiftSet, 0);
            _rd.ComputeListSetPushConstant(compute, _push, (uint)_push.Length);
            _rd.ComputeListDispatch(compute, (uint)((size.X + Group - 1) / Group), (uint)((size.Y + Group - 1) / Group), 1);
            _rd.ComputeListEnd();
            long list = _rd.DrawListBegin(b.Framebuffer, RenderingDevice.DrawFlags.DefaultAll);
            _rd.DrawListBindRenderPipeline(list, CopyPipeline(_rd.FramebufferGetFormat(b.Framebuffer)));
            _rd.DrawListBindUniformSet(list, b.CopySet, 0);
            _rd.DrawListDraw(list, false, 1, 3);
            _rd.DrawListEnd();
        }
    }

    private ViewBindings Bind(RenderSceneBuffersRD buffers, int view, int views, Vector2I size)
    {
        Rid color = views == 1 ? buffers.GetTexture(RenderBuffers, ColorName) : buffers.GetColorLayer((uint)view);
        ViewBindings? cached = _views[view];
        if (cached != null && cached.Color == color && cached.Size == size
            && _rd!.UniformSetIsValid(cached.ShiftSet) && _rd.UniformSetIsValid(cached.CopySet))
            return cached;
        Rid shifted = buffers.GetTextureSlice(Context, ShiftedName, (uint)view, 0, 1, 1);
        var b = new ViewBindings { Color = color, Size = size };
        b.ShiftSet = UniformSetCacheRD.GetCache(_shiftShader, 0, new Godot.Collections.Array<RDUniform> { Sampler(0, color), Image(1, shifted) });
        b.CopySet = UniformSetCacheRD.GetCache(_copyShader, 0, new Godot.Collections.Array<RDUniform> { Sampler(0, shifted) });
        b.Framebuffer = FramebufferCacheRD.GetCacheMultipass(new Godot.Collections.Array<Rid> { color }, new Godot.Collections.Array<RDFramebufferPass>(), 1);
        _views[view] = b;
        return b;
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
        uniform.AddId(_sampler);
        uniform.AddId(texture);
        return uniform;
    }
}
