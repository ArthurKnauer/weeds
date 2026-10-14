using System;
using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// Pause and settings menu (Esc, or when the window loses focus), in three
/// tabs: World (detail and lighting presets, wind, motion blur, fullscreen),
/// Sound & controls, and Debug (a toggle or button for every debug tool
/// otherwise reached by key, plus the grass distance markers).
///
/// Buttons for key-driven tools fire the same input action the key does, so
/// each feature's behaviour stays in its own node. The world keeps moving
/// behind the menu; only the player's controls are taken away (so the player's
/// own options, like fly mode, are set on the player directly).
///
/// The World and Sound &amp; controls settings persist (<see cref="PlayerSettings"/>):
/// loaded at startup, saved when the menu closes and when the game exits, so
/// changes made by key (wind, fullscreen) are kept too. Automated runs skip
/// both, so measurements never depend on a player's file. Tuned values
/// (<see cref="TuningPanel"/>) are loaded right after these.
/// </summary>
public partial class SettingsMenu : Control
{
    [Export] public PlayerController? Player { get; set; }
    [Export] public WindController? Wind { get; set; }
    [Export] public SceneSettings? Settings { get; set; }
    [Export] public Hud? Hud { get; set; }
    [Export] public PerfPanel? Perf { get; set; }
    [Export] public TuningPanel? Tuning { get; set; }
    [Export] public Node3D? MotionBlur { get; set; }
    [Export] public GrassDistanceMarkers? DistanceMarkers { get; set; }
    [Export] public ShadingRate? ShadingRate { get; set; }
    [Export] public int FontSize { get; set; } = 15;
    /// <summary>Open the menu when the window loses focus (off for automated runs).</summary>
    [Export] public bool PauseOnFocusLoss { get; set; } = true;

    private const int MasterBus = 0;

    private float _baseSensitivity;
    private float _baseHeadBob;
    private bool _syncing;
    private bool _persist;

    private OptionButton? _detail, _lighting, _shadingRate;
    private HSlider? _wind, _volume, _sensitivity;
    private CheckButton? _sound, _headBob, _fly, _stats, _perf, _distances, _grass, _fullscreen, _motionBlur;

    public event Action<bool>? OpenChanged;

    public override void _Ready()
    {
        _baseSensitivity = Player?.MouseSensitivity ?? 0.0022f;
        _baseHeadBob = Player?.HeadBobAmount ?? 0.035f;
        Build();
        Visible = false;

        string[] args = OS.GetCmdlineUserArgs();
        if (PlayerSettings.AutomatedRun)
            PauseOnFocusLoss = false;
        _persist = PlayerSettings.Persist;
        if (_persist)
            CallDeferred(MethodName.LoadSettings); // once every node the settings touch is ready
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
        else if (Tuning is { Visible: true })
            Tuning.SetOpen(false); // Esc closes the open panel first
        else
            Open();
        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree()
    {
        MouseCapture.SetCursorWanted(this, false);
        SaveSettings();
    }

    private void LoadSettings()
    {
        Apply(PlayerSettings.Load());
        // After the lighting preset, which sets the sky colours the tuning may override.
        Tuning?.LoadSaved();
    }

    private void SaveSettings()
    {
        if (_persist)
            Capture().Save();
    }

    /// <summary>The persistent settings as they are now.</summary>
    private PlayerSettings Capture() => new(
        Detail: Settings == null ? null : DetailPreset.All[Settings.Detail].Name,
        Lighting: Settings == null ? null : Settings.Lightings[Settings.Lighting].Name,
        Wind: Wind?.Strength,
        MotionBlur: MotionBlur?.Visible,
        Fullscreen: IsFullscreen(),
        Sound: !AudioServer.IsBusMute(MasterBus),
        Volume: Mathf.DbToLinear(AudioServer.GetBusVolumeDb(MasterBus)),
        Sensitivity: Player == null ? null : Player.MouseSensitivity / _baseSensitivity,
        HeadBob: Player == null ? null : Player.HeadBobAmount > 0f);

    /// <summary>Applies every saved value the same way its menu control does; unset or unknown ones are skipped.</summary>
    private void Apply(PlayerSettings s)
    {
        if (Settings != null)
        {
            int detail = Array.FindIndex(DetailPreset.All, p => p.Name == s.Detail);
            if (detail >= 0 && detail != Settings.Detail)
                Settings.ApplyDetail(detail);
            int lighting = Settings.Lightings.ToList().FindIndex(l => l.Name == s.Lighting);
            if (lighting >= 0 && lighting != Settings.Lighting)
                Settings.ApplyLighting(lighting);
        }
        if (s.Wind is float wind && Wind != null)
            Wind.Strength = Mathf.Clamp(wind, 0f, 3f);
        if (s.MotionBlur is bool blur && MotionBlur != null)
            MotionBlur.Visible = blur;
        if (s.Fullscreen is bool fullscreen && fullscreen != IsFullscreen())
            Trigger(InputActions.ToggleFullscreen);
        if (s.Sound is bool sound)
            AudioServer.SetBusMute(MasterBus, !sound);
        if (s.Volume is float volume)
            AudioServer.SetBusVolumeDb(MasterBus, Mathf.LinearToDb(Mathf.Clamp(volume, 0f, 1f)));
        if (s.Sensitivity is float sensitivity && Player != null)
            Player.MouseSensitivity = _baseSensitivity * Mathf.Clamp(sensitivity, 0.25f, 3f);
        if (s.HeadBob is bool headBob && Player != null)
            Player.HeadBobAmount = headBob ? _baseHeadBob : 0f;
    }

    public void Open()
    {
        Visible = true;
        if (Player != null)
            Player.InputEnabled = false;
        MouseCapture.SetCursorWanted(this, true);
        Sync();
        OpenChanged?.Invoke(true);
    }

    public void Close()
    {
        Visible = false;
        if (Player != null)
            Player.InputEnabled = true;
        MouseCapture.SetCursorWanted(this, false);
        OpenChanged?.Invoke(false);
        SaveSettings();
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
        _distances!.ButtonPressed = DistanceMarkers?.Shown ?? false;
        _grass!.ButtonPressed = Hud?.Grass?.Visible ?? true;
        _fullscreen!.ButtonPressed = IsFullscreen();
        _shadingRate!.Selected = (int)(ShadingRate?.Current ?? Meadow.ShadingRate.Mode.Off);
        _shadingRate.Disabled = ShadingRate == null;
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
            OffsetLeft = -270f, OffsetRight = 270f, OffsetTop = -270f, OffsetBottom = 270f,
            GrowHorizontal = GrowDirection.Both, GrowVertical = GrowDirection.Both,
        };
        panel.AddThemeStyleboxOverride("panel", style);
        AddChild(panel);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 10);
        panel.AddChild(layout);

        Label title = AddLabel(layout, "Paused", FontSize + 10, new Color(1f, 0.97f, 0.9f));
        title.HorizontalAlignment = HorizontalAlignment.Center;

        var tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill, TabAlignment = TabBar.AlignmentMode.Center };
        tabs.AddThemeFontSizeOverride("font_size", FontSize);
        tabs.AddThemeStyleboxOverride("panel", new StyleBoxEmpty { ContentMarginTop = 8f });
        layout.AddChild(tabs);

        VBoxContainer world = AddTab(tabs, "World");
        _detail = AddOption(world, "Detail", DetailPreset.All.Select(p => p.Name), i => Settings?.ApplyDetail(i));
        _lighting = AddOption(world, "Lighting", Enumerable.Empty<string>(), i => Settings?.ApplyLighting(i));
        _wind = AddSlider(world, "Wind  (+/-)", 0.0, 3.0, 0.05, v => { if (Wind != null) Wind.Strength = (float)v; });
        _motionBlur = AddCheck(world, "Motion blur", on => { if (MotionBlur != null) MotionBlur.Visible = on; });
        _fullscreen = AddCheck(world, "Fullscreen  (F11)", on => { if (IsFullscreen() != on) Trigger(InputActions.ToggleFullscreen); });

        VBoxContainer input = AddTab(tabs, "Sound & controls");
        AddHeader(input, "Sound");
        _sound = AddCheck(input, "Sound", on => AudioServer.SetBusMute(MasterBus, !on));
        _volume = AddSlider(input, "Volume", 0.0, 1.0, 0.01, v => AudioServer.SetBusVolumeDb(MasterBus, Mathf.LinearToDb((float)v)));
        AddHeader(input, "Controls");
        _sensitivity = AddSlider(input, "Mouse sensitivity", 0.25, 3.0, 0.05, v => { if (Player != null) Player.MouseSensitivity = _baseSensitivity * (float)v; });
        _headBob = AddCheck(input, "Head bob", on => { if (Player != null) Player.HeadBobAmount = on ? _baseHeadBob : 0f; });
        _fly = AddCheck(input, "Fly mode  (F)", on => Player?.SetFlying(on));

        VBoxContainer debug = AddTab(tabs, "Debug");
        AddHeader(debug, "Overlays");
        _stats = AddCheck(debug, "Stats overlay  (F3)", on => { if ((Hud?.Stats?.Visible ?? false) != on) Trigger(InputActions.ToggleStats); });
        _perf = AddCheck(debug, "Performance panel  (F4)", on => { if ((Perf?.Visible ?? false) != on) Trigger(InputActions.TogglePerf); });
        _distances = AddCheck(debug, "Grass distance markers", on => { if (DistanceMarkers != null) DistanceMarkers.Shown = on; });
        _grass = AddCheck(debug, "Grass and flowers  (1)", on => { if ((Hud?.Grass?.Visible ?? true) != on) Trigger(InputActions.ToggleGrass); });
        _shadingRate = AddOption(debug, "Variable-rate shading", Meadow.ShadingRate.Names, i => ShadingRate?.Apply((Meadow.ShadingRate.Mode)i));
        AddHeader(debug, "Tools");
        AddButton(debug, "Shader tuning panel  (F7)", () =>
        {
            Close();
            if (Tuning is not { Visible: true })
                Trigger(InputActions.ToggleTuning);
        });
        AddButton(debug, "Measure GPU cost per feature  (F5)", () => CloseThen(InputActions.MeasureGpuCosts));
        AddButton(debug, "Screenshot  (F12)", () => CloseThen(InputActions.Screenshot, framesLater: 2));

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 10);
        layout.AddChild(footer);
        AddButton(footer, "Resume  (Esc)", Close).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddButton(footer, "Quit", () => GetTree().Quit()).SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    private static VBoxContainer AddTab(TabContainer tabs, string title)
    {
        var rows = new VBoxContainer { Name = title, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 3);
        tabs.AddChild(rows);
        return rows;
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

    private Button AddButton(Container parent, string text, Action action)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, 30f) };
        button.AddThemeFontSizeOverride("font_size", FontSize);
        button.Pressed += action;
        parent.AddChild(button);
        return button;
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
