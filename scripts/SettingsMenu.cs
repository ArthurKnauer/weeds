using System;
using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// Pause and settings menu (Esc, or when the window loses focus): detail and
/// lighting presets, grass type, wind, sound and controls, plus a button for
/// every debug tool otherwise reached by key (F3 - F12).
///
/// Buttons for key-driven tools fire the same input action the key does, so
/// each feature's behaviour stays in its own node. The world keeps moving
/// behind the menu; only the player's controls are taken away (so the player's
/// own options, like fly mode, are set on the player directly).
/// </summary>
public partial class SettingsMenu : Control
{
    [Export] public PlayerController? Player { get; set; }
    [Export] public GrassComparison? Grass { get; set; }
    [Export] public WindController? Wind { get; set; }
    [Export] public SceneSettings? Settings { get; set; }
    [Export] public Hud? Hud { get; set; }
    [Export] public PerfPanel? Perf { get; set; }
    [Export] public TuningPanel? Tuning { get; set; }
    [Export] public Node3D? MotionBlur { get; set; }
    [Export] public int FontSize { get; set; } = 15;
    /// <summary>Open the menu when the window loses focus (off for automated runs).</summary>
    [Export] public bool PauseOnFocusLoss { get; set; } = true;

    private const int MasterBus = 0;

    private float _baseSensitivity;
    private float _baseHeadBob;
    private bool _syncing;

    private OptionButton? _detail, _lighting, _grassType;
    private HSlider? _wind, _volume, _sensitivity;
    private CheckButton? _sound, _headBob, _fly, _stats, _perf, _fullscreen, _motionBlur;

    public event Action<bool>? OpenChanged;

    public override void _Ready()
    {
        InputActions.Register();
        _baseSensitivity = Player?.MouseSensitivity ?? 0.0022f;
        _baseHeadBob = Player?.HeadBobAmount ?? 0.035f;
        Build();
        Visible = false;

        string[] args = OS.GetCmdlineUserArgs();
        bool automated = Array.Exists(args, a => a.StartsWith("--screenshot=", StringComparison.Ordinal)
            || a.StartsWith("--wind-wav=", StringComparison.Ordinal) || a == "--perf-dump");
        if (automated)
            PauseOnFocusLoss = false;
        GetWindow().FocusExited += () =>
        {
            if (PauseOnFocusLoss && !Visible)
                Open();
        };
        // `-- --menu` starts with the menu open.
        if (Array.Exists(args, a => a == "--menu"))
            CallDeferred(MethodName.Open);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.PauseMenu))
            return;
        if (Visible)
            Close();
        else
            Open();
        GetViewport().SetInputAsHandled();
    }

    public void Open()
    {
        Visible = true;
        if (Player != null)
            Player.InputEnabled = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Sync();
        OpenChanged?.Invoke(true);
    }

    public void Close()
    {
        Visible = false;
        if (Player != null)
            Player.InputEnabled = true;
        // The tuning panel needs the cursor; otherwise go back to mouse look.
        if (Tuning is not { Visible: true })
            Input.MouseMode = Input.MouseModeEnum.Captured;
        OpenChanged?.Invoke(false);
    }

    /// <summary>Fires an input action exactly as its key would.</summary>
    public static void Trigger(string action)
    {
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
    }

    /// <summary>Shows the current state of everything that can also change elsewhere (keys, other panels).</summary>
    private void Sync()
    {
        _syncing = true;
        if (Settings != null)
        {
            _detail!.Selected = Settings.Detail;
            Fill(_lighting!, Settings.Lightings.Select(l => l.Name));
            _lighting!.Selected = Settings.Lighting;
        }
        if (Grass != null)
        {
            Fill(_grassType!, Grass.Variants.Select(v => v.Name.ToString()));
            _grassType!.Selected = Grass.ActiveIndex;
        }
        if (Wind != null)
            _wind!.Value = Wind.Strength;
        _motionBlur!.ButtonPressed = MotionBlur?.Visible ?? false;
        _volume!.Value = Mathf.DbToLinear(AudioServer.GetBusVolumeDb(MasterBus));
        _sound!.ButtonPressed = !AudioServer.IsBusMute(MasterBus);
        if (Player != null)
        {
            _sensitivity!.Value = Player.MouseSensitivity / _baseSensitivity;
            _headBob!.ButtonPressed = Player.HeadBobAmount > 0f;
            _fly!.ButtonPressed = Player.Flying;
        }
        _stats!.ButtonPressed = Hud?.Stats?.Visible ?? false;
        _perf!.ButtonPressed = Perf?.Visible ?? false;
        _fullscreen!.ButtonPressed = IsFullscreen();
        _syncing = false;
    }

    private static void Fill(OptionButton option, System.Collections.Generic.IEnumerable<string> items)
    {
        string[] names = items.ToArray();
        if (option.ItemCount == names.Length)
            return;
        option.Clear();
        foreach (string name in names)
            option.AddItem(name);
    }

    private static bool IsFullscreen() => DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;

    // --- Layout ----------------------------------------------------------------

    private void Build()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop; // the scrim swallows clicks meant for the world
        ZIndex = 10;                        // above the HUD's hint and overlays

        AddChild(new ColorRect { Color = new Color(0f, 0f, 0f, 0.35f), MouseFilter = MouseFilterEnum.Ignore, AnchorRight = 1f, AnchorBottom = 1f });

        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.07f, 0.94f),
            BorderColor = new Color(1f, 0.9f, 0.7f, 0.18f),
            ContentMarginLeft = 24f, ContentMarginRight = 24f, ContentMarginTop = 20f, ContentMarginBottom = 20f,
        };
        style.SetCornerRadiusAll(8);
        style.SetBorderWidthAll(1);
        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -260f, OffsetRight = 260f, OffsetTop = -420f, OffsetBottom = 420f,
            GrowHorizontal = GrowDirection.Both, GrowVertical = GrowDirection.Both,
        };
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        panel.AddChild(scroll);
        var rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 3);
        scroll.AddChild(rows);

        Label title = AddLabel(rows, "Paused", FontSize + 10, new Color(1f, 0.97f, 0.9f));
        title.HorizontalAlignment = HorizontalAlignment.Center;
        AddButton(rows, "Resume  (Esc)", Close);

        AddHeader(rows, "World");
        _detail = AddOption(rows, "Detail", DetailPreset.All.Select(p => p.Name), i => Settings?.ApplyDetail(i));
        _lighting = AddOption(rows, "Lighting", Enumerable.Empty<string>(), i => Settings?.ApplyLighting(i));
        _grassType = AddOption(rows, "Grass type  (F6)", Enumerable.Empty<string>(), i => Grass?.Activate(i));
        _motionBlur = AddCheck(rows, "Motion blur", on => { if (MotionBlur != null) MotionBlur.Visible = on; });
        _wind = AddSlider(rows, "Wind  (+/-)", 0.0, 3.0, 0.05, v => { if (Wind != null) Wind.Strength = (float)v; });

        AddHeader(rows, "Sound");
        _sound = AddCheck(rows, "Sound", on => AudioServer.SetBusMute(MasterBus, !on));
        _volume = AddSlider(rows, "Volume", 0.0, 1.0, 0.01, v => AudioServer.SetBusVolumeDb(MasterBus, Mathf.LinearToDb((float)v)));

        AddHeader(rows, "Controls");
        _sensitivity = AddSlider(rows, "Mouse sensitivity", 0.25, 3.0, 0.05, v => { if (Player != null) Player.MouseSensitivity = _baseSensitivity * (float)v; });
        _headBob = AddCheck(rows, "Head bob", on => { if (Player != null) Player.HeadBobAmount = on ? _baseHeadBob : 0f; });
        _fly = AddCheck(rows, "Fly mode  (F)", on => Player?.SetFlying(on));

        AddHeader(rows, "Tools");
        _stats = AddCheck(rows, "Stats overlay  (F3)", on => { if ((Hud?.Stats?.Visible ?? false) != on) Trigger(InputActions.ToggleStats); });
        _perf = AddCheck(rows, "Performance panel  (F4)", on => { if ((Perf?.Visible ?? false) != on) Trigger(InputActions.TogglePerf); });
        AddButton(rows, "Measure GPU cost per feature  (F5)", () => CloseThen(InputActions.MeasureGpuCosts));
        AddButton(rows, "Shader tuning panel  (F7)", () =>
        {
            Close();
            if (Tuning is not { Visible: true })
                Trigger(InputActions.ToggleTuning);
        });
        _fullscreen = AddCheck(rows, "Fullscreen  (F11)", on => { if (IsFullscreen() != on) Trigger(InputActions.ToggleFullscreen); });
        AddButton(rows, "Screenshot  (F12)", () => CloseThen(InputActions.Screenshot, framesLater: 2));

        AddHeader(rows, "");
        AddButton(rows, "Quit", () => GetTree().Quit());
    }

    /// <summary>Closes the menu, then fires an action once the menu is off screen.</summary>
    private async void CloseThen(string action, int framesLater = 0)
    {
        Close();
        for (int i = 0; i < framesLater; i++)
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Trigger(action);
    }

    private Label AddLabel(Container parent, string text, int size, Color color)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    private void AddHeader(Container parent, string text)
    {
        parent.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 4f) });
        if (text.Length > 0)
            AddLabel(parent, text, FontSize + 1, new Color(1f, 0.85f, 0.5f));
    }

    private HBoxContainer AddRow(Container parent, string text)
    {
        var row = new HBoxContainer();
        Label label = AddLabel(row, text, FontSize, new Color(0.92f, 0.93f, 0.9f));
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        parent.AddChild(row);
        return row;
    }

    private void AddButton(Container parent, string text, Action action)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, 30f) };
        button.AddThemeFontSizeOverride("font_size", FontSize);
        button.Pressed += action;
        parent.AddChild(button);
    }

    private OptionButton AddOption(Container parent, string text, System.Collections.Generic.IEnumerable<string> items, Action<int> selected)
    {
        var option = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(220f, 0f) };
        option.AddThemeFontSizeOverride("font_size", FontSize);
        foreach (string item in items)
            option.AddItem(item);
        option.ItemSelected += i => { if (!_syncing) selected((int)i); };
        AddRow(parent, text).AddChild(option);
        return option;
    }

    private HSlider AddSlider(Container parent, string text, double min, double max, double step, Action<double> changed)
    {
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step, FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(220f, 24f), SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        slider.ValueChanged += v => { if (!_syncing) changed(v); };
        AddRow(parent, text).AddChild(slider);
        return slider;
    }

    private CheckButton AddCheck(Container parent, string text, Action<bool> toggled)
    {
        var check = new CheckButton { Text = text, FocusMode = FocusModeEnum.None };
        check.AddThemeFontSizeOverride("font_size", FontSize);
        check.Toggled += on => { if (!_syncing) toggled(on); };
        parent.AddChild(check);
        return check;
    }
}
