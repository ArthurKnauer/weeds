using Godot;

namespace Meadow;

/// <summary>
/// Bloom: what is brighter than the threshold glows, evenly to all sides (<see cref="Spread"/> stretches it sideways,
/// for an anamorphic look), with a tight ring close around it (<see cref="Tight"/>). A compositor effect on the camera
/// (<see cref="BloomEffect"/>), last after the motion blur, on the HDR image before tonemapping. It replaces Godot's glow,
/// which F7 can still switch on beside it. The threshold is the Environment's <c>glow_hdr_threshold</c>, which
/// the motion blur tames highlights by too (<see cref="MotionBlur.GlowThreshold"/>). Off in the
/// shading views (their own environment shows values as they are). Hide the node to switch it off.
/// </summary>
public partial class Bloom : Node3D
{
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>Share of a bright pixel's excess over the threshold that glows around it.</summary>
    [Export(PropertyHint.Range, "0,4,0.01")] public float Intensity { get; set; } = 0.7f;
    /// <summary>How far below (and above) the threshold the glow fades in, in luminance.</summary>
    [Export(PropertyHint.Range, "0,4,0.01")] public float Knee { get; set; } = 0.5f;
    /// <summary>Brightest a pixel blooms with, so the sun disc doesn't flood the screen.</summary>
    [Export(PropertyHint.Range, "1,100,0.5")] public float MaxBrightness { get; set; } = 20f;
    /// <summary>How many times wider the glow reaches across than up and down (1: round).</summary>
    [Export(PropertyHint.Range, "1,6,0.05")] public float Spread { get; set; } = 1f;
    /// <summary>Weight of the small sizes (<see cref="BloomEffect.TightLevels"/>) against the wide ones: the bright ring close around the sun, moon and glints.</summary>
    [Export(PropertyHint.Range, "0,8,0.05")] public float Tight { get; set; } = 2f;

    private BloomEffect? _effect;

    public override void _Ready()
    {
        // After everything that changes the environment this frame (see ProcessOrder).
        ProcessPriority = ProcessOrder.Last;
        if (!NodeRefs.Validate(this))
            return;
        _effect = new BloomEffect();
        // Last in the list, after the effects the other nodes add in their _Ready: as Godot's glow,
        // after the motion blur.
        CallDeferred(MethodName.AddEffect);
    }

    private void AddEffect()
    {
        Camera.Compositor ??= new Compositor();
        Camera.Compositor.CompositorEffects = new Godot.Collections.Array<CompositorEffect>(Camera.Compositor.CompositorEffects) { _effect! };
    }

    public override void _ExitTree()
    {
        if (_effect == null)
            return;
        var effects = Camera.Compositor.CompositorEffects;
        effects.Remove(_effect);
        Camera.Compositor.CompositorEffects = effects;
        _effect.Release();
        _effect = null;
    }

    public override void _Process(double delta)
    {
        if (_effect == null)
            return;
        // A shading view gives the camera its own environment, without glow.
        Environment? environment = Camera.Environment == null ? Camera.GetWorld3D()?.Environment : null;
        bool enabled = environment != null && IsVisibleInTree() && Intensity > 0f;
        if (_effect.Enabled != enabled)
            _effect.Enabled = enabled;
        if (enabled)
            _effect.SetFrame(new BloomEffect.Frame(environment!.GlowHdrThreshold, Knee, MaxBrightness, Intensity, Spread, Tight));
    }
}
