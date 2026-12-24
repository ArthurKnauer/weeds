using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Meadow;

/// <summary>
/// SunshineClouds3 (<c>addons/SunshineClouds3</c>, vendored; our patches in its VENDOR.md): its
/// driver node and compositor effect, made when <see cref="Clouds"/>
/// first shows them.
///
/// The effect goes into the camera's compositor (Godot
/// uses it instead of the WorldEnvironment's), and each frame the driver gets
/// the floating origin and the whole sun's energy (the sun is split in two
/// lights, <see cref="CanopyShadow"/>; the clouds track one).
///
/// Its atmosphere is off (our sky is the atmosphere), and without it its sky light is a
/// fixed fraction of the sun's irradiance, its sunlight white. So each frame the clouds
/// also get our sky's light (<see cref="CloudSkyLight"/>) as their ambient and ground
/// bounce, in scene units, and our sun's colour, white balanced against its solar spectrum.
///
/// `-- --volumetric3=key=value,…` sets settings before creation: a key is a
/// property of the effect (<c>SunshineClouds3.gd</c>), or with a prefix of the
/// first layer (<c>layer.</c>, <c>CloudLayer.gd</c>), the sun's cloud settings
/// (<c>light.</c>, <c>CloudDirectionalLightSettings.gd</c>) or the driver
/// (<c>driver.</c>), or ours (<c>meadow.</c>: <c>sky_ambient</c>, <c>ambient_scale</c>,
/// <c>sun_color</c>, <c>low_sun_tint</c>, <c>droplet_diameter</c>, …, see <see cref="SetOurs"/>). Values are numbers, true / false or #rrggbb colours.
/// </summary>
public sealed class VolumetricClouds3
{
    internal const string DriverScript = "res://addons/SunshineClouds3/SunshineClouds3Driver.gd";
    internal const string EffectScript = "res://addons/SunshineClouds3/SunshineClouds3.gd";
    internal const string LightSettingsScript = "res://addons/SunshineClouds3/Resources/CloudDirectionalLightSettings.gd";
    internal const string LayerScript = "res://addons/SunshineClouds3/Resources/CloudLayer.gd";

    private const string LayerPrefix = "layer.", LightPrefix = "light.", DriverPrefix = "driver.", OurPrefix = "meadow.";

    /// <summary>Without its atmosphere, SunshineClouds3's resolve lights a cloud with sky light =
    /// solar irradiance × radiance_scale × this (<c>Compute/SunshineClouds3Resolve.glsl</c>,
    /// <c>sky_light</c>; guarded by a unit test), times ambient_color × ambient_energy for the sky
    /// above and ground_color × ambient_energy for the ground below.</summary>
    internal static readonly Vector3 FallbackSkyFraction = new(0.04f, 0.06f, 0.1f);

    /// <summary>Where ours differ from the addon's defaults, by key as above.
    /// Our sky (sky.gdshader) is the atmosphere and the sky light, so its own
    /// atmosphere and skybox are off; our lighting presets own the sun's colour;
    /// its projector shadows need an engine build with light projectors, so the
    /// shadows are screen space (and off while <see cref="MeadowShadows"/> puts its map in our own lighting); the clouds drift along our wind. A quarter
    /// of the sky light reaches a cloud sample past the cloud above it (the ambient
    /// that ignores density, mixed in), as from the side: a cloud's base then gets sky
    /// light, not only ground bounce (Tailfin's floor on its sky visibility is about
    /// the same; docs/perf/2026-12-20-clouds3-sky-ambient).</summary>
    internal static readonly Dictionary<string, Variant> OurDefaults = new()
    {
        ["ambient_occlusion"] = 0.75f,
        ["atmosphere_enabled"] = false,
        ["skybox_enabled"] = false,
        ["cloud_shadow_mode"] = 1,
        // Long evening cloud shadows: full strength down to ~10° sun height; below it the shadow
        // march (capped) and the stretched map texels would show (docs/perf/2026-12-21-cloud-shadow-low-sun).
        ["cloud_shadow_horizon_fade"] = 10f,
        [LightPrefix + "drive_light_color"] = false,
        [DriverPrefix + "iterate_wind_in_game"] = true,
        // Coverage drifts with the base noise (the addon's 2x made the clouds boil);
        // listed so Update reads them, with cloud_scale, without a script lookup.
        [LayerPrefix + "coverage_wind_speed"] = 1000f,
        [LayerPrefix + "base_wind_speed"] = 1000f,
        ["cloud_scale"] = 1f,
        // One planet for the clouds' curvature and the atmosphere (the addon's default is the same 6360).
        ["planet_radius"] = Atmosphere.PlanetRadiusKm,
        // Full resolution, picked by the user in F7 (2026-12-21); interlace 8 looked the same to
        // them as 2 and pays for most of it (docs/perf/2026-12-21-clouds3-full-res). Steps past
        // 400 and a 4th sun sample showed no gain.
        ["interlace"] = 8,
        ["raymarch_resolution"] = 1,
        ["max_steps"] = 400,
        [LightPrefix + "shadow_samples"] = 3,
        // Evolution (meadow.evolution, docs/clouds3-evolution.md): a second coverage read at 0.6x the drift,
        // 40 degrees off the wind, reshapes the coverage as much as the first (clouds form and fade over
        // ~15-30 min); the tops lean up to 600 m downwind and the clouds swell and sink up to 300 m in
        // ~6.5 km cells (Tailfin's flow).
        [LayerPrefix + "evolution_strength"] = 1f,
        [LayerPrefix + "evolution_wind_speed"] = 600f,
        [LayerPrefix + "evolution_angle"] = 40f,
        [LayerPrefix + "evolution_shear"] = 600f,
        [LayerPrefix + "evolution_lift"] = 300f,
        // Shapes (docs/visual/2026-12-23-cloud-shapes): the bases sit up to 400 m above the floor in swells a few
        // kilometres long.
        [LayerPrefix + "base_undulation"] = 400f,
        // Each octave of the noise warps the next, with a third one near the camera: finer, frayed edges.
        [LayerPrefix + "octave_warp"] = 1f,
        // Two lower octaves of the coverage: groups of clouds and gaps about twice as wide (docs/visual/2026-12-23-cloud-clusters).
        [LayerPrefix + "cluster_strength"] = 1f,
    };

    /// <summary>The layer settings <see cref="Evolution"/> switches off (to 0) without changing them.</summary>
    private static readonly string[] EvolutionAmounts =
        [LayerPrefix + "evolution_strength", LayerPrefix + "evolution_shear", LayerPrefix + "evolution_lift"];

    /// <summary>The wind's strength now (<see cref="WindController.Strength"/>, 0 to 3): the clouds drift and change with it.
    /// Its breathing and gusts are left out, a cloud layer does not follow them.</summary>
    public float WindStrength { get; set; }
    /// <summary>The clouds' drift speed (m/s) along our wind's direction without wind, and how many times as fast it is in the
    /// strongest (<c>meadow.drift_base</c>, <c>meadow.drift_wind_factor</c>): 20 to 100 m/s, the user's. Real cumulus drift
    /// at 5 to 15. A negative base: the addon's own wind_direction and wind_scale.</summary>
    public float DriftBase { get; set; } = DefaultDriftBase;
    public float DriftWindFactor { get; set; } = DefaultWindFactor;
    /// <summary>The same of the speed the clouds change shape at (<c>meadow.morph_base</c>, <c>meadow.morph_wind_factor</c>).</summary>
    public float MorphBase { get => _morphBase; set => _morphBase = Mathf.Max(value, 0f); }
    private float _morphBase = DefaultMorphBase;
    public float MorphWindFactor { get; set; } = DefaultWindFactor;
    private const float DefaultDriftBase = 20f, DefaultMorphBase = 4f, DefaultWindFactor = 5f;

    /// <summary>A speed in a wind of <paramref name="strength"/>: <paramref name="calm"/> without any, <paramref name="factor"/>
    /// times that in the strongest, even in between.</summary>
    internal static float SpeedInWind(float calm, float factor, float strength) =>
        calm * Mathf.Lerp(1f, Mathf.Max(factor, 0f), Mathf.Clamp(strength / WindController.MaxStrength, 0f, 1f));

    /// <summary>The drift speed now (m/s).</summary>
    public float DriftSpeed => DriftBase < 0f ? -1f : SpeedInWind(DriftBase, DriftWindFactor, WindStrength);
    /// <summary>How fast the clouds change shape now (whole clouds form and fade, lean, swell and sink), apart
    /// from the drift that carries them: 0 not at all, 1 as they did while it followed a drift of <see cref="MorphUnit"/>
    /// (15 to 30 minutes for a cloud). With the addon's own wind (<see cref="DriftBase"/> negative) it follows that.</summary>
    public float MorphSpeed => SpeedInWind(MorphBase, MorphWindFactor, WindStrength);
    /// <summary>The evolution's speed (m/s) at <see cref="MorphSpeed"/> 1: the drift it was tuned at.</summary>
    internal const float MorphUnit = 8f;

    /// <summary>The driver's evolution_speed and detail_evolution_speed. The edges' small bumps keep their own pace from 1 up:
    /// four times as fast they would boil.</summary>
    internal static (float Shapes, float Detail) EvolutionSpeeds(float drift, float morph) =>
        drift < 0f ? (-1f, -1f) : (MorphUnit * morph, MorphUnit * Mathf.Min(morph, 1f));

    /// <summary>The interlace while the camera turns (<c>meadow.turn_interlace</c>; 0, the default: the
    /// base one always). Off by default: interlace 8's smear while turning measured under half a grey
    /// level, and 4 costs +0.3 ms while turning (docs/perf/2026-12-21-clouds3-turn-interlace).</summary>
    public int TurnInterlaceValue { get; set; }
    private readonly TurnInterlace _turn = new();

    /// <summary>The cloud pattern (<c>meadow.seed</c>, the settings menu, <c>--cloud-seed=</c>): every noise of
    /// the clouds is offset by <see cref="SeedOffset"/>, so each seed is another sky, the same every run;
    /// 0 is the addon's own pattern. A change drops the clouds' history and redraws their shadow map
    /// (<c>reset_history</c>, Meadow patch), so the old clouds don't smear into the new.</summary>
    public int Seed
    {
        get => _seed;
        set
        {
            value = ClampSeed(value);
            if (value == _seed)
                return;
            _seed = value;
            _effect?.Call("reset_history");
        }
    }
    private int _seed;

    /// <summary>Seeds run 0 to this.</summary>
    public const int MaxSeed = 9999;
    /// <summary>The coverage key the settings menu drives (one layer, so one value): F7 shows the same.</summary>
    public const string CoverageKey = LayerPrefix + "cloud_coverage";
    /// <summary>The strength of the sunlight the clouds scatter onto each other, 0 = off (F7, <c>--cloud-bounced-light=</c>,
    /// the bench; docs/perf/2026-12-23-cloud-bounced-light).</summary>
    public const string BouncedLightKey = "bounced_light";
    /// <summary>Seed offsets fall in [0, this) metres on each axis: past the largest noise tile
    /// (the coverage noise, 68 km), so the base, coverage, detail and curl noises all land elsewhere.</summary>
    internal const float SeedRange = 100000f;

    internal static int ClampSeed(int seed) => Math.Clamp(seed, 0, MaxSeed);

    internal static float ClampCoverage(float coverage) => float.IsFinite(coverage) ? Math.Clamp(coverage, 0f, 1f) : 0f;

    /// <summary>The noise offset (x, z in metres) of a seed: 0 for seed 0, else a hash (splitmix64)
    /// spread over [0, <see cref="SeedRange"/>), deterministic and the same on every machine.</summary>
    internal static Vector2 SeedOffset(int seed)
    {
        if (seed == 0)
            return Vector2.Zero;
        ulong z = (ulong)seed * 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        // Whole metres: exact in a float at this range, and the same on any platform.
        return new Vector2((uint)z % (uint)SeedRange, (uint)(z >> 32) % (uint)SeedRange);
    }
    private Vector3 _lastForward;
    private int _appliedInterlace = -1;

    private readonly Dictionary<string, Variant> _settings = new(OurDefaults);
    private Node? _driver;
    private CompositorEffect? _effect;
    private Resource? _lightSettings;
    private DirectionalLight3D? _sun;
    private Camera3D? _camera;
    /// <summary>Its solar spectrum (<c>_solar_irradiance()</c>): its sunlight and fallback sky light are
    /// this times the colours it's given.</summary>
    private Vector3 _solar = Vector3.One;
    /// <summary>The spectrum's luminance over each channel: our sun's white stays white.</summary>
    private Vector3 _whiteBalance = Vector3.One;

    /// <summary>Our sky's light as the clouds' ambient (<c>meadow.sky_ambient</c>); off: ambient_color,
    /// ground_color and ambient_energy as set, else the addon's.</summary>
    public bool SkyAmbient { get; set; } = true;
    /// <summary>Scales the sky ambient (<c>meadow.ambient_scale</c>).</summary>
    public float AmbientScale { get; set; } = 1f;
    /// <summary>Our sun's colour for the clouds' sunlight (<c>meadow.sun_color</c>); off: <c>light.color</c>
    /// as set, else the addon's white.</summary>
    public bool SunColor { get; set; } = true;

    /// <summary>How far the clouds' direct light follows the air's transmittance at each sample's own height
    /// (<c>meadow.low_sun_tint</c>, <see cref="CloudLight"/>): 0 one colour for the whole layer, the sun's at
    /// <see cref="AtmosphereLuts.CloudBaseKm"/>, gone as the sun sets on the ground; 1 physical: redder and dimmer
    /// at the bases than at the tops near sunset, and after it the planet's shadow climbs the clouds.</summary>
    public float LowSunTint { get => _lowSunTint; set => _lowSunTint = Mathf.Clamp(value, 0f, 1f); }
    private float _lowSunTint = 1f;

    /// <summary>The cloud droplets' diameter in µm (<c>meadow.droplet_diameter</c>), which shapes how they scatter the direct
    /// sun (<see cref="CloudLight.DropletFit"/>, 5 to 50; real clouds about 10 to 30). 0, the default: the lobes tuned by
    /// eye (the addon's scattering orders).</summary>
    public float DropletDiameter
    {
        get => _dropletDiameter;
        set
        {
            _dropletDiameter = Mathf.Clamp(value, 0f, CloudLight.MaxDroplet);
            ApplyDroplet();
        }
    }
    private float _dropletDiameter;
    private void ApplyDroplet() => _effect?.Set(MeadowDroplet, _dropletDiameter > 0f ? CloudLight.DropletFit(_dropletDiameter) : Vector4.Zero);
    private static readonly StringName MeadowDroplet = "meadow_droplet";

    /// <summary>Cloud shadows on the meadow (<c>meadow.shadows</c>, the settings menu): the clouds'
    /// shadow map dims the sun term of the terrain, grass and flowers (<see cref="CloudShadows"/>),
    /// and the addon's screen-space shadows are off. Off: the addon's screen-space shadows.</summary>
    public bool MeadowShadows
    {
        get => _meadowShadows;
        set
        {
            _meadowShadows = value;
            ApplyScreenSpaceShadows();
        }
    }
    private bool _meadowShadows = true;

    /// <summary>Earth curvature for the clouds (<c>meadow.curvature</c>): the addon's <c>curvature</c>
    /// (Meadow patch, Tailfin's paraboloid; the curve is defined in its <c>planet_height()</c>), so far
    /// clouds sink toward the horizon. Off: the addon's flat layers, for comparison.</summary>
    public bool Curvature
    {
        get => _curvature;
        set
        {
            _curvature = value;
            _effect?.Set(CurvatureName, value);
        }
    }
    private bool _curvature = true;

    /// <summary>The clouds evolve (<c>meadow.evolution</c>): whole clouds form and fade, lean and swell
    /// as they drift (the addon's Evolution settings, <c>layer.evolution_*</c>, Meadow patch). Off: they
    /// only drift, as upstream.</summary>
    public bool Evolution
    {
        get => _evolution;
        set
        {
            _evolution = value;
            if (_driver != null)
                foreach (string key in EvolutionAmounts)
                    Apply(key, Setting(key));
        }
    }
    private bool _evolution = true;

    /// <summary>Moves the clouds' time ahead by <paramref name="seconds"/> at the current drift and morphing speed on the
    /// next frame (<c>--cloud-time=</c>): a later sky, the same every run. <paramref name="aligned"/>
    /// moves the whole field back by the drift, so only what changes besides it shows
    /// (<c>--cloud-time-aligned</c>).</summary>
    public void Advance(float seconds, bool aligned) => _driver?.Call("advance", seconds, aligned);
    private static readonly StringName CurvatureName = "curvature", EvolutionSpeedName = "evolution_speed", DetailEvolutionSpeedName = "detail_evolution_speed";
    private const string ScreenSpaceShadowStrength = "screen_space_shadow_strength";

    /// <summary>The addon's screen-space shadows only without ours (else both would darken the meadow).</summary>
    private void ApplyScreenSpaceShadows()
    {
        if (_effect == null)
            return;
        float strength = _meadowShadows ? 0f : Setting(ScreenSpaceShadowStrength).AsSingle();
        _effect.Set(ScreenSpaceShadowStrength, strength);
    }

    private Color _lastAmbient, _lastGround, _lastSunColor;
    private float _lastEnergy = float.NaN;
    private static readonly StringName AmbientColor = "ambient_color", GroundColor = "ground_color",
        AmbientEnergy = "ambient_energy", LightColor = "color", SkyGround = "ground_color";

    public bool Created => _driver != null;

    /// <summary>The height of the clouds' base (km), as the settings have it.</summary>
    public float BaseKm => Setting(LayerPrefix + "cloud_floor").AsSingle() * Setting("cloud_scale").AsSingle() / 1000f;

    /// <summary>Sets a setting; kept, so it applies on creation when set before.</summary>
    public void Set(string key, Variant value)
    {
        if (key.StartsWith(OurPrefix))
        {
            SetOurs(key[OurPrefix.Length..], value);
            return;
        }
        _settings[key] = value;
        if (_driver != null)
            Apply(key, value);
    }

    private CloudPrototype? _prototype;

    /// <summary>Draws the one cloud of this file in place of the noise clouds (<see cref="CloudPrototype"/>). Before the clouds are
    /// created; settings set later win.</summary>
    public void UsePrototype(string path)
    {
        _prototype = CloudPrototype.Load(path);
        if (_prototype == null)
            return;
        foreach (var (key, value) in _prototype.Settings())
            Set(key, value);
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

    /// <summary>Our own settings: <c>sky_ambient</c> and <c>sun_color</c> (true / false),
    /// <c>ambient_scale</c> (a number).</summary>
    private void SetOurs(string key, Variant value)
    {
        switch (key)
        {
            case "sky_ambient": SkyAmbient = value.AsBool(); break;
            case "ambient_scale": AmbientScale = value.AsSingle(); break;
            case "sun_color": SunColor = value.AsBool(); break;
            case "drift_base": DriftBase = value.AsSingle(); break;
            case "drift_wind_factor": DriftWindFactor = value.AsSingle(); break;
            case "morph_base": MorphBase = value.AsSingle(); break;
            case "morph_wind_factor": MorphWindFactor = value.AsSingle(); break;
            case "shadows": MeadowShadows = value.AsBool(); break;
            case "turn_interlace": TurnInterlaceValue = value.AsInt32(); break;
            case "curvature": Curvature = value.AsBool(); break;
            case "seed": Seed = value.AsInt32(); break;
            case "evolution": Evolution = value.AsBool(); break;
            case "low_sun_tint": LowSunTint = value.AsSingle(); break;
            case "droplet_diameter": DropletDiameter = value.AsSingle(); break;
            default: GD.PushWarning($"Clouds: no setting '{OurPrefix}{key}' (have sky_ambient, ambient_scale, sun_color, drift_base, drift_wind_factor, morph_base, morph_wind_factor, shadows, turn_interlace, curvature, seed, evolution, low_sun_tint, droplet_diameter)."); break;
        }
    }

    /// <summary>Defaults of our own settings (<c>meadow.</c>), as the properties start.</summary>
    private static readonly Dictionary<string, Variant> OurSettingDefaults = new()
    {
        ["sky_ambient"] = true, ["ambient_scale"] = 1f, ["sun_color"] = true, ["shadows"] = true,
        ["drift_base"] = DefaultDriftBase, ["drift_wind_factor"] = DefaultWindFactor, ["morph_base"] = DefaultMorphBase, ["morph_wind_factor"] = DefaultWindFactor,
        ["turn_interlace"] = 0, ["curvature"] = true, ["seed"] = 0, ["evolution"] = true, ["low_sun_tint"] = 1f, ["droplet_diameter"] = 0f,
    };

    /// <summary>A setting's current value, by key as in <see cref="Set"/>: as set, else its default.</summary>
    public Variant Get(string key)
    {
        if (key.StartsWith(OurPrefix))
            return key[OurPrefix.Length..] switch
            {
                "sky_ambient" => SkyAmbient,
                "ambient_scale" => AmbientScale,
                "sun_color" => SunColor,
                "drift_base" => DriftBase,
                "drift_wind_factor" => DriftWindFactor,
                "morph_base" => MorphBase,
                "morph_wind_factor" => MorphWindFactor,
                "shadows" => MeadowShadows,
                "turn_interlace" => TurnInterlaceValue,
                "curvature" => Curvature,
                "seed" => Seed,
                "evolution" => Evolution,
                "low_sun_tint" => LowSunTint,
                "droplet_diameter" => DropletDiameter,
                _ => default,
            };
        return _settings.TryGetValue(key, out Variant value) ? value : Default(key);
    }

    /// <summary>A setting's default: ours where we differ, else the addon's (its script's);
    /// Nil for a key that names no setting.</summary>
    public static Variant Default(string key)
    {
        if (key.StartsWith(OurPrefix))
            return OurSettingDefaults.TryGetValue(key[OurPrefix.Length..], out Variant ours) ? ours : default;
        if (OurDefaults.TryGetValue(key, out Variant value))
            return value;
        var (script, property) = Target(key);
        return GD.Load<Script>(script).GetPropertyDefaultValue(property);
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
        if (!shown)
            CloudShadows.Off();
    }

    /// <summary>Each frame while shown: the floating origin, the sun's share of its energy,
    /// and our sky's light and sun colour.</summary>
    /// <param name="sunColor">The whole sun's colour (sRGB, as a light's).</param>
    /// <param name="sunEnergy">The whole sun's energy (both lights).</param>
    public void Update(float energyMultiplier, Color sunColor, float sunEnergy, float delta)
    {
        if (_driver == null)
            return;
        UpdateInterlace(delta);
        // The addon samples its noise at scene position minus its offsets, which the driver
        // keeps at origin_offset plus the wind: minus the floating origin keeps the clouds put.
        Vector2I origin = WorldOrigin.Offset;
        // The seed's offset rides on it: the driver moves every noise offset along with it.
        Vector2 seed = SeedOffset(_seed);
        _driver.Set("origin_offset", new Vector3(seed.X - origin.X, 0f, seed.Y - origin.Y));
        if (_prototype != null)
            _effect!.Set("prototype_corner", _prototype.Corner(origin));
        UpdateWind();
        _lightSettings!.Set("energy_multiplier", energyMultiplier);
        UpdateSkyLight(sunColor, sunEnergy);
        UpdateLowSun();
        DropHistoryOnLightJump(sunEnergy);
        if (SceneSettings.OwnRadianceExposure != _lastExposure)
        {
            _lastExposure = SceneSettings.OwnRadianceExposure;
            _effect!.Set(MeadowExposure, _lastExposure);
        }
        UpdateDisks();
        CloudShadows.Update(_effect!, MeadowShadows);
    }

    /// <summary>The addon's meadow_disks (Meadow patch, disks through clouds): how large the sky draws the sun and the moon.</summary>
    private void UpdateDisks()
    {
        if (_camera?.GetWorld3D()?.Environment?.Sky?.SkyMaterial is not ShaderMaterial sky)
            return;
        var disks = new Vector2(Atmosphere.SunAngularRadius * DiskSize(sky, SunDiskSize),
            Mathf.DegToRad(SkyEphemeris.MoonAngularRadiusDeg) * DiskSize(sky, MoonDiskSize));
        if (disks == _lastDisks)
            return;
        _lastDisks = disks;
        _effect!.Set(MeadowDisks, disks);
    }

    /// <summary>A disk's size in the sky's material, or the shader's own default (asked for once) while it is not set there.</summary>
    private float DiskSize(ShaderMaterial sky, StringName uniform)
    {
        Variant size = sky.GetShaderParameter(uniform);
        if (size.VariantType != Variant.Type.Nil)
            return size.AsSingle();
        if (!_defaultDiskSizes.TryGetValue(uniform, out float own))
            _defaultDiskSizes[uniform] = own = RenderingServer.ShaderGetParameterDefault(sky.Shader.GetRid(), uniform).AsSingle();
        return own;
    }
    private Vector2 _lastDisks;
    private readonly Dictionary<StringName, float> _defaultDiskSizes = new();
    private static readonly StringName MeadowDisks = "meadow_disks", SunDiskSize = "sun_disk_size", MoonDiskSize = "moon_disk_size";

    /// <summary>The light of the last frame: toward it, its energy and the sky light's.</summary>
    private (Vector3 ToLight, float Sun, float Sky)? _historyLight;

    /// <summary>The clouds' history blends in over about 100 frames, so clouds lit by a full moon would glow on for
    /// seconds after the moon is set to new (F7): a jump of the light starts it anew. With time stopped any change
    /// does, as the history is soon held as it is.</summary>
    private void DropHistoryOnLightJump(float sunEnergy)
    {
        (Vector3 ToLight, float Sun, float Sky) light = (_sun!.GlobalBasis.Z.Normalized(), sunEnergy, _lastEnergy);
        Vector3 sun = AtmosphereLuts.CurrentSun;
        bool dayRuns = SunRanOn(_historySun, sun);
        float leastWeight = dayRuns ? FastDayWeight(Mathf.RadToDeg(_historySun.AngleTo(sun))) : 0f;
        if (leastWeight != _leastWeight)
            _effect!.Set(LeastWeight, _leastWeight = leastWeight);
        _historySun = sun;
        if (_historyLight is { } last && light != last
            && (GameTime.Frozen || !dayRuns && (LightJumped(last.Sun, light.Sun, light.Sky) || LightJumped(last.Sky, light.Sky, light.Sun))))
            _effect!.Call("reset_history");
        _historyLight = light;
    }

    private Vector3 _historySun;
    private float _leastWeight;
    private static readonly StringName LeastWeight = "meadow_least_weight";

    /// <summary>The least weight of a new frame in the clouds' history while the sun moves this many degrees a frame: none up to 0.15
    /// (a one-minute day has 0.1 at 60 fps), about a half at 1 degree (0.1 min), where the usual tenth lags by an hour of the day.</summary>
    internal static float FastDayWeight(float degreesPerFrame) => Mathf.Clamp(0.55f * (degreesPerFrame - 0.15f), 0f, 1f);

    /// <summary>The sun went on by a little, as a running day moves it (1 degree a frame at 0.1 min and 60 fps), and was not set
    /// elsewhere. The light may then fall by more than a stop in a frame, at sunset or as it turns to the moon: the history
    /// blends that, where dropping it showed as a flash of the whole sky.</summary>
    internal static bool SunRanOn(Vector3 before, Vector3 now) =>
        before != now && before.Dot(now) > Mathf.Cos(Mathf.DegToRad(5f)) * before.Length() * now.Length();

    /// <summary>More than a stop in one frame, in a light that matters beside the other one (the sun's last glow at
    /// the horizon falls faster than that on a one-minute day, under a sky 20 times as bright).</summary>
    internal static bool LightJumped(float before, float now, float other) =>
        Mathf.Max(before, now) is var most && most > 0.01f && most > 0.1f * other && most > 2f * Mathf.Min(before, now);

    /// <summary>Fewer frames per traced pixel while the camera turns (<see cref="TurnInterlace"/>). The
    /// history is the resolved image, the same at any interlace, so switching needs no reset.</summary>
    private void UpdateInterlace(float delta)
    {
        Vector3 forward = -_camera!.GlobalBasis.Z.Normalized();
        float speed = delta > 0f && _lastForward != Vector3.Zero
            ? Mathf.RadToDeg(_lastForward.AngleTo(forward)) / delta : 0f;
        _lastForward = forward;
        int interlace = TurnInterlace.Effective(Get("interlace").AsInt32(), TurnInterlaceValue, _turn.Step(speed, delta));
        if (interlace != _appliedInterlace)
        {
            _effect!.Set("interlace", interlace);
            _appliedInterlace = interlace;
        }
    }

    /// <summary>The driver moves the base noise at wind_direction × wind_scale × 0.05 ×
    /// base_wind_speed × cloud_scale m/s: aim it along our wind (xz) at <see cref="DriftSpeed"/>.</summary>
    private void UpdateWind()
    {
        var (shapes, detail) = EvolutionSpeeds(DriftSpeed, MorphSpeed);
        _driver!.Set(EvolutionSpeedName, shapes);
        _driver.Set(DetailEvolutionSpeedName, detail);
        if (DriftSpeed < 0f)
            return;
        Vector2 wind = ShaderGlobals.Get("wind_direction").AsVector2();
        wind = wind.LengthSquared() > 1e-8f ? wind.Normalized() : Vector2.Right;
        float perScale = 0.05f * Setting(LayerPrefix + "base_wind_speed").AsSingle() * Setting("cloud_scale").AsSingle();
        _driver.Set("wind_direction", new Vector3(wind.X, 0f, wind.Y));
        _driver.Set("wind_scale", perScale > 0f ? DriftSpeed / perScale : 0f);
    }

    /// <summary>The addon's meadow_low_sun (Meadow patch, low-sun tint) from <see cref="CloudLight"/>.</summary>
    private void UpdateLowSun()
    {
        float[] v = System.Array.Empty<float>();
        if (_lowSunTint > 0f && SunColor && AtmosphereLuts.CloudAir is { } air && AtmosphereLuts.TransmittanceRd.IsValid)
        {
            float ceilingKm = Setting(LayerPrefix + "cloud_ceiling").AsSingle() * Setting("cloud_scale").AsSingle() / 1000f;
            var (toLight, light) = CloudLight.Choose(air.Air, AtmosphereLuts.CurrentSun, AtmosphereLuts.CurrentMoon, air.MoonOverSun, ceilingKm);
            light *= AtmosphereLuts.PreExposure * _lowSunTint * _whiteBalance;
            v = [toLight.X, toLight.Y, toLight.Z, light.X, light.Y, light.Z, _lowSunTint, toLight.Dot(air.SceneLight) < 0.9999f ? 1f : 0f];
        }
        if (System.MemoryExtensions.SequenceEqual<float>(v, _lastLowSun))
            return;
        _lastLowSun = v;
        _effect!.Set(MeadowTransmittance, AtmosphereLuts.TransmittanceRd);
        _effect.Set(MeadowLowSun, v);
        // As DropHistoryOnLightJump: with time stopped the history is soon held as it is.
        if (GameTime.Frozen)
            _effect.Call("reset_history");
    }
    private float[] _lastLowSun = System.Array.Empty<float>();
    private static readonly StringName MeadowLowSun = "meadow_low_sun", MeadowTransmittance = "meadow_transmittance";

    private void UpdateSkyLight(Color sunColor, float sunEnergy)
    {
        Color sunLinear = sunColor.SrgbToLinear();
        // The physical sky (step 6): the sun at the clouds' height, less reddened than at the camera.
        AtmosphereSkyLight? model = AtmosphereLuts.SkyLight;
        Vector3 tint = model != null ? AtmosphereLuts.CloudSunTint : Vector3.One;
        Color cloudSun = SunColor
            ? new Color(sunLinear.R * _whiteBalance.X * tint.X, sunLinear.G * _whiteBalance.Y * tint.Y, sunLinear.B * _whiteBalance.Z * tint.Z)
            : Setting(LightPrefix + LightColor).AsColor();
        if (cloudSun != _lastSunColor)
        {
            _lightSettings!.Set(LightColor, cloudSun);
            _lastSunColor = cloudSun;
        }

        Color ambient, ground;
        float energy;
        if (SkyAmbient && model is { } m)
        {
            var sky = (_camera!.GetWorld3D()?.Environment?.Sky?.SkyMaterial) as ShaderMaterial;
            Vector3 toLight = _sun!.GlobalBasis.Z.Normalized();
            Color albedo = sky?.GetShaderParameter(SkyGround).AsColor().SrgbToLinear() ?? DefaultGroundAlbedo;
            CloudSkyLight light = CloudSkyLight.FromModel(m, toLight, new Vector3(sunLinear.R, sunLinear.G, sunLinear.B) * sunEnergy, new Vector3(albedo.R, albedo.G, albedo.B));
            (ambient, ground, energy) = AddonAmbient(light, _solar, AmbientScale);
        }
        else if (SkyAmbient)
        {
            return; // the LUTs' first readback has not arrived yet: keep the light as it is
        }
        else
        {
            (ambient, ground, energy) = (Setting(AmbientColor).AsColor(), Setting(GroundColor).AsColor(), Setting(AmbientEnergy).AsSingle());
        }
        if (ambient != _lastAmbient || ground != _lastGround || energy != _lastEnergy)
        {
            _effect!.Set(AmbientColor, ambient);
            _effect.Set(GroundColor, ground);
            _effect.Set(AmbientEnergy, energy);
            (_lastAmbient, _lastGround, _lastEnergy) = (ambient, ground, energy);
        }
    }

    /// <summary>The addon's meadow_aerial (Meadow patch, haze): what the clouds' resolve needs to haze a cloud by the scene
    /// shaders' own lookup (<c>aerial_lookup.gdshaderinc</c>): the froxels' view-projection (column-major), params (farthest
    /// slice km, 1 / margin, -, on), the extinction at the camera; then toward the sun and the camera's radius (km), toward
    /// the moon and the extinction's scale height (km). Off without froxels.</summary>
    private static void SetAerial(GodotObject effect, Projection? viewProj)
    {
        if (viewProj is not { } m || AtmosphereLuts.HazeTextures.Count == 0 || AtmosphereLuts.CurrentFallback is not { } air)
        {
            effect.Set(MeadowAerialTextures, new Godot.Collections.Array<Rid>());
            effect.Set(MeadowAerial, System.Array.Empty<float>());
            return;
        }
        var v = new float[32];
        for (int c = 0; c < 4; c++)
            for (int r = 0; r < 4; r++)
                v[c * 4 + r] = m[c][r];
        (v[16], v[17], v[19]) = (AtmosphereLuts.AerialMaxKm, 1f / AtmosphereLuts.AerialMargin, 1f);
        (v[20], v[21], v[22]) = (air.Extinction.X, air.Extinction.Y, air.Extinction.Z);
        Vector3 sun = AtmosphereLuts.CurrentSun, moon = AtmosphereLuts.CurrentMoon;
        (v[24], v[25], v[26], v[27]) = (sun.X, sun.Y, sun.Z, air.RadiusKm);
        (v[28], v[29], v[30], v[31]) = (moon.X, moon.Y, moon.Z, air.ScaleHeightKm);
        effect.Set(MeadowAerialTextures, AtmosphereLuts.HazeTextures);
        effect.Set(MeadowAerial, v);
    }
    private static readonly StringName MeadowAerial = "meadow_aerial", MeadowAerialTextures = "meadow_aerial_textures";

    /// <summary>The addon's meadow_exposure (<see cref="SceneSettings.OwnRadianceExposure"/>).</summary>
    private static readonly StringName MeadowExposure = "meadow_exposure";
    private float _lastExposure = 1f;

    /// <summary>The meadow's albedo if the sky material can't be read: its ground_color's default.</summary>
    private static readonly Color DefaultGroundAlbedo = new Color(0.32f, 0.34f, 0.26f).SrgbToLinear();

    /// <summary>A setting as given (<see cref="Set"/>), else the addon's default; by key as above.</summary>
    private Variant Setting(string key) => _settings.TryGetValue(key, out Variant value) ? value : Default(key);

    /// <summary>The addon's ambient_color, ground_color and ambient_energy that light a cloud
    /// with our sky's light times <paramref name="scale"/>: its resolve writes scene radiance,
    /// so a cloud sample that sees the whole sky then scatters exactly the sky's light (at
    /// scale 1), as a white surface in the scene would.</summary>
    /// <param name="solar">The addon's solar spectrum, which its fallback sky light is a fraction of.</param>
    internal static (Color Ambient, Color Ground, float Energy) AddonAmbient(CloudSkyLight light, Vector3 solar, float scale)
    {
        Vector3 perUnit = scale * Vector3.One / (solar * FallbackSkyFraction);
        Vector3 sky = light.Above * perUnit;
        Vector3 ground = light.Ground * perUnit;
        float energy = Mathf.Max(sky.X, Mathf.Max(sky.Y, sky.Z));
        if (energy <= 0f)
            return (Colors.Black, Colors.Black, 0f);
        return (ToColor(sky / energy), ToColor(ground / energy), energy);
    }

    private static Color ToColor(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>Luminance of a linear colour over each of its channels (Rec. 709 weights).</summary>
    internal static Vector3 WhiteBalance(Vector3 spectrum)
    {
        float luminance = 0.2126f * spectrum.X + 0.7152f * spectrum.Y + 0.0722f * spectrum.Z;
        return new Vector3(luminance / spectrum.X, luminance / spectrum.Y, luminance / spectrum.Z);
    }

    public void Create(Node parent, Camera3D camera, DirectionalLight3D sun)
    {
        _effect = (CompositorEffect)GD.Load<GDScript>(EffectScript).New().AsGodotObject();
        _effect.Enabled = false;
        if (_prototype != null)
            _effect.Call("set_prototype", _prototype.Texture, _prototype.Voxel);
        _driver = (Node)GD.Load<GDScript>(DriverScript).New().AsGodotObject();
        _driver.Name = "Volumetric3";
        _sun = sun;
        _camera = camera;
        _solar = _effect.Call("_solar_irradiance").AsVector3();
        _whiteBalance = WhiteBalance(_solar);
        _driver.ProcessMode = Node.ProcessModeEnum.Disabled;
        _driver.Set("clouds_resource", _effect);
        // The floating origin moves the scene: the effect moves its history along (no camera cut).
        var effect = _effect;
        Action<Vector3> onShifted = shift => effect.Call("add_origin_shift", shift);
        WorldOrigin.Shifted += onShifted;
        // The clouds' resolve reads the physical sky's aerial-perspective froxels (Meadow patch), with this
        // frame's view-projection as soon as AtmosphereLuts has built it.
        Action<Projection?> onAerial = viewProj => SetAerial(effect, viewProj);
        AtmosphereLuts.AerialFramePublished += onAerial;
        // At exit something can still hold the effect after the RenderingDevice is gone (seen after
        // origin shifts), and its late cleanup then segfaulted. So it goes with the driver: off the
        // compositor and the event, and its GPU resources freed now (`release`, a Meadow patch).
        _driver.TreeExiting += () =>
        {
            WorldOrigin.Shifted -= onShifted;
            AtmosphereLuts.AerialFramePublished -= onAerial;
            if (GodotObject.IsInstanceValid(camera) && camera.Compositor != null)
            {
                var effects = camera.Compositor.CompositorEffects;
                effects.Remove(effect);
                camera.Compositor.CompositorEffects = effects;
            }
            effect.Enabled = false;
            CloudShadows.Release();
            effect.Call("release");
        };
        parent.AddChild(_driver);
        // The driver keeps lights by node path, so it needs the tree first.
        _lightSettings = (Resource)GD.Load<GDScript>(LightSettingsScript).New().AsGodotObject();
        _driver.Call("add_directional_light", sun, _lightSettings);
        foreach (var (key, value) in _settings)
            Apply(key, value);
        ApplyScreenSpaceShadows();
        _effect.Set(CurvatureName, _curvature);
        ApplyDroplet();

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
        {
            if (!_evolution && Array.IndexOf(EvolutionAmounts, key) >= 0)
                value = 0f;
            ((Resource)_effect!.Get("layers").AsGodotArray()[0]).Set(key[LayerPrefix.Length..], value);
        }
        else if (key.StartsWith(LightPrefix))
            _lightSettings!.Set(key[LightPrefix.Length..], value);
        else if (key.StartsWith(DriverPrefix))
            _driver!.Set(key[DriverPrefix.Length..], value);
        else
        {
            _effect!.Set(key, value);
            if (key == "interlace")
                _appliedInterlace = value.AsInt32();
        }
    }
}
