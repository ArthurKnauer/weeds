using System;
using System.Buffers.Binary;
using System.Threading;
using Godot;

namespace Meadow;

/// <summary>
/// The physical sky's LUTs on one <see cref="RenderingDevice"/> (docs/hillaire-sky-plan.md
/// steps 4-5): transmittance (256 × 64) and multiple scattering (32 × 32) when the air changes,
/// the sky view (192 × 108) and the sky light (<see cref="AmbientWidth"/> × 1, <see cref="AtmosphereSkyLight"/>)
/// every frame, all RGBA16F, written by the compute passes of
/// <see cref="SourcePath"/>. No Node: <see cref="AtmosphereLuts"/> runs it on the main device
/// (render thread), the parity tests on a local one.
/// </summary>
public sealed class AtmosphereLutKernels : IDisposable
{
    public const string SourcePath = "res://shaders/atmosphere/atmosphere_luts.glsl.gdshaderinc";
    public const int TransmittanceWidth = 256, TransmittanceHeight = 64, MultiScatterSize = 32, SkyViewWidth = 192, SkyViewHeight = 108, AmbientWidth = 8;
    /// <summary>The aerial perspective's columns across the view (x, y) and slices along it (plan step 7 had
    /// 32 × 32 × 32; sky-todo 1b item 8: 96 × 54 columns, ~1.1° each at the default FOV, so the clouds'
    /// shadow shafts are not one smeared column wide). Passed to the GLSL as defines (<see cref="PassSource"/>).</summary>
    public const int AerialColumnsX = 96, AerialColumnsY = 54, AerialSlices = 32;
    /// <summary>Bytes of the aerial pass's block (a mat4 and eight vec4).</summary>
    public const int AerialBytes = 192;
    /// <summary>The clouds' height without clouds (km): SunshineClouds3's default <c>cloud_floor</c>, 2000 m (a test
    /// compares them). With clouds it is <see cref="AtmosphereLuts.CloudBaseKm"/>.</summary>
    public const float CloudHeightKm = 2f;
    /// <summary>Bytes of the parameter block (eight vec4).</summary>
    public const int ParamBytes = 128;

    private readonly RenderingDevice _rd;
    private const int Passes = 5;
    // Indices past the passes: the sky light and the aerial perspective with the moon (ATMO_MOON), dispatched
    // only while it lights them, so the day's passes carry none of its code (it cost 0.012 ms skipped by a branch).
    private const int AmbientMoon = Passes, AerialMoon = Passes + 1, Variants = Passes + 2;
    private readonly Rid[] _shader = new Rid[Variants], _pipeline = new Rid[Variants], _set = new Rid[Variants];
    private Rid _aerialMoonShadow;
    private Rid _params, _moonParams, _moonSet, _sampler, _aerialParams, _litShadow, _aerialShadow;
    public Rid Transmittance { get; private set; }
    public Rid MultiScatter { get; private set; }
    public Rid SkyView { get; private set; }
    /// <summary>The sky view lit by the moon (the sky view pass with the moon's parameter block).</summary>
    public Rid SkyViewMoon { get; private set; }
    public Rid Ambient { get; private set; }
    /// <summary>The aerial perspective, <see cref="AerialColumnsX"/> × <see cref="AerialColumnsY"/> × <see cref="AerialSlices"/>
    /// RGBA16F: rgb the in-scatter, a the mean transmittance.</summary>
    public Rid Aerial { get; private set; }
    /// <summary>Beside <see cref="Aerial"/>, same size: rgb the single-scattered sun light the clouds' shadows took
    /// out of the in-scatter up to each froxel (unshadowed minus shadowed; exactly 0 without clouds), a unused.
    /// The sky above the horizon subtracts it (in-world sun shafts, sky-todo 1b item 8).</summary>
    public Rid AerialShadowLoss { get; private set; }

    private AtmosphereLutKernels(RenderingDevice rd) => _rd = rd;

    /// <summary>The GLSL of one pass (1 transmittance, 2 multiple scattering, 3 sky view, 4 sky light, 5 aerial perspective).</summary>
    public static string PassSource(int pass, bool moon = false)
    {
        GdShaderGlsl.Result translated = GdShaderGlsl.Translate(Godot.FileAccess.GetFileAsString(SourcePath), Godot.FileAccess.GetFileAsString);
        if (translated.Uniforms.Count > 0)
            throw new FormatException($"{SourcePath}: the atmosphere's shared maths must declare no Godot uniforms");
        return $"#version 450\n#define PASS {pass}\n{(moon ? "#define ATMO_MOON\n" : "")}#define AERIAL_COLUMNS_X {AerialColumnsX}\n#define AERIAL_COLUMNS_Y {AerialColumnsY}\n"
            + $"#define AERIAL_SLICES {AerialSlices}\n{translated.Code}";
    }

    /// <summary>The passes' parameter block: the air, the camera's radius from the planet's
    /// centre (km), the sun's cos(zenith), the light the sky view is lit by and the clouds' height (km).
    /// The sky light pass (4) also adds the moonlit sky: <paramref name="moonInSunFrame"/> is toward the moon in the
    /// sky view's frame (the sun in the xy plane, x toward it; <see cref="MoonInSunFrame"/>), <paramref name="moonSolar"/>
    /// the moon's irradiance at the top (as <paramref name="solar"/>, × <paramref name="moonWeight"/>, <see cref="AtmosphereLuts.MoonLightWeight"/>;
    /// zero: none), which also scales the moon's sky view (lit by the unweighted irradiance) in the gradient texels.</summary>
    public static byte[] ParamBlock(AtmosphereParams air, float viewRadiusKm, float sunCosZenith, Vector3 solar, float cloudHeightKm = CloudHeightKm,
        Vector3 moonInSunFrame = default, Vector3 moonSolar = default, float moonWeight = 0f)
    {
        var b = new byte[ParamBytes];
        Write(b, 0, air.RayleighScattering.X, air.RayleighScattering.Y, air.RayleighScattering.Z, air.RayleighScaleHeight);
        Write(b, 16, air.MieScattering, air.MieExtinction, air.MieScaleHeight, air.MieG);
        Write(b, 32, air.OzoneAbsorption.X, air.OzoneAbsorption.Y, air.OzoneAbsorption.Z, air.OzoneCenterKm);
        Write(b, 48, air.OzoneHalfWidthKm, air.GroundAlbedo, viewRadiusKm, sunCosZenith);
        Write(b, 64, solar.X, solar.Y, solar.Z, cloudHeightKm);
        Write(b, 80, air.MieAbsorption.X, air.MieAbsorption.Y, air.MieAbsorption.Z, 0f);
        Write(b, 96, moonInSunFrame.X, moonInSunFrame.Y, moonInSunFrame.Z, moonWeight);
        Write(b, 112, moonSolar.X, moonSolar.Y, moonSolar.Z, moonSolar == Vector3.Zero ? 0f : 1f);
        return b;
    }

    /// <summary>The aerial pass's block: <paramref name="invViewProjection"/> takes (ndc x, ndc y, 0.5, 1) to a point
    /// on the view ray (camera at 0, world axes), <paramref name="margin"/> widens the columns past the view
    /// (ndc × margin), the mist ceiling (km, world height) and extinction (km⁻¹), the clouds' floor (km), and the
    /// cloud-shadow map's rows (<see cref="CloudShadows.UvRows"/>), strength and softness; shadows off when
    /// <paramref name="shadows"/> is false. The moonlit haze: <paramref name="moon"/> toward the moon (world), <paramref name="moonOverSun"/>
    /// its irradiance over the sun's (rgb, × <see cref="AtmosphereLuts.MoonLightWeight"/>; zero skips the moon's term).
    /// The map shades the haze of the light it was made for (<see cref="CloudShadows.OfMoon"/>).</summary>
    public static byte[] AerialBlock(Projection invViewProjection, Vector3 sun, float maxKm, Vector3 cameraScene, float margin,
        Vector2 mist, float cloudFloorKm, bool shadows, Vector4 shadowX, Vector4 shadowY, float strength, float softness, int shadowTest = 0,
        Vector3 moon = default, Vector3 moonOverSun = default)
    {
        var b = new byte[AerialBytes];
        // Column-major, as std140 reads a mat4.
        Write(b, 0, invViewProjection.X.X, invViewProjection.X.Y, invViewProjection.X.Z, invViewProjection.X.W);
        Write(b, 16, invViewProjection.Y.X, invViewProjection.Y.Y, invViewProjection.Y.Z, invViewProjection.Y.W);
        Write(b, 32, invViewProjection.Z.X, invViewProjection.Z.Y, invViewProjection.Z.Z, invViewProjection.Z.W);
        Write(b, 48, invViewProjection.W.X, invViewProjection.W.Y, invViewProjection.W.Z, invViewProjection.W.W);
        Write(b, 64, sun.X, sun.Y, sun.Z, maxKm);
        Write(b, 80, cameraScene.X, cameraScene.Y, cameraScene.Z, margin);
        Write(b, 96, mist.X, mist.Y, cloudFloorKm, shadows ? 1f : 0f);
        Write(b, 112, shadowX.X, shadowX.Y, shadowX.Z, shadowX.W);
        Write(b, 128, shadowY.X, shadowY.Y, shadowY.Z, shadowY.W);
        Write(b, 144, strength, softness, shadowTest, CloudShadows.OfMoon(shadowX, shadowY, sun, moon) ? 1f : 0f);
        Write(b, 160, moon.X, moon.Y, moon.Z, 0f);
        Write(b, 176, moonOverSun.X, moonOverSun.Y, moonOverSun.Z, moonOverSun == Vector3.Zero ? 0f : 1f);
        return b;
    }

    /// <summary>Toward the moon in the sky view's frame (the sun at azimuth 0 in the xy plane, as the sky light pass
    /// builds it): the moon's height kept, its azimuth taken relative to the sun's (the side, ±z, does not matter there).</summary>
    public static Vector3 MoonInSunFrame(Vector3 sun, Vector3 moon)
    {
        moon = moon.Normalized();
        var s = new Vector2(sun.X, sun.Z);
        var m = new Vector2(moon.X, moon.Z);
        float ml = m.Length();
        if (ml < 1e-6f)
            return new Vector3(0f, Mathf.Sign(moon.Y), 0f);
        float d = s.Length() < 1e-6f ? 0f : s.AngleTo(m);
        return new Vector3(Mathf.Cos(d) * ml, moon.Y, Mathf.Abs(Mathf.Sin(d)) * ml);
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
        for (int variant = 0; variant < Variants; variant++)
        {
            int pass = variant == AmbientMoon ? 3 : variant == AerialMoon ? 4 : variant;
            var source = new RDShaderSource { SourceCompute = PassSource(pass + 1, variant >= Passes), Language = RenderingDevice.ShaderLanguage.Glsl };
            RDShaderSpirV spirv = rd.ShaderCompileSpirVFromSource(source);
            if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
            {
                error = $"atmosphere LUT pass {pass + 1} does not compile:\n{spirv.CompileErrorCompute}";
                k.Dispose();
                return null;
            }
            k._shader[variant] = rd.ShaderCreateFromSpirV(spirv, $"atmosphere_lut_pass{pass + 1}{(variant >= Passes ? "_moon" : "")}");
            k._pipeline[variant] = rd.ComputePipelineCreate(k._shader[variant]);
        }
        k._params = rd.UniformBufferCreate(ParamBytes);
        k._moonParams = rd.UniformBufferCreate(ParamBytes);
        k._sampler = rd.SamplerCreate(new RDSamplerState
        {
            MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear,
            RepeatU = RenderingDevice.SamplerRepeatMode.ClampToEdge, RepeatV = RenderingDevice.SamplerRepeatMode.ClampToEdge,
        });
        k.Transmittance = k.Lut(TransmittanceWidth, TransmittanceHeight);
        k.MultiScatter = k.Lut(MultiScatterSize, MultiScatterSize);
        k.SkyView = k.Lut(SkyViewWidth, SkyViewHeight);
        k.SkyViewMoon = k.Lut(SkyViewWidth, SkyViewHeight);
        k.Ambient = k.Lut(AmbientWidth, 1);
        RDTextureFormat froxels = new()
        {
            TextureType = RenderingDevice.TextureType.Type3D,
            Width = AerialColumnsX, Height = AerialColumnsY, Depth = AerialSlices, Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat,
            UsageBits = RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.SamplingBit
                | RenderingDevice.TextureUsageBits.CanCopyFromBit,
        };
        k.Aerial = rd.TextureCreate(froxels, new RDTextureView());
        k.AerialShadowLoss = rd.TextureCreate(froxels, new RDTextureView());
        k._aerialParams = rd.UniformBufferCreate(AerialBytes);
        var white = new Godot.Collections.Array<byte[]> { new byte[] { 0, 0x3c, 0, 0x3c, 0, 0x3c, 0, 0x3c } };
        k._litShadow = rd.TextureCreate(new RDTextureFormat
        {
            Width = 1, Height = 1, Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit,
        }, new RDTextureView(), white);
        k._set[0] = k.Set(0, k.Transmittance);
        k._set[1] = k.Set(1, k.MultiScatter, k.Transmittance);
        k._set[2] = k.Set(2, k.SkyView, k.Transmittance, k.MultiScatter);
        k._set[3] = k.Set(3, k.Ambient, k.Transmittance, k.MultiScatter, k.SkyView);
        k._set[AmbientMoon] = k.Set(AmbientMoon, k.Ambient, k.Transmittance, k.MultiScatter, k.SkyView, k.SkyViewMoon);
        k._moonSet = k.SetWith(2, k.SkyViewMoon, k._moonParams, k.Transmittance, k.MultiScatter);
        error = "";
        return k;
    }

    private Rid Lut(int width, int height) => _rd.TextureCreate(new RDTextureFormat
    {
        Width = (uint)width, Height = (uint)height, Format = RenderingDevice.DataFormat.R16G16B16A16Sfloat,
        UsageBits = RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.SamplingBit
            | RenderingDevice.TextureUsageBits.CanCopyFromBit,
    }, new RDTextureView());

    private Rid Set(int pass, Rid output, params Rid[] inputs) => SetWith(pass, output, _params, inputs);

    private Rid SetWith(int pass, Rid output, Rid paramBlock, params Rid[] inputs)
    {
        var uniforms = new Godot.Collections.Array<RDUniform>();
        var block = new RDUniform { UniformType = RenderingDevice.UniformType.UniformBuffer, Binding = 0 };
        block.AddId(paramBlock);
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
        if (pass == 4 || pass == AerialMoon)
        {
            var aerialBlock = new RDUniform { UniformType = RenderingDevice.UniformType.UniformBuffer, Binding = 5 };
            aerialBlock.AddId(_aerialParams);
            uniforms.Add(aerialBlock);
            var loss = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 6 };
            loss.AddId(AerialShadowLoss);
            uniforms.Add(loss);
        }
        return _rd.UniformSetCreate(uniforms, _shader[pass], 0);
    }

    public void SetParams(byte[] block) => _rd.BufferUpdate(_params, 0, ParamBytes, block);

    /// <summary>The moon's sky view (<see cref="ParamBlock"/> with the moon's height and light).</summary>
    public void DispatchSkyViewMoon(byte[] block)
    {
        _rd.BufferUpdate(_moonParams, 0, ParamBytes, block);
        Dispatch(_pipeline[2], _moonSet, (SkyViewWidth + 7) / 8, (SkyViewHeight + 7) / 8);
    }

    /// <summary>The aerial pass's block (<see cref="AerialBlock"/>).</summary>
    public void SetAerialParams(byte[] block) => _rd.BufferUpdate(_aerialParams, 0, AerialBytes, block);

    /// <summary>The aerial perspective (reads the transmittance and MS LUTs, and <paramref name="shadowMap"/>,
    /// the clouds' shadow map, an RD texture; an invalid one is the lit placeholder).
    /// <paramref name="moon"/>: the variant with the moonlit haze (the block's moon must be set).</summary>
    public void DispatchAerial(Rid shadowMap, bool moon = false)
    {
        Rid shadow = shadowMap.IsValid && _rd.TextureIsValid(shadowMap) ? shadowMap : _litShadow;
        int v = moon ? AerialMoon : 4;
        ref Rid bound = ref moon ? ref _aerialMoonShadow : ref _aerialShadow;
        if (shadow != bound || !_set[v].IsValid || !_rd.UniformSetIsValid(_set[v]))
        {
            if (_set[v].IsValid && _rd.UniformSetIsValid(_set[v]))
                _rd.FreeRid(_set[v]);
            _set[v] = Set(v, Aerial, Transmittance, MultiScatter, shadow);
            bound = shadow;
        }
        Dispatch(v, (AerialColumnsX + 7) / 8, (AerialColumnsY + 7) / 8);
    }

    /// <summary>Transmittance, then multiple scattering (which reads it).</summary>
    public void DispatchAir()
    {
        Dispatch(0, (TransmittanceWidth + 7) / 8, (TransmittanceHeight + 7) / 8);
        Dispatch(1, MultiScatterSize, MultiScatterSize);
    }

    /// <summary>The sky view at the parameters' camera radius and sun (reads both other LUTs).</summary>
    public void DispatchSkyView() => Dispatch(2, (SkyViewWidth + 7) / 8, (SkyViewHeight + 7) / 8);

    /// <summary>The sky light (reads the sky view, so after it).
    /// <paramref name="moon"/>: the variant that adds the moonlit sky (reads the moon's sky view, so after it).</summary>
    public void DispatchAmbient(bool moon = false) => Dispatch(moon ? AmbientMoon : 3, AmbientWidth, 1);

    // One compute list per pass: the next reads what this one wrote, the graph orders them.
    private void Dispatch(int pass, int x, int y) => Dispatch(_pipeline[pass], _set[pass], x, y);

    private void Dispatch(Rid pipeline, Rid set, int x, int y)
    {
        long list = _rd.ComputeListBegin();
        _rd.ComputeListBindComputePipeline(list, pipeline);
        _rd.ComputeListBindUniformSet(list, set, 0);
        _rd.ComputeListDispatch(list, (uint)x, (uint)y, 1);
        _rd.ComputeListEnd();
    }

    public void Dispose()
    {
        foreach (int v in new[] { 4, AerialMoon })
            if (_set[v].IsValid && !_rd.UniformSetIsValid(_set[v]))
                _set[v] = default;
        // Sets before the textures and shaders they use; freeing a shader frees its pipeline.
        foreach (Rid rid in _set)
            if (rid.IsValid)
                _rd.FreeRid(rid);
        foreach (Rid rid in new[] { _moonSet, Transmittance, MultiScatter, SkyView, SkyViewMoon, Ambient, Aerial, AerialShadowLoss, _litShadow,
                     _sampler, _params, _moonParams, _aerialParams })
            if (rid.IsValid)
                _rd.FreeRid(rid);
        foreach (Rid rid in _shader)
            if (rid.IsValid)
                _rd.FreeRid(rid);
        Transmittance = MultiScatter = SkyView = SkyViewMoon = Ambient = Aerial = AerialShadowLoss = default;
    }
}

/// <summary>
/// Runs <see cref="AtmosphereLutKernels"/> for the game's sky (while <see cref="Enabled"/>): the air LUTs when <see cref="Air"/> changes, the sky
/// view every frame from the camera's height and the sun, on the render thread before the frame
/// renders (as <see cref="GrassGpuField"/>). Publishes the LUTs as global shader textures
/// (<c>atmo_transmittance</c>, <c>atmo_multiscatter</c>, <c>atmo_skyview</c>) with the camera's
/// radius (<c>atmo_view_radius_km</c>) and <see cref="SolarIrradiance"/>
/// (<c>atmo_solar_irradiance</c>). Every frame it also builds the sky light (8 × 1) and reads it back
/// (asynchronously, a few frames late) as <see cref="SkyLight"/>, from which it publishes the grass's sky
/// gradient (<c>atmo_sky_zenith</c>, <c>atmo_sky_horizon</c>, <c>atmo_sky_sunset</c>,
/// <c>atmo_sky_falloff</c>) and the ground under the sky cubemap (<c>atmo_ground_radiance</c>); the
/// clouds read it too (step 6). Disabled it dispatches nothing.
/// </summary>
public partial class AtmosphereLuts : Node
{
    /// <summary>GPU timestamps around the air LUTs and the sky view (<see cref="PerfPanel"/> adds them to the frame).</summary>
    public const string AirTimestamp = "Atmosphere air LUTs (compute)", SkyViewTimestamp = "Atmosphere sky view and light (compute)";
    private const string AirTimestampEnd = "<Atmosphere air LUTs", SkyViewTimestampEnd = "<Atmosphere sky view";

    private static readonly StringName TransmittanceGlobal = "atmo_transmittance", MultiScatterGlobal = "atmo_multiscatter",
 SkyViewGlobal = "atmo_skyview", SkyViewMoonGlobal = "atmo_skyview_moon", MoonIrradianceGlobal = "atmo_moon_irradiance", ViewRadiusGlobal = "atmo_view_radius_km", StarlightGlobal = "atmo_starlight", SolarGlobal = "atmo_solar_irradiance",
        ZenithGlobal = "atmo_sky_zenith", HorizonGlobal = "atmo_sky_horizon", SunsetGlobal = "atmo_sky_sunset",
        FalloffGlobal = "atmo_sky_falloff", GroundGlobal = "atmo_ground_radiance",
        GroundLightGlobal = "atmo_ground_light", GroundSkyGlobal = "atmo_ground_sky",
        AerialGlobal = "atmo_aerial", AerialViewProjGlobal = "atmo_aerial_view_proj", AerialParamsGlobal = "atmo_aerial_params",
        AerialFallbackGlobal = "atmo_aerial_fallback", AerialShadowLossGlobal = "atmo_aerial_shadow_loss",
        AerialShadowParamsGlobal = "atmo_aerial_shadow_params", SunGlobal = "atmo_sun_direction";

    /// <summary>The aerial perspective's farthest slice (km, the plan's 0–32 km).</summary>
    public const float AerialMaxKm = 32f;
    /// <summary>The froxel columns reach this much past the view's edges (ndc × it).</summary>
    public const float AerialMargin = 1.05f;
    /// <summary>The terrain's far ring's half size (m): the sky below the horizon is the haze at its edge.</summary>
    public float FarRingHalfSize { get; set; } = 2400f;
    /// <summary>The aerial perspective hazes the scene; off, the scene has no haze
    /// (`--aerial=off`, the bench step <c>aerial</c>).</summary>
    public bool AerialEnabled { get; set; } = true;
    /// <summary>The clouds' shadows in the aerial perspective (light shafts, plan step 8; bench step <c>apshadow</c>).</summary>
    public bool AerialShadows { get; set; } = true;
    /// <summary>GPU timestamps around the aerial perspective.</summary>
    public const string AerialTimestamp = "Atmosphere aerial perspective (compute)";
    private const string AerialTimestampEnd = "<Atmosphere aerial";

    /// <summary>The haze used where no froxel is (off the view, past <see cref="AerialMaxKm"/>, the clouds'
    /// resolve): the extinction at the camera (km⁻¹, per channel) thinning with height by e over a
    /// scale height (km, the extinction-weighted mean of the air's), the colour the sky's behind it.</summary>
    public static (Vector3 Extinction, float ScaleHeightKm) AerialFallback(AtmosphereParams air, float heightKm)
    {
        Vector3 ext = Atmosphere.Extinction(air, heightKm);
        float rayleigh = Atmosphere.Luminance(air.RayleighScattering) * Mathf.Exp(-heightKm / air.RayleighScaleHeight);
        float mie = (air.MieExtinction + Atmosphere.Luminance(air.MieAbsorption)) * Mathf.Exp(-heightKm / air.MieScaleHeight);
        float h = (rayleigh * air.RayleighScaleHeight + mie * air.MieScaleHeight) / Mathf.Max(rayleigh + mie, 1e-9f);
        return (ext, h);
    }

    /// <summary>The latest fallback haze (published as <c>atmo_aerial_fallback</c>), for the clouds' resolve.</summary>
    /// <summary>RadiusKm: the camera's distance from the planet's centre, as <c>atmo_view_radius_km</c>.</summary>
    public static (Vector3 Extinction, float ScaleHeightKm, float RadiusKm)? CurrentFallback { get; private set; }

    /// <summary>The RD textures of <c>aerial_lookup.gdshaderinc</c> (the froxels, their shadow loss, the sun's and the moon's sky view; empty while off) and, after each frame's build, the view-projection
    /// they were built with: for renderers outside Godot's shaders (the clouds' resolve).</summary>
    public static Godot.Collections.Array<Rid> HazeTextures { get; private set; } = new();
    /// <summary>Raised from _Process once this frame's froxels are set up: their view-projection, or null while off.</summary>
    public static event System.Action<Projection?>? AerialFramePublished;

    /// <summary>The solar irradiance at the top of the atmosphere in our units, π·K·W (the plan's
    /// "Brightness units", step 6): the sky view is lit by it, the sun disk too. One source for every consumer.
    /// The π: a Godot light of energy e lights a white Lambertian surface to radiance e·cos (Godot
    /// multiplies a light's energy by π against its BRDF's 1/π), which a physical irradiance E does at
    /// E·cos/π. The sun light's energy is K·W·T (<see cref="Atmosphere.SunLight"/>), so the sun's
    /// irradiance in the same units is π·K·W·T, and the sky must be lit by π·K·W for the sky light
    /// (Godot's ambient: the cubemap's irradiance / π) and the sun to keep the model's ratio.
    /// Times <see cref="PreExposure"/>.</summary>
    public static Vector3 SolarIrradiance => Mathf.Pi * Atmosphere.K * Atmosphere.W * PreExposure;

    /// <summary>The part of the day's exposure applied to the light sources rather than by the camera (pre-exposure,
    /// <see cref="DayExposure.PreExposure"/>): 1 by day, tens of thousands at night, so the moonlit scene (1/400 000
    /// of the sun) stays well inside the half-float buffers. Every light (sun, moon, stars, sky) is scaled by it
    /// alike, so their ratios stay physical. Set by <see cref="SceneSettings"/>.</summary>
    public static float PreExposure { get; set; } = 1f;

    /// <summary>The starlight on the ground, times its physical amount (0 none; <see cref="SceneSettings.Starlight"/>).</summary>
    public float Starlight { get; set; } = 1f;
    /// <summary>The moonless night sky's mean radiance, pre-exposed, as it lights the scene (the sky's cubemap, the grass's sky,
    /// the clouds): <see cref="NightSky.StarlightRadiance"/> in the sunlight's colour, as the visible sky's glow.</summary>
    private Vector3 StarlightRadiance =>
        SolarIrradiance * (NightSky.StarlightRadiance * Starlight / Atmosphere.Luminance(Mathf.Pi * Atmosphere.K * Atmosphere.W));

    /// <summary>Toward the moon, and its irradiance over the sun's (rgb: <see cref="SkyEphemeris.MoonOverSun"/>
    /// × <see cref="SkyEphemeris.MoonTint"/>; zero lights nothing). The moon's sky view is lit by it.</summary>
    public Vector3 MoonDirection { get; set; } = Vector3.Down;
    public Vector3 MoonOverSun { get; set; }
    /// <summary>The directional light's direction (sun or moon) for the clouds' sun tint (<see cref="CloudSunTint"/>).</summary>
    public Vector3 LightDirection { get; set; } = Vector3.Up;
    /// <summary>Its colour (linear) × energy, for the ground past the far ring (shaders/far_meadow_light.gdshaderinc).</summary>
    public Vector3 LightRadiance { get; set; }

    /// <summary>The height of the clouds' base (km), up to which their shadows darken the air and at which the sky and
    /// the sun light them; <see cref="Clouds"/> sets it from their settings every frame. Kept just above the
    /// ground, where the sky light is still defined.</summary>
    public static float CloudBaseKm
    {
        get => _cloudBaseKm;
        set => _cloudBaseKm = Mathf.Max(value, 0.001f);
    }
    private static float _cloudBaseKm = AtmosphereLutKernels.CloudHeightKm;

    /// <summary>Toward the sun as the sky was last built (the night's Purkinje shift reads its height).</summary>
    public static Vector3 CurrentSun { get; private set; } = Vector3.Up;
    /// <summary>Toward the moon, as the moon's sky view was last built with.</summary>
    public static Vector3 CurrentMoon { get; private set; } = Vector3.Down;

    /// <summary>The latest sky light read back (null while disabled or before the first read).</summary>
    public static AtmosphereSkyLight? SkyLight { get; private set; }

    /// <summary>The sun's colour at the clouds' height over its colour at the camera, T(cloud) / T(camera)
    /// (the clouds see a less reddened sun; the light's colour × energy is the camera's).</summary>
    public static Vector3 CloudSunTint { get; private set; } = Vector3.One;

    /// <summary>What lights the clouds by their own height (<see cref="CloudLight"/>): the air, the moon's light over the
    /// sun's, and toward the scene's light, all as of the last frame; null while disabled.</summary>
    public static (AtmosphereParams Air, Vector3 MoonOverSun, Vector3 SceneLight)? CloudAir { get; private set; }
    /// <summary>The transmittance LUT on the rendering device, once built.</summary>
    public static Rid TransmittanceRd { get; private set; }

    /// <summary>The meadow's albedo under the sky cubemap: <see cref="SkyMaterialGround"/>, else this.</summary>
    private static readonly Color DefaultGroundAlbedo = new Color(0.32f, 0.34f, 0.26f).SrgbToLinear();

    /// <summary>The sky material's <c>ground_color</c> (linear): the meadow's albedo seen from far away,
    /// which the sky's cubemap and the clouds' ground light use too.</summary>
    public static Vector3 SkyMaterialGround(Viewport? viewport)
    {
        var sky = viewport?.FindWorld3D()?.Environment?.Sky?.SkyMaterial as ShaderMaterial;
        Color c = sky?.GetShaderParameter("ground_color").AsColor().SrgbToLinear() ?? DefaultGroundAlbedo;
        return new Vector3(c.R, c.G, c.B);
    }

    /// <summary>Whether the LUTs are built and the sky view updated each frame.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (value && !_enabled)
                _airDirty = true;
            if (!value)
            {
                SkyLight = null;
                CurrentFallback = null;
                RenderingServer.GlobalShaderParameterSet(AerialParamsGlobal, Vector4.Zero);
                _ambientRaw = null;
                CloudSunTint = Vector3.One;
                CloudAir = null;
            }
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
    /// <summary>The valley mist (<see cref="AtmosphereLook.Mist"/>): ceiling km (world height), extinction km⁻¹; y 0 is none.</summary>
    public Vector2 Mist { get; set; }
    /// <summary>The look's artistic tint on the sky's in-scatter (never the sun).</summary>
    public Color Tint { get; set; } = Colors.White;
    /// <summary>Rebuilds the air LUTs every frame (the bench step <c>atmoluts</c> measures their cost).</summary>
    public bool RebuildEveryFrame { get; set; }

    /// <summary>Frames whose air LUTs were rebuilt (tests: none in steady state).</summary>
    public int AirBuilds => Volatile.Read(ref _airBuilds);
    /// <summary>Frames whose sky view was built (none while disabled).</summary>
    public int SkyViewBuilds => Volatile.Read(ref _skyViewBuilds);
    /// <summary>Sky-light read-backs that arrived.</summary>
    public int SkyLightReads => Volatile.Read(ref _skyLightReads);

    private bool _enabled;
    private AtmosphereParams _air = Atmosphere.ReferenceAir;
    private bool _airDirty = true;
    private int _airBuilds, _skyViewBuilds, _skyLightReads;
    private float[]? _ambientRaw;
    private volatile bool _readPending;

    // Render thread.
    private AtmosphereLutKernels? _kernels;
    private bool _failed;
    private volatile bool _ready, _exited;
    private Texture2Drd? _transmittance, _multiscatter, _skyview, _skyviewMoon;
    private Texture3Drd? _aerial, _aerialLoss;
    private Projection _aerialViewProj;
    private ImageTexture? _blank;

    public override void _EnterTree() => _exited = false;

    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.Plants; // after the camera moved
        // `-- --ap-shadows=off` / `--aerial=off` (to compare looks).
        if (CommandLine.Value("--ap-shadows") == "off")
            AerialShadows = false;
        if (CommandLine.Value("--aerial") == "off")
            AerialEnabled = false;
    }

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
        Vector3 moon = MoonDirection.Normalized();
        Vector3 moonSolar = solar * MoonOverSun;
        // The moon lights the haze and the sky light too once its direct light on the ground is no longer
        // lost in the sun's (faded in, so the switch does not pop; 0 by day keeps the day's image as it was).
        float moonWeight = MoonLightWeight(
            Atmosphere.Luminance(Atmosphere.SunAtGround(_air, sun, height)) * Mathf.Max(sun.Y, 0f),
            Atmosphere.Luminance(Atmosphere.SunAtGround(_air, moon, height) * MoonOverSun) * Mathf.Max(moon.Y, 0f));
        // By night always in full: the moon's sky glows before it rises and after it sets, as the sun's does.
        moonWeight = Mathf.Max(moonWeight, NightMoonWeight(DayExposure.Elevation(sun)));
        MoonWeight = moonWeight;
        byte[] block = AtmosphereLutKernels.ParamBlock(_air, radius, sun.Y, solar, CloudBaseKm,
            AtmosphereLutKernels.MoonInSunFrame(sun, moon), moonSolar * moonWeight, moonWeight);
        byte[] moonBlock = AtmosphereLutKernels.ParamBlock(_air, radius, moon.Y, moonSolar, CloudBaseKm);
        SetGlobal(MoonIrradianceGlobal, SolarIrradiance * MoonOverSun);
        SetGlobal(ViewRadiusGlobal, radius);
        SetGlobal(SolarGlobal, SolarIrradiance);
        SetGlobal(StarlightGlobal, StarlightRadiance);
        SetGlobal(SunGlobal, sun);
        (CurrentSun, CurrentMoon) = (sun, moon);
        byte[]? aerial = camera != null && AerialEnabled ? AerialFrame(camera, sun, moon, MoonOverSun * moonWeight) : null;
        RenderingServer.GlobalShaderParameterSet(AerialParamsGlobal,
            new Vector4(AerialMaxKm, 1f / AerialMargin, FarRingHalfSize, aerial != null && _aerial != null ? 1f : 0f));
        var (ext, scale) = AerialFallback(_air, height);
        CurrentFallback = (ext, scale, radius);
        RenderingServer.GlobalShaderParameterSet(AerialFallbackGlobal, new Vector4(ext.X, ext.Y, ext.Z, scale));
        AerialFramePublished?.Invoke(aerial != null && _aerial != null ? _aerialViewProj : null);
        Rid shadowMap = AerialShadows ? CloudShadows.MapRd : default;
        // The sky above the horizon takes the clouds' shadows out of its air up to their floor (sky.gdshader).
        RenderingServer.GlobalShaderParameterSet(AerialShadowParamsGlobal, new Vector4(CloudBaseKm, 0f, 0f,
            aerial != null && _aerialLoss != null && AerialShadows && CloudShadows.Active ? 1f : 0f));
        bool air = _airDirty || RebuildEveryFrame;
        _airDirty = false;
        RenderingServer.CallOnRenderThread(Callable.From(() => Dispatch(block, moonBlock, air, aerial, shadowMap, moonWeight > 0f)));
        UpdateSkyLight(sun, height);
    }

    /// <summary>This frame's aerial block, and publishes the view-projection the shaders look the froxels up
    /// with (the same as built with: no lag between the froxels and the frame's lookups).</summary>
    private byte[] AerialFrame(Camera3D camera, Vector3 sun, Vector3 moon, Vector3 moonOverSun)
    {
        var view = new Projection(new Transform3D(camera.GlobalBasis.Orthonormalized().Inverse(), Vector3.Zero));
        Projection viewProj = camera.GetCameraProjection() * view;
        RenderingServer.GlobalShaderParameterSet(AerialViewProjGlobal, viewProj);
        _aerialViewProj = viewProj;
        Vector2 mist = Mist;
        bool shadows = AerialShadows && CloudShadows.Active;
        return AtmosphereLutKernels.AerialBlock(viewProj.Inverse(), sun, AerialMaxKm, camera.GlobalPosition, AerialMargin, mist,
            CloudBaseKm, shadows, CloudShadows.RowXValue, CloudShadows.RowYValue,
            ShaderGlobals.Get(CloudShadows.StrengthGlobal).AsSingle(), ShaderGlobals.Get(CloudShadows.SoftnessGlobal).AsSingle(),
            ShaftDebug.ShadowTest, moon, moonOverSun);
    }

    /// <summary>How much of the moon's light the haze and the sky light take (0..1), from the luminance of the sun's
    /// and the moon's direct light on the flat ground: 0 while the moon's is under 1/1000 of the sun's (by day, 1/400 000),
    /// 1 from 1/100 on (from just before sunset); smooth between, where the moon's share is too small to see.</summary>
    public static float MoonLightWeight(float sunGround, float moonGround)
    {
        if (moonGround <= 0f)
            return 0f;
        if (sunGround <= 0f)
            return 1f;
        return Mathf.SmoothStep(1e-3f, 1e-2f, moonGround / sunGround);
    }

    /// <summary>The least <see cref="MoonLightWeight"/> by the sun's height: the moon's sky must not wait for its disk to rise
    /// (it popped in then, plain to see once the eye is adapted to the dark). Comes in where twilight outshines it.</summary>
    public static float NightMoonWeight(float sunElevationDeg) => Mathf.SmoothStep(-6f, -8f, sunElevationDeg);

    /// <summary>This frame's <see cref="MoonLightWeight"/> (tests, debugging).</summary>
    public float MoonWeight { get; private set; }

    /// <summary>The sky light from the latest read-back, and what follows from it.</summary>
    private void UpdateSkyLight(Vector3 sun, float heightKm)
    {
        // Along the light the clouds are lit by: once the moon is the light, the sun's ratio (deep red, ×4
        // where the sun has just set: its light still reaches the clouds, not the ground) tinted the
        // moonlit clouds red-brown.
        Vector3 toLight = LightDirection.Normalized();
        Vector3 groundT = Atmosphere.Transmittance(_air, heightKm, toLight.Y);
        Vector3 cloudT = Atmosphere.Transmittance(_air, CloudBaseKm, toLight.Y);
        CloudSunTint = new Vector3(SunRatio(cloudT.X, groundT.X), SunRatio(cloudT.Y, groundT.Y), SunRatio(cloudT.Z, groundT.Z));
        CloudAir = (_air, MoonOverSun, toLight);
        float[]? raw = Volatile.Read(ref _ambientRaw);
        if (raw == null)
            return;
        AtmosphereSkyLight air = AtmosphereSkyLight.FromTexels(raw);
        AtmosphereSkyLight light = air.Plus(StarlightRadiance);
        SkyLight = light;
        var (zenith, horizon, sunset, falloff) = light.Gradient();
        SetGlobal(ZenithGlobal, zenith);
        SetGlobal(HorizonGlobal, horizon);
        SetGlobal(SunsetGlobal, sunset);
        SetGlobal(FalloffGlobal, falloff);
        Vector3 sunLight = Atmosphere.K * PreExposure * Atmosphere.SunAtGround(_air, sun, heightKm);
        Vector3 moon = MoonDirection.Normalized();
        Vector3 moonLight = Atmosphere.K * PreExposure * Atmosphere.SunAtGround(_air, moon, heightKm) * MoonOverSun;
        // The sun's and the moon's light on the flat ground (each × its cosine).
        Vector3 ground = sunLight * Mathf.Max(sun.Y, 0f) + moonLight * Mathf.Max(moon.Y, 0f);
        SetGlobal(GroundGlobal, light.GroundRadiance(SkyMaterialGround(GetViewport()), ground, 1f));
        SetGlobal(GroundLightGlobal, LightRadiance);
        SetGlobal(GroundSkyGlobal, light.GroundIrradiance / Mathf.Pi);
    }

    private readonly System.Collections.Generic.Dictionary<StringName, Vector3> _published = new();

    // Only on a change: a global the sky shader reads marks the sky (and its radiance cubemap) for an update.
    private void SetGlobal(StringName name, Vector3 value)
    {
        if (_published.TryGetValue(name, out Vector3 last) && last == value)
            return;
        _published[name] = value;
        RenderingServer.GlobalShaderParameterSet(name, value);
    }

    private void SetGlobal(StringName name, float value)
    {
        var v = new Vector3(value, 0f, 0f);
        if (_published.TryGetValue(name, out Vector3 last) && last == v)
            return;
        _published[name] = v;
        RenderingServer.GlobalShaderParameterSet(name, value);
    }

    // Capped: past the camera's horizon the ratio would grow without bound while both fade out.
    private static float SunRatio(float cloud, float ground) => ground > 1e-4f ? Mathf.Min(cloud / ground, 4f) : 1f;

    private void Dispatch(byte[] block, byte[] moonBlock, bool air, byte[]? aerial, Rid shadowMap, bool moon)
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
        _kernels.DispatchSkyViewMoon(moonBlock);
        _kernels.DispatchAmbient(moon); // with the moon: reads both sky views
        rd.CaptureTimestamp(SkyViewTimestampEnd);
        Interlocked.Increment(ref _skyViewBuilds);
        if (aerial != null)
        {
            rd.CaptureTimestamp(AerialTimestamp);
            _kernels.SetAerialParams(aerial);
            _kernels.DispatchAerial(shadowMap, moon);
            rd.CaptureTimestamp(AerialTimestampEnd);
        }
        if (!_readPending)
        {
            _readPending = true;
            rd.TextureGetDataAsync(_kernels.Ambient, 0, Callable.From<byte[]>(OnSkyLight));
        }
        _ready = true;
    }

    // Render thread, once the copy is done.
    private void OnSkyLight(byte[] data)
    {
        _readPending = false;
        if (_exited || !_enabled)
            return;
        var f = new float[data.Length / 2];
        for (int i = 0; i < f.Length; i++)
            f[i] = (float)BitConverter.ToHalf(data, i * 2);
        Volatile.Write(ref _ambientRaw, f);
        Interlocked.Increment(ref _skyLightReads);
    }

    private void Publish()
    {
        AtmosphereLutKernels k = _kernels!;
        _transmittance = new Texture2Drd { TextureRdRid = k.Transmittance };
        TransmittanceRd = k.Transmittance;
        _multiscatter = new Texture2Drd { TextureRdRid = k.MultiScatter };
        _skyview = new Texture2Drd { TextureRdRid = k.SkyView };
        _skyviewMoon = new Texture2Drd { TextureRdRid = k.SkyViewMoon };
        RenderingServer.GlobalShaderParameterSet(SkyViewMoonGlobal, _skyviewMoon);
        _aerial = new Texture3Drd { TextureRdRid = k.Aerial };
        HazeTextures = new Godot.Collections.Array<Rid> { k.Aerial, k.AerialShadowLoss, k.SkyView, k.SkyViewMoon };
        RenderingServer.GlobalShaderParameterSet(AerialGlobal, _aerial);
        _aerialLoss = new Texture3Drd { TextureRdRid = k.AerialShadowLoss };
        RenderingServer.GlobalShaderParameterSet(AerialShadowLossGlobal, _aerialLoss);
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
            foreach (StringName name in new[] { TransmittanceGlobal, MultiScatterGlobal, SkyViewGlobal, SkyViewMoonGlobal })
                RenderingServer.GlobalShaderParameterSet(name, _blank);
            var blank3d = new ImageTexture3D();
            blank3d.Create(Image.Format.Rgbaf, 1, 1, 1, false, new Godot.Collections.Array<Image> { Image.CreateEmpty(1, 1, false, Image.Format.Rgbaf) });
            RenderingServer.GlobalShaderParameterSet(AerialGlobal, blank3d);
            RenderingServer.GlobalShaderParameterSet(AerialShadowLossGlobal, blank3d);
            RenderingServer.GlobalShaderParameterSet(AerialParamsGlobal, Vector4.Zero);
            RenderingServer.GlobalShaderParameterSet(AerialShadowParamsGlobal, Vector4.Zero);
            _transmittance = _multiscatter = _skyview = _skyviewMoon = null;
            _aerial = _aerialLoss = null;
            HazeTextures = new();
            TransmittanceRd = default;
            AerialFramePublished?.Invoke(null);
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
