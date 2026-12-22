using Godot;

namespace Meadow;

/// <summary>
/// Debug overlays for the in-world sun shafts (sky-todo 1b item 8; shaders/debug/shaft_debug.gdshader
/// says what each shows): a full-screen quad in front of the camera, in the shading-view cycle (P) as
/// the <c>shaft-*</c> views, or <c>-- --shading-view=shaft-slice</c> (also <c>--debug-view=</c>).
/// Hidden, it draws nothing. <c>--shaft-slice=N</c> picks the froxel slice (PageUp / PageDown in the
/// view), <c>--shaft-gain=G</c> the amplification. <c>--shadow-test=stripes|hole|full</c> swaps the clouds'
/// shadow map for a test pattern in the aerial pass and the overlays (the meadow keeps the real one).
/// docs/visual/2026-12-22-shaft-debug/notes.md.
/// </summary>
public partial class ShaftDebug : MeshInstance3D
{
    /// <summary>The shading-view defines that are these overlays, in view order (1 to 5).</summary>
    public static readonly string[] Defines = { "DEBUG_VIEW_SHAFT_SLICE", "DEBUG_VIEW_SHAFT_FROXEL", "DEBUG_VIEW_SHAFT_RAY", "DEBUG_VIEW_SHAFT_SKY", "DEBUG_VIEW_SHAFT_MAP" };
    private static readonly float[] DefaultGain = { 1f, 4f, 1f, 10f, 1f };

    /// <summary>The aerial pass's test map: 0 off (the clouds' map), 1 stripes, 2 hole, 3 full (all shadowed).</summary>
    public static int ShadowTest { get; } = CommandLine.Value("--shadow-test") switch { "stripes" => 1, "hole" => 2, "full" => 3, _ => 0 };

    private readonly ShaderMaterial _material = new() { Shader = GD.Load<Shader>("res://shaders/debug/shaft_debug.gdshader") };
    private int _slice = int.TryParse(CommandLine.Value("--shaft-slice"), out int s) ? s : 8;
    private readonly float? _gain = float.TryParse(CommandLine.Value("--shaft-gain"), System.Globalization.CultureInfo.InvariantCulture, out float g) ? g : null;

    public ShaftDebug()
    {
        Name = "ShaftDebug";
        Mesh = new QuadMesh { Size = new Vector2(1f, 1f) };
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        ExtraCullMargin = 16384f;
        Visible = false;
        _material.SetShaderParameter("shadow_test", ShadowTest);
        _material.SetShaderParameter("slice", _slice);
    }

    private static readonly CameraAttributesPractical Neutral = new() { ExposureMultiplier = 1f, AutoExposureEnabled = false };
    private CameraAttributes? _cameraAttributes;

    public static bool IsOverlay(string? define) => define != null && System.Array.IndexOf(Defines, define) >= 0;

    /// <summary>Shows the overlay for <paramref name="define"/>, or hides it (null or another view).</summary>
    public void Show(string? define)
    {
        int view = define == null ? -1 : System.Array.IndexOf(Defines, define);
        // Exposure 1 while shown, so the overlay's values reach the screen as they are (sRGB-encoded).
        var camera = GetParent<Camera3D>();
        if (view >= 0 && !Visible)
            (_cameraAttributes, camera.Attributes) = (camera.Attributes, Neutral);
        else if (view < 0 && Visible)
            camera.Attributes = _cameraAttributes;
        Visible = view >= 0;
        if (view < 0)
            return;
        _material.SetShaderParameter("view", view + 1);
        _material.SetShaderParameter("gain", _gain ?? DefaultGain[view]);
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (!Visible || @event is not InputEventKey { Pressed: true } key || (key.Keycode != Key.Pageup && key.Keycode != Key.Pagedown))
            return;
        _slice = Mathf.Clamp(_slice + (key.Keycode == Key.Pageup ? 1 : -1), 0, AtmosphereLutKernels.AerialSlices - 1);
        _material.SetShaderParameter("slice", _slice);
        float f = (_slice + 0.5f) / AtmosphereLutKernels.AerialSlices;
        Toasts.Post($"Froxel slice {_slice}: {AtmosphereLuts.AerialMaxKm * f * f:0.0} km");
    }
}
