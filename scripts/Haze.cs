using Godot;

namespace Meadow;

/// <summary>
/// The haze's switch and the light that warms it, for the clouds' resolve: each frame it publishes them as
/// global shader parameters, which <see cref="VolumetricClouds3"/> passes on with the physical sky's analytic
/// haze (<c>haze_of()</c> in <c>sky_haze.gdshaderinc</c>), so far clouds fade as the far ground does. The
/// scene shaders' haze is the aerial perspective (<c>haze.gdshaderinc</c>). The switch is the environment's
/// fog (perf panel).
/// </summary>
public partial class Haze : Node
{
    /// <summary>Its world's environment and sky are read.</summary>
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>The sun: its direction warms the haze.</summary>
    [Export] public DirectionalLight3D Sun { get; set; } = null!;
    /// <summary>Height (m) over which the haze thins by e: low keeps the sky above clear,
    /// so clouds overhead keep their contrast while those near the horizon fade.</summary>
    [Export(PropertyHint.Range, "20,5000,10,suffix:m")] public float ScaleHeight { get; set; } = 60f;
    /// <summary>Height (m, scene y) where the haze has the environment's fog density.</summary>
    [Export(PropertyHint.Range, "-100,500,1,suffix:m")] public float BaseHeight { get; set; } = 0f;

    internal static readonly StringName ParamsGlobal = "haze_params", SunGlobal = "haze_sun";
    private static readonly StringName MoonGlobal = "moon_direction";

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

        Vector3 toSun = Sun.GlobalBasis.Z.Normalized();
        // The sky shader's test: once the light is the moon, it lies on moon_direction's side.
        bool sunlit = toSun.Dot(ShaderGlobals.Get(MoonGlobal).AsVector3()) <= 0f;
        ShaderGlobals.Publish(SunGlobal, sunlit ? toSun : -toSun);
    }
}
