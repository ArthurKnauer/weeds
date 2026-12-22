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
    /// Glints: the glint factor (glints.gdshaderinc) of each far-ground cell
    /// and far blade, whatever the sun's angle: black none, 0.25 grey the mean,
    /// white 4 x or more; in the scene the sun's reflection lobe weights it.
    /// Normals: world space, xyz as rgb (0.5 is 0). Plant normals: the plant's
    /// own, before the blend toward the field normal. Diffuse light: on a white
    /// albedo, ambient included. Light through plants: the sun through the blades
    /// and the far canopy, on a white albedo. Emission: the sky fuzz. Tufts: a
    /// hue per tuft (neighbours differ), grey without tufts; the rest dark grey.
    /// Tuft stiffness: each blade's, black (softest clump_stiffness allows) to
    /// white (stiffest), 0.5 grey as wind_bend alone; the rest dark blue. Sway
    /// frequency: each blade's over sway_frequency, log scale, black 1/4 or
    /// less, 0.5 grey equal, white 4 x or more; the rest dark blue. Bend: as
    /// drawn, over its limit (1.25), the room a stronger wind still has: black
    /// upright to white at 0.9 of it, pink at 0.95, red at the limit; the rest dark blue.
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
        ("glints", "DEBUG_VIEW_GLINTS"),
        ("tufts", "DEBUG_VIEW_TUFTS"),
        ("tuft stiffness", "DEBUG_VIEW_TUFT_STIFFNESS"),
        ("sway frequency", "DEBUG_VIEW_SWAY_FREQUENCY"),
        ("bend", "DEBUG_VIEW_BEND"),
        // Overlays, not material defines (ShaftDebug, shaders/debug/shaft_debug.gdshader).
        ("shafts: slice toward the sun", "DEBUG_VIEW_SHAFT_SLICE"),
        ("shafts: froxel slice loss", "DEBUG_VIEW_SHAFT_FROXEL"),
        ("shafts: ray in shadow", "DEBUG_VIEW_SHAFT_RAY"),
        ("shafts: sky loss", "DEBUG_VIEW_SHAFT_SKY"),
        ("shafts: shadow map", "DEBUG_VIEW_SHAFT_MAP"),
    };

    // The blade views by their blade_view value (1 to 4, mirrored by the
    // BLADE_VIEW_* constants in grass_blade.gdshaderinc): the grass compute
    // pass then writes each blade's view colour as its colour (grass_blade.gdshaderinc).
    private static readonly string[] BladeViewDefines = { "DEBUG_VIEW_TUFTS", "DEBUG_VIEW_TUFT_STIFFNESS", "DEBUG_VIEW_SWAY_FREQUENCY", "DEBUG_VIEW_BEND" };
    private static readonly StringName BladeViewParam = "blade_view";

    /// <summary>Plant shader parameters this node sets; tuning them on the material has no effect.</summary>
    public static readonly string[] DrivenShaderParameters = { BladeViewParam };

    private const string DefinePrefix = "DEBUG_VIEW_";

    /// <summary>Render layer 20: scenery the views leave out (the motes).</summary>
    public const uint SceneryLayer = 1u << 19;

    /// <summary>The materials whose shaders include debug_view.gdshaderinc.</summary>
    public ShaderMaterial[] Materials { get; init; } = System.Array.Empty<ShaderMaterial>();
    public Camera3D Camera { get; init; } = null!;
    public GeometryInstance3D Motes { get; init; } = null!;
    /// <summary>The sun-shaft overlays (the <c>shaft-*</c> views).</summary>
    private ShaftDebug _shafts = null!;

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
        _shafts = new ShaftDebug();
        Camera.AddChild(_shafts);
        if ((CommandLine.Value("--shading-view") ?? CommandLine.Value("--debug-view")) is string key)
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
        _shafts.Show(to);
        // The overlays leave the materials as in the scene.
        string? fromMaterial = ShaftDebug.IsOverlay(from) ? null : from, toMaterial = ShaftDebug.IsOverlay(to) ? null : to;
        foreach (ShaderMaterial material in fromMaterial == toMaterial ? System.Array.Empty<ShaderMaterial>() : Materials)
        {
            if (material.Shader is not Shader shader)
                continue;
            if (fromMaterial != null)
                shader = ShaderVariants.Without(shader, fromMaterial);
            if (toMaterial != null)
                shader = ShaderVariants.With(shader, toMaterial);
            material.Shader = shader;
            int bladeView = System.Array.IndexOf(BladeViewDefines, toMaterial) + 1;
            if (bladeView != 0 || System.Array.IndexOf(BladeViewDefines, fromMaterial) >= 0)
                material.SetShaderParameter(BladeViewParam, bladeView);
        }
        if (from == null)
        {
            _cameraEnvironment = Camera.Environment;
            Camera.Environment = DebugEnvironment(SceneEnvironment());
            Camera.CullMask &= ~SceneryLayer;
        }
        else if (to == null)
        {
            Camera.Environment = _cameraEnvironment;
            Camera.CullMask |= SceneryLayer;
        }
        Current = index;
    }

    private Environment? SceneEnvironment() => Camera.GetWorld3D()?.Environment;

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
