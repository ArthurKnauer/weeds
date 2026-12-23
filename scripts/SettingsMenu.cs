using System;
using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// Pause and settings menu (Esc, or when the window loses focus), in four
/// tabs: World (time of day, wind, cloud coverage and seed), Graphics (fullscreen, motion blur, sun shafts,
/// <see cref="Antialiasing"/>), Sound & controls, and Debug (a toggle or button for every debug tool
/// otherwise reached by key, plus the grass distance markers).
///
/// Buttons for key-driven tools fire the same input action the key does, so
/// each feature's behaviour stays in its own node. The world keeps moving
/// behind the menu; only the player's controls are taken away (so the player's
/// own options, like fly mode, are set on the player directly).
///
/// The World, Graphics and Sound &amp; controls settings persist (<see cref="PlayerSettings"/>):
/// loaded at startup, saved when the menu closes and when the game exits, so
/// changes made by key (wind, fullscreen) are kept too. Automated runs skip
/// both, so measurements never depend on a player's file. Tuned values
/// (<see cref="GameTuningPanel"/>) are loaded right after these.
/// </summary>
public partial class SettingsMenu : Control
{
    [Export] public PlayerController Player { get; set; } = null!;
    [Export] public WindController Wind { get; set; } = null!;
    [Export] public SceneSettings Settings { get; set; } = null!;
    [Export] public Hud Hud { get; set; } = null!;
    [Export] public AppCommands Commands { get; set; } = null!;
    [Export] public PerfPanel Perf { get; set; } = null!;
    [Export] public GameTuningPanel Tuning { get; set; } = null!;
    [Export] public MotionBlur MotionBlur { get; set; } = null!;
    [Export] public SunShafts SunShafts { get; set; } = null!;
    [Export] public Clouds Clouds { get; set; } = null!;
    [Export] public GrassDistanceMarkers DistanceMarkers { get; set; } = null!;
    [Export] public ShadingRate ShadingRate { get; set; } = null!;
    /// <summary>Open the menu when the window loses focus (off for automated runs).</summary>
    [Export] public bool PauseOnFocusLoss { get; set; } = true;

    private const int MasterBus = 0;

    private float _baseSensitivity;
    private float _baseHeadBob;
    private bool _syncing;
    private bool _persist;
    private Window? _window;

    // Built in _Ready (Build).
    private TabContainer _tabs = null!;
    private OptionButton _shadingRate = null!, _shadingView = null!, _msaa = null!, _screenAA = null!, _renderScale = null!;
    private HSlider _timeOfDay = null!, _dayLength = null!, _wind = null!, _cloudCoverage = null!, _volume = null!, _sensitivity = null!;
    /// <summary>The sliders' value texts, one column (<see cref="FitValues"/>).</summary>
    private readonly System.Collections.Generic.List<(Label Label, string[] Widest)> _values = new();
    private readonly System.Collections.Generic.Dictionary<HSlider, Action> _showValue = new();
    private bool _draggingTime;
    private SpinBox _cloudSeed = null!;
    private CheckButton _sound = null!, _headBob = null!, _fly = null!, _stats = null!, _perf = null!,
        _distances = null!, _grass = null!, _windView = null!, _trampleView = null!, _canopySim = null!, _windTurn = null!, _fadeBall = null!, _fadeCoverage = null!, _fullscreen = null!, _motionBlur = null!, _sunShafts = null!, _cloudShadows = null!, _eyeAdaptation = null!, _roughnessLimiter = null!, _blurTaming = null!, _tufts = null!, _timeFrozen = null!, _dayStopped = null!;

    public event Action<bool>? OpenChanged;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _baseSensitivity = Player.MouseSensitivity;
        _baseHeadBob = Player.HeadBobAmount;
        Build();
        Visible = false;

        // `-- --no-focus-pause`: a measuring run in the normal game must not pause when
        // the window loses focus (the menu would stay open and change the frames).
        if (CommandLine.AutomatedRun || CommandLine.Has("--no-focus-pause"))
            PauseOnFocusLoss = false;
        _persist = PlayerSettings.Persist;
        if (_persist)
            CallDeferred(MethodName.LoadSettings); // once every node the settings touch is ready
        // The window outlives this menu: disconnected in _ExitTree.
        _window = GetWindow();
        _window.FocusExited += OnWindowFocusExited;
        // `-- --menu` starts with the menu open, `-- --menu=Debug` on that tab.
        string? tab = CommandLine.Value("--menu");
        if (tab != null && _tabs.GetNodeOrNull<Control>(tab) is Control page)
            _tabs.CurrentTab = page.GetIndex();
        if (tab != null || CommandLine.Has("--menu"))
            CallDeferred(MethodName.Open);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.PauseMenu))
            return;
        if (Visible)
            Close();
        else if (Tuning.Visible)
            Tuning.SetOpen(false); // Esc closes the open panel first
        else
            Open();
        GetViewport().SetInputAsHandled();
    }

    private void OnWindowFocusExited()
    {
        // An embedded popup (the tuning panel's preset list, a colour picker) takes the
        // focus from the window too, while the game keeps it: only pause when the OS
        // window lost it.
        if (PauseOnFocusLoss && !Visible && !DisplayServer.WindowIsFocused(_window!.GetWindowId()))
            Open();
    }

    public override void _ExitTree()
    {
        if (_window != null)
            _window.FocusExited -= OnWindowFocusExited;
        MouseCapture.SetCursorWanted(this, false);
        SaveSettings();
    }

    private void LoadSettings()
    {
        Apply(PlayerSettings.Load());
        // After the lighting preset, which sets the sky colours the tuning may override.
        Tuning.LoadSaved();
    }

    private void SaveSettings()
    {
        if (_persist)
            Capture().Save();
    }

    /// <summary>The persistent settings as they are now.</summary>
    private PlayerSettings Capture() => new(
        Wind: Wind.Strength,
        MotionBlur: MotionBlur.Visible,
        SunShafts: SunShafts.Visible,
        CloudShadows: Clouds.Volumetric3.MeadowShadows,
        EyeAdaptation: Settings.EyeAdaptation,
        Fullscreen: AppCommands.IsFullscreen,
        Msaa: Antialiasing.MsaaModes[Antialiasing.MsaaIndex(GetViewport())].Name,
        ScreenAA: Antialiasing.ScreenModes[Antialiasing.ScreenIndex(GetViewport())].Name,
        RenderScale: GetViewport().Scaling3DScale,
        Sound: !AudioServer.IsBusMute(MasterBus),
        Volume: Mathf.DbToLinear(AudioServer.GetBusVolumeDb(MasterBus)),
        Sensitivity: Player.MouseSensitivity / _baseSensitivity,
        HeadBob: Player.HeadBobAmount > 0f,
        TimeOfDay: Settings.SunHours,
        DayLength: Settings.DayLength,
        CloudCoverage: Clouds.Volumetric3.Get(VolumetricClouds3.CoverageKey).AsSingle(),
        CloudSeed: Clouds.Volumetric3.Seed);

    /// <summary>Applies every saved value the same way its menu control does; unset or unknown ones are skipped.</summary>
    private void Apply(PlayerSettings s)
    {
        if (s.TimeOfDay is float hours)
            Settings.SunHours = Mathf.Clamp(hours, 0f, 24f);
        if (s.DayLength is float minutes)
            Settings.DayLength = Mathf.Clamp(minutes, 0f, DayClock.MaxDayMinutes);
        if (s.Wind is float wind)
            Wind.Strength = Mathf.Clamp(wind, 0f, WindController.MaxStrength);
        if (s.CloudCoverage is float coverage)
            Clouds.Volumetric3.Set(VolumetricClouds3.CoverageKey, VolumetricClouds3.ClampCoverage(coverage));
        if (s.CloudSeed is int seed)
            Clouds.Volumetric3.Seed = seed; // clamped by the property
        if (s.MotionBlur is bool blur)
            MotionBlur.Visible = blur;
        if (s.SunShafts is bool shafts)
            SunShafts.Visible = shafts;
        if (s.CloudShadows is bool cloudShadows)
            Clouds.Volumetric3.MeadowShadows = cloudShadows;
        // An explicit flag wins over the saved choice.
        if (s.EyeAdaptation is bool adaptation && CommandLine.Value("--eye-adaptation") == null)
            Settings.EyeAdaptation = adaptation;
        if (s.Fullscreen is bool fullscreen && fullscreen != AppCommands.IsFullscreen)
            Trigger(InputActions.ToggleFullscreen);
        if (s.Msaa != null && Antialiasing.FindByName(s.Msaa, Array.ConvertAll(Antialiasing.MsaaModes, m => m.Name)) is >= 0 and int msaa)
            Antialiasing.SetMsaa(GetViewport(), msaa);
        if (s.ScreenAA != null && Antialiasing.FindByName(s.ScreenAA, Array.ConvertAll(Antialiasing.ScreenModes, m => m.Name)) is >= 0 and int screen)
            Antialiasing.SetScreen(GetViewport(), screen);
        if (s.RenderScale is float scale)
            Antialiasing.SetScale(GetViewport(), scale);
        if (s.Sound is bool sound)
            AudioServer.SetBusMute(MasterBus, !sound);
        if (s.Volume is float volume)
            AudioServer.SetBusVolumeDb(MasterBus, Mathf.LinearToDb(Mathf.Clamp(volume, 0f, 1f)));
        if (s.Sensitivity is float sensitivity)
            Player.MouseSensitivity = _baseSensitivity * Mathf.Clamp(sensitivity, 0.25f, 3f);
        if (s.HeadBob is bool headBob)
            Player.HeadBobAmount = headBob ? _baseHeadBob : 0f;
    }

    public void Open()
    {
        Visible = true;
        Player.InputEnabled = false;
        MouseCapture.SetCursorWanted(this, true);
        Sync();
        OpenChanged?.Invoke(true);
    }

    public void Close()
    {
        Visible = false;
        EndTimeDrag(); // closed by key mid-drag
        Player.InputEnabled = true;
        MouseCapture.SetCursorWanted(this, false);
        OpenChanged?.Invoke(false);
        SaveSettings();
    }

    /// <summary>Fires an input action exactly as its key would.</summary>
    public static void Trigger(StringName action)
    {
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
    }

    /// <summary>Shows the current state of everything that can also change elsewhere (keys, other panels).</summary>
    private void Sync()
    {
        _syncing = true;
        _timeOfDay.Value = Settings.SunHours;
        _dayLength.Value = DayClock.Travel(Settings.DayLength);
        _wind.Value = Wind.Strength;
        _cloudCoverage.Value = Clouds.Volumetric3.Get(VolumetricClouds3.CoverageKey).AsSingle();
        _cloudSeed.Value = Clouds.Volumetric3.Seed;
        _motionBlur.ButtonPressed = MotionBlur.Visible;
        _sunShafts.ButtonPressed = SunShafts.Visible;
        _cloudShadows.ButtonPressed = Clouds.Volumetric3.MeadowShadows;
        _eyeAdaptation.ButtonPressed = Settings.EyeAdaptation;
        _volume.Value = Mathf.DbToLinear(AudioServer.GetBusVolumeDb(MasterBus));
        _sound.ButtonPressed = !AudioServer.IsBusMute(MasterBus);
        _sensitivity.Value = Player.MouseSensitivity / _baseSensitivity;
        _headBob.ButtonPressed = Player.HeadBobAmount > 0f;
        _fly.ButtonPressed = Player.Flying;
        _stats.ButtonPressed = Hud.Stats.Visible;
        _perf.ButtonPressed = Perf.Visible;
        _distances.ButtonPressed = DistanceMarkers.Shown;
        _grass.ButtonPressed = Commands.Grass.Visible;
        _windView.ButtonPressed = Commands.WindView;
        _trampleView.ButtonPressed = Commands.TrampleView;
        _shadingView.Selected = Commands.ShadingView.Current;
        _canopySim.ButtonPressed = Commands.CanopySim.Enabled;
        _windTurn.ButtonPressed = Commands.Grass.WindTurn;
        _fadeBall.ButtonPressed = Commands.FadeBall.Shown;
        _fadeCoverage.ButtonPressed = Commands.NearFadeCoverage;
        _blurTaming.ButtonPressed = MotionBlur.TameAboveGlowOnly;
        _fullscreen.ButtonPressed = AppCommands.IsFullscreen;
        _msaa.Selected = Antialiasing.MsaaIndex(GetViewport());
        _screenAA.Selected = Antialiasing.ScreenIndex(GetViewport());
        _renderScale.Selected = Antialiasing.ScaleIndex(GetViewport());
        _roughnessLimiter.ButtonPressed = RoughnessLimiter.Enabled;
        _shadingRate.Selected = (int)ShadingRate.Current;
        _tufts.ButtonPressed = Commands.Grass.Tufts;
        _timeFrozen.ButtonPressed = GameTime.Frozen;
        _syncing = false;
        // A value the slider already had, or one between its steps, sends no signal.
        foreach (Action show in _showValue.Values)
            show();
    }

    /// <summary>The time of day runs on behind the open menu and can be stopped by key: its controls follow, except in the player's hand.</summary>
    public override void _Process(double delta)
    {
        if (!Visible || _timeOfDay == null)
            return;
        // T works while the menu is open, and at day length "stop" there is nothing for it to stop.
        _dayStopped.SetPressedNoSignal(Settings.DayStopped);
        _dayStopped.Disabled = Settings.DayLength <= 0f;
        _dayStopped.TooltipText = _dayStopped.Disabled ? "The day length is at stop: they stand still already" : "Wind, clouds and grass go on";
        if (_draggingTime)
            return;
        _timeOfDay.SetValueNoSignal(Settings.SunHours);
        _showValue[_timeOfDay]();
    }

    private void EndTimeDrag() => _draggingTime = Settings.DayHeld = false;

    private static void Fill(OptionButton option, System.Collections.Generic.IEnumerable<string> items)
    {
        string[] names = items.ToArray();
        if (option.ItemCount == names.Length)
            return;
        option.Clear();
        foreach (string name in names)
            option.AddItem(name);
    }

    // --- Layout ----------------------------------------------------------------

    private void Build()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop; // the scrim swallows clicks meant for the world
        ZIndex = 10;                        // above the HUD's hint and overlays

        Theme = UiTheme.Menu;
        AddChild(new ColorRect { Color = UiTheme.Scrim, MouseFilter = MouseFilterEnum.Ignore, AnchorRight = 1f, AnchorBottom = 1f });

        var panel = new PanelContainer
        {
            ThemeTypeVariation = UiTheme.DialogPanel,
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -270f, OffsetRight = 270f, OffsetTop = -270f, OffsetBottom = 270f,
            GrowHorizontal = GrowDirection.Both, GrowVertical = GrowDirection.Both,
        };
        AddChild(panel);

        var layout = new VBoxContainer { ThemeTypeVariation = UiTheme.Spaced };
        panel.AddChild(layout);

        layout.AddChild(new Label { Text = "Paused", ThemeTypeVariation = UiTheme.Title, HorizontalAlignment = HorizontalAlignment.Center });

        var tabs = new TabContainer { ThemeTypeVariation = UiTheme.PlainTabs, SizeFlagsVertical = SizeFlags.ExpandFill, TabAlignment = TabBar.AlignmentMode.Center };
        layout.AddChild(tabs);
        _tabs = tabs;

        VBoxContainer world = AddTab(tabs, "World");
        _timeOfDay = AddSlider(world, "Time of day", 0.0, 24.0, 0.05, v => Settings.SunHours = (float)v, v => ClockTime((float)v), "00:00");
        // The day waits while the time is dragged, and the slider follows the day otherwise (_Process).
        _timeOfDay.DragStarted += () => _draggingTime = Settings.DayHeld = true;
        _timeOfDay.DragEnded += _ => EndTimeDrag();
        // Its value is the place on DayClock's logarithmic travel; the text is the length itself, also one between the slider's steps.
        _dayLength = AddSlider(world, "Day length", 0.0, 1.0, 0.001, v =>
        {
            Settings.DayLength = (float)DayClock.FromTravel(v);
            if (Settings.DayLength <= 0f)
                _dayLength.SetValueNoSignal(0.0); // the stop holds the grabber at the end
        }, _ => DayClock.LengthText(Settings.DayLength), DayClock.WidestLengthTexts);
        _dayLength.TooltipText = $"Real time per day, {DayClock.LengthText(DayClock.MinDayMinutes)} to 24 h (real time); at the left end the time of day stops";
        _dayLength.Scrollable = false; // a wheel step from the stop would snap back to it
        _dayStopped = AddCheck(world, "Stop sun, moon and stars  (Ctrl+T)", on => { if (Settings.DayStopped != on) Trigger(InputActions.ToggleDayStop); });
        _wind = AddSlider(world, "Wind", 0.0, WindController.MaxStrength, 0.05, v => Wind.Strength = (float)v, v => Number(v, "0.00"), "0.00");
        _cloudCoverage = AddSlider(world, "Cloud coverage", 0.0, 1.0, 0.01,
            v => Clouds.Volumetric3.Set(VolumetricClouds3.CoverageKey, VolumetricClouds3.ClampCoverage((float)v)), Percent, "100 %");
        _cloudSeed = new SpinBox
        {
            MinValue = 0, MaxValue = VolumetricClouds3.MaxSeed, Step = 1, Rounded = true,
            CustomMinimumSize = new Vector2(120f, 0f), SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        _cloudSeed.ValueChanged += v => { if (!_syncing) Clouds.Volumetric3.Seed = (int)v; };
        HBoxContainer seedRow = AddRow(world, "Cloud seed");
        seedRow.AddChild(_cloudSeed);
        var randomSeed = new Button { Text = "Random", FocusMode = FocusModeEnum.None };
        randomSeed.Pressed += () => _cloudSeed.Value = 1 + (int)(GD.Randi() % VolumetricClouds3.MaxSeed);
        seedRow.AddChild(randomSeed);

        VBoxContainer graphics = AddTab(tabs, "Graphics");
        _fullscreen = AddCheck(graphics, "Fullscreen  (F11)", on => { if (AppCommands.IsFullscreen != on) Trigger(InputActions.ToggleFullscreen); });
        _motionBlur = AddCheck(graphics, "Motion blur", on => MotionBlur.Visible = on);
        _sunShafts = AddCheck(graphics, "Sun shafts (rays toward a low sun)", on => SunShafts.Visible = on);
        _cloudShadows = AddCheck(graphics, "Cloud shadows on the meadow", on => Clouds.Volumetric3.MeadowShadows = on);
        _eyeAdaptation = AddCheck(graphics, "Eye adaptation (exposure follows the view)", on => Settings.EyeAdaptation = on);
        AddHeader(graphics, "Antialiasing");
        _msaa = AddOption(graphics, "MSAA (edges)", Antialiasing.MsaaModes.Select(m => m.Name), i => Antialiasing.SetMsaa(GetViewport(), i));
        _screenAA = AddOption(graphics, "Screen-space AA", Antialiasing.ScreenModes.Select(m => m.Name), i => Antialiasing.SetScreen(GetViewport(), i));
        _renderScale = AddOption(graphics, "Render scale (supersampling)", Antialiasing.RenderScales.Select(Antialiasing.ScaleName),
            i => Antialiasing.SetScale(GetViewport(), Antialiasing.RenderScales[i]));
        _roughnessLimiter = AddCheck(graphics, "Specular AA (roughness limiter)", on => RoughnessLimiter.Enabled = on);

        VBoxContainer input = AddTab(tabs, "Sound & controls");
        AddHeader(input, "Sound");
        _sound = AddCheck(input, "Sound", on => AudioServer.SetBusMute(MasterBus, !on));
        _volume = AddSlider(input, "Volume", 0.0, 1.0, 0.01, v => AudioServer.SetBusVolumeDb(MasterBus, Mathf.LinearToDb((float)v)), Percent, "100 %");
        AddHeader(input, "Controls");
        _sensitivity = AddSlider(input, "Mouse sensitivity", 0.25, 3.0, 0.05, v => Player.MouseSensitivity = _baseSensitivity * (float)v, v => Number(v, "0.00"), "0.00");
        _headBob = AddCheck(input, "Head bob", on => Player.HeadBobAmount = on ? _baseHeadBob : 0f);
        _fly = AddCheck(input, "Fly mode  (F)", on => Player.SetFlying(on));

        VBoxContainer debug = AddTab(tabs, "Debug");
        AddHeader(debug, "Overlays");
        _stats = AddCheck(debug, "Stats overlay  (F3)", on => { if (Hud.Stats.Visible != on) Trigger(InputActions.ToggleStats); });
        _perf = AddCheck(debug, "Performance panel  (F4)", on => { if (Perf.Visible != on) Trigger(InputActions.TogglePerf); });
        _distances = AddCheck(debug, "Grass distance markers  (6)", on => { if (DistanceMarkers.Shown != on) Trigger(InputActions.ToggleDistanceMarkers); });
        _grass = AddCheck(debug, "Grass and flowers  (1)", on => { if (Commands.Grass.Visible != on) Trigger(InputActions.ToggleGrass); });
        _windView = AddCheck(debug, "Wind field on the ground  (2: bend, pattern)", on => { if (Commands.WindView != on) Commands.SetWindView(on); });
        _trampleView = AddCheck(debug, "Trampled grass on the ground  (0)", on => { if (Commands.TrampleView != on) Trigger(InputActions.ToggleTrampleView); });
        _canopySim = AddCheck(debug, "Wind simulation near you  (3)", on => { if (Commands.CanopySim.Enabled != on) Trigger(InputActions.ToggleCanopySim); });
        _windTurn = AddCheck(debug, "Blades turn into the wind  (4)", on => { if (Commands.Grass.WindTurn != on) Trigger(InputActions.ToggleWindTurn); });
        _fadeBall = AddCheck(debug, "Ball in the near fade band  (5: colours)", on => { if (Commands.FadeBall.Shown != on) Commands.FadeBall.Shown = on; });
        _fadeCoverage = AddCheck(debug, "Near fade as MSAA coverage, with MSAA  (7)", on => { if (Commands.NearFadeCoverage != on) Trigger(InputActions.ToggleFadeCoverage); });
        _blurTaming = AddCheck(debug, "Motion blur tames only glow highlights  (8)", on => { if (MotionBlur.TameAboveGlowOnly != on) Trigger(InputActions.ToggleBlurTaming); });
        _tufts = AddCheck(debug, "Blades in tufts  (9)", on => { if (Commands.Grass.Tufts != on) Trigger(InputActions.ToggleTufts); });
        _timeFrozen = AddCheck(debug, "Freeze everything  (Shift+T)", on => { if (GameTime.Frozen != on) Trigger(InputActions.ToggleTimeFreeze); });
        _shadingRate = AddOption(debug, "Variable-rate shading", Meadow.ShadingRate.Names, i => ShadingRate.Apply((Meadow.ShadingRate.Mode)i));
        _shadingView = AddOption(debug, "Shading view  (P, Shift+P back)", ShadingView.Views.Select(v => v.Name), i => Commands.ShadingView.Show(i));
        AddHeader(debug, "Tools");
        AddButton(debug, "Shader tuning panel  (F7)", () =>
        {
            Close();
            if (!Tuning.Visible)
                Trigger(InputActions.ToggleTuning);
        });
        AddButton(debug, "Measure GPU cost per feature  (F5)", () => CloseThen(InputActions.MeasureGpuCosts));
        AddButton(debug, "Screenshot  (F12)", () => CloseThen(InputActions.Screenshot, framesLater: 2));

        var footer = new HBoxContainer { ThemeTypeVariation = UiTheme.Spaced };
        layout.AddChild(footer);
        AddButton(footer, "Resume  (Esc)", Close).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddButton(footer, "Quit", () => GetTree().Quit()).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        FitValues();
    }

    private static string Percent(double v) => $"{v * 100.0:0} %";

    private static string Number(double v, string format) => v.ToString(format, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Solar time as a clock reads it: 18.5 is "18:30".</summary>
    private static string ClockTime(float hours)
    {
        int minutes = Mathf.RoundToInt(hours * 60f) % (24 * 60);
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }

    private static VBoxContainer AddTab(TabContainer tabs, string title)
    {
        var rows = new VBoxContainer { Name = title, ThemeTypeVariation = UiTheme.Rows, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        tabs.AddChild(rows);
        return rows;
    }

    /// <summary>Closes the menu, then fires an action once the menu is off screen.</summary>
    private async void CloseThen(StringName action, int framesLater = 0)
    {
        Close();
        for (int i = 0; i < framesLater; i++)
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Trigger(action);
    }

    private static void AddHeader(Container parent, string text) =>
        parent.AddChild(new Label { Text = text, ThemeTypeVariation = UiTheme.Heading });

    private static HBoxContainer AddRow(Container parent, string text)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        parent.AddChild(row);
        return row;
    }

    private Button AddButton(Container parent, string text, Action action)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0f, 30f) };
        button.Pressed += action;
        parent.AddChild(button);
        return button;
    }

    private OptionButton AddOption(Container parent, string text, System.Collections.Generic.IEnumerable<string> items, Action<int> selected)
    {
        var option = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(220f, 0f) };
        foreach (string item in items)
            option.AddItem(item);
        option.ItemSelected += i => { if (!_syncing) selected((int)i); };
        AddRow(parent, text).AddChild(option);
        return option;
    }

    /// <summary>One width for every slider's value, that of the longest text any of them can show: a slider
    /// neither moves nor resizes as its text changes, and all of them stand below each other.</summary>
    private void FitValues()
    {
        float width = _values.Max(v => TuningKit.TextFit.Width(v.Label, v.Widest));
        foreach (var (label, _) in _values)
            label.CustomMinimumSize = new Vector2(width, 0f);
    }

    /// <param name="shown">The text for the slider's value, in the column right of it.</param>
    /// <param name="widest">The longest texts <paramref name="shown"/> gives (any digits).</param>
    private HSlider AddSlider(Container parent, string text, double min, double max, double step, Action<double> changed,
        Func<double, string> shown, params string[] widest)
    {
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step, FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(220f, 24f), SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        HBoxContainer row = AddRow(parent, text);
        row.AddChild(slider);
        var value = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        row.AddChild(value);
        _values.Add((value, widest));
        void Show() => value.Text = shown(slider.Value);
        _showValue[slider] = Show;
        slider.ValueChanged += v =>
        {
            if (_syncing)
                return; // Sync shows them all
            changed(v);
            Show();
        };
        return slider;
    }

    private CheckButton AddCheck(Container parent, string text, Action<bool> toggled)
    {
        var check = new CheckButton { Text = text, FocusMode = FocusModeEnum.None };
        check.Toggled += on => { if (!_syncing) toggled(on); };
        parent.AddChild(check);
        return check;
    }
}
