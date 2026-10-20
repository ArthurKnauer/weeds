using System;
using Godot;

namespace Meadow;

/// <summary>Which clouds the sky shows (<see cref="Clouds.Mode"/>).</summary>
public enum CloudMode
{
    /// <summary>The sky shader's clouds: photographed cards and the noise layer (<see cref="CloudField"/>).</summary>
    Photo,
    /// <summary>Ray-marched volumetric clouds, SunshineClouds2 (<c>addons/SunshineClouds2</c>, vendored).</summary>
    Volumetric,
    /// <summary>A clear sky.</summary>
    None,
}

/// <summary>
/// Picks the cloud system, so each can be compared with the others or left
/// out: one mode is shown, the others draw and cost nothing.
/// `-- --clouds=photo|volumetric|none` picks one at startup.
///
/// The volumetric clouds are SunshineClouds2's driver node and compositor
/// effect, made the first time the mode is picked (the addon is GDScript and
/// stays unchanged; see its <c>VENDOR.md</c>). Its driver would put the
/// effect into the WorldEnvironment's compositor, but the camera has its own
/// (sun shafts, motion blur, occlusion culling), which Godot uses instead, so
/// the effect goes there. Each frame this node hands the driver the floating
/// origin and the whole sun's energy (the sun is split in two lights,
/// <see cref="CanopyShadow"/>; the driver tracks one).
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

    private const string DriverScript = "res://addons/SunshineClouds2/SunshineCloudsDriver.gd";
    private const string EffectScript = "res://addons/SunshineClouds2/SunshineClouds.gd";

    private CloudMode _mode = CloudMode.Photo;
    private Node? _driver;
    private CompositorEffect? _effect;

    private static readonly StringName OriginOffset = "origin_offset", PowerMultiplier = "directional_light_power_multiplier";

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
        Apply();
    }

    public override void _Process(double delta)
    {
        if (_driver == null || _mode != CloudMode.Volumetric)
            return;
        // The addon samples its noise at scene position minus this offset: minus the
        // floating origin keeps the clouds put in the world when the origin shifts.
        Vector2I origin = WorldOrigin.Offset;
        _driver.Set(OriginOffset, new Vector3(-origin.X, 0f, -origin.Y));
        float sun = Sun.LightEnergy;
        float total = CanopyShadow?.TotalEnergy ?? sun;
        _driver.Set(PowerMultiplier, sun > 0f ? total / sun : 1f);
    }

    private void Apply()
    {
        Photo.Shown = _mode == CloudMode.Photo;
        bool volumetric = _mode == CloudMode.Volumetric;
        if (volumetric && _driver == null)
            CreateVolumetric();
        if (_effect != null)
            _effect.Enabled = volumetric;
        if (_driver != null)
            _driver.ProcessMode = volumetric ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
    }

    private void CreateVolumetric()
    {
        _effect = (CompositorEffect)GD.Load<GDScript>(EffectScript).New().AsGodotObject();
        // Its ground haze would miss the grass and flowers, which draw after it (alpha pass).
        _effect.Set("fog_effect_ground", 0f);
        // Its own small atmosphere would veil our sky (sky.gdshader is the atmosphere).
        _effect.Set("atmospheric_density", 0f);

        _driver = (Node)GD.Load<GDScript>(DriverScript).New().AsGodotObject();
        _driver.Name = "Volumetric";
        // Set before the driver enters the tree, so it doesn't add the effect to the WorldEnvironment.
        _driver.Set("clouds_resource", _effect);
        _driver.Set("tracked_directional_lights", new Godot.Collections.Array<DirectionalLight3D> { Sun });
        _driver.Set("tracked_directional_light_shadow_steps", new Godot.Collections.Array<int> { 12 });
        AddChild(_driver);
        // Starts the wind drift and hands the lights to the effect (needs the tree).
        _driver.Set("update_continuously", true);

        Camera.Compositor ??= new Compositor();
        Camera.Compositor.CompositorEffects = new Godot.Collections.Array<CompositorEffect>(Camera.Compositor.CompositorEffects) { _effect };
    }
}
