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

        Sun.GlobalTransform = new Transform3D(Basis.LookingAt(-preset.SunDirection, Vector3.Up), Sun.GlobalPosition);
        if (CanopyShadow != null)
        {
            CanopyShadow.SunColor = preset.SunColor;
            CanopyShadow.TotalEnergy = preset.SunEnergy;
        }
        else
        {
            Sun.LightColor = preset.SunColor;
            Sun.LightEnergy = preset.SunEnergy;
        }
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
            Sun.GlobalBasis.Z.Normalized(),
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
