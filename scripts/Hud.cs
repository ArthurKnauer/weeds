using Godot;

namespace Meadow;

/// <summary>
/// Minimal overlay: a fading controls hint, an optional stats readout (F3),
/// the <see cref="Toasts"/> and the <see cref="Banner"/> (`--banner`).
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
    private bool _soccerHint;
    private Label? _matchStatus;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        Stats.Visible = false;
        var toasts = new Toasts { Name = "Toasts" };
        AddChild(toasts);
        if (Banner.FromCommandLine() is Banner banner)
        {
            AddChild(banner);
            // Below the banner, which sits where the toasts start.
            toasts.OffsetTop += 80f;
        }
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("HUD");

        _time += GameTime.Unscaled(delta);
        if (Grass.Target is PlayerController player && player.SoccerActive && player.SoccerMobs?.Store is MobStore store)
        {
            if (!_soccerHint)
            {
                _soccerHint = true;
                Hint.Text = "WASD move · tap LMB to pass, hold to charge and release to kick · RMB slide · mouse aim · Esc team & settings\nSpace jump/header · B ball debug view · F7 tuning · T stop time · F3 stats · F12 screenshot";
            }
            _matchStatus ??= new Label { Position = new Vector2(20f, 20f), Theme = UiTheme.Menu };
            if (_matchStatus.GetParent() == null) AddChild(_matchStatus);
            string team = player.SoccerMobs.HumanTeam == 0 ? "Skeletons" : "Zombies";
            SoccerRestartState restart = store.Soccer.Restart;
            string instruction = restart.Active ? $" · {restart.Kind}: {(restart.Delivered ? "ready to kick" : restart.Kind == SoccerRestartKind.Centre ? "ghost returning the ball" : "the ball returns shortly")}" : "";
            if (restart.Active && restart.Taker == store.Soccer.HumanId) instruction += " · your restart";
            _matchStatus.Text = $"Your team: {team}{instruction}";
        }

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
                $"wind: {Wind.CurrentStrength:0.00}  (F7 → Wind)" +
                PoseLine();
        }
    }

    // The camera's pose as start flags (PlayerController), to reproduce a view.
    private string PoseLine()
    {
        if (GetViewport().GetCamera3D() is not Camera3D camera)
            return "";
        var (x, z) = WorldOrigin.ToWorldPrecise(camera.GlobalPosition);
        Vector3 rotation = camera.GlobalRotation;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "\npose: --pos={0:0.0},{1:0.0} --yaw={2:0} --pitch={3:0}",
            x, z, Mathf.RadToDeg(rotation.Y), Mathf.RadToDeg(rotation.X));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.ToggleStats))
            Stats.Visible = !Stats.Visible;
    }
}
