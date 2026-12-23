using System;
using System.Globalization;
using Godot;

namespace Meadow;

/// <summary>
/// The one place that reads the command line. User flags go after `--`
/// (`godot --path . -- --bench=5`); keep this list and the README's debug args in step.
///
/// <list type="bullet">
/// <item>`--pos=X,Z`, `--yaw=DEG`, `--pitch=DEG`: start pose in world metres and degrees; `--height=M` starts flying M m above the ground (<see cref="PlayerController"/>).</item>
/// <item>`--lighting=NAME`: start with a preset; `golden-hour` finds "Golden hour" (<see cref="SceneSettings"/>).</item>
/// <item>`--exposure=curve|fixed|auto|X`: the day's exposure curve (default), 1, Godot's auto exposure or a fixed multiplier;
/// `--night-brightness=0.25..4` scales the curve's night, `--sunset-brightness=0.6..2` its sunset (<see cref="SceneSettings"/>);
/// `--night-blue=0..1` is the strength of the night's blue (<see cref="PurkinjeShift"/>).</item>
/// <item>`--sun-size=X`, `--moon-size=X`: the disks, times their real size (<see cref="SceneSettings"/>).</item>
/// <item>`--dark-adaptation=0..1`, `--starlight=0..4`: how far a moonless night's exposure opens, and the stars' light on the
/// ground (<see cref="SceneSettings"/>).</item>
/// <item>`--cloud-haze-exposure=0..1`: how much of the camera's exposure the clouds and the haze take (<see cref="SceneSettings"/>).</item>
/// <item>`--eye-adaptation=on|off`: on in the game, off by default in automated runs and tests (<see cref="EyeAdaptation"/>).</item>
/// <item>`--clouds=on|none`: show the clouds in a bench (also `volumetric3`), or hide them in any run (<see cref="Clouds"/>).</item>
/// <item>`--cloud-coverage=0..1`, `--cloud-seed=0..9999`: the clouds' coverage and pattern, as the settings menu sets them (<see cref="Clouds"/>).</item>
/// <item>`--msaa=4x`, `--screen-aa=smaa`, `--render-scale=1.5`: start with this antialiasing (<see cref="Antialiasing"/>).</item>
/// <item>`--vrs=off|2x1|1x2|2x2|turning`: variable-rate shading mode (<see cref="ShadingRate"/>).</item>
/// <item>`--windowed`: stay in a 1600x900 window instead of going fullscreen; the engine's
/// own `--windowed` does not reach the game (<see cref="AppCommands"/>).</item>
/// <item>`--background`: minimised, never focused, muted, the mouse never captured: for launches
/// that should stay out of the user's way (<see cref="BackgroundRun"/>).</item>
/// <item>`--menu`: start with the pause menu open (<see cref="SettingsMenu"/>).</item>
/// <item>`--no-focus-pause`: the pause menu does not open when the window loses focus
/// (as in automated runs, <see cref="SettingsMenu"/>).</item>
/// <item>`--banner=TEXT`: bold TEXT at the top, why the window is open; `--banner-seconds=N`
/// adds a countdown to when it closes (<see cref="Banner"/>).</item>
/// <item>`--tune`: start with the tuning panel open; `--tune=wind` on that tab (<see cref="GameTuningPanel"/>).</item>
/// <item>`--no-occlusion`: start with occlusion culling off, O (<see cref="GrassGpuField.Occlusion"/>);
/// `--hzb-probe` only counts what it would cull;
/// `--hzb-view[=LEVEL]` shows its depth pyramid, Shift+H (<see cref="HzbOverlay"/>).</item>
/// <item>`--cull-radii`: start with each blade drawn as a line as tall as its culling radius, Ctrl+H (<see cref="GrassField.CullRadii"/>).</item>
/// <item>`--preset=NAME`: start with a tuning preset, e.g. `large-rocks` (the presets of `scenes/main_tuning.json`).</item>
/// <item>`--distances`: start with the grass distance markers shown (<see cref="GrassDistanceMarkers"/>).</item>
/// <item>`--wind-view`: start in the wind view, key 2 (<see cref="AppCommands"/>).</item>
/// <item>`--trample-view`: start in the trample view, key 0 (<see cref="AppCommands"/>).</item>
/// <item>`--shading-view=albedo|normal|plant-normal|roughness|specular|ao|diffuse-light|specular-light|transmission|emission|cloud-light|…`:
/// start in a shading debug view, key P (<see cref="ShadingView"/>).</item>
/// <item>`--canopy-sim=off|on`: the wind simulation near the player, key 3 (<see cref="CanopySim"/>).</item>
/// <item>`--no-boulders`: leaves the boulders out (<see cref="Boulders"/>).</item>
/// <item>`--torch`: start with the torch lit, T (<see cref="Torch"/>).</item>
/// <item>`--perf`: start with the perf panel open; `--perf-dump` also runs the per-feature
/// GPU breakdown, prints it and quits (<see cref="PerfPanel"/>).</item>
/// <item>`--bench=SECONDS`: the grass bench, prints and quits (<see cref="GrassBench"/>).</item>
/// <item>`--screenshot=PATH`: captures a frame after 4 s and quits (<see cref="AppCommands"/>).</item>
/// <item>`--wind-wav=PATH`: records the wind sound and its levels, then quits (<see cref="WindAudio"/>).</item>
/// <item>`--only=STEP,STEP`: smoke test steps to run (tests/SmokeTest.cs).</item>
/// </list>
///
/// Engine flags read here (before `--`): `--fixed-fps N` (<see cref="FixedFps"/>) and
/// `--write-movie PATH` (an <see cref="AutomatedRun"/>).
/// </summary>
public static class CommandLine
{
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
