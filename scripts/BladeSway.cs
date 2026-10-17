using Godot;

namespace Meadow;

/// <summary>
/// Gives each plant a damped sway of its own (docs/wind-research.md, R2):
/// the grass and flower materials read their flutter from a motion texture
/// (assets/wind/blade_sway.exr, baked by tools/build_sway_texture.py) along
/// a line per plant, so each one lags, overshoots and rings at its own
/// resonance instead of following a sine (grass_sway in
/// grass_common.gdshaderinc).
/// </summary>
public partial class BladeSway : Node
{
    [Export] public WindController Wind { get; set; } = null!;
    [Export] public GrassField Grass { get; set; } = null!;
    [Export] public GrassField Flowers { get; set; } = null!;
    [Export] public Texture2D Motion { get; set; } = null!;

    private static readonly StringName FrequencyParam = "sway_frequency", MotionParam = "sway_motion";

    /// <summary>Plant shader parameters this node sets; tuning them on the material has no effect.</summary>
    public static readonly string[] DrivenShaderParameters = { FrequencyParam };

    private float _frequency = float.NaN;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        SetOnMaterials(MotionParam, Motion);
    }

    // The plants' resonance is the honami frequency (WindController.WaveFrequency:
    // the plants set it, and the F7 panel tunes it).
    public override void _Process(double delta)
    {
        if (Wind == null || Wind.WaveFrequency == _frequency)
            return;
        _frequency = Wind.WaveFrequency;
        SetOnMaterials(FrequencyParam, _frequency);
    }

    private void SetOnMaterials(StringName param, Variant value)
    {
        Grass?.GrassMaterial?.SetShaderParameter(param, value);
        Flowers?.GrassMaterial?.SetShaderParameter(param, value);
    }
}
