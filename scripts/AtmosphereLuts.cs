using System;
using System.Buffers.Binary;
using System.Threading;
using Godot;

namespace Meadow;

/// <summary>
/// The physical sky's LUTs on one <see cref="RenderingDevice"/> (docs/hillaire-sky-plan.md
/// steps 4-5): transmittance (256 × 64) and multiple scattering (32 × 32) when the air changes,
/// the sky view (192 × 108) every frame, all RGBA16F, written by the compute passes of
/// <see cref="SourcePath"/>. No Node: <see cref="AtmosphereLuts"/> runs it on the main device
/// (render thread), the parity tests on a local one.
/// </summary>
public sealed class AtmosphereLutKernels : IDisposable
{
    public const string SourcePath = "res://shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc";
    public const int TransmittanceWidth = 256, TransmittanceHeight = 64, MultiScatterSize = 32, SkyViewWidth = 192, SkyViewHeight = 108;
    /// <summary>Bytes of the parameter block (five vec4).</summary>
    public const int ParamBytes = 80;

    private readonly RenderingDevice _rd;
    private readonly Rid[] _shader = new Rid[3], _pipeline = new Rid[3], _set = new Rid[3];
    private Rid _params, _sampler;
    public Rid Transmittance { get; private set; }
    public Rid MultiScatter { get; private set; }
    public Rid SkyView { get; private set; }

    private AtmosphereLutKernels(RenderingDevice rd) => _rd = rd;

    /// <summary>The GLSL of one pass (1 transmittance, 2 multiple scattering, 3 sky view).</summary>
    public static string PassSource(int pass)
    {
        GdShaderGlsl.Result translated = GdShaderGlsl.Translate(Godot.FileAccess.GetFileAsString(SourcePath), Godot.FileAccess.GetFileAsString);
        if (translated.Uniforms.Count > 0)
            throw new FormatException($"{SourcePath}: the atmosphere's shared maths must declare no Godot uniforms");
        return $"#version 450\n#define PASS {pass}\n{translated.Code}";
    }

    /// <summary>The passes' parameter block: the air, the camera's radius from the planet's
    /// centre (km), the sun's cos(zenith) and the light the sky view is lit by.</summary>
    public static byte[] ParamBlock(AtmosphereParams air, float viewRadiusKm, float sunCosZenith, Vector3 solar)
    {
        var b = new byte[ParamBytes];
        Write(b, 0, air.RayleighScattering.X, air.RayleighScattering.Y, air.RayleighScattering.Z, air.RayleighScaleHeight);
        Write(b, 16, air.MieScattering, air.MieExtinction, air.MieScaleHeight, air.MieG);
        Write(b, 32, air.OzoneAbsorption.X, air.OzoneAbsorption.Y, air.OzoneAbsorption.Z, air.OzoneCenterKm);
        Write(b, 48, air.OzoneHalfWidthKm, air.GroundAlbedo, viewRadiusKm, sunCosZenith);
        Write(b, 64, solar.X, solar.Y, solar.Z, 0f);
        return b;
    }

    private static void Write(byte[] b, int at, float x, float y, float z, float w)
    {
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at), x);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at + 4), y);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at + 8), z);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(at + 12), w);
    }

    /// <summary>Compiles the passes and makes the LUTs on <paramref name="rd"/>; null with the error when a pass fails.</summary>
    public static AtmosphereLutKernels? Create(RenderingDevice rd, out string error)
    {
        var k = new AtmosphereLutKernels(rd);
        for (int pass = 0; pass < 3; pass++)
        {
            var source = new RDShaderSource { SourceCompute = PassSource(pass + 1), Language = RenderingDevice.ShaderLanguage.Glsl };
            RDShaderSpirV spirv = rd.ShaderCompileSpirVFromSource(source);
            if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
            {
                error = $"atmosphere LUT pass {pass + 1} does not compile:\n{spirv.CompileErrorCompute}";
                k.Dispose();
                return null;
            }
            k._shader[pass] = rd.ShaderCreateFromSpirV(spirv, $"atmosphere_lut_pass{pass + 1}");
            k._pipeline[pass] = rd.ComputePipelineCreate(k._shader[pass]);
        }
        k._params = rd.UniformBufferCreate(ParamBytes);
        k._sampler = rd.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });
        k.Transmittance = k.Lut(TransmittanceWidth, TransmittanceHeight);
        k.MultiScatter = k.Lut(MultiScatterSize, MultiScatterSize);
        k.SkyView = k.Lut(SkyViewWidth, SkyViewHeight);
        k._set[0] = k.Set(0, k.Transmittance);
        k._set[1] = k.Set(1, k.MultiScatter, k.Transmittance);
        k._set[2] = k.Set(2, k.SkyView, k.Transmittance, k.MultiScatter);
        error = "";
        return k;
    }

    private Rid Lut(int width, int height) => _rd.TextureCreate(new RDTextureFormat
    {
        Width = (uint)width, Height = (uint)height, Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat,
        UsageBits = RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.SamplingBit
            | RenderingDevice.TextureUsageBits.CanCopyFromBit,
    }, new RDTextureView());

    private Rid Set(int pass, Rid output, params Rid[] inputs)
    {
        var uniforms = new Godot.Collections.Array<RDUniform>();
        var block = new RDUniform { UniformType = RenderingDevice.UniformType.UniformBuffer, Binding = 0 };
        block.AddId(_params);
        uniforms.Add(block);
        var image = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 1 };
        image.AddId(output);
        uniforms.Add(image);
        for (int i = 0; i < inputs.Length; i++)
        {
            var sampled = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = 2 + i };
            sampled.AddId(_sampler);
            sampled.AddId(inputs[i]);
            uniforms.Add(sampled);
        }
        return _rd.UniformSetCreate(uniforms, _shader[pass], 0);
    }

    public void SetParams(byte[] block) => _rd.BufferUpdate(_params, 0, ParamBytes, block);

    /// <summary>Transmittance, then multiple scattering (which reads it).</summary>
    public void DispatchAir()
    {
        Dispatch(0, (TransmittanceWidth + 7) / 8, (TransmittanceHeight + 7) / 8);
        Dispatch(1, MultiScatterSize, MultiScatterSize);
    }

    /// <summary>The sky view at the parameters' camera radius and sun (reads both other LUTs).</summary>
    public void DispatchSkyView() => Dispatch(2, (SkyViewWidth + 7) / 8, (SkyViewHeight + 7) / 8);

    // One compute list per pass: the next reads what this one wrote, the graph orders them.
    private void Dispatch(int pass, int x, int y)
    {
        long list = _rd.ComputeListBegin();
        _rd.ComputeListBindComputePipeline(list, _pipeline[pass]);
        _rd.ComputeListBindUniformSet(list, _set[pass], 0);
        _rd.ComputeListDispatch(list, (uint)x, (uint)y, 1);
        _rd.ComputeListEnd();
    }

    public void Dispose()
    {
        foreach (Rid rid in new[] { _set[0], _set[1], _set[2], Transmittance, MultiScatter, SkyView, _sampler, _params,
                     _pipeline[0], _pipeline[1], _pipeline[2], _shader[0], _shader[1], _shader[2] })
            if (rid.IsValid)
                _rd.FreeRid(rid);
        Transmittance = MultiScatter = SkyView = default;
    }
}

/// <summary>
/// Runs <see cref="AtmosphereLutKernels"/> for the game while the sky is Hillaire's
/// (<see cref="SceneSettings.SkyModel"/>): the air LUTs when <see cref="Air"/> changes, the sky
/// view every frame from the camera's height and the sun, on the render thread before the frame
/// renders (as <see cref="GrassGpuField"/>). Publishes the LUTs as global shader textures
/// (<c>atmo_transmittance</c>, <c>atmo_multiscatter</c>, <c>atmo_skyview</c>) with the camera's
/// radius (<c>atmo_view_radius_km</c>) and <see cref="SolarIrradiance"/>
/// (<c>atmo_solar_irradiance</c>). Disabled it dispatches nothing.
/// </summary>
public partial class AtmosphereLuts : Node
{
    /// <summary>GPU timestamps around the air LUTs and the sky view (<see cref="PerfPanel"/> adds them to the frame).</summary>
    public const string AirTimestamp = "Atmosphere air LUTs (compute)", SkyViewTimestamp = "Atmosphere sky view (compute)";
    private const string AirTimestampEnd = "<Atmosphere air LUTs", SkyViewTimestampEnd = "<Atmosphere sky view";

    private static readonly StringName TransmittanceGlobal = "atmo_transmittance", MultiScatterGlobal = "atmo_multiscatter",
        SkyViewGlobal = "atmo_skyview", ViewRadiusGlobal = "atmo_view_radius_km", SolarGlobal = "atmo_solar_irradiance";

    /// <summary>The solar irradiance at the top of the atmosphere in our units, K·W (the plan's
    /// "Brightness units"): the sky view is lit by it, the sun disk too. One source for every consumer.</summary>
    public static Vector3 SolarIrradiance => Atmosphere.K * Atmosphere.W;

    /// <summary>Whether the LUTs are built and the sky view updated each frame.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (value && !_enabled)
                _airDirty = true;
            _enabled = value;
        }
    }

    /// <summary>The air; a change rebuilds transmittance and multiple scattering.</summary>
    public AtmosphereParams Air
    {
        get => _air;
        set
        {
            if (value == _air)
                return;
            _air = value;
            _airDirty = true;
        }
    }

    /// <summary>Unit direction toward the sun (also below the horizon: twilight).</summary>
    public Vector3 SunDirection { get; set; } = Vector3.Up;
    /// <summary>The look's artistic tint on the sky's in-scatter (never the sun).</summary>
    public Color Tint { get; set; } = Colors.White;
    /// <summary>Rebuilds the air LUTs every frame (the bench step <c>atmoluts</c> measures their cost).</summary>
    public bool RebuildEveryFrame { get; set; }

    /// <summary>Frames whose air LUTs were rebuilt (tests: none in steady state).</summary>
    public int AirBuilds => Volatile.Read(ref _airBuilds);
    /// <summary>Frames whose sky view was built (none while disabled).</summary>
    public int SkyViewBuilds => Volatile.Read(ref _skyViewBuilds);

    private bool _enabled;
    private AtmosphereParams _air = Atmosphere.ReferenceAir;
    private bool _airDirty = true;
    private int _airBuilds, _skyViewBuilds;

    // Render thread.
    private AtmosphereLutKernels? _kernels;
    private bool _failed;
    private volatile bool _ready, _exited;
    private Texture2Drd? _transmittance, _multiscatter, _skyview;
    private ImageTexture? _blank;

    public override void _EnterTree() => _exited = false;

    public override void _Ready() => ProcessPriority = ProcessOrder.Plants; // after the camera moved

    public override void _Process(double delta)
    {
        if (!_enabled)
            return;
        if (_ready && _transmittance == null)
            Publish();
        Camera3D? camera = GetViewport()?.GetCamera3D();
        // World height: the floating origin shifts only x and z.
        float height = camera != null ? Mathf.Max(camera.GlobalPosition.Y, 0f) / 1000f : 0f;
        float radius = Atmosphere.PlanetRadiusKm + height + 0.001f;
        Vector3 sun = SunDirection.Normalized();
        Color tint = Tint;
        Vector3 solar = SolarIrradiance * new Vector3(tint.R, tint.G, tint.B);
        byte[] block = AtmosphereLutKernels.ParamBlock(_air, radius, sun.Y, solar);
        RenderingServer.GlobalShaderParameterSet(ViewRadiusGlobal, radius);
        RenderingServer.GlobalShaderParameterSet(SolarGlobal, SolarIrradiance);
        bool air = _airDirty || RebuildEveryFrame;
        _airDirty = false;
        RenderingServer.CallOnRenderThread(Callable.From(() => Dispatch(block, air)));
    }

    private void Dispatch(byte[] block, bool air)
    {
        if (_failed || _exited)
            return;
        RenderingDevice? rd = RenderingServer.GetRenderingDevice();
        if (rd == null)
        {
            _failed = true;
            GD.PushError("AtmosphereLuts: no RenderingDevice (the Compatibility renderer has no compute).");
            return;
        }
        if (_kernels == null)
        {
            _kernels = AtmosphereLutKernels.Create(rd, out string error);
            if (_kernels == null)
            {
                _failed = true;
                GD.PushError($"AtmosphereLuts: {error}");
                return;
            }
            air = true;
        }
        _kernels.SetParams(block);
        if (air)
        {
            rd.CaptureTimestamp(AirTimestamp);
            _kernels.DispatchAir();
            rd.CaptureTimestamp(AirTimestampEnd);
            Interlocked.Increment(ref _airBuilds);
        }
        rd.CaptureTimestamp(SkyViewTimestamp);
        _kernels.DispatchSkyView();
        rd.CaptureTimestamp(SkyViewTimestampEnd);
        Interlocked.Increment(ref _skyViewBuilds);
        _ready = true;
    }

    private void Publish()
    {
        AtmosphereLutKernels k = _kernels!;
        _transmittance = new Texture2Drd { TextureRdRid = k.Transmittance };
        _multiscatter = new Texture2Drd { TextureRdRid = k.MultiScatter };
        _skyview = new Texture2Drd { TextureRdRid = k.SkyView };
        RenderingServer.GlobalShaderParameterSet(TransmittanceGlobal, _transmittance);
        RenderingServer.GlobalShaderParameterSet(MultiScatterGlobal, _multiscatter);
        RenderingServer.GlobalShaderParameterSet(SkyViewGlobal, _skyview);
    }

    public override void _ExitTree()
    {
        if (_transmittance != null)
        {
            // Off the LUTs before they are freed.
            _blank ??= ImageTexture.CreateFromImage(Image.CreateEmpty(1, 1, false, Image.Format.Rgbaf));
            foreach (StringName name in new[] { TransmittanceGlobal, MultiScatterGlobal, SkyViewGlobal })
                RenderingServer.GlobalShaderParameterSet(name, _blank);
            _transmittance = _multiscatter = _skyview = null;
        }
        _exited = true;
        _ready = false;
        // After any dispatch still queued.
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            _kernels?.Dispose();
            _kernels = null;
        }));
    }
}
