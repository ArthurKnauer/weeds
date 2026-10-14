using System;
using Godot;

namespace Meadow;

/// <summary>
/// Minimal overlay: a fading controls hint, an optional stats readout (F3),
/// the grass toggle (1: hides grass and flowers, to compare the bare ground
/// with them), fullscreen toggle (F11) and screenshots (F12).
///
/// Passing <c>-- --screenshot=path.png</c> on the command line captures one
/// frame after a short warm-up and quits (handy for automated checks).
/// </summary>
public partial class Hud : CanvasLayer
{
    [Export] public Label? Hint { get; set; }
    [Export] public Label? Stats { get; set; }
    [Export] public GrassField? Grass { get; set; }
    /// <summary>Hidden along with the grass by the grass toggle.</summary>
    [Export] public GrassField? Flowers { get; set; }
    [Export] public WindController? Wind { get; set; }
    [Export] public float HintDuration { get; set; } = 8f;

    private double _time;
    private string? _autoScreenshotPath;
    private const double AutoScreenshotDelay = 4.0;

    public override void _Ready()
    {
        InputActions.Register();

        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--screenshot=", StringComparison.Ordinal))
                _autoScreenshotPath = arg["--screenshot=".Length..];
        }

        if (Stats != null)
            Stats.Visible = false;
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("HUD");

        _time += delta;

        if (Hint != null)
        {
            float alpha = 1f - Mathf.Clamp(((float)_time - HintDuration) / 2f, 0f, 1f);
            Hint.Modulate = new Color(1f, 1f, 1f, alpha);
            Hint.Visible = alpha > 0f;
        }

        if (Stats is { Visible: true })
        {
            Stats.Text =
                $"{Engine.GetFramesPerSecond()} fps\n" +
                $"grass chunks: {Grass?.ActiveChunkCount ?? 0}\n" +
                $"grass instances: {(Grass?.ActiveBladeCount ?? 0) / 1000}k\n" +
                $"wind: {Wind?.CurrentStrength ?? 0f:0.00}  (+/- to change)";
        }

        if (_autoScreenshotPath != null && _time > AutoScreenshotDelay)
        {
            GD.Print($"{Engine.GetFramesPerSecond()} fps, grass: {Grass?.ActiveChunkCount} chunks, {Grass?.ActiveBladeCount} instances");
            SaveScreenshot(_autoScreenshotPath);
            _autoScreenshotPath = null;
            GetTree().Quit();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.ToggleStats) && Stats != null)
        {
            Stats.Visible = !Stats.Visible;
        }
        else if (@event.IsActionPressed(InputActions.ToggleGrass) && Grass != null)
        {
            Grass.Visible = !Grass.Visible;
            if (Flowers != null)
                Flowers.Visible = Grass.Visible;
        }
        else if (@event.IsActionPressed(InputActions.ToggleFullscreen))
        {
            bool fullscreen = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
            DisplayServer.WindowSetMode(fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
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
