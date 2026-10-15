using System;
using Godot;

namespace Meadow;

/// <summary>
/// App and debug commands reached by key: wind strength (+/-), the grass toggle
/// (1: hides grass and flowers, to compare the bare ground with them),
/// fullscreen (F11) and screenshots (F12). The pause menu's buttons fire the
/// same input actions (<see cref="SettingsMenu.Trigger"/>).
///
/// The wind keys are held, so they are polled; they rest while the player's
/// controls are taken away (pause menu open, automated runs).
///
/// Passing <c>-- --screenshot=path.png</c> on the command line captures one
/// frame after a short warm-up and quits (handy for automated checks).
/// </summary>
public partial class AppCommands : Node
{
    [Export] public GrassField Grass { get; set; } = null!;
    /// <summary>Hidden along with the grass by the grass toggle.</summary>
    [Export] public GrassField Flowers { get; set; } = null!;
    [Export] public WindController Wind { get; set; } = null!;
    /// <summary>The wind keys act only while its <see cref="PlayerController.InputEnabled"/> is set.</summary>
    [Export] public PlayerController Player { get; set; } = null!;

    private const float WindChangePerSecond = 0.6f;
    private const double AutoScreenshotDelay = 4.0;

    private double _time;
    private string? _autoScreenshotPath;

    public static bool IsFullscreen =>
        DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;

    public static void ToggleFullscreen() =>
        DisplayServer.WindowSetMode(IsFullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);

    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.Commands;
        if (!NodeRefs.Validate(this))
            return;
        _autoScreenshotPath = CommandLine.Value("--screenshot");
    }

    public override void _Process(double delta)
    {
        _time += delta;

        if (Player.InputEnabled)
        {
            float change = (float)delta * WindChangePerSecond;
            if (Input.IsActionPressed(InputActions.WindUp))
                Wind.Strength = Mathf.Min(Wind.Strength + change, WindController.MaxStrength);
            if (Input.IsActionPressed(InputActions.WindDown))
                Wind.Strength = Mathf.Max(Wind.Strength - change, 0f);
        }

        if (_autoScreenshotPath != null && _time > AutoScreenshotDelay)
        {
            GD.Print($"{Engine.GetFramesPerSecond()} fps, grass: {Grass.ActiveChunkCount} chunks, {Grass.ActiveBladeCount} instances");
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
        }
        else if (@event.IsActionPressed(InputActions.ToggleFullscreen))
        {
            ToggleFullscreen();
        }
        else if (@event.IsActionPressed(InputActions.Screenshot))
        {
            DirAccess.MakeDirRecursiveAbsolute("user://screenshots");
            SaveScreenshot($"user://screenshots/meadow_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        }
    }

    private void SaveScreenshot(string path)
    {
        Image image = GetViewport().GetTexture().GetImage();
        Error error = image.SavePng(path);
        if (error == Error.Ok)
            GD.Print($"Screenshot saved to {ProjectSettings.GlobalizePath(path)}");
        else
            GD.PushError($"Failed to save screenshot to {path}: {error}");
    }
}
