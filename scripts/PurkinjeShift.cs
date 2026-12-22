using Godot;

namespace Meadow;

/// <summary>
/// The night's Purkinje shift (<see cref="Purkinje"/>, <see cref="PurkinjeEffect"/>): a compositor effect on the
/// camera, last (after the bloom), on while the sun is below <see cref="OnBelowDeg"/> (by day no pixel is dim
/// enough for the rods, so it would change nothing). Off in the shading views. Hide the node to switch it off.
/// </summary>
public partial class PurkinjeShift : Node3D
{
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>The sun's height (degrees) below which the shift runs: at 2° the darkest ground is still ~30 cd/m², photopic.</summary>
    public const float OnBelowDeg = 2f;

    private PurkinjeEffect? _effect;

    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.Last;
        if (!NodeRefs.Validate(this))
            return;
        _effect = new PurkinjeEffect { Enabled = false };
        // After the bloom's (deferred in its _Ready; this node comes after it in the scene).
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
        bool enabled = Camera.Environment == null && IsVisibleInTree()
            && (AtmosphereLuts.CurrentSun.Y < Mathf.Sin(Mathf.DegToRad(OnBelowDeg)));
        if (_effect.Enabled != enabled)
            _effect.Enabled = enabled;
        if (enabled)
        {
            CameraAttributes? attributes = Camera.Attributes ?? Camera.GetWorld3D()?.CameraAttributes;
            _effect.SetFrame(Purkinje.CdPerUnit(AtmosphereLuts.PreExposure, attributes?.ExposureMultiplier ?? 1f));
        }
    }
}
