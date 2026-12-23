using Godot;

namespace Meadow;

/// <summary>
/// The menu settings a player expects to keep between runs, stored in
/// <see cref="Path"/>. A null value was never saved (or could not be read) and
/// leaves the scene's own value alone. Presets and modes are stored by name,
/// so adding or reordering them doesn't change what a saved file means. The
/// specular antialiasing (roughness limiter) is kept with the tuned values.
/// <see cref="SettingsMenu"/> captures, applies, loads and saves them.
/// </summary>
public sealed record PlayerSettings(
    float? Wind = null, bool? MotionBlur = null, bool? SunShafts = null, bool? CloudShadows = null, bool? EyeAdaptation = null, bool? Fullscreen = null,
    string? Msaa = null, string? ScreenAA = null, float? RenderScale = null, bool? Sound = null, float? Volume = null, float? Sensitivity = null, bool? HeadBob = null,
    float? TimeOfDay = null, float? DayLength = null, float? CloudCoverage = null, int? CloudSeed = null)
{
    public const string Path = "user://settings.cfg";

    /// <summary>Whether the player's files (these settings and the tuned values) are loaded at startup and saved: the one
    /// rule for both, see <see cref="PersistIn"/>.</summary>
    public static bool Persist => PersistIn((Engine.GetMainLoop() as SceneTree)?.CurrentScene?.SceneFilePath,
        CommandLine.AutomatedRun, CommandLine.Has("--background"));

    /// <summary>Only in the normal game: started as the project's main scene, not inside another scene (the tests, a probe),
    /// and neither a <see cref="CommandLine.AutomatedRun"/> nor a <see cref="BackgroundRun"/>.</summary>
    internal static bool PersistIn(string? runningScene, bool automated, bool background) =>
        !automated && !background && !string.IsNullOrEmpty(runningScene)
        && runningScene == ProjectSettings.GetSetting("application/run/main_scene").AsString();

    public void WriteTo(ConfigFile config)
    {
        Write(config, "world", "wind", Wind);
        Write(config, "world", "time_of_day", TimeOfDay);
        Write(config, "world", "day_length", DayLength);
        Write(config, "world", "cloud_coverage", CloudCoverage);
        Write(config, "world", "cloud_seed", CloudSeed);
        Write(config, "world", "motion_blur", MotionBlur);
        Write(config, "graphics", "sun_shafts", SunShafts);
        Write(config, "graphics", "cloud_shadows", CloudShadows);
        Write(config, "graphics", "eye_adaptation", EyeAdaptation);
        Write(config, "world", "fullscreen", Fullscreen);
        Write(config, "graphics", "msaa", Msaa);
        Write(config, "graphics", "screen_aa", ScreenAA);
        Write(config, "graphics", "render_scale", RenderScale);
        Write(config, "sound", "enabled", Sound);
        Write(config, "sound", "volume", Volume);
        Write(config, "controls", "mouse_sensitivity", Sensitivity);
        Write(config, "controls", "head_bob", HeadBob);
    }

    public static PlayerSettings ReadFrom(ConfigFile config) => new(
        Wind: ReadFloat(config, "world", "wind"),
        MotionBlur: ReadBool(config, "world", "motion_blur"),
        SunShafts: ReadBool(config, "graphics", "sun_shafts"),
        CloudShadows: ReadBool(config, "graphics", "cloud_shadows"),
        EyeAdaptation: ReadBool(config, "graphics", "eye_adaptation"),
        Fullscreen: ReadBool(config, "world", "fullscreen"),
        Msaa: ReadString(config, "graphics", "msaa"),
        ScreenAA: ReadString(config, "graphics", "screen_aa"),
        RenderScale: ReadFloat(config, "graphics", "render_scale"),
        Sound: ReadBool(config, "sound", "enabled"),
        Volume: ReadFloat(config, "sound", "volume"),
        Sensitivity: ReadFloat(config, "controls", "mouse_sensitivity"),
        HeadBob: ReadBool(config, "controls", "head_bob"),
        TimeOfDay: ReadFloat(config, "world", "time_of_day"),
        DayLength: ReadFloat(config, "world", "day_length"),
        CloudCoverage: ReadFloat(config, "world", "cloud_coverage"),
        CloudSeed: ReadInt(config, "world", "cloud_seed"));

    /// <summary>The saved settings, or all unset when there is no readable file.</summary>
    public static PlayerSettings Load()
    {
        var config = new ConfigFile();
        return config.Load(Path) == Error.Ok ? ReadFrom(config) : new PlayerSettings();
    }

    public void Save()
    {
        var config = new ConfigFile();
        WriteTo(config);
        Error error = config.Save(Path);
        if (error != Error.Ok)
            GD.PushWarning($"PlayerSettings: could not save {Path}: {error}");
    }

    private static void Write(ConfigFile config, string section, string key, string? value)
    {
        if (value != null)
            config.SetValue(section, key, value);
    }

    private static void Write(ConfigFile config, string section, string key, float? value)
    {
        if (value is float v)
            config.SetValue(section, key, v);
    }

    private static void Write(ConfigFile config, string section, string key, int? value)
    {
        if (value is int v)
            config.SetValue(section, key, v);
    }

    private static void Write(ConfigFile config, string section, string key, bool? value)
    {
        if (value is bool v)
            config.SetValue(section, key, v);
    }

    // GetValue logs an error for a missing key unless given a non-null default.
    private static Variant Get(ConfigFile config, string section, string key) =>
        config.HasSectionKey(section, key) ? config.GetValue(section, key) : default;

    private static string? ReadString(ConfigFile config, string section, string key) =>
        Get(config, section, key) is { VariantType: Variant.Type.String } v ? v.AsString() : null;

    // Whole numbers are written without a fraction ("wind=2"), so accept ints too.
    private static float? ReadFloat(ConfigFile config, string section, string key) =>
        Get(config, section, key) switch
        {
            { VariantType: Variant.Type.Float } v => (float)v.AsDouble(),
            { VariantType: Variant.Type.Int } v => v.AsInt64(),
            _ => null,
        };

    private static int? ReadInt(ConfigFile config, string section, string key) =>
        Get(config, section, key) is { VariantType: Variant.Type.Int } v && v.AsInt64() is >= int.MinValue and <= int.MaxValue
            ? (int)v.AsInt64() : null;

    private static bool? ReadBool(ConfigFile config, string section, string key) =>
        Get(config, section, key) is { VariantType: Variant.Type.Bool } v ? v.AsBool() : null;
}
