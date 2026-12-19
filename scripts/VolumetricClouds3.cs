using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Meadow;

/// <summary>
/// SunshineClouds3 (<c>addons/SunshineClouds3</c>, vendored, unchanged): its
/// driver node and compositor effect, made on first use by <see cref="Clouds"/>
/// for <see cref="CloudMode.Volumetric3"/>. Being evaluated against
/// SunshineClouds2 (<c>docs/volumetric-clouds.md</c>).
///
/// As with SunshineClouds2, the effect goes into the camera's compositor (Godot
/// uses it instead of the WorldEnvironment's), and each frame the driver gets
/// the floating origin and the whole sun's energy (the sun is split in two
/// lights, <see cref="CanopyShadow"/>; the clouds track one).
///
/// `-- --volumetric3=key=value,…` sets settings before creation: a key is a
/// property of the effect (<c>SunshineClouds3.gd</c>), or with a prefix of the
/// first layer (<c>layer.</c>, <c>CloudLayer.gd</c>), the sun's cloud settings
/// (<c>light.</c>, <c>CloudDirectionalLightSettings.gd</c>) or the driver
/// (<c>driver.</c>). Values are numbers, true / false or #rrggbb colours.
/// </summary>
public sealed class VolumetricClouds3
{
    internal const string DriverScript = "res://addons/SunshineClouds3/SunshineClouds3Driver.gd";
    internal const string EffectScript = "res://addons/SunshineClouds3/SunshineClouds3.gd";
    internal const string LightSettingsScript = "res://addons/SunshineClouds3/Resources/CloudDirectionalLightSettings.gd";
    internal const string LayerScript = "res://addons/SunshineClouds3/Resources/CloudLayer.gd";

    private const string LayerPrefix = "layer.", LightPrefix = "light.", DriverPrefix = "driver.";

    /// <summary>Where ours differ from the addon's defaults, by key as above.
    /// Our sky (sky.gdshader) is the atmosphere and the sky light, so its own
    /// atmosphere and skybox are off; our lighting presets own the sun's colour;
    /// its projector shadows need an engine build with light projectors, so the
    /// shadows are screen space; the clouds drift as SunshineClouds2's do.</summary>
    internal static readonly Dictionary<string, Variant> OurDefaults = new()
    {
        ["atmosphere_enabled"] = false,
        ["skybox_enabled"] = false,
        ["cloud_shadow_mode"] = 1,
        [LightPrefix + "drive_light_color"] = false,
        [DriverPrefix + "iterate_wind_in_game"] = true,
    };

    private readonly Dictionary<string, Variant> _settings = new(OurDefaults);
    private Node? _driver;
    private CompositorEffect? _effect;
    private Resource? _lightSettings;

    public bool Created => _driver != null;

    /// <summary>Sets a setting; kept, so it applies on creation when set before.</summary>
    public void Set(string key, Variant value)
    {
        _settings[key] = value;
        if (_driver != null)
            Apply(key, value);
    }

    public void SetFromCommandLine(string settings)
    {
        foreach (string pair in settings.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] kv = pair.Split('=', 2);
            if (kv.Length != 2)
                GD.PushWarning($"Clouds: --volumetric3 needs key=value, got '{pair}'.");
            else if (ParseValue(kv[1]) is Variant value)
                Set(kv[0], value);
            else
                GD.PushWarning($"Clouds: --volumetric3 value '{kv[1]}' of '{kv[0]}' is no number, true / false or #rrggbb colour.");
        }
    }

    internal static Variant? ParseValue(string text)
    {
        if (bool.TryParse(text, out bool flag))
            return flag;
        if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number))
            return number;
        if (text.StartsWith('#') && Color.HtmlIsValid(text))
            return Color.FromHtml(text);
        return null;
    }

    public void Show(bool shown)
    {
        if (_effect != null)
            _effect.Enabled = shown;
        if (_driver != null)
            _driver.ProcessMode = shown ? Node.ProcessModeEnum.Inherit : Node.ProcessModeEnum.Disabled;
    }

    /// <summary>Each frame while shown: the floating origin and the sun's share of its energy.</summary>
    public void Update(float energyMultiplier)
    {
        if (_driver == null)
            return;
        // The addon samples its noise at scene position minus its offsets, which the driver
        // keeps at origin_offset plus the wind: minus the floating origin keeps the clouds put.
        Vector2I origin = WorldOrigin.Offset;
        _driver.Set("origin_offset", new Vector3(-origin.X, 0f, -origin.Y));
        _lightSettings!.Set("energy_multiplier", energyMultiplier);
    }

    public void Create(Node parent, Camera3D camera, DirectionalLight3D sun)
    {
        _effect = (CompositorEffect)GD.Load<GDScript>(EffectScript).New().AsGodotObject();
        _effect.Enabled = false;
        _driver = (Node)GD.Load<GDScript>(DriverScript).New().AsGodotObject();
        _driver.Name = "Volumetric3";
        _driver.ProcessMode = Node.ProcessModeEnum.Disabled;
        _driver.Set("clouds_resource", _effect);
        parent.AddChild(_driver);
        // The driver keeps lights by node path, so it needs the tree first.
        _lightSettings = (Resource)GD.Load<GDScript>(LightSettingsScript).New().AsGodotObject();
        _driver.Call("add_directional_light", sun, _lightSettings);
        foreach (var (key, value) in _settings)
            Apply(key, value);

        camera.Compositor ??= new Compositor();
        camera.Compositor.CompositorEffects = new Godot.Collections.Array<CompositorEffect>(camera.Compositor.CompositorEffects) { _effect };
    }

    /// <summary>The script that declares a setting's property, and the property, by key as above.</summary>
    internal static (string Script, string Property) Target(string key) =>
        key.StartsWith(LayerPrefix) ? (LayerScript, key[LayerPrefix.Length..])
        : key.StartsWith(LightPrefix) ? (LightSettingsScript, key[LightPrefix.Length..])
        : key.StartsWith(DriverPrefix) ? (DriverScript, key[DriverPrefix.Length..])
        : (EffectScript, key);

    private void Apply(string key, Variant value)
    {
        if (key.StartsWith(LayerPrefix))
            ((Resource)_effect!.Get("layers").AsGodotArray()[0]).Set(key[LayerPrefix.Length..], value);
        else if (key.StartsWith(LightPrefix))
            _lightSettings!.Set(key[LightPrefix.Length..], value);
        else if (key.StartsWith(DriverPrefix))
            _driver!.Set(key[DriverPrefix.Length..], value);
        else
            _effect!.Set(key, value);
    }
}
