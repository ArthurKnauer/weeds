using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// Shading debug views (P steps through them, Shift+P back, Ctrl+P to the scene;
/// settings menu → Debug): one part of the plants', the ground's and the fade ball's shading
/// at a time (shaders/debug_view.gdshaderinc). Each view swaps their
/// materials to a shader variant compiled with its define
/// (<see cref="ShaderVariants"/>; the first switch to a view compiles it, a
/// short hitch), so the scene view runs the unchanged shaders at no cost.
///
/// In a view the camera gets its own environment: a black background (the
/// sky's light stays in the ambient and reflections), a linear tonemap and
/// no fog, glow or adjustments, so the values reach the screen as they are.
/// The motes are hidden through a render layer the camera leaves out, which
/// nothing else touches. <c>-- --shading-view=&lt;key&gt;</c> starts in a
/// view (<see cref="Key"/>: the define's name, e.g. <c>plant-normal</c>).
/// </summary>
public partial class ShadingView : Node
{
    /// <summary>
    /// Normals: world space, xyz as rgb (0.5 is 0). Plant normals: the plant's
    /// own, before the blend toward the field normal. Diffuse light: on a white
    /// albedo, ambient included. Light through plants: the sun through the blades
    /// and the far canopy, on a white albedo. Emission: the sky fuzz.
    /// </summary>
    public static readonly (string Name, string? Define)[] Views =
    {
        ("scene", null),
        ("albedo", "DEBUG_VIEW_ALBEDO"),
        ("normals", "DEBUG_VIEW_NORMAL"),
        ("plant normals", "DEBUG_VIEW_PLANT_NORMAL"),
        ("roughness", "DEBUG_VIEW_ROUGHNESS"),
        ("specular (F0)", "DEBUG_VIEW_SPECULAR"),
        ("ambient occlusion", "DEBUG_VIEW_AO"),
        ("diffuse light", "DEBUG_VIEW_DIFFUSE_LIGHT"),
        ("specular light", "DEBUG_VIEW_SPECULAR_LIGHT"),
        ("light through plants", "DEBUG_VIEW_TRANSMISSION"),
        ("emission (fuzz)", "DEBUG_VIEW_EMISSION"),
    };

    private const string DefinePrefix = "DEBUG_VIEW_";

    /// <summary>Render layer 20: scenery the views leave out (the motes).</summary>
    public const uint SceneryLayer = 1u << 19;

    /// <summary>The materials whose shaders include debug_view.gdshaderinc.</summary>
    public ShaderMaterial[] Materials { get; init; } = System.Array.Empty<ShaderMaterial>();
    public Camera3D Camera { get; init; } = null!;
    public GeometryInstance3D Motes { get; init; } = null!;

    /// <summary>Index into <see cref="Views"/>; 0 is the scene.</summary>
    public int Current { get; private set; }

    public string CurrentName => Views[Current].Name;

    private Environment? _cameraEnvironment;

    public ShadingView() => Name = "ShadingView";

    /// <summary>The view's command-line name: its define without the prefix, lower case, dashes for underscores.</summary>
    public static string Key(int index) =>
        Views[index].Define is string define ? define[DefinePrefix.Length..].ToLowerInvariant().Replace('_', '-') : "scene";

    public override void _Ready()
    {
        Motes.Layers = SceneryLayer;
        if (CommandLine.Value("--shading-view") is string key)
        {
            int index = Enumerable.Range(0, Views.Length).FirstOrDefault(i => Key(i) == key, -1);
            if (index >= 0)
                Show(index);
            else
                GD.PushError($"--shading-view={key}: unknown view; one of {string.Join(", ", Enumerable.Range(0, Views.Length).Select(Key))}");
        }
    }

    /// <summary>The view <paramref name="step"/> on (-1: the one before), wrapping around past the scene.</summary>
    public void Cycle(int step = 1) => Show(((Current + step) % Views.Length + Views.Length) % Views.Length);

    public void Show(int index)
    {
        if (index < 0 || index >= Views.Length || index == Current)
            return;
        string? from = Views[Current].Define, to = Views[index].Define;
        foreach (ShaderMaterial material in Materials)
        {
            if (material.Shader is not Shader shader)
                continue;
            if (from != null)
                shader = ShaderVariants.Without(shader, from);
            if (to != null)
                shader = ShaderVariants.With(shader, to);
            material.Shader = shader;
        }

        if (from == null)
        {
            _cameraEnvironment = Camera.Environment;
            Camera.Environment = DebugEnvironment(Camera.GetWorld3D()?.Environment);
            Camera.CullMask &= ~SceneryLayer;
        }
        else if (to == null)
        {
            Camera.Environment = _cameraEnvironment;
            Camera.CullMask |= SceneryLayer;
        }
        Current = index;
    }

    /// <summary>Black background and nothing on top of the shading, with the scene's sky light.</summary>
    private static Environment DebugEnvironment(Environment? scene)
    {
        var env = new Environment
        {
            BackgroundMode = Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            TonemapMode = Environment.ToneMapper.Linear,
        };
        if (scene == null)
            return env;
        env.Sky = scene.Sky;
        env.SkyRotation = scene.SkyRotation;
        // "Background" would now be the black colour: name the sky.
        env.AmbientLightSource = scene.AmbientLightSource == Environment.AmbientSource.Bg ? Environment.AmbientSource.Sky : scene.AmbientLightSource;
        env.AmbientLightColor = scene.AmbientLightColor;
        env.AmbientLightEnergy = scene.AmbientLightEnergy;
        env.AmbientLightSkyContribution = scene.AmbientLightSkyContribution;
        env.ReflectedLightSource = scene.ReflectedLightSource == Environment.ReflectionSource.Bg ? Environment.ReflectionSource.Sky : scene.ReflectedLightSource;
        return env;
    }
}
