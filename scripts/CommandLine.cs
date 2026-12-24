using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Meadow;

/// <summary>
/// The one place that reads the command line. User flags go after `--`
/// (`godot --path . -- --bench=5`); <see cref="Flags"/> lists them all.
///
/// Engine flags read here (before `--`): `--fixed-fps N` (<see cref="FixedFps"/>) and
/// `--write-movie PATH` (an <see cref="AutomatedRun"/>).
/// </summary>
public static class CommandLine
{
    /// <summary>A user flag: <paramref name="Value"/> is what goes after `=`: empty for a bare flag, in [brackets]
    /// where the bare flag works too.</summary>
    public sealed record Flag(string Name, string Value, string Help)
    {
        public bool TakesValue => Value.Length > 0;
        public bool NeedsValue => TakesValue && Value[0] != '[';
    }

    /// <summary>Every user flag. One missing here is reported as unknown (<see cref="WarnAboutUnknown"/>), and a unit test
    /// finds flags the code reads that are not listed, and listed ones nothing reads.</summary>
    public static readonly Flag[] Flags =
    {
        // start
        new("--pos", "X,Z", "start here (world metres)"),
        new("--yaw", "DEG", "start looking this way"),
        new("--pitch", "DEG", "start looking up (+) or down (-)"),
        new("--height", "M", "start flying this high above the ground (PlayerController)"),
        new("--fov", "DEG", "the camera's vertical field of view, for framing a picture"),
        new("--turn", "DEG", "turn left at this many degrees a second, to see flicker and smearing in motion"),
        new("--preset", "NAME", "start with a tuning preset, e.g. large-rocks (the presets of scenes/main_tuning.json)"),

        // time, light and sky (SceneSettings)
        new("--sun", "HOURS,MONTH,LATITUDE", "where the sun stands: solar time 0 to 24, month 0 to 12, degrees north"),
        new("--day-length", "MIN", "minutes per day, 0 (stopped, the default) to 1440"),
        new("--moon", "DAYS", "the moon's age: 0 new, 14.77 full (the default)"),
        new("--lighting", "NAME", "a lighting preset; golden-hour finds \"Golden hour\""),
        new("--weather", "NAME", "a weather: clear, hazy-summer, humid-morning, smoky"),
        new("--exposure", "curve,fixed,auto or X", "the day's exposure curve (default), 1, Godot's auto exposure or a fixed multiplier"),
        new("--night-brightness", "0.25..4", "times the curve's night"),
        new("--sunset-brightness", "0.6..2", "times the curve's sunset"),
        new("--night-blue", "0..1", "strength of the night's blue (PurkinjeShift)"),
        new("--dark-adaptation", "0..1", "how far a moonless night's exposure opens"),
        new("--starlight", "0..4", "the stars' light on the ground"),
        new("--cloud-haze-exposure", "0..1", "how much of the camera's exposure the clouds and the haze take"),
        new("--eye-adaptation", "on,off", "on in the game, off by default in automated runs and tests (EyeAdaptation)"),
        new("--sun-size", "X", "the sun's disk, times its real size"),
        new("--moon-size", "X", "the moon's disk, times its real size"),
        new("--sky-process", "MODE", "how the sky's ambient is redrawn: automatic, quality, incremental, realtime"),
        new("--sky-radiance", "PX", "the size of the sky's ambient map, 32 to 2048"),
        new("--sun-shafts", "on,off", "the screen-space sun shafts"),
        new("--aerial", "on,off", "off: no aerial perspective, to compare"),
        new("--ap-shadows", "on,off", "off: no cloud shadows in the aerial perspective, to compare"),

        // clouds (Clouds)
        new("--clouds", "on,none", "show the clouds in a bench, or hide them in any run (also volumetric3, off)"),
        new("--cloud-coverage", "0..1", "the clouds' coverage, as the settings menu sets it"),
        new("--cloud-bounced-light", "0..4", "sunlight scattered from lit parts of the clouds onto shaded ones, 0 (the default) off"),
        new("--cloud-prototype", "PATH", "one cumulus from a volume of tools/build_cumulus.py in place of the clouds, a slow look test (CloudPrototype)"),
        new("--cloud-seed", "0..9999", "the clouds' pattern"),
        new("--cloud-time", "S", "start this many seconds of drift later"),
        new("--cloud-time-aligned", "", "with --cloud-time: move the field back by the drift, so only the change of shape shows"),
        new("--volumetric3", "KEY=VALUE,...", "any cloud setting (VolumetricClouds3.Set)"),

        // picture
        new("--msaa", "off,2x,4x,8x", "start with this antialiasing (Antialiasing)"),
        new("--screen-aa", "off,fxaa,smaa", "start with this screen-space antialiasing"),
        new("--render-scale", "X", "start with this render scale, e.g. 1.5"),
        new("--vrs", "off,2x1,1x2,2x2,turning", "variable-rate shading (ShadingRate)"),
        new("--motion-blur", "on,off", "off: start without it"),
        new("--blur-probe", "YAW,PITCH[,FORWARD]", "blur as if the camera moved this much a frame (degrees, metres)"),
        new("--torch", "", "start with the torch lit (Torch)"),

        // grass
        new("--segment-tiers", "N@M,...,N", "the blades' segments and up to which distance, e.g. 10@6,4@25,2 (GrassField)"),
        new("--tier-height", "M", "the blade height the tiers are made for"),
        new("--grass-distance", "M", "the blades' draw distance"),
        new("--fade-dither", "", "fade near blades by a pixel dither instead of MSAA coverage, key 7"),
        new("--canopy-sim", "on,off", "the wind simulation near the player, key 3 (CanopySim)"),
        new("--no-occlusion", "", "start with occlusion culling off, O (GrassGpuField)"),
        new("--hzb-probe", "", "occlusion culling only counts what it would cull"),
        new("--occlusion-probe", "[cull]", "count, or cull, the blades behind the terrain"),
        new("--no-boulders", "", "leave the boulders out (Boulders)"),

        // views for debugging
        new("--shading-view", "NAME", "start in a shading view, key P: albedo, normal, roughness, ... (ShadingView)"),
        new("--debug-view", "NAME", "the same as --shading-view"),
        new("--wind-view", "[pattern]", "start in the wind view, key 2"),
        new("--trample-view", "", "start in the trample view, key 0"),
        new("--hzb-view", "[LEVEL]", "show the depth pyramid, Shift+H (HzbOverlay)"),
        new("--cull-radii", "", "draw each blade as a line as tall as its culling radius, Ctrl+H"),
        new("--distances", "", "show the grass distance markers, key 6 (GrassDistanceMarkers)"),
        new("--fade-ball", "", "show the fade ball, key 5 (FadeBall)"),
        new("--shadow-test", "stripes,hole,full", "a test map in place of the clouds' shadow in the air (ShaftDebug)"),
        new("--shaft-slice", "N", "the froxel slice the shaft views show"),
        new("--shaft-gain", "X", "the shaft views' brightness"),

        // window and panels
        new("--windowed", "", "stay in a 1600x900 window; the engine's own --windowed does not reach the game (AppCommands)"),
        new("--background", "", "minimised, never focused, muted, the mouse never captured, the player's files left alone (BackgroundRun)"),
        new("--banner", "TEXT", "bold text at the top: why the window is open (Banner)"),
        new("--banner-seconds", "N", "with --banner: a countdown to when it closes"),
        new("--menu", "[TAB]", "start with the pause menu open (SettingsMenu)"),
        new("--no-focus-pause", "", "the pause menu does not open when the window loses focus (as in automated runs)"),
        new("--tune", "[TAB]", "start with the tuning panel open (GameTuningPanel)"),
        new("--perf", "", "start with the perf panel open (PerfPanel)"),

        // runs that measure or capture, then quit
        new("--perf-dump", "", "print the perf panel and the GPU time of each feature"),
        new("--bench", "SECONDS", "the grass bench, seconds per step (GrassBench)"),
        new("--bench-quick", "", "with --bench: only with and without the grass"),
        new("--bench-breakdown", "", "with --bench: more steps, to find what to optimise"),
        new("--bench-steps", "A,B", "with --bench: only these steps (GrassBench.StepNames)"),
        new("--screenshot", "PATH", "capture a frame after 4 s (AppCommands)"),
        new("--wind-wav", "PATH", "record the wind sound and its levels (WindAudio)"),

        // tests
        new("--only", "A,B", "smoke test steps (tests/SmokeTest.cs), or unit tests whose name contains this"),
    };

    /// <summary>Warns once about every user argument that is no flag of <see cref="Flags"/>, or lacks its value or has one too
    /// many: a mistyped flag would otherwise show the default without anyone noticing.</summary>
    public static void WarnAboutUnknown()
    {
        foreach (string problem in Problems(OS.GetCmdlineUserArgs()))
            Warn(problem);
    }

    /// <summary>What is wrong with these user arguments, one line each.</summary>
    internal static IEnumerable<string> Problems(string[] args)
    {
        foreach (string arg in args)
        {
            int equals = arg.IndexOf('=');
            string name = equals < 0 ? arg : arg[..equals];
            Flag? flag = Array.Find(Flags, f => f.Name == name);
            if (flag == null)
                yield return $"unknown argument '{arg}' is ignored (the flags are listed in scripts/CommandLine.cs)";
            else if (equals >= 0 && !flag.TakesValue)
                yield return $"'{arg}' is ignored: {name} takes no value";
            else if (equals < 0 && flag.NeedsValue)
                yield return $"'{arg}' is ignored: write {name}={flag.Value}";
        }
    }

    private static readonly HashSet<string> Warned = new();

    private static void Warn(string problem)
    {
        lock (Warned)
            if (!Warned.Add(problem))
                return;
        GD.PushWarning("Command line: " + problem);
    }

    /// <summary>The number after `flag=`, or null when the flag is missing or (with a warning) no number.</summary>
    public static float? Float(string flag) => Numbers(flag, 1, 1) is [double value] ? (float)value : null;

    /// <summary>The comma-separated numbers after `flag=`, <paramref name="min"/> to <paramref name="max"/> of them, or null when
    /// the flag is missing or (with a warning) reads otherwise.</summary>
    public static double[]? Numbers(string flag, int min, int max)
    {
        if (Value(flag) is not string text)
            return null;
        if (ParseNumbers(text, min, max) is { } numbers)
            return numbers;
        Warn($"'{flag}={text}' is ignored: write {flag}={Array.Find(Flags, f => f.Name == flag)?.Value}");
        return null;
    }

    internal static double[]? ParseNumbers(string text, int min, int max)
    {
        string[] parts = text.Split(',');
        if (parts.Length < min || parts.Length > max)
            return null;
        var numbers = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]) || !double.IsFinite(numbers[i]))
                return null;
        return numbers;
    }

    /// <summary>Whether the bare user flag (e.g. `--menu`) was passed.</summary>
    public static bool Has(string flag) => Has(OS.GetCmdlineUserArgs(), flag);

    /// <summary>The text after `flag=` (e.g. `--bench` gives "5" for `--bench=5`), the
    /// last one if repeated, or null when the flag is missing.</summary>
    public static string? Value(string flag) => Value(OS.GetCmdlineUserArgs(), flag);

    /// <summary>
    /// Screenshot, bench, perf dump, wind recording or Movie Maker run: its output
    /// must be reproducible, so it neither reads nor writes a player's files and
    /// takes no player input (a stray mouse move would change the view mid-measurement).
    /// </summary>
    public static bool AutomatedRun => IsAutomated(OS.GetCmdlineUserArgs(), OS.GetCmdlineArgs())
        // Godot 4.8 leaves --write-movie out of the command line it gives: movie runs read the
        // player's tuning (interlace 1 etc.) until 2026-12-21.
        || Engine.GetWriteMoviePath().Length > 0;

    /// <summary>The engine's `--fixed-fps N`, or 60 when it is not set.</summary>
    public static double FixedFps => FixedFpsOf(OS.GetCmdlineArgs());

    internal static bool Has(string[] args, string flag) => Array.IndexOf(args, flag) >= 0;

    internal static string? Value(string[] args, string flag)
    {
        string prefix = flag + "=";
        string? arg = Array.FindLast(args, a => a.StartsWith(prefix, StringComparison.Ordinal));
        return arg?[prefix.Length..];
    }

    internal static bool IsAutomated(string[] userArgs, string[] engineArgs) =>
        Value(userArgs, "--screenshot") != null || Value(userArgs, "--bench") != null
        || Value(userArgs, "--wind-wav") != null || Has(userArgs, "--perf-dump")
        || Has(engineArgs, "--write-movie");

    internal static double FixedFpsOf(string[] engineArgs)
    {
        int i = Array.IndexOf(engineArgs, "--fixed-fps");
        return i >= 0 && i + 1 < engineArgs.Length
            && double.TryParse(engineArgs[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double fps) && fps > 0
            ? fps
            : 60.0;
    }
}
