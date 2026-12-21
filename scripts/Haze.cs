using Godot;

namespace Meadow;

/// <summary>
/// The aerial-perspective haze's one source: each frame it publishes the haze's
/// parameters as global shader parameters, which the scene shaders read through
/// <c>haze.gdshaderinc</c> (their <c>FOG</c>) and <see cref="VolumetricClouds3"/>
/// passes on to the clouds' resolve, so the far ground, the plants and the clouds
/// fade into the same haze (maths: <c>haze_of()</c> in <c>sky_haze.gdshaderinc</c>).
///
/// The haze's density at ground level, the valley mist and the switch are the
/// environment's fog settings (lighting presets, tuning panel, perf panel), so
/// they stay where they were tuned; this adds the height it thins with, which
/// lets the clouds kilometres up stay clear overhead and melt into the horizon.
/// Materials that don't write <c>FOG</c> keep Godot's own fog with the same density.
/// </summary>
public partial class Haze : Node
{
    /// <summary>Its world's environment and sky are read.</summary>
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>The sun: its direction and colour warm the haze like the sky's glow.</summary>
    [Export] public DirectionalLight3D Sun { get; set; } = null!;
    /// <summary>Owns the sun's total energy when it is split. Optional.</summary>
    [Export] public CanopyShadow? CanopyShadow { get; set; }
    /// <summary>Height (m) over which the haze thins by e: low keeps the sky above clear,
    /// so clouds overhead keep their contrast while those near the horizon fade.</summary>
    [Export(PropertyHint.Range, "20,5000,10,suffix:m")] public float ScaleHeight { get; set; } = 60f;
    /// <summary>Height (m, scene y) where the haze has the environment's fog density.</summary>
    [Export(PropertyHint.Range, "-100,500,1,suffix:m")] public float BaseHeight { get; set; } = 0f;

    internal static readonly StringName ParamsGlobal = "haze_params", MistGlobal = "haze_mist",
        GlowGlobal = "haze_glow", SunGlobal = "haze_sun";
    private static readonly StringName SunGlow = "sun_glow", MoonGlobal = "moon_direction";

    public override void _Ready()
    {
        NodeRefs.Validate(this);
        // `-- --haze-height=<m>` sets the scale height (to compare looks).
        if (float.TryParse(CommandLine.Value("--haze-height"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float height) && height > 0f)
            ScaleHeight = height;
    }

    public override void _Process(double delta)
    {
        Environment? env = Camera.GetWorld3D()?.Environment;
        if (env == null)
            return;
        ShaderGlobals.Publish(ParamsGlobal, new Vector4(env.FogDensity, ScaleHeight, BaseHeight, env.FogEnabled ? 1f : 0f));
        ShaderGlobals.Publish(MistGlobal, new Vector2(env.FogHeight, env.FogHeightDensity));

        Vector3 toSun = Sun.GlobalBasis.Z.Normalized();
        // The sky shader's test: once the light is the moon, it lies on moon_direction's side.
        bool sunlit = toSun.Dot(ShaderGlobals.Get(MoonGlobal).AsVector3()) <= 0f;
        Vector3 glow = Vector3.Zero;
        if (sunlit)
        {
            Color color = (CanopyShadow?.SunColor ?? Sun.LightColor).SrgbToLinear();
            float energy = CanopyShadow?.TotalEnergy ?? Sun.LightEnergy;
            float sunGlow = (env.Sky?.SkyMaterial as ShaderMaterial)?.GetShaderParameter(SunGlow).AsSingle() ?? 1f;
            glow = new Vector3(color.R, color.G, color.B) * energy * sunGlow * CloudSkyLight.GlowWarm; // sky_glow_warm (unit test)
        }
        ShaderGlobals.Publish(GlowGlobal, glow);
        ShaderGlobals.Publish(SunGlobal, sunlit ? toSun : -toSun);
    }
}
