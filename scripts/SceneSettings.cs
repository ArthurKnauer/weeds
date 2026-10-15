using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Applies <see cref="DetailPreset"/>s and <see cref="LightingPreset"/>s to the
/// scene. The authored scene is captured at startup: it is the "Balanced"
/// detail level and the "Golden hour" lighting, so those values live only in
/// main.tscn and project.godot.
///
/// Shader globals and the roughness limiter are engine-wide and outlive the
/// scene, so they are reset to the project's values when the scene enters and
/// leaves the tree: a reload (or the next test) never starts from, or
/// captures, a previous run's tuning. (<see cref="FloatingOrigin"/> resets the
/// world origin the same way; <see cref="MouseCapture"/> drops overlays that
/// left the tree by itself.)
/// </summary>
public partial class SceneSettings : Node
{
    [Export] public GrassField? Grass { get; set; }
    [Export] public GrassField? Flowers { get; set; }
    [Export] public DirectionalLight3D? Sun { get; set; }
    /// <summary>Owns the sun's colour and energy (it splits the sun in two); without it they are set on the sun.</summary>
    [Export] public CanopyShadow? CanopyShadow { get; set; }
    [Export] public WorldEnvironment? WorldEnvironment { get; set; }
    [Export] public GpuParticles3D? Motes { get; set; }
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
    private float _shadowDistance;
    private bool _glow;
    private Viewport.Msaa _msaa;
    private int _motes;

    public IReadOnlyList<LightingPreset> Lightings => _lightings;
    public int Detail { get; private set; } = DetailPreset.Default;
    public int Lighting { get; private set; }

    public override void _EnterTree() => ResetEngineState();

    public override void _ExitTree()
    {
        ResetEngineState();
        // The Environment is a resource the next instance of the scene shares:
        // leave it as authored, so that one captures golden hour again.
        if (_lightings.Count > 0 && WorldEnvironment?.Environment is { } env)
        {
            LightingPreset authored = _lightings[0];
            foreach (string property in LightingPreset.EnvironmentProperties)
                env.Set(property, authored.EnvironmentValue(property));
            env.FogHeightDensity = authored.FogHeightDensity;
        }
    }

    private static void ResetEngineState()
    {
        ShaderGlobals.ResetAll();
        RoughnessLimiter.Reset();
    }

    public override void _Ready()
    {
        _shadowDistance = Sun?.DirectionalShadowMaxDistance ?? 0f;
        _glow = WorldEnvironment?.Environment?.GlowEnabled ?? false;
        _msaa = GetViewport().Msaa3D;
        _motes = Motes?.Amount ?? 0;
        _lightings.Add(CaptureLighting("Golden hour"));
        _valleyMistDensity = _lightings[0].FogHeightDensity;
        ApplyValleyMist();
        _lightings.Add(LightingPreset.Morning);

        // `-- --detail=Ultra --lighting=Morning` pick presets at startup.
        if (CommandLine.Value("--detail") is string detail)
            ApplyByName(detail, Array.ConvertAll(DetailPreset.All, p => p.Name), ApplyDetail);
        if (CommandLine.Value("--lighting") is string lighting)
            ApplyByName(lighting, _lightings.ConvertAll(l => l.Name).ToArray(), ApplyLighting);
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

    /// <summary>The fields a detail preset scales: the grass and the flowers.</summary>
    private IEnumerable<GrassField> Fields()
    {
        if (Grass != null)
            yield return Grass;
        if (Flowers != null)
            yield return Flowers;
    }

    public void ApplyDetail(int index)
    {
        Detail = Mathf.Clamp(index, 0, DetailPreset.All.Length - 1);
        DetailPreset preset = DetailPreset.All[Detail];

        foreach (GrassField field in Fields())
            field.SetDetail(preset.GrassDensity, preset.GrassDistance, preset.GrassShadows);
        if (Sun != null)
            Sun.DirectionalShadowMaxDistance = _shadowDistance * preset.ShadowDistance;
        if (WorldEnvironment?.Environment is { } env)
            env.GlowEnabled = preset.Glow ?? _glow;
        GetViewport().Msaa3D = preset.Msaa ?? _msaa;
        if (Motes != null)
            Motes.Amount = Mathf.Max(1, Mathf.RoundToInt(_motes * preset.Motes));
    }

    public void ApplyLighting(int index)
    {
        Lighting = Mathf.Clamp(index, 0, _lightings.Count - 1);
        LightingPreset preset = _lightings[Lighting];

        if (Sun != null)
        {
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
        }
        ShaderGlobals.Set(SkyGlobals[0], preset.SkyZenith);
        ShaderGlobals.Set(SkyGlobals[1], preset.SkyHorizon);
        ShaderGlobals.Set(SkyGlobals[2], preset.SkySunset);
        if (WorldEnvironment?.Environment is { } env)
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
        if (_lightings.Count > 0 && WorldEnvironment?.Environment is { } env)
            env.FogHeightDensity = _valleyMist ? _valleyMistDensity : 0f;
    }

    private LightingPreset CaptureLighting(string name)
    {
        Godot.Environment? env = WorldEnvironment?.Environment;
        return new LightingPreset(
            name,
            Sun?.GlobalBasis.Z.Normalized() ?? Vector3.Up,
            Sun?.LightColor ?? Colors.White,
            CanopyShadow?.TotalEnergy ?? Sun?.LightEnergy ?? 1f,
            ShaderGlobals.Get(SkyGlobals[0]).AsVector3(),
            ShaderGlobals.Get(SkyGlobals[1]).AsVector3(),
            ShaderGlobals.Get(SkyGlobals[2]).AsVector3(),
            env?.FogLightColor ?? Colors.White,
            env?.FogDensity ?? 0f,
            env?.FogHeight ?? 0f,
            env?.FogHeightDensity ?? 0f);
    }
}
