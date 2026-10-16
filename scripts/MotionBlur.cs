using Godot;

namespace Meadow;

/// <summary>
/// Camera motion blur (Godot has none built in): a full-screen quad, child of
/// the camera, running <c>shaders/motion_blur.gdshader</c>, which reprojects
/// every pixel with last frame's camera and smears it along the difference.
///
/// The blur length follows a camera shutter: <see cref="ShutterSeconds"/> of
/// motion is smeared, so it looks the same at any frame rate. It is drawn
/// first among transparent objects, so the motes stay sharp, and before the 2D
/// layer, so the HUD does. Hide the node to switch it off.
/// </summary>
public partial class MotionBlur : MeshInstance3D
{
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>Exposure time: 1/120 s is a "180 degree shutter" at 60 fps; 0 is off.</summary>
    [Export(PropertyHint.Range, "0,0.05,0.0005")] public float ShutterSeconds { get; set; } = 1f / 120f;
    [Export(PropertyHint.Range, "2,48")] public int Samples { get; set; } = 12;
    /// <summary>Longest blur in pixels, so fast turns stay readable.</summary>
    [Export(PropertyHint.Range, "1,256")] public float MaxBlurPixels { get; set; } = 64f;
    /// <summary>Only taps brighter than the glow threshold weigh less (key 8 off: every tap
    /// by its brightness, as before, which dims a far field while turning).</summary>
    public bool TameAboveGlowOnly { get; set; } = true;

    private const string ShaderPath = "res://shaders/motion_blur.gdshader";
    // Set every frame: StringNames made from strings each call would be finalizable garbage.
    private static readonly StringName BlurScale = "blur_scale", PreviousView = "previous_view",
        MaxBlurPixelsParam = "max_blur_pixels", SamplesParam = "samples", HighlightKnee = "highlight_knee";

    private ShaderMaterial? _material;
    private Transform3D _previousCamera;
    private bool _hasPrevious;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree() => WorldOrigin.Shifted -= OnOriginShifted;

    // The camera's position from last frame lives in the old scene coordinates.
    private void OnOriginShifted(Vector3 shift) => _previousCamera.Origin -= shift;

    public override void _Ready()
    {
        // After everything that moves the camera this frame (see ProcessOrder).
        ProcessPriority = ProcessOrder.Last;
        if (!NodeRefs.Validate(this))
            return;
        _material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath), RenderPriority = (int)Material.RenderPriorityMin };
        Mesh = new QuadMesh { Size = new Vector2(2f, 2f) };
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
        GIMode = GIModeEnum.Disabled;
        // The vertex shader covers the screen wherever the quad is: never cull it.
        ExtraCullMargin = 16384f;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.ToggleBlurTaming))
            return;
        TameAboveGlowOnly = !TameAboveGlowOnly;
        Toasts.Post(TameAboveGlowOnly
            ? $"Motion blur tames highlights above the glow threshold ({GlowThreshold:0.##})"
            : "Motion blur tames every tap by its brightness (old)");
    }

    public override void _Process(double delta)
    {
        if (_material == null)
            return;
        Transform3D camera = Camera.GlobalTransform;
        if (!_hasPrevious)
        {
            _previousCamera = camera;
            _hasPrevious = true;
        }

        // Exposure as a share of this frame's motion; a long frame (hitch) blurs less, not more.
        float frame = Mathf.Max((float)delta, 1e-3f);
        _material.SetShaderParameter(BlurScale, Mathf.Clamp(ShutterSeconds / frame, 0f, 4f));
        // A Projection Variant owns native memory; disposing it at once keeps it off the finalizer queue.
        using (Variant view = new Projection(_previousCamera.AffineInverse()))
            _material.SetShaderParameter(PreviousView, view);
        _material.SetShaderParameter(MaxBlurPixelsParam, MaxBlurPixels);
        _material.SetShaderParameter(SamplesParam, Samples);
        _material.SetShaderParameter(HighlightKnee, TameAboveGlowOnly ? GlowThreshold : 0f);
        _previousCamera = camera;
    }

    /// <summary>Brightness above which glow blooms: what a smeared highlight must not reach.</summary>
    public float GlowThreshold => (Camera.Environment ?? Camera.GetWorld3D()?.Environment)?.GlowHdrThreshold ?? 1f;
}
