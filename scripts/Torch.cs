using Godot;

namespace Meadow;

/// <summary>
/// The torch (key T): a flickering, flame-coloured light above the player's head, which lights grass, ground, flowers and boulders.
/// Its brightness is on the screen's scale, not on the day's pre-exposure, and falls off as the camera closes down by day (<see cref="DayShare"/>), where a torch hardly shows: a real torch at the exposure of a moonlit meadow would be a white-out, as the eye would close down.
/// The night's Purkinje shift leaves what it lights in its own colour (<see cref="Purkinje.TorchShare"/>). Hidden it costs
/// nothing. The clouds don't get it (their addon lights only what it is given).
/// </summary>
public partial class Torch : OmniLight3D
{
    [Export] public PlayerController Player { get; set; } = null!;
    /// <summary>The blades, which cast shadows in its light only (<see cref="GrassField.TorchCasts"/>).</summary>
    [Export] public GrassField Grass { get; set; } = null!;
    /// <summary>The light's energy without flicker.</summary>
    [Export(PropertyHint.Range, "0,40,0.1")] public float Brightness { get; set; } = 8f;
    /// <summary>How far it reaches (m).</summary>
    [Export(PropertyHint.Range, "2,80,0.5")] public float Reach { get; set; } = 25f;
    /// <summary>How deep the flame flickers: at 1 down to about half its light, 0 steady.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float Flicker { get; set; } = 1f;
    /// <summary>How high it burns above the eyes (m).</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float Height { get; set; } = 1f;

    private double _time;

    /// <summary>The falloff Godot's omni light has here: 1/d², windowed to 0 at the reach.</summary>
    internal const float Decay = 2f;

    /// <summary>The lit torch now, for the Purkinje shift; null while it is out.</summary>
    internal static Torch? Lit { get; private set; }

    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.Last - 1; // after the player's eyes have moved, before the Purkinje shift reads it
        if (!NodeRefs.Validate(this))
            return;
        OmniAttenuation = Decay;
        if (CommandLine.Has("--torch"))
            Visible = true;
        VisibilityChanged += Update;
        Update();
    }

    public override void _ExitTree()
    {
        if (Lit == this)
            Lit = null;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        _time += delta; // scaled time: it stands still with everything else (Shift+T)
        Update();
    }

    private void Update()
    {
        Lit = IsVisibleInTree() ? this : null;
        Grass.TorchCasts = Lit != null && ShadowEnabled;
        if (Lit == null)
            return;
        LightEnergy = Brightness * DayShare(SceneSettings.CameraExposure) * FlameAt((float)_time, Flicker);
        OmniRange = Reach;
        Vector2 sway = SwayAt((float)_time) * Flicker;
        Position = new Vector3(sway.X, Player.CurrentEyeHeight + Height, sway.Y);
    }

    /// <summary>What is left of it at the camera's exposure multiplier: all from sunset on (<see cref="DayExposure.CameraTable"/>'s
    /// most), an eighth under a high sun.</summary>
    internal static float DayShare(float cameraExposure)
    {
        float open = Mathf.Min(cameraExposure / DayExposure.CameraTable[0].Exposure, 1f);
        return open * open;
    }

    /// <summary>The flame's light at a time (s), about 1 on average: slow breathing, a faster flutter and now and then a dip,
    /// smooth and the same every run.</summary>
    internal static float FlameAt(float t, float flicker)
    {
        float breathe = 0.5f * Mathf.Sin(t * 2.3f) + 0.5f * Mathf.Sin(t * 3.7f + 1.1f);
        float flutter = 0.6f * Mathf.Sin(t * 11.3f + 2f * Mathf.Sin(t * 1.9f)) + 0.4f * Mathf.Sin(t * 19.1f + 1.5f * Mathf.Sin(t * 4.3f));
        float dip = Mathf.Pow(Mathf.Max(0.5f + 0.25f * Mathf.Sin(t * 1.37f) + 0.25f * Mathf.Sin(t * 5.03f + 0.7f), 0f), 6f);
        return Mathf.Max(1f + flicker * (0.08f * breathe + 0.1f * flutter - 0.25f * dip), 0f);
    }

    /// <summary>The torch for the shift, in view space (xyz), and its light as the radiance of a white surface 1 m from it, facing it,
    /// before the camera's exposure (w); its reach apart. All 0 while it is out.</summary>
    internal static (Vector4 Light, float Reach) InView(Transform3D camera)
    {
        if (Lit is not { } torch)
            return (Vector4.Zero, 0f);
        Vector3 p = camera.AffineInverse() * torch.GlobalPosition;
        return (new Vector4(p.X, p.Y, p.Z, torch.LightEnergy * Atmosphere.Luminance(ToLinear(torch.LightColor))), torch.OmniRange);
    }

    private static Vector3 ToLinear(Color c)
    {
        Color l = c.SrgbToLinear();
        return new Vector3(l.R, l.G, l.B);
    }

    /// <summary>How far (m, across) the flame leans: a few centimetres, so the light's edges stir.</summary>
    private static Vector2 SwayAt(float t) => new(
        0.04f * Mathf.Sin(t * 3.1f) + 0.02f * Mathf.Sin(t * 8.3f + 0.4f), 0.04f * Mathf.Sin(t * 2.7f + 2f) + 0.02f * Mathf.Sin(t * 9.7f));
}
