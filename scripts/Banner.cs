using System;
using Godot;

namespace Meadow;

/// <summary>
/// `-- --banner=TEXT` shows TEXT in bold at the top centre, so whoever sees the
/// window knows why it was launched (a bench, a screenshot run, …);
/// `--banner-seconds=N` adds how long it stays open, counted down in real
/// time (the frame step may be fixed). The <see cref="Hud"/> adds it. It hides
/// itself for a <see cref="AppCommands"/> screenshot, so captured frames match
/// runs without it, and keeps running while the game is paused.
/// </summary>
public partial class Banner : PanelContainer
{
    private static event Action? CaptureComing;

    /// <summary>Hides the banner before a screenshot (does nothing without one).</summary>
    public static void HideForCapture() => CaptureComing?.Invoke();

    private Label _title = null!, _countdown = null!;
    private ulong _closesAtMsec;

    /// <summary>The banner the command line asks for, or null without `--banner`.</summary>
    public static Banner? FromCommandLine()
    {
        string? text = CommandLine.Value("--banner");
        if (string.IsNullOrWhiteSpace(text))
            return null;
        string? secondsArg = CommandLine.Value("--banner-seconds");
        double seconds = 0.0;
        if (secondsArg != null && (!double.TryParse(secondsArg, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out seconds) || seconds <= 0))
        {
            GD.PushWarning($"Banner: bad --banner-seconds={secondsArg}, expected seconds like --banner-seconds=60.");
            seconds = 0.0;
        }
        return new Banner(text, seconds);
    }

    private Banner(string text, double seconds)
    {
        Name = "Banner";
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = UiTheme.Toast;
        ThemeTypeVariation = UiTheme.OverlayPanel;

        var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(rows);
        _title = new Label { Text = text, ThemeTypeVariation = UiTheme.Title, HorizontalAlignment = HorizontalAlignment.Center };
        _title.AddThemeFontOverride("font", new SystemFont { FontWeight = 700 });
        _title.AddThemeFontSizeOverride("font_size", 22);
        rows.AddChild(_title);
        _countdown = new Label { ThemeTypeVariation = UiTheme.Note, HorizontalAlignment = HorizontalAlignment.Center, Visible = seconds > 0.0 };
        rows.AddChild(_countdown);
        _closesAtMsec = Time.GetTicksMsec() + (ulong)Math.Round(seconds * 1000.0);
    }

    public override void _EnterTree()
    {
        CaptureComing += OnCaptureComing;
        // Laid out once in the tree, as the toasts: the anchors need the parent.
        SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize);
        OffsetTop += 16f;
        OffsetBottom += 16f;
        GrowHorizontal = GrowDirection.Both;
        GrowVertical = GrowDirection.End;
    }

    public override void _ExitTree() => CaptureComing -= OnCaptureComing;

    private void OnCaptureComing() => Visible = false;

    public override void _Process(double delta)
    {
        if (!_countdown.Visible)
            return;
        ulong now = Time.GetTicksMsec();
        if (now >= _closesAtMsec)
        {
            _countdown.Text = "closing any moment";
            return;
        }
        int left = (int)Math.Ceiling((_closesAtMsec - now) / 1000.0);
        _countdown.Text = $"closes in {left / 60}:{left % 60:00} · please don't click into the window";
    }
}
