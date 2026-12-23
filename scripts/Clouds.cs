using Godot;

namespace Meadow;

/// <summary>
/// Owns the sky's clouds, SunshineClouds3 (<see cref="VolumetricClouds3"/>). They are always
/// shown in the game; hidden, they draw and cost nothing. The grass bench starts under a
/// clear sky (steadier grass numbers): `-- --clouds=on` (or `volumetric3`) shows them there,
/// `-- --clouds=none` (or `off`) hides them in any run, for a clear-sky reference;
/// `-- --volumetric3=…` sets SunshineClouds3's settings (<see cref="VolumetricClouds3"/>).
/// </summary>
public partial class Clouds : Node
{
    /// <summary>Its compositor gets the volumetric clouds' effect.</summary>
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>The light the volumetric clouds are lit by.</summary>
    [Export] public DirectionalLight3D Sun { get; set; } = null!;
    /// <summary>Owns the sun's total energy when it is split. Optional.</summary>
    [Export] public CanopyShadow? CanopyShadow { get; set; }
    /// <summary>Its strength carries the clouds; without one they are in still air.</summary>
    [Export] public WindController? Wind { get; set; }

    // Shown everywhere but the grass bench, which runs under a clear sky (steadier grass
    // numbers; `--clouds=on` measures the clouds against it).
    private bool _shown = CommandLine.Value("--bench") == null;
    private readonly VolumetricClouds3 _volumetric3 = new();

    /// <summary>SunshineClouds3's settings (F7 "clouds3:" rows), also before the clouds exist.</summary>
    public VolumetricClouds3 Volumetric3 => _volumetric3;

    /// <summary>Whether the sky shows the clouds (the perf panel's clouds toggle, `--clouds=`).</summary>
    public bool Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            if (IsNodeReady())
                Apply();
        }
    }

    public override void _EnterTree() => CloudShadows.Init();

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (CommandLine.Value("--clouds") is string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "on" or "volumetric3": _shown = true; break;
                case "off" or "none": _shown = false; break;
                default: GD.PushWarning($"Clouds: '--clouds={name}' is none of on, volumetric3, off, none."); break;
            }
        }
        if (CommandLine.Value("--volumetric3") is string settings3)
            _volumetric3.SetFromCommandLine(settings3);
        // After --volumetric3=, so these win: the same values the settings menu sets.
        if (CommandLine.Value("--cloud-coverage") is string coverage)
        {
            if (float.TryParse(coverage, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float c))
                _volumetric3.Set(VolumetricClouds3.CoverageKey, VolumetricClouds3.ClampCoverage(c));
            else
                GD.PushWarning($"Clouds: '--cloud-coverage={coverage}' is no number (0 to 1).");
        }
        if (CommandLine.Value("--cloud-seed") is string seed)
        {
            if (int.TryParse(seed, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n))
                _volumetric3.Seed = n;
            else
                GD.PushWarning($"Clouds: '--cloud-seed={seed}' is no whole number (0 to {VolumetricClouds3.MaxSeed}).");
        }
        if (CommandLine.Value("--cloud-time") is string time)
        {
            if (float.TryParse(time, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float t))
                _advance = t;
            else
                GD.PushWarning($"Clouds: '--cloud-time={time}' is no number (seconds).");
        }
        Apply();
    }

    /// <summary>`--cloud-time=<s>`: the clouds start this many seconds of drift later (deterministic
    /// stills of a later sky); applied on the first frame they are shown. `--cloud-time-aligned` moves
    /// the field back by the drift (docs/perf/2026-12-22-clouds3-evolution).</summary>
    private float _advance;

    public override void _Process(double delta)
    {
        _volumetric3.WindStrength = Wind?.Strength ?? 0f;
        if (_shown && _advance != 0f && _volumetric3.Created)
        {
            _volumetric3.Advance(_advance, CommandLine.Has("--cloud-time-aligned"));
            _advance = 0f;
        }
        if (_shown)
            _volumetric3.Update(SunEnergyMultiplier(), CanopyShadow?.SunColor ?? Sun.LightColor, CanopyShadow?.TotalEnergy ?? Sun.LightEnergy, (float)delta);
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
        if (_shown && !_volumetric3.Created)
            _volumetric3.Create(this, Camera, Sun);
        _volumetric3.Show(_shown);
    }
}
