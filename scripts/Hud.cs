using Godot;

namespace Meadow;

/// <summary>
/// Minimal overlay: a fading controls hint, an optional stats readout (F3)
/// and the <see cref="Toasts"/>.
/// Display only; the app commands (grass toggle, wind view, fullscreen,
/// screenshots) live in <see cref="AppCommands"/>.
/// </summary>
public partial class Hud : CanvasLayer
{
    [Export] public Label Hint { get; set; } = null!;
    [Export] public Label Stats { get; set; } = null!;
    [Export] public GrassField Grass { get; set; } = null!;
    [Export] public WindController Wind { get; set; } = null!;
    [Export] public float HintDuration { get; set; } = 8f;

    private double _time;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        Stats.Visible = false;
        AddChild(new Toasts { Name = "Toasts" });
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("HUD");

        _time += GameTime.Unscaled(delta);

        float alpha = 1f - Mathf.Clamp(((float)_time - HintDuration) / 2f, 0f, 1f);
        Hint.Modulate = new Color(1f, 1f, 1f, alpha);
        Hint.Visible = alpha > 0f;

        if (Stats.Visible)
        {
            Stats.Text =
                $"{Engine.GetFramesPerSecond()} fps\n" +
                $"grass chunks: {Grass.ActiveChunkCount}\n" +
                $"grass instances: {Grass.ActiveBladeCount / 1000}k\n" +
                (Grass.GpuField?.DrawnBlades is int drawn and >= 0 ? $"grass drawn: {drawn / 1000}k (GPU culled)\n" : "") +
                $"wind: {Wind.CurrentStrength:0.00}  (F7 → Wind)";
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.ToggleStats))
            Stats.Visible = !Stats.Visible;
    }
}
