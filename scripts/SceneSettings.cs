using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Applies <see cref="LightingPreset"/>s to the scene, and the
/// <see cref="Antialiasing"/> flags of the command line. The authored scene is
/// captured at startup: it is the "Golden hour" lighting, so those values live
/// only in main.tscn and project.godot.
///
/// Shader globals, the roughness limiter and the root viewport's antialiasing
/// are engine-wide and outlive the scene, so they are reset to the project's
/// values when the scene enters and leaves the tree: a reload (or the next
/// test) never starts from, or captures, a previous run's tuning. (<see cref="FloatingOrigin"/> resets the
/// world origin the same way; <see cref="MouseCapture"/> drops overlays that
/// left the tree by itself.)
/// </summary>
public partial class SceneSettings : Node
{
    public enum SkyModelKind { HandTuned, Hillaire }

    [Export] public DirectionalLight3D Sun { get; set; } = null!;
    /// <summary>Owns the sun's colour and energy (it splits the sun in two). Optional: a scene
    /// without the canopy shadow works too, then the presets set them on the sun.</summary>
    [Export] public CanopyShadow? CanopyShadow { get; set; }
    [Export] public WorldEnvironment WorldEnvironment { get; set; } = null!;
    /// <summary>Height fog in the valleys (the lighting preset's <see cref="LightingPreset.FogHeightDensity"/>);
    /// off, the fog is distance haze only. Costs about 0.007 ms.</summary>
    [Export] public bool ValleyMist
    {
        get => _valleyMist;
        set
        {
            _valleyMist = value;
            ApplyValleyMist();
        }
    }

    // Where the sun stands (SolarPosition): local solar time, month and
    // latitude; below the horizon it fades out. The lighting preset gives its
    // colour, energy, sky and fog. `-- --sun=18.5,6,52` sets all three.
    // The game, benches, screenshots and tests all start at golden hour
    // (ComparableRunHours); a time saved in the player's settings wins.
    /// <summary>Local solar time, 0 to 24.</summary>
    [Export(PropertyHint.Range, "0,24,0.05")] public float SunHours { get => _sunHours; set { _sunHours = value; ApplySun(); } }
    /// <summary>0 (January 1st) to 12 (December 24th).</summary>
    [Export(PropertyHint.Range, "0,12,0.05")] public float SunMonth { get => _sunMonth; set { _sunMonth = value; ApplySun(); } }
    /// <summary>Degrees, north positive.</summary>
    [Export(PropertyHint.Range, "-90,90,0.5")] public float SunLatitude { get => _sunLatitude; set { _sunLatitude = value; ApplySun(); } }

    /// <summary>Which sky lights the scene: the hand-tuned one (presets' colours) or the physical
    /// Hillaire model (docs/hillaire-sky-plan.md). The sun's colour and energy and the sky follow it
    /// (the global shader parameter <c>sky_model</c>, 0 or 1; its project.godot value is the
    /// default); `-- --sky=old|hillaire` picks it at startup, the F7 panel's Sky tab at run time.</summary>
    [Export] public SkyModelKind SkyModel { get => _skyModel; set { _skyModel = value; ApplySun(); } }
    private SkyModelKind _skyModel = SkyModelKind.HandTuned;
    private const string SkyModelGlobal = "sky_model";

    /// <summary>Builds the physical sky's LUTs while <see cref="SkyModel"/> is Hillaire.</summary>
    public AtmosphereLuts? Luts { get; private set; }

    /// <summary>The full moon's light, which takes over from the sun once it has set.</summary>
    [Export] public Color MoonColor { get; set; } = new(0.62f, 0.72f, 1f);
    [Export] public float MoonEnergy { get; set; } = 0.3f;

    /// <summary>How far (unit direction's y) below the horizon the sun is when the light turns to the moon.</summary>
    private const float MoonSwitchHeight = 0.01f;

    private Color _dayFog;
    /// <summary>The haze colour <see cref="ApplyNightFog"/> set last.</summary>
    private Color? _nightFog;

    private float _sunHours = ComparableRunHours;
    private const float ComparableRunHours = 18.5f;
    private float _sunMonth = 6f;
    private float _sunLatitude = 52f;

    /// <summary>How fast the valley mist thickens per metre while it is on: the lighting
    /// preset's value until set, and again after the next preset change.</summary>
    public float ValleyMistDensity
    {
        get => _valleyMistDensity;
        set
        {
            _valleyMistDensity = value;
            ApplyValleyMist();
        }
    }

    private bool _valleyMist;
    private float _valleyMistDensity;

    private static readonly string[] SkyGlobals = { "sky_zenith_color", "sky_horizon_color", "sky_sunset_color" };

    private readonly List<LightingPreset> _lightings = new();

    public IReadOnlyList<LightingPreset> Lightings => _lightings;
    public int Lighting { get; private set; }

    public override void _EnterTree() => ResetEngineState();

    public override void _ExitTree()
    {
        ResetEngineState();
        // The Environment is a resource the next instance of the scene shares:
        // leave it as authored, so that one captures golden hour again.
        if (_lightings.Count > 0 && WorldEnvironment.Environment is { } env)
        {
            LightingPreset authored = _lightings[0];
            foreach (string property in LightingPreset.EnvironmentProperties)
                env.Set(property, authored.EnvironmentValue(property));
            env.FogHeightDensity = authored.FogHeightDensity;
        }
    }

    private void ResetEngineState()
    {
        NightSky.Reset();
        ShaderGlobals.ResetAll();
        RoughnessLimiter.Reset();
        Antialiasing.Reset(GetViewport());
    }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _lightings.Add(CaptureLighting("Golden hour"));
        _valleyMistDensity = _lightings[0].FogHeightDensity;
        ApplyValleyMist();
        _lightings.Add(LightingPreset.Morning);
        _skyModel = ShaderGlobals.ProjectValue(SkyModelGlobal).AsInt32() == 1 ? SkyModelKind.Hillaire : SkyModelKind.HandTuned;
        Luts = new AtmosphereLuts { Name = "AtmosphereLuts" };
        AddChild(Luts);

        if (CommandLine.Value("--sun")?.Split(',') is [string h, string m, string lat]
            && float.TryParse(h, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float hours)
            && float.TryParse(m, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float month)
            && float.TryParse(lat, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float latitude))
        {
            (_sunHours, _sunMonth, _sunLatitude) = (hours, month, latitude);
        }
        if (CommandLine.Value("--sky") is string sky)
        {
            if (sky == "old")
                _skyModel = SkyModelKind.HandTuned;
            else if (sky == "hillaire")
                _skyModel = SkyModelKind.Hillaire;
            else
                GD.PushWarning($"SceneSettings: --sky={sky}: expected old or hillaire.");
        }
        ApplySun();

        // `-- --lighting=Morning` picks a preset at startup.
        if (CommandLine.Value("--lighting") is string lighting)
            ApplyByName(lighting, _lightings.ConvertAll(l => l.Name).ToArray(), ApplyLighting);
        Antialiasing.ApplyCommandLine(GetViewport());
    }

    private static void ApplyByName(string name, string[] names, Action<int> apply)
    {
        // Spaces are awkward on a command line: "golden-hour" finds "Golden hour".
        int index = Array.FindIndex(names, n => n.Replace(' ', '-').Equals(name, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
            apply(index);
        else
            GD.PushWarning($"SceneSettings: no preset named '{name}' (have: {string.Join(", ", names)}).");
    }

    public void ApplyLighting(int index)
    {
        Lighting = Mathf.Clamp(index, 0, _lightings.Count - 1);
        LightingPreset preset = _lightings[Lighting];

        ShaderGlobals.Set(SkyGlobals[0], preset.SkyZenith);
        ShaderGlobals.Set(SkyGlobals[1], preset.SkyHorizon);
        ShaderGlobals.Set(SkyGlobals[2], preset.SkySunset);
        if (WorldEnvironment.Environment is { } env)
        {
            foreach (string property in LightingPreset.EnvironmentProperties)
                env.Set(property, preset.EnvironmentValue(property));
        }
        _valleyMistDensity = preset.FogHeightDensity;
        ApplyValleyMist();
        ApplySun(); // the sun's colour, and the night over the preset's haze
    }

    /// <summary>The sun's direction (<see cref="SolarPosition"/>), colour and energy (the
    /// preset's, faded out as it sets), and the night (<see cref="NightSky"/>). Once the sun
    /// is down the light is the full moon's, opposite it: it rises as the sun sets.</summary>
    private void ApplySun()
    {
        // Not while the scene loads: golden hour is captured from the sun first.
        if (_lightings.Count == 0)
            return;
        LightingPreset preset = _lightings[Lighting];
        Vector3 sun = SolarPosition.Direction(_sunHours, _sunMonth, _sunLatitude);
        // The light turns to the moon where neither shines (the sun just under the
        // horizon, the moon just over it), so it never jumps.
        bool moon = sun.Y < -MoonSwitchHeight;
        Vector3 direction = moon ? -sun : sun;
        float energy;
        Color color;
        if (moon)
            (color, energy) = (MoonColor, MoonEnergy * Mathf.SmoothStep(MoonSwitchHeight, MoonSwitchHeight + 0.06f, -sun.Y));
        else if (_skyModel == SkyModelKind.Hillaire)
            (color, energy) = PhysicalSun(sun, preset.Air);
        else
            (color, energy) = (preset.SunColor, preset.SunEnergy * Mathf.SmoothStep(-MoonSwitchHeight, 0.05f, sun.Y));
        // Straight up or down LookingAt has no defined roll: tilt it a hair.
        if (Mathf.Abs(direction.Y) > 0.9999f)
            direction = new Vector3(1e-3f, Mathf.Sign(direction.Y), 0f).Normalized();
        Sun.GlobalTransform = new Transform3D(Basis.LookingAt(-direction, Vector3.Up), Sun.GlobalPosition);
        if (CanopyShadow != null)
        {
            CanopyShadow.SunColor = color;
            CanopyShadow.TotalEnergy = energy;
        }
        else
        {
            Sun.LightColor = color;
            Sun.LightEnergy = energy;
        }
        ApplySkyModel(sun, preset);
        float night = NightSky.AmountAt(sun.Y);
        NightSky.Set(night, sun);
        ApplyNightFog(night);
    }

    /// <summary>The sky shaders' <c>sky_model</c> and the LUTs: in the old mode they dispatch nothing.</summary>
    private void ApplySkyModel(Vector3 sun, LightingPreset preset)
    {
        bool hillaire = _skyModel == SkyModelKind.Hillaire;
        if (ShaderGlobals.Get(SkyModelGlobal).AsInt32() != (int)_skyModel)
            ShaderGlobals.Set(SkyModelGlobal, (int)_skyModel);
        if (Luts == null)
            return;
        Luts.Enabled = hillaire;
        Luts.Air = AtmosphereParams.FromLook(preset.Air);
        Luts.Tint = preset.Air.Tint;
        Luts.SunDirection = sun;
    }

    /// <summary>The sun's light colour (sRGB, as Godot reads light colours) and energy from the
    /// atmosphere's transmittance (<see cref="Atmosphere.SunLight"/>): white and 1.9 at 60°, redder and
    /// dimmer lower, fading out as the disk sets.</summary>
    public static (Color Color, float Energy) PhysicalSun(Vector3 sun, AtmosphereLook look)
    {
        (Vector3 c, float energy) = Atmosphere.SunLight(AtmosphereParams.FromLook(look), sun, Atmosphere.SunHeightKm);
        return (new Color(c.X, c.Y, c.Z).LinearToSrgb(), energy);
    }

    /// <summary>Darkens the haze towards <see cref="NightSky.Fog"/> by the night. Its day
    /// colour is whatever was set last (a preset, or the tuning panel): taken over
    /// whenever the haze isn't the colour this last gave it.</summary>
    private void ApplyNightFog(float night)
    {
        if (WorldEnvironment.Environment is not { } env)
            return;
        if (_nightFog is not Color given || env.FogLightColor != given)
            _dayFog = env.FogLightColor;
        Color fog = _dayFog.Lerp(NightSky.Fog, night);
        env.FogLightColor = fog;
        _nightFog = fog;
    }

    private void ApplyValleyMist()
    {
        // Not while the scene loads: golden hour is captured from the Environment first.
        if (_lightings.Count > 0 && WorldEnvironment.Environment is { } env)
            env.FogHeightDensity = _valleyMist ? _valleyMistDensity : 0f;
    }

    private LightingPreset CaptureLighting(string name)
    {
        Godot.Environment? env = WorldEnvironment.Environment;
        return new LightingPreset(
            name,
            Sun.LightColor,
            CanopyShadow?.TotalEnergy ?? Sun.LightEnergy,
            ShaderGlobals.Get(SkyGlobals[0]).AsVector3(),
            ShaderGlobals.Get(SkyGlobals[1]).AsVector3(),
            ShaderGlobals.Get(SkyGlobals[2]).AsVector3(),
            env?.FogLightColor ?? Colors.White,
            env?.FogDensity ?? 0f,
            env?.FogHeight ?? 0f,
            env?.FogHeightDensity ?? 0f);
    }
}
