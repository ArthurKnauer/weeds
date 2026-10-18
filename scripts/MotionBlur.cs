using Godot;

namespace Meadow;

/// <summary>
/// Camera motion blur (Godot has none built in): every pixel is reprojected
/// with last frame's camera and smeared along the difference, by a compositor
/// effect on the camera (<see cref="MotionBlurEffect"/>) after the
/// transparent pass, so the grass and flowers in the alpha pass blur too.
///
/// The blur length follows a camera shutter: <see cref="ShutterSeconds"/> of
/// motion is smeared, so it looks the same at any frame rate. It runs before
/// glow and tonemapping and before the 2D layer, so the HUD stays sharp; the
/// motes blur with the camera like everything else. Hide the node to switch
/// it off. A still camera skips it: the view renders exactly as without it.
/// </summary>
public partial class MotionBlur : Node3D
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

    private MotionBlurEffect? _effect;
    private Transform3D _previousCamera;
    private bool _hasPrevious;
    private Vector3? _probe;

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        if (_effect == null)
            return;
        // The compositor outlives this node only if the camera does; either way the effect ends here.
        var effects = Camera.Compositor.CompositorEffects;
        effects.Remove(_effect);
        Camera.Compositor.CompositorEffects = effects;
        _effect.Release();
        _effect = null;
    }

    // The camera's position from last frame lives in the old scene coordinates.
    private void OnOriginShifted(Vector3 shift) => _previousCamera.Origin -= shift;

    public override void _Ready()
    {
        // After everything that moves the camera this frame (see ProcessOrder).
        ProcessPriority = ProcessOrder.Last;
        if (!NodeRefs.Validate(this))
            return;
        _effect = new MotionBlurEffect();
        Camera.Compositor ??= new Compositor();
        Camera.Compositor.CompositorEffects = new Godot.Collections.Array<CompositorEffect>(Camera.Compositor.CompositorEffects) { _effect };
        _probe = ProbeFromCommandLine();
        // `-- --motion-blur=off` starts without it (a saved setting still applies after).
        if (CommandLine.Value("--motion-blur") == "off")
            Visible = false;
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
        if (_effect == null)
            return;
        Transform3D camera = Camera.GlobalTransform;
        if (!_hasPrevious)
        {
            _previousCamera = camera;
            _hasPrevious = true;
        }

        Transform3D previous = _probe is Vector3 probe
            ? camera * new Transform3D(Basis.FromEuler(new Vector3(-Mathf.DegToRad(probe.Y), -Mathf.DegToRad(probe.X), 0f)), new Vector3(0f, 0f, probe.Z))
            : _previousCamera;
        // Exposure as a share of this frame's motion; a long frame (hitch) blurs less, not more.
        float frame = Mathf.Max((float)GameTime.Unscaled(delta), 1e-3f);
        bool moving = !previous.IsEqualApprox(camera) && ShutterSeconds > 0f;
        // Off while still: then Godot does not even call it (each call wraps its
        // render data in new objects for the GC).
        bool enabled = moving && IsVisibleInTree();
        if (_effect.Enabled != enabled)
            _effect.Enabled = enabled;
        _effect.SetFrame(new MotionBlurEffect.Frame(
            previous, moving,
            Mathf.Clamp(ShutterSeconds / frame, 0f, 4f), MaxBlurPixels, Samples,
            TameAboveGlowOnly ? GlowThreshold : 0f));
        _previousCamera = camera;
    }

    /// <summary>`--blur-probe=YAW,PITCH[,FORWARD]`: the blur sees a camera turned by these
    /// degrees and moved FORWARD metres every frame, so screenshots and the bench show
    /// it deterministically.</summary>
    private static Vector3? ProbeFromCommandLine()
    {
        if (CommandLine.Value("--blur-probe") is not string value)
            return null;
        string[] parts = value.Split(',');
        var values = new float[3];
        bool ok = parts.Length is 2 or 3;
        for (int i = 0; ok && i < parts.Length; i++)
            ok = float.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out values[i]);
        if (ok)
            return new Vector3(values[0], values[1], values[2]);
        GD.PushWarning($"MotionBlur: --blur-probe needs YAW,PITCH[,FORWARD] (degrees, metres), got '{value}'.");
        return null;
    }

    /// <summary>Brightness above which glow blooms: what a smeared highlight must not reach.</summary>
    public float GlowThreshold => (Camera.Environment ?? Camera.GetWorld3D()?.Environment)?.GlowHdrThreshold ?? 1f;
}
