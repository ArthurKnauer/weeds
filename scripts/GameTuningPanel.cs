using System.Linq;
using Godot;
using TuningKit;

namespace Meadow;

/// <summary>
/// The game's tuning panel (F7): the tuning panel addon (addons/tuning_panel) with
/// this game's layout (<c>scenes/main_tuning.json</c>, paths relative to main.tscn)
/// and what the addon cannot know:
/// <list type="bullet">
/// <item>"global:" values go through <see cref="ShaderGlobals"/>, which keeps their linear copies;</item>
/// <item>"clouds3:" values are SunshineClouds3's, keys as in <see cref="VolumetricClouds3.Set"/>;</item>
/// <item>"limiter:" values are the roughness limiter's (<see cref="RoughnessLimiter"/>);</item>
/// <item>the fog and sky colours and the valley mist default to the current lighting preset's;</item>
/// <item>uniforms that code drives are left out;</item>
/// <item>the cursor is free while the panel is open (<see cref="MouseCapture"/>), saving is off in
/// automated runs, and the header has the distance markers toggle.</item>
/// </list>
/// `-- --tune` starts with the panel open (`--tune=wind` on that tab), `-- --preset=large-rocks`
/// with that preset (then the saved values are not loaded).
/// </summary>
public partial class GameTuningPanel : TuningPanel
{
    /// <summary>Its current lighting preset gives the defaults of the fog and sky colours.</summary>
    [Export] public SceneSettings Settings { get; set; } = null!;
    [Export] public Clouds Clouds { get; set; } = null!;
    [Export] public GrassDistanceMarkers DistanceMarkers { get; set; } = null!;

    /// <summary>Path prefix of the environment's properties.</summary>
    public const string Environment = "WorldEnvironment:environment:";
    public const string GrassMaterial = "Grass:GrassMaterial", FlowerMaterial = "Flowers:GrassMaterial", TerrainMaterial = "Terrain:TerrainMaterial";
    public const string Clouds3Scheme = "clouds3", LimiterScheme = "limiter";

    /// <summary>Terrain uniforms a node sets: <see cref="CanopyShadow.FadeEnd"/> (a row of its own) and the wind
    /// and trample views (keys 2 and 0, <see cref="AppCommands"/>).</summary>
    public static readonly string[] TerrainDriven = { "canopy_shadow_end", "wind_view", "wind_view_pattern", "trample_view" };

    /// <summary>Uniforms of the grass and flower materials that code drives.</summary>
    public static string[] PlantDriven => [.. GrassField.DrivenShaderParameters, .. BladeSway.DrivenShaderParameters, .. ShadingView.DrivenShaderParameters];

    private bool _valid;

    public override void _Ready()
    {
        _valid = NodeRefs.Validate(this);
        if (!_valid)
            return;
        base._Ready();
        if (CommandLine.Has("--tune") || CommandLine.Value("--tune") != null)
            Callable.From(() => SetOpen(true, CommandLine.Value("--tune"))).CallDeferred();
        if (StartPreset is string preset)
            Callable.From(() =>
            {
                if (!ApplyPreset(preset))
                    GD.PushWarning($"TuningPanel: no preset '{preset}' for --preset; known: {string.Join(", ", State.PresetNames)}.");
            }).CallDeferred();
    }

    protected override void Configure()
    {
        Theme = UiTheme.Tuning;
        FrameVariation = UiTheme.OverlayPanel;
        TitleVariation = UiTheme.Title;
        ToggleAction = InputActions.ToggleTuning;
        CancelAction = InputActions.PauseMenu;
        Persist = PlayerSettings.Persist;

        AddScheme("global", Global);
        AddScheme(Clouds3Scheme, Clouds3);
        AddScheme(LimiterScheme, Limiter);
        SetScale("SceneSettings:DayLength", new SliderScale(DayClock.Travel, DayClock.FromTravel, DayClock.LengthText, DayClock.WidestLengthTexts));
        foreach (string property in LightingPreset.EnvironmentProperties)
            SetDefault(Environment + property, () => Lighting.EnvironmentValue(property));
        SetDefault("SceneSettings:ValleyMistDensity", () => Lighting.FogHeightDensity);
        // The physical sky's air defaults to the weather's (or the lighting preset's) look.
        SetDefault("SceneSettings:Turbidity", () => Weather.Turbidity);
        SetDefault("SceneSettings:Humidity", () => Weather.Humidity);
        SetDefault("SceneSettings:Ozone", () => Weather.Ozone);
        SetDefault("SceneSettings:SmokeTint", () => Weather.SmokeTint);
        SetDefault("SceneSettings:AirTint", () => Weather.Tint);
        SetDefault("SceneSettings:MistHeight", () => Weather.MistHeight);
        SetDefault("SceneSettings:MistDensity", () => Weather.MistDensity);

        Exclude(new[] { GrassMaterial, FlowerMaterial }.SelectMany(m => PlantDriven.Select(p => $"{m}:shader_parameter/{p}"))
            .Concat(TerrainDriven.Select(p => $"{TerrainMaterial}:shader_parameter/{p}")));

        // A view toggle, no tuned value (also in the Esc menu).
        var markers = new CheckBox { Text = "distance markers", FocusMode = FocusModeEnum.None, TooltipText = "Grass distance markers" };
        markers.Toggled += on => DistanceMarkers.Shown = on;
        AddHeaderControl(markers);
        OpenChanged += open =>
        {
            MouseCapture.SetCursorWanted(this, open);
            if (open)
                markers.SetPressedNoSignal(DistanceMarkers.Shown);
        };
    }

    public override void _ExitTree()
    {
        MouseCapture.SetCursorWanted(this, false);
        if (_valid)
            base._ExitTree();
    }

    /// <summary>Applies the values a previous run saved, unless `--preset` asks for a preset.</summary>
    public override void LoadSaved()
    {
        if (!_valid || StartPreset != null)
            return;
        base.LoadSaved();
        var saved = new ConfigFile();
        if (Persist && saved.Load(SavePath) == Error.Ok)
            ApplyOldSunDisk(State, saved);
    }

    public const string SkyMaterial = Environment + "sky:sky_material:shader_parameter/";

    /// <summary>Files from before 2026-12-23 have the sun's disk as a radius in degrees and a radiance; now both are times the
    /// real sun's (sky.gdshader). Saved under the new names from then on.</summary>
    internal static void ApplyOldSunDisk(TuningState state, ConfigFile saved)
    {
        foreach (var (old, now, one) in new[] { ("physical_sun_angular_radius", "sun_disk_size", 0.27), ("physical_sun_disk_intensity", "sun_disk_brightness", 5.73) })
            if (saved.HasSectionKey(TuningState.ValuesSection, SkyMaterial + old) && !saved.HasSectionKey(TuningState.ValuesSection, SkyMaterial + now))
                state.Set(SkyMaterial + now, saved.GetValue(TuningState.ValuesSection, SkyMaterial + old).AsDouble() / one);
    }

    private static string? StartPreset => CommandLine.Value("--preset");

    private AtmosphereLook Weather => Settings.WeatherLook(Settings.Weather);

    private LightingPreset Lighting => Settings.Lightings[Mathf.Clamp(Settings.Lighting, 0, Settings.Lightings.Count - 1)];

    private static TuningBinding? Global(string name)
    {
        if (!ShaderGlobals.Exists(name))
            return null;
        return new TuningBinding(() => ShaderGlobals.Get(name), v => ShaderGlobals.Set(name, v))
        {
            Default = () => ShaderGlobals.ProjectValue(name),
            Type = ShaderGlobals.ProjectValue(name).VariantType,
            CopyHeading = "; project.godot [shader_globals]",
            CopyKey = name,
        };
    }

    /// <summary>Applies at once when the clouds exist, else when they are made. Resolution and
    /// interlace need no rebuild: the addon remakes its buffers when their size changes.</summary>
    private TuningBinding? Clouds3(string key)
    {
        Variant @default = VolumetricClouds3.Default(key);
        if (@default.VariantType == Variant.Type.Nil)
            return null;
        return new TuningBinding(() => Clouds.Volumetric3.Get(key), v => Clouds.Volumetric3.Set(key, v))
        {
            Default = () => VolumetricClouds3.Default(key),
            Type = @default.VariantType,
            CopyHeading = "; VolumetricClouds3 settings (OurDefaults, or --volumetric3=)",
            CopyKey = key,
        };
    }

    private static TuningBinding? Limiter(string key)
    {
        TuningBinding Binding(System.Func<Variant> get, System.Action<Variant> set, System.Func<Variant> project) =>
            new(get, set) { Default = project, Type = project().VariantType, CopyHeading = "; project.godot [rendering]", CopyKey = RoughnessLimiter.Setting + key };
        return key switch
        {
            "enabled" => Binding(() => RoughnessLimiter.Enabled, v => RoughnessLimiter.Enabled = v.AsBool(), () => RoughnessLimiter.ProjectEnabled),
            "amount" => Binding(() => RoughnessLimiter.Amount, v => RoughnessLimiter.Amount = (float)v.AsDouble(), () => RoughnessLimiter.ProjectAmount),
            "limit" => Binding(() => RoughnessLimiter.Limit, v => RoughnessLimiter.Limit = (float)v.AsDouble(), () => RoughnessLimiter.ProjectLimit),
            _ => null,
        };
    }
}
