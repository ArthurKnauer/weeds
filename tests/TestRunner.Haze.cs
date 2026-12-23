using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

/// <summary>
/// The haze's numbers: what a surface gets (<c>SCENE_HAZE_OUTPUT</c>, haze.gdshaderinc), what a cloud gets (the
/// resolve's <c>host_haze()</c>, with the running effect's own Params buffer and textures) and the C# model
/// (<see cref="Atmosphere.AerialPerspective"/>), at the same points in the running scene.
/// </summary>
public partial class TestRunner
{
    private const int HazeDirections = Grid / 6;
    /// <summary>In-scatter that shows as black: the least the errors of light are relative to.</summary>
    private const float BlackHaze = 1e-4f;

    /// <summary>One situation: its name, the sun, the moon's age, <see cref="SceneSettings.CloudHazeExposure"/>, the camera's height
    /// above the ground (m) and whether the clouds' shadows are in the air (the C# model has none).
    /// Afterglow: the sky's light comes from hundreds of km away, over the shadowed air in between. Past the froxels
    /// aerial_lookup() spreads it over all the air, so the model's far light is only printed.</summary>
    private sealed record HazeCase(string Name, float Hours, float Month, float Latitude, float MoonAge, float Exposure, float Height, bool Shadows, bool Afterglow = false);

    private static readonly HazeCase[] HazeCases =
    {
        new("noon", 13f, 6f, 48f, 14.77f, 1f, 0f, false),
        new("noon, 1500 m up", 13f, 6f, 48f, 14.77f, 1f, 1500f, false),
        new("low sun", 19f, 6f, 48f, 14.77f, 1f, 0f, false),
        new("low sun, half the exposure", 19f, 6f, 48f, 14.77f, 0.5f, 0f, false),
        new("low sun, clouds' shadows, 150 m up", 19f, 6f, 48f, 14.77f, 1f, 150f, true),
        new("sunset, 1500 m up", 19.8f, 6f, 48f, 14.77f, 1f, 1500f, false),
        new("full moon", 19f, 0f, 52f, 14.77f, 1f, 0f, false),
        new("full moon, no exposure", 19f, 0f, 52f, 14.77f, 0f, 0f, false),
        new("moonless twilight", 17.3f, 0f, 52f, 0f, 1f, 0f, false, true),
        new("moonless", 19f, 0f, 52f, 0f, 1f, 0f, false, true),
    };

    [Test("Haze: a surface, a cloud and the C# model get the same transmittance and in-scatter per channel, 10 m to 120 km, by day, low sun and night")]
    private async Task HazeParity()
    {
        double timeScale = Engine.TimeScale;
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var settings = main.GetNode<SceneSettings>("SceneSettings");
            var camera = main.GetNode<Camera3D>("Player/Head/Camera3D");
            var player = main.GetNode<Node3D>("Player");
            for (int i = 0; i < 20; i++)
                await NextFrame(); // the player lands, the textures come
            Engine.TimeScale = 0.0; // every frame the same from here
            float ground = player.GlobalPosition.Y;
            float[] distances = Enumerable.Range(0, Grid).Select(i => 10f * Mathf.Pow(12000f, i / (Grid - 1f))).ToArray();
            
            var multiScatter = new Dictionary<AtmosphereParams, Func<float, float, Vector3>>();
            foreach (HazeCase c in HazeCases)
            {
                (settings.SunMonth, settings.SunLatitude, settings.SunHours) = (c.Month, c.Latitude, c.Hours);
                (settings.MoonAge, settings.CloudHazeExposure) = (c.MoonAge, c.Exposure);
                settings.Luts!.AerialShadows = c.Shadows;
                player.GlobalPosition = player.GlobalPosition with { Y = ground + c.Height };
                for (int i = 0; i < 8; i++)
                    await NextFrame();

                Vector3[] directions = HazeTestDirections(camera);
                float[] surface = null!;
                await GpuFloatGrid("res://tests/haze_parity.gdshader", new Action<ShaderMaterial>[] { m =>
                {
                    m.SetShaderParameter("camera_to_world", new Projection(camera.GlobalTransform));
                    m.SetShaderParameter("directions", directions);
                    m.SetShaderParameter("distances", distances);
                } }, (_, values) => surface = values);
                float[] cloud = await CloudHaze(main, directions.SelectMany(d => distances.Select(m => d * m)).ToArray());

                float exposure = SceneSettings.OwnRadianceExposure;
                Vector3 T(int d, int i) => new(surface[(d * 6) * Grid + i], surface[(d * 6 + 1) * Grid + i], surface[(d * 6 + 2) * Grid + i]);
                Vector3 L(int d, int i) => new(surface[(d * 6 + 3) * Grid + i], surface[(d * 6 + 4) * Grid + i], surface[(d * 6 + 5) * Grid + i]);
                // Errors of light are relative to the haze's full light in that direction (the farthest point's).
                float cloudError = 0f, step = 0f;
                for (int d = 0; d < directions.Length; d++)
                {
                    float full = Mathf.Max(MaxAbs(L(d, Grid - 1)), BlackHaze); // a moonless night has none
                    Check(float.IsFinite(full) && (full > BlackHaze || c.MoonAge == 0f), $"{c.Name}: no haze toward {directions[d]} ({L(d, Grid - 1)})");
                    for (int i = 0; i < Grid; i++)
                    {
                        int at = (d * Grid + i) * 8;
                        // The surface's light has the exposure from Godot; the cloud's gets it in host_haze().
                        var cloudT = new Vector3(cloud[at], cloud[at + 1], cloud[at + 2]) / exposure;
                        var cloudL = new Vector3(cloud[at + 4], cloud[at + 5], cloud[at + 6]);
                        float error = Mathf.Max(MaxAbs(cloudT - T(d, i)), MaxAbs(cloudL - L(d, i)) / full);
                        Check(float.IsFinite(error) && error < 1e-3f,
                            $"{c.Name}, {distances[i]:0} m toward {directions[d]}: surface T {T(d, i)} L {L(d, i)}, cloud T {cloudT} L {cloudL}");
                        cloudError = Mathf.Max(cloudError, error);
                        // No step anywhere, the froxels' end included: distances 10 % apart.
                        if (i > 0)
                            step = Mathf.Max(step, Mathf.Max(MaxAbs(T(d, i) - T(d, i - 1)), MaxAbs(L(d, i) - L(d, i - 1)) / full));
                    }
                }
                // Before 2026-12-23 the surfaces' light fell to nothing past the froxels under a full moon.
                Check(step < 0.1f, $"{c.Name}: a step of {step:0.000} between points 10 % apart");
                string model = "";
                if (!c.Shadows)
                {
                    AtmosphereParams air = settings.Luts.Air;
                    if (!multiScatter.TryGetValue(air, out var ms))
                        multiScatter[air] = ms = MultiScatterSampler(BuildAtmosphereLuts(air, 30f).MultiScatter);
                    var (near, far) = HazeAgainstModel(c, settings.Luts, ms, camera.GlobalPosition.Y / 1000f, directions, distances, T, L, exposure);
                    model = $"; C# model to 31 km: T {near.T:0.000}, light {near.Light:0.000}, past: T {far.T:0.000}, light {far.Light:0.000}";
                    // The froxels hold one transmittance, spread over the channels as at the camera, and few columns near the
                    // horizon; past them the air thins by one scale height.
                    Check(near.T < 0.05f && near.Light < 0.1f && far.T < 0.15f && (c.Afterglow || far.Light < 0.25f), $"{c.Name}: off the C# model{model}");
                }
                GD.Print($"    {c.Name} (exposure {exposure:0.00}, pre-exposure {AtmosphereLuts.PreExposure:0.00}): cloud vs surface {cloudError:0.0000000}, largest step {step:0.000}{model}");
            }
        }
        finally
        {
            Engine.TimeScale = timeScale;
            // The night's exposure is static: back to the day's for the tests after this one.
            main.GetNode<SceneSettings>("SceneSettings").SunHours = 13f;
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    /// <summary>Three columns of the view from a little under the horizon to its top, and one direction behind the camera.</summary>
    private static Vector3[] HazeTestDirections(Camera3D camera)
    {
        Vector3 ahead = -camera.GlobalBasis.Z;
        ahead = (ahead with { Y = 0f }).Normalized();
        var directions = new List<Vector3>();
        foreach (float yaw in new[] { -0.5f, 0f, 0.5f })
            foreach (float up in new[] { -0.02f, 0.003f, 0.03f, 0.1f, 0.3f })
                directions.Add((ahead.Rotated(Vector3.Up, yaw) + Vector3.Up * up).Normalized());
        directions.Add((-ahead + Vector3.Up * 0.05f).Normalized());
        Check(directions.Count == HazeDirections, "one direction per six rows");
        return directions.ToArray();
    }

    /// <summary>The largest differences of the surface's haze from <see cref="Atmosphere.AerialPerspective"/>, sun and moon.</summary>
    private static ((float T, float Light) Near, (float T, float Light) Far) HazeAgainstModel(HazeCase c, AtmosphereLuts luts, Func<float, float, Vector3> ms, float heightKm,
        Vector3[] directions, float[] distances, Func<int, int, Vector3> t, Func<int, int, Vector3> l, float exposure)
    {
        float r = Atmosphere.PlanetRadiusKm + heightKm + 0.001f;
        (float T, float Light) near = default, far = default;
        for (int d = 0; d < directions.Length - 1; d++) // not the one behind: the froxels aren't there
        {
            float full = Mathf.Max(MaxAbs(l(d, Grid - 1)), BlackHaze) / exposure;
            for (int i = 23; i < Grid; i += 8)
            {
                float km = distances[i] / 1000f;
                if ((new Vector3(0f, r, 0f) + directions[d] * km).Length() < Atmosphere.PlanetRadiusKm)
                    continue; // under the ground
                var (light, modelT) = Atmosphere.AerialPerspective(luts.Air, r, directions[d], AtmosphereLuts.CurrentSun, AtmosphereLuts.SolarIrradiance, ms, km, luts.Mist, 1f, 100);
                if (luts.MoonWeight > 0f)
                    light += Atmosphere.AerialPerspective(luts.Air, r, directions[d], AtmosphereLuts.CurrentMoon, AtmosphereLuts.SolarIrradiance * luts.MoonOverSun * luts.MoonWeight, ms, km, luts.Mist, 1f, 100).InScatter;
                float lightError = MaxAbs(l(d, i) / exposure - light) / full, tError = MaxAbs(t(d, i) - modelT);
                if (km < 31f)
                    near = (Mathf.Max(near.T, tError), Mathf.Max(near.Light, lightError));
                else
                    far = (Mathf.Max(far.T, tError), Mathf.Max(far.Light, lightError));
            }
        }
        return (near, far);
    }

    /// <summary>The resolve's haze on a white cloud with no light to add, and the light it adds to a black opaque one
    /// (8 floats a point: rgb and 0, twice), by the resolve's own code, Params buffer and textures.</summary>
    private async Task<float[]> CloudHaze(Node main, Vector3[] points)
    {
        const string compute = "res://addons/SunshineClouds3/Compute/";
        string common = FileAccess.GetFileAsString(compute + "SunshineClouds3Common.glslinc");
        string source = $"#version 450\n#define MAX_DIRECTIONAL_LIGHTS 4\n#define COUNT {points.Length * 2}\n"
            + Regex.Match(common, @"layout\(set = 0, binding = 3, std140\) uniform Params \{.*?\} params;", RegexOptions.Singleline).Value + "\n"
            + string.Concat(new[] { "sky_haze", "atmosphere_maths", "aerial_lookup" }.Select(f => FileAccess.GetFileAsString($"res://shaders/{f}.gdshaderinc") + "\n"))
            + FileAccess.GetFileAsString(compute + "SunshineClouds3HostHaze.glslinc") + """

            layout(local_size_x = 64) in;
            layout(set = 0, binding = 0, std430) restrict buffer Points { vec4 at[]; } points;
            void main() {
                uint i = gl_GlobalInvocationID.x * 2u;
                if (i >= uint(COUNT)) return;
                vec3 p = points.at[i].xyz;
                points.at[i] = vec4(host_haze(vec3(1.0), 0.0, p), 0.0);
                points.at[i + 1u] = vec4(host_haze(vec3(0.0), 1.0, p), 0.0);
            }
            """;
        Check(common.Contains("#define MAX_DIRECTIONAL_LIGHTS 4"), "SunshineClouds3's MAX_DIRECTIONAL_LIGHTS changed: update CloudHaze()");
        CompositorEffect effect = main.GetNode<Clouds>("Clouds").Camera.Compositor.CompositorEffects.First(e => e.Get("meadow_aerial").VariantType == Variant.Type.PackedFloat32Array);
        Check(effect.Get("meadow_aerial").AsFloat32Array().Length == 32, "the clouds have no aerial perspective");
        var parameters = effect.Get("params_buffer").AsRid();
        Rid[] textures = AtmosphereLuts.HazeTextures.ToArray();
        var bytes = new byte[points.Length * 32];
        Buffer.BlockCopy(points.SelectMany(p => new[] { p.X, p.Y, p.Z, 0f, 0f, 0f, 0f, 0f }).ToArray(), 0, bytes, 0, bytes.Length);
        byte[]? result = null;
        string error = "";
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            RenderingDevice rd = RenderingServer.GetRenderingDevice();
            RDShaderSpirV spirv = rd.ShaderCompileSpirVFromSource(new RDShaderSource { Language = RenderingDevice.ShaderLanguage.Glsl, SourceCompute = source });
            if (spirv.CompileErrorCompute.Length > 0)
            {
                (error, result) = (spirv.CompileErrorCompute, Array.Empty<byte>());
                return;
            }
            Rid shader = rd.ShaderCreateFromSpirV(spirv), buffer = rd.StorageBufferCreate((uint)bytes.Length, bytes);
            Rid sampler = rd.SamplerCreate(new RDSamplerState { MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear });
            var uniforms = new Godot.Collections.Array<RDUniform>();
            void Bind(RenderingDevice.UniformType type, int binding, params Rid[] ids)
            {
                var u = new RDUniform { UniformType = type, Binding = binding };
                foreach (Rid id in ids)
                    u.AddId(id);
                uniforms.Add(u);
            }
            Bind(RenderingDevice.UniformType.StorageBuffer, 0, buffer);
            Bind(RenderingDevice.UniformType.UniformBuffer, 3, parameters);
            for (int i = 0; i < textures.Length; i++)
                Bind(RenderingDevice.UniformType.SamplerWithTexture, 38 + i, sampler, textures[i]);
            Rid set = rd.UniformSetCreate(uniforms, shader, 0), pipeline = rd.ComputePipelineCreate(shader);
            long list = rd.ComputeListBegin();
            rd.ComputeListBindComputePipeline(list, pipeline);
            rd.ComputeListBindUniformSet(list, set, 0);
            rd.ComputeListDispatch(list, (uint)(points.Length + 63) / 64, 1, 1);
            rd.ComputeListEnd();
            result = rd.BufferGetData(buffer);
            foreach (Rid rid in new[] { set, pipeline, shader, buffer, sampler })
                rd.FreeRid(rid);
        }));
        for (int i = 0; i < 10 && result == null; i++)
            await NextFrame();
        Check(error == "" && result != null, "host_haze() did not run: " + error);
        var values = new float[result!.Length / 4];
        Buffer.BlockCopy(result, 0, values, 0, result.Length);
        return values;
    }
}
