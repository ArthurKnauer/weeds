using System;
using Godot;

namespace Meadow;

/// <summary>
/// App and debug commands reached by key: the grass toggle
/// (1: hides grass and flowers, to compare the bare ground with them), the
/// wind view (2: hides them too and paints the wind field on the ground: the
/// bend the grass feels, 2 again the gust pattern without the strength, 2 again off), the
/// canopy simulation near the player (3: on or off, to compare), blades
/// turning into the wind (4: <see cref="GrassField.WindTurn"/>), a ball in
/// the near density fade band (5: cycles colours, then off; <see cref="FadeBall"/>), how
/// that band fades (7: <see cref="NearFadeCoverage"/>), tufts (9: on or off,
/// <see cref="GrassField.Tufts"/>), the trample view (0: like the wind view,
/// with the trampled canopy on the ground; <see cref="CanopySim"/>), the
/// shading debug views (P steps through them, Shift+P back, Ctrl+P to the scene;
/// <see cref="ShadingView"/>),
/// the torch (T), stopping sun, moon and stars (Ctrl+T: <see cref="SceneSettings.DayStopped"/>) or everything (Shift+T: <see cref="GameTime"/>), freezing the grass culling (H) and
/// occlusion culling (O: against last frame's depth, <see cref="GrassGpuField.Occlusion"/>),
/// the HZB view (Shift+H: its depth pyramid), the radius
/// view (Ctrl+H: each blade as a line as tall as its culling radius),
/// fullscreen (F11) and screenshots (F12). Each but fullscreen posts a
/// <see cref="Toasts"/> note. The pause menu's buttons fire the
/// same input actions (<see cref="SettingsMenu.Trigger"/>). The wind strength
/// is set in the pause menu and the tuning panel (F7 → Wind).
///
/// Passing <c>-- --screenshot=path.png</c> on the command line captures one
/// frame after a short warm-up and quits (handy for automated checks);
/// <c>-- --wind-view</c> starts in the wind view (<c>--wind-view=pattern</c> in its pattern mode), <c>-- --trample-view</c> in the trample view, <c>-- --fade-ball</c> with the ball shown,
/// <c>-- --fade-dither</c> with the near fade as the pixel dither instead of MSAA coverage,
/// <c>-- --shading-view=&lt;key&gt;</c> in a shading view,
/// <c>-- --cull-radii</c> with the radius view (Ctrl+H; <see cref="GrassField.CullRadii"/>),
/// <c>-- --hzb-view[=LEVEL]</c> with the HZB view (Shift+H, with occlusion culling on; <see cref="Meadow.HzbOverlay"/>).
/// </summary>
public partial class AppCommands : Node
{
    [Export] public GrassField Grass { get; set; } = null!;
    /// <summary>Hidden along with the grass by the grass toggle.</summary>
    [Export] public GrassField Flowers { get; set; } = null!;
    /// <summary>Shows the wind field in the wind view.</summary>
    [Export] public Terrain Terrain { get; set; } = null!;
    [Export] public CanopySim CanopySim { get; set; } = null!;
    [Export] public Torch Torch { get; set; } = null!;
    /// <summary>Has the time of day that Ctrl+T stops.</summary>
    [Export] public SceneSettings Settings { get; set; } = null!;
    /// <summary>Gets the shading views' environment.</summary>
    [Export] public Camera3D Camera { get; set; } = null!;
    /// <summary>Hidden in the shading views.</summary>
    [Export] public GeometryInstance3D Motes { get; set; } = null!;

    private const double AutoScreenshotDelay = 4.0;

    private static readonly StringName WindViewParam = "wind_view", WindViewPatternParam = "wind_view_pattern", TrampleViewParam = "trample_view";

    private double _time;
    private bool _grassBeforeView;
    private string? _autoScreenshotPath;
    private bool _nearFadeCoverage = true;
    private bool _nearFadeMsaa;

    public bool WindView { get; private set; }
    /// <summary>The wind view leaves the strength out: the gust pattern at full contrast whatever the wind.</summary>
    public bool WindViewPattern { get; private set; }
    /// <summary>The ground shows the trampled canopy (key 0); like the wind view, it hides the grass.</summary>
    public bool TrampleView { get; private set; }

    /// <summary>
    /// The near fade as MSAA coverage (<see cref="GrassField.NearFadeCoverage"/>),
    /// on from the start: wanted here, used while MSAA is on. Without MSAA
    /// coverage has no samples to drop, so the grass falls back to the pixel
    /// dither until MSAA is back (a detail preset can switch it off).
    /// </summary>
    public bool NearFadeCoverage
    {
        get => _nearFadeCoverage;
        set
        {
            _nearFadeCoverage = value;
            ApplyNearFade();
        }
    }

    /// <summary>Whether MSAA is on, so <see cref="NearFadeCoverage"/> takes effect.</summary>
    public bool HasMsaa => GetViewport().Msaa3D != Viewport.Msaa.Disabled;

    public FadeBall FadeBall { get; private set; } = null!;

    public ShadingView ShadingView { get; private set; } = null!;

    public static bool IsFullscreen =>
        DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;

    public static void ToggleFullscreen() =>
        DisplayServer.WindowSetMode(IsFullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        CommandLine.WarnAboutUnknown();
        FadeBall = new FadeBall { Grass = Grass, Shown = CommandLine.Has("--fade-ball") };
        AddChild(FadeBall);
        ShadingView = new ShadingView
        {
            // GrassField reports a missing material itself.
            Materials = new[] { Grass.GrassMaterial!, Flowers.GrassMaterial!, Terrain.TerrainMaterial, FadeBall.Material },
            Camera = Camera,
            Motes = Motes,
        };
        AddChild(ShadingView);
        _autoScreenshotPath = CommandLine.Value("--screenshot");
        // The project starts windowed and goes fullscreen here, so `-- --windowed` can
        // keep the window: as a project setting, exclusive fullscreen won over the
        // engine's `--windowed` and runs came out at the display's size.
        if (!CommandLine.Has("--windowed") && !BackgroundRun.Active)
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.ExclusiveFullscreen);
        if (CommandLine.Has("--wind-view") || CommandLine.Value("--wind-view") == "pattern")
            SetWindView(true, CommandLine.Value("--wind-view") == "pattern");
        if (CommandLine.Has("--trample-view"))
            SetTrampleView(true);
        NearFadeCoverage = !CommandLine.Has("--fade-dither");
        Grass.CullRadii = CommandLine.Has("--cull-radii");
    }

    private HzbOverlay? _hzbOverlay;
    // `--hzb-view[=LEVEL]`: show the HZB view once the probe's effect exists.
    private string? _startHzbView = CommandLine.Has("--hzb-view") ? "0" : CommandLine.Value("--hzb-view");

    /// <summary>The HZB view for the grass's current HZB probe (made on first use), or null without the probe.</summary>
    private HzbOverlay? HzbOverlay()
    {
        if (Grass.GpuField is not GrassGpuField field || field.Occlusion == GrassGpuField.OcclusionMode.Off)
            return null;
        HzbEffect effect = field.Hzb;
        if (_hzbOverlay?.Effect != effect)
        {
            _hzbOverlay?.QueueFree();
            _hzbOverlay = new HzbOverlay(effect);
            AddChild(_hzbOverlay);
        }
        return _hzbOverlay;
    }

    /// <summary>What the frozen culling's red tint means with the probes in use.</summary>
    private string HiddenTint()
    {
        GrassGpuField? field = Grass.GpuField;
        string terrain = field?.OcclusionProbe == true && !GrassGpuField.OcclusionProbeCulls ? "behind the terrain" : "";
        string hzb = field != null && field.Occlusion != GrassGpuField.OcclusionMode.Off ? "behind the HZB" : "";
        string both = terrain.Length > 0 && hzb.Length > 0 ? $"{terrain} or {hzb}" : terrain + hzb;
        return both.Length > 0 ? $", red {both}" : "";
    }

    private void ApplyNearFade()
    {
        _nearFadeMsaa = HasMsaa;
        Grass.NearFadeCoverage = _nearFadeCoverage && _nearFadeMsaa;
    }

    public override void _Process(double delta)
    {
        _time += GameTime.Unscaled(delta);
        if (HasMsaa != _nearFadeMsaa)
            ApplyNearFade();
        if (_startHzbView != null && HzbOverlay() is HzbOverlay overlay)
        {
            int level = int.TryParse(_startHzbView, out int l) ? l : 0;
            overlay.Show(System.Math.Max(0, System.Array.IndexOf(Meadow.HzbOverlay.Levels, level)));
            _startHzbView = null;
        }

        // A few frames ahead, so the captured frame is drawn without it.
        if (_autoScreenshotPath != null && _time > AutoScreenshotDelay - 0.25)
            Banner.HideForCapture();
        if (_autoScreenshotPath != null && _time > AutoScreenshotDelay)
        {
            GD.Print($"{Engine.GetFramesPerSecond()} fps, grass: {Grass.ActiveChunkCount} chunks, {Grass.ActiveBladeCount} instances, "
                + $"window {DisplayServer.WindowGetMode()} {DisplayServer.WindowGetSize()}, viewport {GetViewport().GetVisibleRect().Size}");
            SaveScreenshot(_autoScreenshotPath);
            _autoScreenshotPath = null;
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.ToggleGrass))
        {
            Grass.Visible = !Grass.Visible;
            Flowers.Visible = Grass.Visible;
            Toasts.Post($"Grass and flowers: {Toasts.OnOff(Grass.Visible)}");
        }
        else if (@event.IsActionPressed(InputActions.ToggleWindView))
        {
            // Off, then the bend, then the pattern.
            if (!WindView)
                SetWindView(true);
            else if (!WindViewPattern)
                SetWindView(true, pattern: true);
            else
                SetWindView(false);
            Toasts.Post(!WindView ? "Wind field view: off"
                : WindViewPattern ? "Wind field view: gust pattern, strength left out  (2: off)"
                : "Wind field view: bend the grass feels  (2: gust pattern)");
        }
        else if (@event.IsActionPressed(InputActions.ToggleTrampleView))
        {
            SetTrampleView(!TrampleView);
            Toasts.Post($"Trampled grass view: {Toasts.OnOff(TrampleView)}");
        }
        else if (@event.IsActionPressed(InputActions.ToggleCanopySim))
        {
            CanopySim.Enabled = !CanopySim.Enabled;
            Toasts.Post($"Wind simulation near you: {Toasts.OnOff(CanopySim.Enabled)}");
        }
        else if (@event.IsActionPressed(InputActions.ToggleWindTurn))
        {
            Grass.WindTurn = !Grass.WindTurn;
            Toasts.Post($"Blades turn into the wind: {Toasts.OnOff(Grass.WindTurn)}");
        }
        else if (@event.IsActionPressed(InputActions.ToggleTimeFreeze))
        {
            // Before T: Shift+T matches the plain T action too.
            GameTime.Frozen = !GameTime.Frozen;
            Toasts.Post(GameTime.Frozen ? "Everything frozen  (Shift+T: run on)"
                : Settings.DayStopped ? "Everything runs on but sun, moon and stars  (Ctrl+T)" : "Everything runs on");
        }
        else if (@event.IsActionPressed(InputActions.ToggleDayStop))
        {
            // Before T, as above.
            Toasts.Post(Settings.ToggleDayStopped());
        }
        else if (@event.IsActionPressed(InputActions.ToggleTorch))
        {
            Torch.Visible = !Torch.Visible;
            Toasts.Post($"Torch: {Toasts.OnOff(Torch.Visible)}");
        }
        else if (@event.IsActionPressed(InputActions.ToggleCullRadii))
        {
            // Before H: Ctrl+H matches the plain H action too.
            Grass.CullRadii = !Grass.CullRadii;
            Toasts.Post(Grass.CullRadii ? "Radius view: each blade as a line as tall as its culling radius (cyan short, magenta largest)" : "Radius view: off");
        }
        else if (@event.IsActionPressed(InputActions.CycleHzbView))
        {
            // Before H: Shift+H matches the plain H action too.
            Toasts.Post(HzbOverlay() is HzbOverlay overlay ? overlay.Step() : "HZB view needs occlusion culling on (O)");
        }
        else if (@event.IsActionPressed(InputActions.ToggleOcclusion))
        {
            if (Grass.GpuField is not GrassGpuField field)
            {
                Toasts.Post("Occlusion culling needs the GPU-driven grass");
                return;
            }
            field.Occlusion = field.Occlusion == GrassGpuField.OcclusionMode.Off ? GrassGpuField.OcclusionMode.Cull : GrassGpuField.OcclusionMode.Off;
            if (field.Occlusion == GrassGpuField.OcclusionMode.Off)
                _hzbOverlay?.Show(-1);
            Toasts.Post(field.Occlusion == GrassGpuField.OcclusionMode.Off ? "Occlusion culling (HZB): off"
                : "Occlusion culling (HZB): on. Grass behind last frame's depth is culled (H: red instead)");
        }
        else if (@event.IsActionPressed(InputActions.ToggleCullFreeze))
        {
            Grass.CullFrozen = !Grass.CullFrozen;
            Toasts.Post(Grass.CullFrozen
                ? "Grass culling frozen: fly away to see what this view draws. Segment tiers nearest first: cyan, blue, green, orange, purple; yellower: casts shadows"
                    + HiddenTint() + "  (H: live)"
                : Grass.GpuField == null ? "Grass culling freeze needs the GPU-driven grass" : "Grass culling: live");
        }
        else if (@event.IsActionPressed(InputActions.ToggleFadeBall))
        {
            Toasts.Post($"Ball in the near fade band: {FadeBall.Cycle()}");
        }
        else if (@event.IsActionPressed(InputActions.ToggleFadeCoverage))
        {
            NearFadeCoverage = !NearFadeCoverage;
            Toasts.Post($"Near fade: {(!NearFadeCoverage ? "pixel dither" : HasMsaa ? "MSAA coverage" : "MSAA coverage (pixel dither while MSAA is off)")}");
        }
        else if (@event.IsActionPressed(InputActions.ToggleTufts))
        {
            Grass.Tufts = !Grass.Tufts;
            Toasts.Post($"Blades in tufts: {Toasts.OnOff(Grass.Tufts)}");
        }
        else if (@event.IsActionPressed(InputActions.ResetShadingView))
        {
            ShadingView.Show(0);
            Toasts.Post($"Shading view: {ShadingView.CurrentName}");
        }
        else if (@event.IsActionPressed(InputActions.CycleShadingViewBack) || @event.IsActionPressed(InputActions.CycleShadingView))
        {
            ShadingView.Cycle(@event.IsActionPressed(InputActions.CycleShadingViewBack) ? -1 : 1);
            Toasts.Post($"Shading view: {ShadingView.CurrentName}  ({ShadingView.Current + 1}/{ShadingView.Views.Length})");
        }
        else if (@event.IsActionPressed(InputActions.ToggleFullscreen))
        {
            ToggleFullscreen();
        }
        else if (@event.IsActionPressed(InputActions.Screenshot))
        {
            DirAccess.MakeDirRecursiveAbsolute("user://screenshots");
            string path = $"user://screenshots/meadow_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            if (SaveScreenshot(path))
                Toasts.Post($"Screenshot saved: {path.GetFile()}");
        }
    }

    /// <summary>The wind view (key 2): the bend the grass feels, or with <paramref name="pattern"/> the gust
    /// pattern without the strength. The ground views hide the grass, one at a time; leaving them restores
    /// what the grass toggle had.</summary>
    public void SetWindView(bool on, bool pattern = false)
    {
        SetGroundView(on, false);
        WindViewPattern = on && pattern;
        Terrain.TerrainMaterial.SetShaderParameter(WindViewPatternParam, WindViewPattern);
    }

    private void SetTrampleView(bool on) => SetGroundView(false, on);

    private void SetGroundView(bool wind, bool trample)
    {
        bool wasOn = WindView || TrampleView, on = wind || trample;
        if (on && !wasOn)
            _grassBeforeView = Grass.Visible;
        WindView = wind;
        TrampleView = trample;
        Terrain.TerrainMaterial.SetShaderParameter(WindViewParam, wind);
        Terrain.TerrainMaterial.SetShaderParameter(TrampleViewParam, trample);
        if (on != wasOn)
        {
            Grass.Visible = !on && _grassBeforeView;
            Flowers.Visible = Grass.Visible;
        }
    }

    private bool SaveScreenshot(string path)
    {
        Image image = GetViewport().GetTexture().GetImage();
        Error error = image.SavePng(path);
        if (error == Error.Ok)
            GD.Print($"Screenshot saved to {ProjectSettings.GlobalizePath(path)}");
        else
            GD.PushError($"Failed to save screenshot to {path}: {error}");
        return error == Error.Ok;
    }
}
