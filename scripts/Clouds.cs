using System;
using Godot;

namespace Meadow;

/// <summary>Which clouds the sky shows (<see cref="Clouds.Mode"/>).</summary>
public enum CloudMode
{
    /// <summary>The sky shader's clouds: photographed cards and the noise layer (<see cref="CloudField"/>).</summary>
    Photo,
    /// <summary>Was SunshineClouds2 (removed); kept so the numbers of saved modes stay as
    /// they were. Shows a clear sky.</summary>
    Volumetric,
    /// <summary>A clear sky.</summary>
    None,
    /// <summary>Ray-marched volumetric clouds, SunshineClouds3 (<c>addons/SunshineClouds3</c>, vendored;
    /// <see cref="VolumetricClouds3"/>). Last, so the
    /// values saved for the other modes stay as they were.</summary>
    Volumetric3,
}

/// <summary>
/// Picks the cloud system, so each can be compared with the others or left
/// out: one mode is shown, the others draw and cost nothing.
/// `-- --clouds=photo|volumetric3|none` picks one at startup;
/// `-- --volumetric3=…` sets SunshineClouds3's settings (<see cref="VolumetricClouds3"/>).
/// </summary>
public partial class Clouds : Node
{
    [Export] public CloudField Photo { get; set; } = null!;
    /// <summary>Its compositor gets the volumetric clouds' effect.</summary>
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>The light the volumetric clouds are lit by.</summary>
    [Export] public DirectionalLight3D Sun { get; set; } = null!;
    /// <summary>Owns the sun's total energy when it is split. Optional.</summary>
    [Export] public CanopyShadow? CanopyShadow { get; set; }

    // SunshineClouds3 everywhere but the grass bench, which runs under a clear sky (steadier
    // grass numbers; `--clouds=volumetric3` measures the clouds against it).
    private CloudMode _mode = CommandLine.Value("--bench") != null ? CloudMode.None : CloudMode.Volumetric3;
    private readonly VolumetricClouds3 _volumetric3 = new();

    /// <summary>SunshineClouds3's settings (F7 "clouds3:" rows), also before the clouds exist.</summary>
    public VolumetricClouds3 Volumetric3 => _volumetric3;

    [Export]
    public CloudMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            if (IsNodeReady())
                Apply();
        }
    }

    /// <summary>Labels for <see cref="CloudMode"/>, by value.</summary>
    public static string[] ModeNames => Enum.GetNames<CloudMode>();

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (CommandLine.Value("--clouds") is string name)
        {
            if (Enum.TryParse(name, ignoreCase: true, out CloudMode mode) && Enum.IsDefined(mode))
                _mode = mode;
            else
                GD.PushWarning($"Clouds: no cloud mode '{name}' (have: {string.Join(", ", ModeNames)}).");
        }
        if (CommandLine.Value("--volumetric3") is string settings3)
            _volumetric3.SetFromCommandLine(settings3);
        Photo.Sun = Sun;
        Apply();
    }

    public override void _Process(double delta)
    {
        if (_mode == CloudMode.Volumetric3)
            _volumetric3.Update(SunEnergyMultiplier(), CanopyShadow?.SunColor ?? Sun.LightColor, CanopyShadow?.TotalEnergy ?? Sun.LightEnergy);
    }

    /// <summary>The whole sun's energy over the tracked light's.</summary>
    private float SunEnergyMultiplier()
    {
        float sun = Sun.LightEnergy;
        float total = CanopyShadow?.TotalEnergy ?? sun;
        return sun > 0f ? total / sun : 1f;
    }

    private void Apply()
    {
        Photo.Shown = _mode == CloudMode.Photo;
        bool volumetric3 = _mode == CloudMode.Volumetric3;
        if (volumetric3 && !_volumetric3.Created)
            _volumetric3.Create(this, Camera, Sun);
        _volumetric3.Show(volumetric3);
    }
}
