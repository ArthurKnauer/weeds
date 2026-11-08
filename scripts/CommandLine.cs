using System;
using System.Globalization;
using Godot;

namespace Meadow;

/// <summary>
/// The one place that reads the command line. User flags go after `--`
/// (`godot --path . -- --bench=5`); keep this list and the README's debug args in step.
///
/// <list type="bullet">
/// <item>`--team=skeleton|zombie`: choose the human team; otherwise random on each launch (<see cref="Mobs"/>).</item>
/// <item>`--test-map`: only the player (a skeleton) and the ball in the field, no other players (<see cref="Mobs.Solo"/>).</item>
/// <item>`--spectator`: keep the legacy Death/free camera; grass benches do so automatically (<see cref="PlayerController"/>).</item>
/// <item>`--pos=X,Z`, `--yaw=DEG`, `--pitch=DEG`: start pose in world metres and degrees (<see cref="PlayerController"/>).</item>
/// <item>`--goalie-hold`: a goalie stands in front of the human holding the ball for good, to look at its arms (<see cref="Pumpkins"/>).</item>
/// <item>`--ghost-near`: the ghost hangs 6 m in front of the camera, facing it, to look at it; `--ghost-near=fetch` tilted as it dives for a ball (<see cref="Ghosts"/>).</item>
/// <item>`--celebrate`: two skeletons and two zombies stand in front of the human frozen mid-celebration after a goal, jumping jacks and hung heads, to look at the poses (<see cref="Mobs"/>, <see cref="SoccerCelebration"/>).</item>
/// <item>`--lighting=NAME`: start with a preset; `golden-hour` finds "Golden hour" (<see cref="SceneSettings"/>).</item>
/// <item>`--clouds=photo|volumetric|none`: which clouds the sky shows (<see cref="Clouds"/>).</item>
/// <item>`--tower-bearing=DEG`: compass bearing of the relit cloud tower, 0 north, 90 east (<see cref="CloudField.TowerBearing"/>).</item>
/// <item>`--tower-skylight=X`: multiplies the tower's skylight (<see cref="CloudField.TowerSkylight"/>).</item>
/// <item>`--tower-card=res://….json`: another six-way card for the tower (<see cref="CloudField.TowerPath"/>).</item>
/// <item>`--tower-count=N`, `--tower-shadows=on|off`: relit towers, and whether they shade each other
/// (<see cref="CloudField.TowerCount"/>, <see cref="CloudField.TowerShadows"/>); `--tower-shadow-culling=off`:
/// each tower tests every other one for shadows, not only the listed ones (<see cref="CloudField.TowerShadowCulling"/>);
/// `--tower-shadow-softness=M`: the shadows' blur in metres (<see cref="CloudField.TowerShadowSoftness"/>);
/// `--tower-shadow-fade-in=M`: how far towards the sun a shadow builds up (<see cref="CloudField.TowerShadowFadeIn"/>).</item>
/// <item>`--msaa=4x`, `--screen-aa=smaa`, `--render-scale=1.5`: start with this antialiasing (<see cref="Antialiasing"/>).</item>
/// <item>`--vrs=off|2x1|1x2|2x2|turning`: variable-rate shading mode (<see cref="ShadingRate"/>).</item>
/// <item>`--windowed`: stay in a 1600x900 window instead of going fullscreen; the engine's
/// own `--windowed` does not reach the game (<see cref="AppCommands"/>).</item>
/// <item>`--background`: minimised, never focused, muted, the mouse never captured: for launches
/// that should stay out of the user's way (<see cref="BackgroundRun"/>).</item>
/// <item>`--menu`: start with the pause menu open on the kids' menu, `--menu=full` or `--menu=TAB` on the full one (<see cref="SettingsMenu"/>).</item>
/// <item>`--no-focus-pause`: the pause menu does not open when the window loses focus
/// (as in automated runs, <see cref="SettingsMenu"/>).</item>
/// <item>`--banner=TEXT`: bold TEXT at the top, why the window is open; `--banner-seconds=N`
/// adds a countdown to when it closes (<see cref="Banner"/>).</item>
/// <item>`--tune`: start with the tuning panel open; `--tune=wind` on that tab (<see cref="TuningPanel"/>).</item>
/// <item>`--no-occlusion`: start with occlusion culling off, O (<see cref="GrassGpuField.Occlusion"/>);
/// `--hzb-probe` only counts what it would cull;
/// `--hzb-view[=LEVEL]` shows its depth pyramid, Shift+H (<see cref="HzbOverlay"/>).</item>
/// <item>`--cull-radii`: start with each blade drawn as a line as tall as its culling radius, Ctrl+H (<see cref="GrassField.CullRadii"/>).</item>
/// <item>`--preset=NAME`: start with a tuning preset, e.g. `large-rocks` (<see cref="TuningPresets"/>).</item>
/// <item>`--distances`: start with the grass distance markers shown (<see cref="GrassDistanceMarkers"/>).</item>
/// <item>`--wind-view`: start in the wind view, key 2 (<see cref="AppCommands"/>).</item>
/// <item>`--trample-view`: start in the trample view, key 0 (<see cref="AppCommands"/>).</item>
/// <item>`--shading-view=albedo|normal|plant-normal|roughness|specular|ao|diffuse-light|specular-light|transmission|emission|cloud-light|…`:
/// start in a shading debug view, key P (<see cref="ShadingView"/>).</item>
/// <item>`--canopy-sim=off|on`: the wind simulation near the player, key 3 (<see cref="CanopySim"/>).</item>
/// <item>`--no-boulders`: leaves the boulders out (<see cref="Boulders"/>).</item>
/// <item>`--no-mobs`: leaves the wandering mobs out; `--mob-count=N` overrides how many there are; `--mob-kind=skeleton|zombie|mummy`
/// spawns only that kind; `--mob-near` puts the first fill within 5–30 m (<see cref="Mobs"/>; tuning panel: Mobs tab).</item>
/// <item>`--perf`: start with the perf panel open; `--perf-dump` also runs the per-feature
/// GPU breakdown, prints it and quits (<see cref="PerfPanel"/>).</item>
/// <item>`--bench=SECONDS`: the grass bench, prints and quits (<see cref="GrassBench"/>).</item>
/// <item>`--screenshot=PATH`: captures a frame after 4 s (`--screenshot-delay=SECONDS`: after that long) and quits (<see cref="AppCommands"/>).</item>
/// <item>`--spectator --fly=HEIGHT`: start flying that many metres above the ground, e.g. to see the whole pitch (<see cref="PlayerController"/>).</item>
/// <item>`--field-yaw=DEG`: turns the playing field that many degrees from the way the player faces, e.g. to look across it at a score pole (<see cref="Goals"/>).</item>
/// <item>`--field-along=M`: slides the playing field's middle M m back along its length, so the player stands M m nearer the goal ahead, e.g. to look at a goal's net (<see cref="Goals"/>).</item>
/// <item>`--tune-section=TEXT`: with `--tune`, folds every section not starting with TEXT, for a screenshot of one.</item>
/// <item>`--poof-freeze=SECONDS`: sends the ball out over the end line the view looks at, every taker poofing, and stops time that far into the poof's flight, for screenshots (<see cref="Pumpkins"/>).</item>
/// <item>`--slash-at=SECONDS`: holds the attack's slash that far in, left to right, for screenshots (<see cref="AttackSlash"/>).</item>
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
    public static bool AutomatedRun => IsAutomated(OS.GetCmdlineUserArgs(), OS.GetCmdlineArgs());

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
        || Value(userArgs, "--soccer-match") != null || Value(userArgs, "--wind-wav") != null || Has(userArgs, "--perf-dump")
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
