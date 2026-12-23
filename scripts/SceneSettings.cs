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
            ApplySun();
        }
    }

    // Where the sun stands (SolarPosition): local solar time, month and
    // latitude; below the horizon it fades out. The air gives its colour and
    // energy, the lighting preset the air and fog. `-- --sun=18.5,6,52` sets all three.
    // The game, benches, screenshots and tests all start at golden hour
    // (ComparableRunHours); a time saved in the player's settings wins.
    /// <summary>Local solar time, 0 to 24.</summary>
    [Export(PropertyHint.Range, "0,24,0.05")] public float SunHours { get => (float)_sunHours; set { _sunHours = value; ApplySun(); } }
    /// <summary>Real minutes per 24 hours of <see cref="SunHours"/> (<see cref="DayClock"/>); 0 stops the day,
    /// the default, so screenshots and benches stay fixed; up to 1440 (real time).
    /// `-- --day-length=<min>` sets it; Ctrl+T stops it too (<see cref="DayStopped"/>).</summary>
    [Export(PropertyHint.Range, "0,1440,0.1")] public float DayLength
    {
        get => _dayLength;
        set
        {
            float minutes = Mathf.Clamp(value, 0f, DayClock.MaxDayMinutes);
            // Set going or stopped by its length: an older T must not keep a day still that was just given a length.
            if (minutes <= 0f || _dayLength <= 0f)
                DayStopped = false;
            _dayLength = minutes;
            ApplySkyProcess();
        }
    }
    private float _dayLength;
    /// <summary>The time of day stands still, and with it sun, moon and stars (Ctrl+T); wind, clouds, grass and weather
    /// changes go on. Only a day with a length can be stopped. Not saved. <see cref="GameTime.Frozen"/> freezes everything.</summary>
    public bool DayStopped { get; private set; }

    /// <summary>Ctrl+T: stops the day or lets it run on, and says so, also when there is nothing to stop.</summary>
    public string ToggleDayStopped()
    {
        if (_dayLength <= 0f)
            return "Sun, moon and stars already stand still: the day length is at stop  (Esc menu, World)";
        DayStopped = !DayStopped;
        string everything = GameTime.Frozen ? ", once everything is unfrozen  (Shift+T)" : "";
        return DayStopped ? "Sun, moon and stars stopped  (Ctrl+T: run on)" : $"Sun, moon and stars run on{everything}";
    }

    /// <summary>The day waits, whatever its length: the time of day is being dragged and must not run on under the hand.</summary>
    public bool DayHeld { get; set; }
    /// <summary>Days shorter than this (minutes) redraw the sky's radiance (ambient, reflections) in real time at 256 px:
    /// the authored automatic mode refilters it over 8 frames, a visible 8-frame staircase in a 2-minute dusk
    /// (~1 of 255 a step), below one code value from 10 minutes on. Costs 0.16 ms a frame instead of 0.055 while
    /// the sun moves (docs/perf/2026-12-22-sky-cubemap-moving-sun).</summary>
    public const float RealtimeSkyBelowMinutes = 10f;
    /// <summary>Whether a day of <paramref name="dayMinutes"/> needs the real-time sky radiance.</summary>
    public static bool RealtimeSkyFor(float dayMinutes) => dayMinutes > 0f && dayMinutes < RealtimeSkyBelowMinutes;
    private (Sky.ProcessModeEnum Mode, Sky.RadianceSizeEnum Size)? _authoredSky;
    private bool _skyFixed; // --sky-process / --sky-radiance given
    /// <summary>0 (January 1st) to 12 (December 24th).</summary>
    [Export(PropertyHint.Range, "0,12,0.05")] public float SunMonth { get => _sunMonth; set { _sunMonth = value; ApplySun(); } }
    /// <summary>Degrees, north positive.</summary>
    [Export(PropertyHint.Range, "-90,90,0.5")] public float SunLatitude { get => _sunLatitude; set { _sunLatitude = value; ApplySun(); } }

    /// <summary>The physical sky's weather (plan step 9): 0 the lighting preset's own air, then
    /// <see cref="WeatherPreset.All"/>. A change blends over <see cref="AtmosphereBlend.Seconds"/>;
    /// `-- --weather=hazy-summer` picks one at startup. The values below then start from it.</summary>
    [Export] public int Weather
    {
        get => _weather;
        set
        {
            _weather = Mathf.Clamp(value, 0, WeatherPreset.All.Length);
            Retarget(WeatherLook(_weather));
        }
    }
    private int _weather;

    // The physical sky's air knobs (F7, Sky > Weather): they edit the look the air is going to.
    /// <summary>1–10, the aerosol amount (<see cref="AtmosphereLook.Turbidity"/>).</summary>
    [Export(PropertyHint.Range, "1,10,0.1")] public float Turbidity { get => _air.Target.Turbidity; set => Retarget(_air.Target with { Turbidity = value }); }
    /// <summary>0–1, whiter, taller haze (<see cref="AtmosphereLook.Humidity"/>).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float Humidity { get => _air.Target.Humidity; set => Retarget(_air.Target with { Humidity = value }); }
    [Export(PropertyHint.Range, "0,2,0.01")] public float Ozone { get => _air.Target.Ozone; set => Retarget(_air.Target with { Ozone = value }); }
    /// <summary>The aerosol's albedo per channel (<see cref="AtmosphereLook.SmokeTint"/>).</summary>
    [Export] public Color SmokeTint { get => _air.Target.SmokeTint; set => Retarget(_air.Target with { SmokeTint = value }); }
    /// <summary>The artistic tint on the sky's in-scatter (<see cref="AtmosphereLook.Tint"/>).</summary>
    [Export] public Color AirTint { get => _air.Target.Tint; set => Retarget(_air.Target with { Tint = value }); }
    /// <summary>The valley mist's ceiling (m, world height).</summary>
    [Export(PropertyHint.Range, "-40,40,0.5")] public float MistHeight { get => _air.Target.MistHeight; set => Retarget(_air.Target with { MistHeight = value }); }
    /// <summary>The valley mist's extinction (km⁻¹), 0 none.</summary>
    [Export(PropertyHint.Range, "0,30,0.1")] public float MistDensity { get => _air.Target.MistDensity; set => Retarget(_air.Target with { MistDensity = value }); }

    /// <summary>The physical sky's air now (mid-blend while the weather changes).</summary>
    public AtmosphereLook Air => _air.Current;
    /// <summary>Whether a change of weather or lighting preset is still blending in (on real time: also while time stands still).</summary>
    public bool AirBlending => _air.Blending;
    /// <summary>The look the weather (or lighting preset) gives, before any F7 edit.</summary>
    public AtmosphereLook WeatherLook(int weather) => weather > 0 && weather <= WeatherPreset.All.Length
        ? WeatherPreset.All[weather - 1].Look
        : (_lightings.Count > 0 ? _lightings[Lighting].Air : AtmosphereLook.Default);
    private readonly AtmosphereBlend _air = new(AtmosphereLook.Default);
    /// <summary>Changes the air every frame (the bench step <c>weather</c>: a blend that never ends).</summary>
    public bool WeatherSweep
    {
        get => _sweepFrom != null;
        set
        {
            if (value == WeatherSweep)
                return;
            if (value)
                _sweepFrom = _air.Target;
            else
            {
                _air.SetTarget(_sweepFrom!, false);
                _sweepFrom = null;
                ApplySun();
            }
        }
    }
    private AtmosphereLook? _sweepFrom;
    /// <summary>Moves the sun every frame, also with time frozen (the bench step <c>sunsweep</c>).</summary>
    public bool SunSweep
    {
        get => _sunSweeping;
        set
        {
            if (value == _sunSweeping)
                return;
            _sunSweeping = value;
            if (value)
                (_sunSweepFrom, _sunSweepFrame) = (SunHours, 0);
            else
                SunHours = _sunSweepFrom;
        }
    }
    private bool _sunSweeping;
    private float _sunSweepFrom;
    private int _sunSweepFrame;
    private int _sweepFrame;
    private bool _started;

    /// <summary>The physical sky's exposure (plan step 10): the curve over the sun's elevation
    /// (<see cref="DayExposure"/>, the default), fixed 1, or Godot's auto exposure;
    /// `-- --exposure=curve|fixed|auto|<multiplier>`.</summary>
    [Export] public DayExposure.Mode Exposure { get => _exposure; set { _exposure = value; ApplySun(); } }
    private DayExposure.Mode _exposure = DayExposure.Mode.Curve;
    /// <summary>The physical sky's exposure multiplier in the Fixed mode (`-- --exposure=1.4`, to tune the curve).</summary>
    public float FixedExposure { get; set; } = 1f;
    /// <summary>How bright the night is shown, times the day curve's own (<see cref="DayExposure.PreExposure"/>):
    /// 0.25 by the user's choice, 1 is the curve as made for a readable night. `-- --night-brightness=1.4`, F7.</summary>
    [Export(PropertyHint.Range, "0.25,4,0.05")] public float NightBrightness { get => _nightBrightness; set { _nightBrightness = Mathf.Clamp(value, 0.25f, 4f); ApplySun(); } }
    private float _nightBrightness = 0.25f;
    /// <summary>How bright the sunset and the dusk are shown, times the day curve's own: in full with the sun on the horizon, none
    /// from 12° up and 10° down, where <see cref="NightBrightness"/> has taken over (<see cref="DayExposure.SunsetGain"/>).
    /// 0.6 by the user's choice. `-- --sunset-brightness=0.6..2`, F7.</summary>
    [Export(PropertyHint.Range, "0.6,2,0.05")] public float SunsetBrightness { get => _sunsetBrightness; set { _sunsetBrightness = Mathf.Clamp(value, DayExposure.MinSunsetBrightness, DayExposure.MaxSunsetBrightness); ApplySun(); } }
    private float _sunsetBrightness = 0.6f;
    /// <summary>The dark adaptation's gain now, a part of <see cref="AtmosphereLuts.PreExposure"/>.</summary>
    private float _darkGain = 1f;
    /// <summary>How much the night's exposure opens as the moonlight goes (<see cref="DayExposure.DarkAdaptation"/>): 0 not at all,
    /// 1 up to 26 times under the stars alone. `-- --dark-adaptation=0..1`, F7.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float DarkAdaptation { get => _darkAdaptation; set { _darkAdaptation = Mathf.Clamp(value, 0f, 1f); ApplySun(); } }
    private float _darkAdaptation = 1f;
    /// <summary>The starlight and airglow on the ground, times the physical <see cref="NightSky.StarlightLux"/> (0 none).
    /// The visible stars and sky keep theirs. `-- --starlight=0..4`, F7.</summary>
    [Export(PropertyHint.Range, "0,4,0.05")] public float Starlight { get => _starlight; set { _starlight = Mathf.Clamp(value, 0f, 4f); ApplySun(); } }
    private float _starlight = 1f;
    /// <summary>How much of the camera's exposure multiplier the clouds and the haze take: 1 all of it, as the sky and the lit
    /// ground do, 0 none (Godot leaves it out of what writes scene radiance itself, so at sunset they were 3.2 times too dark
    /// against the sky). `-- --cloud-haze-exposure=0..1`, F7.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float CloudHazeExposure { get => _cloudHazeExposure; set { _cloudHazeExposure = Mathf.Clamp(value, 0f, 1f); ApplySun(); } }
    private float _cloudHazeExposure = 1f;
    /// <summary>The gain the clouds' resolve and the haze apply themselves (<c>own_radiance_exposure</c>).</summary>
    public static float OwnRadianceExposure { get; private set; } = 1f;
    private static readonly StringName OwnRadianceExposureGlobal = "own_radiance_exposure";
    /// <summary>The camera's exposure multiplier in effect. The sky divides it out of the radiance map it gives Godot
    /// (<c>camera_exposure</c>, sky.gdshader), which would otherwise count it twice in the ambient light and reflections.</summary>
    public static float CameraExposure { get; private set; } = 1f;
    private static readonly StringName CameraExposureGlobal = "camera_exposure";
    /// <summary>The multiplier Godot renders with: the camera's own attributes (<see cref="ShaftDebug"/>'s) win over the world's.</summary>
    private float ActiveMultiplier() =>
        Mathf.Max((GetViewport().GetCamera3D()?.Attributes ?? WorldEnvironment.CameraAttributes)?.ExposureMultiplier ?? 1f, 1e-3f);
    /// <summary><paramref name="amount"/> of <paramref name="multiplier"/>, in stops: 1 at 0, all of it at 1.</summary>
    public static float OwnRadianceExposureOf(float multiplier, float amount) => amount <= 0f ? 1f : amount >= 1f ? multiplier : Mathf.Pow(multiplier, amount);
    /// <summary>The eye adapts to what the view shows, within <see cref="AdaptationRange"/> stops of the day's curve
    /// (<see cref="Meadow.EyeAdaptation"/>). On in the game, off in runs that must repeat (benches, screenshots,
    /// recordings, tests) unless `-- --eye-adaptation=on`. Only with the exposure <see cref="DayExposure.Mode.Curve"/>.</summary>
    public bool EyeAdaptation { get => _eyeAdaptation; set { _eyeAdaptation = value; ApplySun(); } }
    private bool _eyeAdaptation;
    /// <summary>How far the eye adapts, in stops either way.</summary>
    [Export(PropertyHint.Range, "0,2,0.05")] public float AdaptationRange { get => _adaptationRange; set { _adaptationRange = value; ApplySun(); } }
    private float _adaptationRange = Meadow.EyeAdaptation.DefaultRange;
    /// <summary>How fast it adapts; into the light it is faster than into the dark, as an eye.</summary>
    [Export(PropertyHint.Range, "0.05,4,0.05")] public float AdaptationSpeed { get => _adaptationSpeed; set { _adaptationSpeed = value; ApplySun(); } }
    private float _adaptationSpeed = Meadow.EyeAdaptation.DefaultSpeed;
    /// <summary>A shading view shows values as they are: no adaptation while the camera has an environment of its own.</summary>
    private bool _shadingView;
    private int _frames;
    private CameraAttributes? _authoredAttributes;
    private CameraAttributesPractical? _dayAttributes;

    /// <summary>Builds the physical sky's LUTs.</summary>
    public AtmosphereLuts? Luts { get; private set; }

    /// <summary>The moon's age in days (0 new, 14.77 full, 29.53 new again; `-- --moon=<days>`): its place and phase
    /// (<see cref="SkyEphemeris"/>). Full by default.</summary>
    [Export(PropertyHint.Range, "0,29.53,0.01")] public float MoonAge { get => _moonAge; set { _moonAge = value; ApplySun(); } }
    private float _moonAge = SkyEphemeris.FullMoonAge;

    private Color _dayFog;
    /// <summary>The haze colour <see cref="ApplyNightFog"/> set last.</summary>
    private Color? _nightFog;

    /// <summary>A double, so the small steps of a long day add up (<see cref="DayClock.Advance"/>).</summary>
    private double _sunHours = ComparableRunHours;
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
            ApplySun();
        }
    }

    private bool _valleyMist;
    private float _valleyMistDensity;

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
        if (_authoredSky is { } sky && WorldEnvironment.Environment?.Sky is { } skyRes)
            (skyRes.ProcessMode, skyRes.RadianceSize) = sky;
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
        _authoredAttributes = WorldEnvironment.CameraAttributes;
        _air.SetTarget(_lightings[0].Air, false);
        Luts = new AtmosphereLuts { Name = "AtmosphereLuts", Enabled = true };
        AddChild(Luts);

        if (CommandLine.Value("--sun")?.Split(',') is [string h, string m, string lat]
            && float.TryParse(h, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float hours)
            && float.TryParse(m, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float month)
            && float.TryParse(lat, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float latitude))
        {
            (_sunHours, _sunMonth, _sunLatitude) = (hours, month, latitude);
        }
        if (CommandLine.Value("--day-length") is string dayLength)
        {
            if (float.TryParse(dayLength, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float minutes))
                DayLength = minutes;
            else
                GD.PushWarning($"SceneSettings: --day-length={dayLength}: expected minutes per day, 0 (stopped) to 1440.");
        }
        if (float.TryParse(CommandLine.Value("--moon"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float age))
            _moonAge = age;
        if (float.TryParse(CommandLine.Value("--night-brightness"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float nightBrightness))
            NightBrightness = nightBrightness;
        if (float.TryParse(CommandLine.Value("--sunset-brightness"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sunsetBrightness))
            SunsetBrightness = sunsetBrightness;
        if (float.TryParse(CommandLine.Value("--dark-adaptation"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float darkAdaptation))
            DarkAdaptation = darkAdaptation;
        if (float.TryParse(CommandLine.Value("--starlight"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float starlight))
            Starlight = starlight;
        if (float.TryParse(CommandLine.Value("--cloud-haze-exposure"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float cloudHazeExposure))
            CloudHazeExposure = cloudHazeExposure;
        _eyeAdaptation = CommandLine.Value("--eye-adaptation") is string adaptation ? adaptation != "off" : PlayerSettings.Persist;
        if (CommandLine.Value("--exposure") is string exposure)
        {
            if (float.TryParse(exposure, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fixedExposure))
                (_exposure, FixedExposure) = (DayExposure.Mode.Fixed, fixedExposure);
            else if (Enum.TryParse(exposure, true, out DayExposure.Mode mode))
                _exposure = mode;
            else
                GD.PushWarning($"SceneSettings: --exposure={exposure}: expected curve, fixed, auto or a fixed multiplier.");
        }
        // `-- --sun-size=2.5`, `-- --moon-size=2.5`: the disks, times their real size (F7 has them too).
        foreach (var (flag, uniform) in new[] { ("--sun-size", "sun_disk_size"), ("--moon-size", "moon_disk_size") })
            if (float.TryParse(CommandLine.Value(flag), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float size))
                (WorldEnvironment.Environment?.Sky?.SkyMaterial as ShaderMaterial)?.SetShaderParameter(uniform, size);
        if (WorldEnvironment.Environment?.Sky is { } authoredSky)
            _authoredSky = (authoredSky.ProcessMode, authoredSky.RadianceSize);
        if (!ApplySkyCommandLine())
            ApplySkyProcess();
        ApplySun();

        // `-- --lighting=Morning` picks a preset at startup.
        if (CommandLine.Value("--lighting") is string lighting)
            ApplyByName(lighting, _lightings.ConvertAll(l => l.Name).ToArray(), ApplyLighting);
        // `-- --weather=smoky` a weather (at once, no blend).
        if (CommandLine.Value("--weather") is string weather)
            ApplyByName(weather, WeatherPreset.Names, w => Weather = w);
        _started = true;
        Antialiasing.ApplyCommandLine(GetViewport());
    }

    /// <summary>`-- --sky-process=automatic|quality|incremental|realtime` and `-- --sky-radiance=<px>`
    /// (32 … 2048) set how the sky's radiance cubemap (ambient and reflections) is redrawn, to measure
    /// them with a moving sun (docs/perf/2026-12-22-sky-cubemap-moving-sun).</summary>
    /// <returns>Whether either flag was given (they then win over <see cref="ApplySkyProcess"/>).</returns>
    private bool ApplySkyCommandLine()
    {
        if (WorldEnvironment.Environment?.Sky is not { } sky)
            return false;
        bool given = CommandLine.Value("--sky-process") != null || CommandLine.Value("--sky-radiance") != null;
        _skyFixed = given;
        if (CommandLine.Value("--sky-process") is string process)
        {
            if (Enum.TryParse(process, true, out Sky.ProcessModeEnum mode))
                sky.ProcessMode = mode;
            else
                GD.PushWarning($"SceneSettings: --sky-process={process}: expected automatic, quality, incremental or realtime.");
        }
        if (CommandLine.Value("--sky-radiance") is string radiance)
        {
            string[] sizes = { "32", "64", "128", "256", "512", "1024", "2048" };
            int index = Array.IndexOf(sizes, radiance);
            if (index >= 0)
                sky.RadianceSize = (Sky.RadianceSizeEnum)index;
            else
                GD.PushWarning($"SceneSettings: --sky-radiance={radiance}: expected one of {string.Join(", ", sizes)}.");
        }
        return given;
    }

    /// <summary>The sky's radiance follows a fast day in real time (<see cref="RealtimeSkyFor"/>), else as authored.</summary>
    private void ApplySkyProcess()
    {
        if (_skyFixed || _authoredSky is not { } authored || WorldEnvironment?.Environment?.Sky is not { } sky)
            return;
        var (mode, size) = RealtimeSkyFor(_dayLength) ? (Sky.ProcessModeEnum.Realtime, Sky.RadianceSizeEnum.Size256) : authored;
        if (sky.ProcessMode != mode)
            sky.ProcessMode = mode;
        if (sky.RadianceSize != size)
            sky.RadianceSize = size;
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

        if (WorldEnvironment.Environment is { } env)
        {
            foreach (string property in LightingPreset.EnvironmentProperties)
                env.Set(property, preset.EnvironmentValue(property));
        }
        _valleyMistDensity = preset.FogHeightDensity;
        ApplyValleyMist();
        if (_weather == 0)
            Retarget(preset.Air);
        ApplySun(); // the sun's colour, and the night over the preset's haze
    }

    /// <summary>Sends the physical sky's air to <paramref name="look"/>: blended at run time, at once while
    /// the scene starts (command line, screenshots).</summary>
    private void Retarget(AtmosphereLook look)
    {
        _air.SetTarget(look, _started);
        ApplySun();
    }

    public override void _Process(double delta)
    {
        bool shadingView = GetViewport().GetCamera3D()?.Environment != null;
        _frames++;
        if (shadingView != _shadingView || _frames == Meadow.EyeAdaptation.WarmUpFrames || ActiveMultiplier() != CameraExposure)
        {
            _shadingView = shadingView;
            ApplySun();
        }
        // The day runs on the scaled step: DayStopped (Ctrl+T) stops it alone, GameTime.Frozen with everything else. ApplySun below or here, once.
        bool sunMoved = false;
        if (_dayLength > 0f && !DayStopped && !DayHeld)
        {
            double hours = DayClock.Advance(_sunHours, delta, _dayLength);
            sunMoved = (float)hours != SunHours;
            _sunHours = hours;
        }
        if (SunSweep)
        {
            // The sun swings ±0.5 h around where it stood over 4 s of frames, frozen time or not
            // (the bench step `sunsweep`: the sky's radiance redrawn every frame as the day runs).
            _sunSweepFrame++;
            _sunHours = _sunSweepFrom + 0.5f * Mathf.Sin(_sunSweepFrame * Mathf.Tau / 240f);
            sunMoved = true;
        }
        if (WeatherSweep)
        {
            // A blend that never ends: the turbidity swings 2 → 6 → 2 over 4 s of frames (deterministic).
            _sweepFrame++;
            float swing = 0.5f - 0.5f * Mathf.Cos(_sweepFrame * Mathf.Tau / 240f);
            _air.SetTarget(_sweepFrom! with { Turbidity = 2f + 4f * swing }, false);
            ApplySun();
        }
        else if (_air.Advance((float)GameTime.Unscaled(delta)) || sunMoved)
            ApplySun();
    }

    /// <summary>The sun's direction (<see cref="SolarPosition"/>), colour and energy (from the
    /// atmosphere, <see cref="PhysicalSun"/>), and the night (<see cref="NightSky"/>). Once the sun
    /// is down the light is the full moon's, opposite it: it rises as the sun sets.</summary>
    private void ApplySun()
    {
        // Not while the scene loads: golden hour is captured from the sun first.
        if (_lightings.Count == 0)
            return;
        Vector3 sun = SolarPosition.Direction(SunHours, _sunMonth, _sunLatitude);
        Vector3 moonDir = SkyEphemeris.MoonDirection(SunHours, _sunMonth, _sunLatitude, _moonAge);
        float moonOverSun = SkyEphemeris.MoonOverSun(SkyEphemeris.PhaseAngleDeg(_moonAge));
        float elevation = DayExposure.Elevation(sun);
        _darkGain = DarkGain(elevation, moonDir, moonOverSun, _air.Current, _darkAdaptation);
        float pre = DayExposure.PreExposure(elevation, _nightBrightness, _sunsetBrightness) * _darkGain;
        AtmosphereLuts.PreExposure = pre;
        var (direction, color, lightEnergy) = SunOrMoonLight(sun, moonDir, moonOverSun, _air.Current);
        float energy = lightEnergy * pre;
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
        if (Luts != null)
        {
            Luts.MoonDirection = moonDir;
            Luts.MoonOverSun = SkyEphemeris.MoonTint * moonOverSun;
            Luts.LightDirection = direction;
            Color linear = color.SrgbToLinear();
            Luts.LightRadiance = new Vector3(linear.R, linear.G, linear.B) * energy;
            Luts.Starlight = _starlight;
        }
        ApplyAtmosphere(sun);
        float night = NightSky.AmountAt(sun.Y);
        NightSky.Set(night, sun, moonDir, SkyEphemeris.EquatorialToScene(SunHours, _sunMonth, _sunLatitude),
            SkyEphemeris.PhaseAngleDeg(_moonAge));
        ApplyNightFog(night);
    }

    /// <summary>The one directional light: the sun or the moon, whichever shines brighter. They cross where both
    /// are faint (the sun's disk just set, its light ~1e-4 of sunset's), so the switch of direction and colour
    /// doesn't show in the light itself (tested); what follows the light's direction must not hold a glow that
    /// stays with the sun (docs/perf/2026-12-22-sky-cubemap-moving-sun).</summary>
    public static (Vector3 Direction, Color Color, float Energy) SunOrMoonLight(Vector3 sun, Vector3 moonDir, float moonOverSun, AtmosphereLook look)
    {
        var (sunColor, sunEnergy) = PhysicalSun(sun, look);
        var (moonColor, moonEnergy) = PhysicalMoon(moonDir, moonOverSun, look);
        bool moon = moonEnergy > sunEnergy;
        return moon ? (moonDir, moonColor, moonEnergy) : (sun, sunColor, sunEnergy);
    }

    /// <summary>The exposure and the LUTs' air and sun.</summary>
    private void ApplyAtmosphere(Vector3 sun)
    {
        if (Luts == null)
            return;
        ApplyExposure(sun);
        CameraExposure = ActiveMultiplier();
        // Only on a change: the sky shader reads it, so setting it redraws the sky's radiance map.
        if (ShaderGlobals.Get(CameraExposureGlobal).AsSingle() != CameraExposure)
            ShaderGlobals.Publish(CameraExposureGlobal, CameraExposure);
        OwnRadianceExposure = OwnRadianceExposureOf(CameraExposure, _cloudHazeExposure);
        ShaderGlobals.Publish(OwnRadianceExposureGlobal, OwnRadianceExposure);
        AtmosphereLook look = _air.Current;
        Luts.Air = AtmosphereParams.FromLook(look);
        Luts.Tint = look.Tint;
        Luts.Mist = MistFor(look, _valleyMist, _valleyMistDensity);
        Luts.SunDirection = sun;
    }

    /// <summary>The physical sky's valley mist: the look's (weather), or while the look has none and the old
    /// valley-mist toggle is on, the toggle's thickening per metre as km⁻¹ (as step 7 read the height fog).</summary>
    public static Vector2 MistFor(AtmosphereLook look, bool valleyMist, float valleyMistDensity)
    {
        Vector2 mist = look.Mist;
        if (mist.Y <= 0f && valleyMist)
            mist.Y = Mathf.Max(valleyMistDensity, 0f) * 1000f;
        return mist;
    }

    /// <summary>The physical sky's exposure (<see cref="Exposure"/>); fixed at 1, the scene's own camera attributes.</summary>
    private void ApplyExposure(Vector3 sun)
    {
        if (_exposure == DayExposure.Mode.Fixed && FixedExposure == 1f)
        {
            if (WorldEnvironment.CameraAttributes != _authoredAttributes)
                WorldEnvironment.CameraAttributes = _authoredAttributes;
            return;
        }
        _dayAttributes ??= new CameraAttributesPractical();
        bool auto = _exposure == DayExposure.Mode.Auto;
        bool adapt = _eyeAdaptation && _exposure == DayExposure.Mode.Curve && !_shadingView
            && _frames >= Meadow.EyeAdaptation.WarmUpFrames;
        if (adapt)
        {
            float elevation = DayExposure.Elevation(sun);
            Meadow.EyeAdaptation.Apply(_dayAttributes, Meadow.EyeAdaptation.Key(elevation, _nightBrightness, _darkGain, _cloudHazeExposure, _sunsetBrightness), _adaptationRange, _adaptationSpeed);
        }
        _dayAttributes.AutoExposureEnabled = auto || adapt;
        if (auto)
        {
            // Fast, so a screenshot a few seconds in shows where it settles.
            _dayAttributes.AutoExposureSpeed = 4f;
            _dayAttributes.ExposureMultiplier = 1f;
        }
        else
            _dayAttributes.ExposureMultiplier = _exposure == DayExposure.Mode.Fixed ? FixedExposure : DayExposure.Camera(DayExposure.Elevation(sun));
        if (WorldEnvironment.CameraAttributes != _dayAttributes)
            WorldEnvironment.CameraAttributes = _dayAttributes;
    }

    /// <summary>The sun's light colour (sRGB, as Godot reads light colours) and energy from the
    /// atmosphere's transmittance (<see cref="Atmosphere.SunLight"/>): white and 1.9 at 60°, redder and
    /// dimmer lower, fading out as the disk sets.</summary>
    public static (Color Color, float Energy) PhysicalSun(Vector3 sun, AtmosphereLook look)
    {
        (Vector3 c, float energy) = Atmosphere.SunLight(AtmosphereParams.FromLook(look), sun, Atmosphere.SunHeightKm);
        return (new Color(c.X, c.Y, c.Z).LinearToSrgb(), energy);
    }

    /// <summary>The moonlight as a Godot light (sRGB colour, energy before <see cref="AtmosphereLuts.PreExposure"/>):
    /// the sun's light through the atmosphere along the moon's direction (<see cref="Atmosphere.SunLight"/>), times
    /// the moon's irradiance over the sun's (<see cref="SkyEphemeris.MoonOverSun"/>), tinted by the regolith.</summary>
    public static (Color Color, float Energy) PhysicalMoon(Vector3 moon, float moonOverSun, AtmosphereLook look)
    {
        (Vector3 c, float energy) = Atmosphere.SunLight(AtmosphereParams.FromLook(look), moon, Atmosphere.SunHeightKm);
        c *= SkyEphemeris.MoonTint;
        return (new Color(c.X, c.Y, c.Z).LinearToSrgb(), energy * moonOverSun);
    }

    /// <summary>The moonlight on flat open ground (lux): the moon's, from the light the scene has
    /// (<see cref="PhysicalMoon"/>), and its sky's, which is there before it rises.</summary>
    public static float MoonGroundLux(Vector3 moon, float moonOverSun, AtmosphereLook look)
    {
        var (color, energy) = PhysicalMoon(moon, moonOverSun, look);
        Color c = color.SrgbToLinear();
        float direct = Atmosphere.Luminance(new Vector3(c.R, c.G, c.B)) * energy * Mathf.Max(moon.Y, 0f)
            * Purkinje.SunIlluminanceLux / Atmosphere.ReferenceSunEnergy;
        return direct + moonOverSun * DayExposure.Interpolate(DayExposure.SkyLuxTable, DayExposure.Elevation(moon), true);
    }

    /// <summary><see cref="DayExposure.DarkAdaptation"/> for a sun's height and a moon, in the same air as the full moon it
    /// is measured against (so haze alone doesn't open it).</summary>
    public static float DarkGain(float sunElevationDeg, Vector3 moon, float moonOverSun, AtmosphereLook look, float strength) =>
        strength <= 0f || sunElevationDeg >= 0f ? 1f : DayExposure.DarkAdaptation(MoonGroundLux(moon, moonOverSun, look),
            MoonGroundLux(DayExposure.TableMoon(sunElevationDeg), SkyEphemeris.MoonOverSun(0f), look), sunElevationDeg, strength);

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
            env?.FogLightColor ?? Colors.White,
            env?.FogDensity ?? 0f,
            env?.FogHeight ?? 0f,
            env?.FogHeightDensity ?? 0f);
    }
}
