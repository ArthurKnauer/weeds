using Godot;

namespace Meadow;

/// <summary>
/// Minimal overlay: a fading controls hint and an optional stats readout (F3).
/// Display only; the app commands (grass toggle, fullscreen, screenshots,
/// wind keys) live in <see cref="AppCommands"/>.
/// </summary>
public partial class Hud : CanvasLayer
{
    [Export] public Label? Hint { get; set; }
    [Export] public Label? Stats { get; set; }
    [Export] public GrassField? Grass { get; set; }
    [Export] public WindController? Wind { get; set; }
    [Export] public float HintDuration { get; set; } = 8f;

    private double _time;

    public override void _Ready()
    {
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
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.ToggleStats) && Stats != null)
            Stats.Visible = !Stats.Visible;
    }
}
