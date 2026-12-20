using System;
using System.Collections.Generic;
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
    /// <summary>Ray-marched volumetric clouds, SunshineClouds3 (<c>addons/SunshineClouds3</c>, vendored;
    /// being evaluated against SunshineClouds2, <see cref="VolumetricClouds3"/>). Last, so the
    /// values saved for the other modes stay as they were.</summary>
    Volumetric3,
}

/// <summary>
/// Picks the cloud system, so each can be compared with the others or left
/// out: one mode is shown, the others draw and cost nothing.
/// `-- --clouds=photo|volumetric|volumetric3|none` picks one at startup;
/// `-- --volumetric=property=value,…` sets volumetric settings (numbers, or true / false),
/// `-- --volumetric3=…` SunshineClouds3's (<see cref="VolumetricClouds3"/>).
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

    internal const string DriverScript = "res://addons/SunshineClouds2/SunshineCloudsDriver.gd";
    internal const string EffectScript = "res://addons/SunshineClouds2/SunshineClouds.gd";

    // SunshineClouds3 everywhere but the grass bench, which runs under a clear sky (steadier
    // grass numbers; `--clouds=volumetric3` measures the clouds against it).
    private CloudMode _mode = CommandLine.Value("--bench") != null ? CloudMode.None : CloudMode.Volumetric3;
    private Node? _driver;
    private CompositorEffect? _effect;
    private readonly VolumetricClouds3 _volumetric3 = new();

    /// <summary>SunshineClouds3's settings (F7 "clouds3:" rows), also before the clouds exist.</summary>
    public VolumetricClouds3 Volumetric3 => _volumetric3;

    /// <summary>The volumetric clouds' settings changed from their defaults, by property:
    /// kept here so they can be tuned (and loaded) before the clouds exist.</summary>
    private readonly Dictionary<string, Variant> _volumetric = new();

    /// <summary>Where ours differ from the addon's defaults. Its ground haze would miss the
    /// grass and flowers, which draw after it (alpha pass); its own small atmosphere would
    /// veil our sky (sky.gdshader is the atmosphere).</summary>
    private static readonly Dictionary<string, Variant> OurDefaults = new()
    {
        ["fog_effect_ground"] = 0f,
        ["atmospheric_density"] = 0f,
    };

    /// <summary>Light-march steps toward the sun: the one entry of the driver's
    /// <c>tracked_directional_light_shadow_steps</c> (one per tracked light).</summary>
    public const string LightSteps = "light_steps";
    private const int DefaultLightSteps = 12;

    /// <summary>Settings of the driver node; every other one is the effect's.</summary>
    private static readonly HashSet<string> DriverProperties = new()
    {
        LightSteps, "extra_large_structures_wind_speed", "large_structures_wind_speed",
        "medium_structures_wind_speed", "small_structures_wind_speed",
    };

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
        if (CommandLine.Value("--volumetric") is string settings)
            SetVolumetricFromCommandLine(settings);
        if (CommandLine.Value("--volumetric3") is string settings3)
            _volumetric3.SetFromCommandLine(settings3);
        Photo.Sun = Sun;
        Apply();
    }

    public override void _Process(double delta)
    {
        if (_mode == CloudMode.Volumetric3)
            _volumetric3.Update(SunEnergyMultiplier(), CanopyShadow?.SunColor ?? Sun.LightColor, CanopyShadow?.TotalEnergy ?? Sun.LightEnergy);
        if (_driver == null || _mode != CloudMode.Volumetric)
            return;
        // The addon samples its noise at scene position minus this offset: minus the
        // floating origin keeps the clouds put in the world when the origin shifts.
        Vector2I origin = WorldOrigin.Offset;
        _driver.Set(OriginOffset, new Vector3(-origin.X, 0f, -origin.Y));
        _driver.Set(PowerMultiplier, SunEnergyMultiplier());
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
        bool volumetric = _mode == CloudMode.Volumetric;
        if (volumetric && _driver == null)
            CreateVolumetric();
        if (_effect != null)
            _effect.Enabled = volumetric;
        if (_driver != null)
            _driver.ProcessMode = volumetric ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        bool volumetric3 = _mode == CloudMode.Volumetric3;
        if (volumetric3 && !_volumetric3.Created)
            _volumetric3.Create(this, Camera, Sun);
        _volumetric3.Show(volumetric3);
    }

    private void SetVolumetricFromCommandLine(string settings)
    {
        foreach (string pair in settings.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] kv = pair.Split('=', 2);
            if (kv.Length != 2)
            {
                GD.PushWarning($"Clouds: --volumetric needs property=value, got '{pair}'.");
                continue;
            }
            if (bool.TryParse(kv[1], out bool flag))
                SetVolumetric(kv[0], flag);
            else if (float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float number))
                SetVolumetric(kv[0], number);
            else
                GD.PushWarning($"Clouds: --volumetric value '{kv[1]}' of '{kv[0]}' is neither a number nor true / false.");
        }
    }

    /// <summary>A volumetric cloud setting: a property of the addon's effect
    /// (<c>SunshineClouds.gd</c>) or driver, or <see cref="LightSteps"/>.</summary>
    public Variant GetVolumetric(string property) =>
        _volumetric.TryGetValue(property, out Variant value) ? value : VolumetricDefault(property);

    public void SetVolumetric(string property, Variant value)
    {
        _volumetric[property] = value;
        ApplyVolumetric(property, value);
    }

    /// <summary>Our default of a volumetric setting: <see cref="OurDefaults"/>, else the
    /// addon's (its script's default; an exported game has none, so then a live value).</summary>
    public Variant VolumetricDefault(string property)
    {
        if (OurDefaults.TryGetValue(property, out Variant ours))
            return ours;
        if (property == LightSteps)
            return DefaultLightSteps;
        bool driver = DriverProperties.Contains(property);
        Variant value = GD.Load<Script>(driver ? DriverScript : EffectScript).GetPropertyDefaultValue(property);
        if (value.VariantType != Variant.Type.Nil)
            return value;
        if (_driver == null)
            CreateVolumetric();
        return driver ? _driver!.Get(property) : _effect!.Get(property);
    }

    private void ApplyVolumetric(string property, Variant value)
    {
        if (_driver == null || _effect == null)
            return;
        if (property == LightSteps)
            _driver.Set("tracked_directional_light_shadow_steps", new Godot.Collections.Array<int> { Mathf.RoundToInt(value.AsDouble()) });
        else if (DriverProperties.Contains(property))
            _driver.Set(property, value);
        else
            _effect.Set(property, value);
    }

    private void CreateVolumetric()
    {
        _effect = (CompositorEffect)GD.Load<GDScript>(EffectScript).New().AsGodotObject();
        _effect.Enabled = false;
        _driver = (Node)GD.Load<GDScript>(DriverScript).New().AsGodotObject();
        _driver.Name = "Volumetric";
        _driver.ProcessMode = ProcessModeEnum.Disabled;
        // Set before the driver enters the tree, so it doesn't add the effect to the WorldEnvironment.
        _driver.Set("clouds_resource", _effect);
        _driver.Set("tracked_directional_lights", new Godot.Collections.Array<DirectionalLight3D> { Sun });
        foreach (var (property, value) in OurDefaults)
            ApplyVolumetric(property, value);
        ApplyVolumetric(LightSteps, DefaultLightSteps);
        foreach (var (property, value) in _volumetric)
            ApplyVolumetric(property, value);
        AddChild(_driver);
        // Starts the wind drift and hands the lights to the effect (needs the tree).
        _driver.Set("update_continuously", true);

        Camera.Compositor ??= new Compositor();
        Camera.Compositor.CompositorEffects = new Godot.Collections.Array<CompositorEffect>(Camera.Compositor.CompositorEffects) { _effect };
    }
}
