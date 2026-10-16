using System;
using Godot;

namespace Meadow;

/// <summary>
/// The antialiasing of the 3D view, set on the viewport, which keeps it (the
/// one source of truth; nothing is cached here). Chosen in the Esc menu
/// (Graphics), or at startup with <c>-- --msaa=4x --screen-aa=smaa --render-scale=1.5</c>.
/// The specular antialiasing is the <see cref="RoughnessLimiter"/>.
///
/// <list type="bullet">
/// <item>MSAA smooths polygon edges, and the blades' near fade becomes MSAA
/// coverage (<see cref="AppCommands.NearFadeCoverage"/>).</item>
/// <item>Screen-space AA (FXAA, SMAA) smooths edges found in the final image.</item>
/// <item>A render scale above 100 % supersamples: the 3D view renders larger
/// and is scaled down, which smooths everything at its cost in pixels.</item>
/// </list>
///
/// The root viewport outlives the scene, so <see cref="Reset"/> restores the
/// project.godot values when the scene enters and leaves the tree.
/// </summary>
public static class Antialiasing
{
    public static readonly (string Name, Viewport.Msaa Value)[] MsaaModes =
    {
        ("Off", Viewport.Msaa.Disabled), ("2×", Viewport.Msaa.Msaa2X), ("4×", Viewport.Msaa.Msaa4X), ("8×", Viewport.Msaa.Msaa8X),
    };

    public static readonly (string Name, Viewport.ScreenSpaceAAEnum Value)[] ScreenModes =
    {
        ("Off", Viewport.ScreenSpaceAAEnum.Disabled), ("FXAA", Viewport.ScreenSpaceAAEnum.Fxaa), ("SMAA", Viewport.ScreenSpaceAAEnum.Smaa),
    };

    /// <summary>Render scales offered, 1 first (no supersampling).</summary>
    public static readonly float[] RenderScales = { 1f, 1.25f, 1.5f, 2f };

    public static string ScaleName(float scale) => $"{scale * 100f:0} %";

    public static int MsaaIndex(Viewport viewport) => Math.Max(0, Array.FindIndex(MsaaModes, m => m.Value == viewport.Msaa3D));

    public static int ScreenIndex(Viewport viewport) => Math.Max(0, Array.FindIndex(ScreenModes, m => m.Value == viewport.ScreenSpaceAA));

    /// <summary>The offered scale nearest the viewport's.</summary>
    public static int ScaleIndex(Viewport viewport)
    {
        int best = 0;
        for (int i = 1; i < RenderScales.Length; i++)
            if (Mathf.Abs(RenderScales[i] - viewport.Scaling3DScale) < Mathf.Abs(RenderScales[best] - viewport.Scaling3DScale))
                best = i;
        return best;
    }

    public static void SetMsaa(Viewport viewport, int index) => viewport.Msaa3D = MsaaModes[Math.Clamp(index, 0, MsaaModes.Length - 1)].Value;

    public static void SetScreen(Viewport viewport, int index) => viewport.ScreenSpaceAA = ScreenModes[Math.Clamp(index, 0, ScreenModes.Length - 1)].Value;

    /// <summary>Above 1 the view is scaled down bilinearly (FSR 1 only upscales).</summary>
    public static void SetScale(Viewport viewport, float scale)
    {
        viewport.Scaling3DScale = Mathf.Clamp(scale, RenderScales[0], RenderScales[^1]);
        if (viewport.Scaling3DScale > 1f)
            viewport.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
    }

    /// <summary>Whether the view renders as project.godot sets it up (the grass budget assumes so).</summary>
    public static bool IsProjectDefault(Viewport viewport) =>
        viewport.Msaa3D == ProjectMsaa && viewport.ScreenSpaceAA == ProjectScreen
        && viewport.Scaling3DScale == ProjectScale && viewport.Scaling3DMode == ProjectScaleMode;

    /// <summary>Back to the project.godot values.</summary>
    public static void Reset(Viewport viewport)
    {
        viewport.Msaa3D = ProjectMsaa;
        viewport.ScreenSpaceAA = ProjectScreen;
        viewport.Scaling3DScale = ProjectScale;
        viewport.Scaling3DMode = ProjectScaleMode;
    }

    /// <summary>Applies <c>--msaa=off|2x|4x|8x</c>, <c>--screen-aa=off|fxaa|smaa</c> and <c>--render-scale=1.5</c>.</summary>
    public static void ApplyCommandLine(Viewport viewport)
    {
        if (CommandLine.Value("--msaa") is string msaa)
            ApplyByName(msaa, Array.ConvertAll(MsaaModes, m => m.Name), i => SetMsaa(viewport, i), "--msaa");
        if (CommandLine.Value("--screen-aa") is string screen)
            ApplyByName(screen, Array.ConvertAll(ScreenModes, m => m.Name), i => SetScreen(viewport, i), "--screen-aa");
        if (CommandLine.Value("--render-scale") is string scale)
        {
            if (float.TryParse(scale, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value))
                SetScale(viewport, value);
            else
                GD.PushWarning($"Antialiasing: --render-scale needs a number, got '{scale}'.");
        }
    }

    /// <summary>Index of a mode by name, as typed on a command line or saved: "4x" finds "4×".</summary>
    public static int FindByName(string name, string[] names) =>
        Array.FindIndex(names, n => n.Replace('×', 'x').Equals(name.Replace('×', 'x'), StringComparison.OrdinalIgnoreCase));

    private static void ApplyByName(string name, string[] names, Action<int> apply, string flag)
    {
        int index = FindByName(name, names);
        if (index >= 0)
            apply(index);
        else
            GD.PushWarning($"Antialiasing: {flag} has no mode '{name}' (have: {string.Join(", ", names)}).");
    }

    private static Viewport.Msaa ProjectMsaa => (Viewport.Msaa)ProjectSettings.GetSetting("rendering/anti_aliasing/quality/msaa_3d").AsInt32();
    private static Viewport.ScreenSpaceAAEnum ProjectScreen => (Viewport.ScreenSpaceAAEnum)ProjectSettings.GetSetting("rendering/anti_aliasing/quality/screen_space_aa").AsInt32();
    private static float ProjectScale => (float)ProjectSettings.GetSetting("rendering/scaling_3d/scale").AsDouble();
    private static Viewport.Scaling3DModeEnum ProjectScaleMode => (Viewport.Scaling3DModeEnum)ProjectSettings.GetSetting("rendering/scaling_3d/mode").AsInt32();
}
