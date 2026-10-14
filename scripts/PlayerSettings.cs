using System;
using Godot;

namespace Meadow;

/// <summary>
/// The menu settings a player expects to keep between runs, stored in
/// <see cref="Path"/>. A null value was never saved (or could not be read) and
/// leaves the scene's own value alone. Presets are stored by name, so adding
/// or reordering presets doesn't change what a saved file means.
/// <see cref="SettingsMenu"/> captures, applies, loads and saves them.
/// </summary>
public sealed record PlayerSettings(
    string? Detail = null, string? Lighting = null, float? Wind = null, bool? MotionBlur = null, bool? Fullscreen = null,
    bool? Sound = null, float? Volume = null, float? Sensitivity = null, bool? HeadBob = null)
{
    public const string Path = "user://settings.cfg";

    /// <summary>Off for tests, which must neither depend on nor change a player's file.</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>Screenshot, bench, perf dump, wind recording or Movie Maker run: measurements
    /// must not depend on a player's files.</summary>
    public static bool AutomatedRun
    {
        get
        {
            string[] args = OS.GetCmdlineUserArgs();
            return Array.Exists(args, a => a.StartsWith("--screenshot=", StringComparison.Ordinal)
                || a.StartsWith("--wind-wav=", StringComparison.Ordinal) || a == "--perf-dump"
                || a.StartsWith("--bench=", StringComparison.Ordinal))
                || Array.Exists(OS.GetCmdlineArgs(), a => a == "--write-movie");
        }
    }

    /// <summary>Whether settings (and tuned values) are loaded at startup and saved.</summary>
    public static bool Persist => Enabled && !AutomatedRun;

    public void WriteTo(ConfigFile config)
    {
        Write(config, "world", "detail", Detail);
        Write(config, "world", "lighting", Lighting);
        Write(config, "world", "wind", Wind);
        Write(config, "world", "motion_blur", MotionBlur);
        Write(config, "world", "fullscreen", Fullscreen);
        Write(config, "sound", "enabled", Sound);
        Write(config, "sound", "volume", Volume);
        Write(config, "controls", "mouse_sensitivity", Sensitivity);
        Write(config, "controls", "head_bob", HeadBob);
    }

    public static PlayerSettings ReadFrom(ConfigFile config) => new(
        Detail: ReadString(config, "world", "detail"),
        Lighting: ReadString(config, "world", "lighting"),
        Wind: ReadFloat(config, "world", "wind"),
        MotionBlur: ReadBool(config, "world", "motion_blur"),
        Fullscreen: ReadBool(config, "world", "fullscreen"),
        Sound: ReadBool(config, "sound", "enabled"),
        Volume: ReadFloat(config, "sound", "volume"),
        Sensitivity: ReadFloat(config, "controls", "mouse_sensitivity"),
        HeadBob: ReadBool(config, "controls", "head_bob"));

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

    private static bool? ReadBool(ConfigFile config, string section, string key) =>
        Get(config, section, key) is { VariantType: Variant.Type.Bool } v ? v.AsBool() : null;
}
