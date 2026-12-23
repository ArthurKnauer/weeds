using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace TuningKit;

/// <summary>
/// Live tuning overlay: tabs of foldable sections of rows, each row a value of
/// the running game, laid out by a JSON spec (<see cref="SpecPath"/>, see the
/// addon's README.md). A row names its value by path:
/// <list type="bullet">
/// <item>"Node/Path:property", "Node/Path:resource:property", relative to <see cref="Root"/>:
/// any property of a node or of an object it holds, shader uniforms as
/// "…:material:shader_parameter/name";</item>
/// <item>"global:name": a global shader parameter (project.godot's [shader_globals]);</item>
/// <item>"scheme:key": a value the game binds itself (<see cref="AddScheme"/>).</item>
/// </list>
/// The control, its range and choices follow from the value's type and property
/// hint unless the row says otherwise. Each value has a default: its value when
/// the panel starts, unless its binding or <see cref="SetDefault"/> gives one. A
/// preset resets everything, then applies its values; each row resets to the
/// preset's value, else the default; Copy puts the changed values on the clipboard.
/// Changed values are saved to <see cref="SavePath"/> when the panel closes and
/// when the game exits (with <see cref="Persist"/>), and loaded by <see cref="LoadSaved"/>.
/// <para>
/// Place the node where the frame should be (it fills the node's rect and grows
/// in its grow direction when the tabs need more width). Configure it before it is
/// ready: from a subclass's <see cref="Configure"/>, or from a parent's code
/// before adding it to the tree.
/// </para>
/// </summary>
public partial class TuningPanel : Control
{
    /// <summary>The layout: a JSON file (res://…).</summary>
    [Export(PropertyHint.File, "*.json")] public string SpecPath { get; set; } = "";

    /// <summary>What node paths are relative to; empty: the scene the panel belongs to (its owner).</summary>
    [Export] public NodePath Root { get; set; } = new();

    /// <summary>The input action that opens and closes the panel; created with <see cref="ToggleKey"/> when missing.</summary>
    [Export] public StringName ToggleAction { get; set; } = "toggle_tuning_panel";
    [Export] public Key ToggleKey { get; set; } = Key.F7;

    /// <summary>The input action that closes the panel and discards a number being typed.</summary>
    [Export] public StringName CancelAction { get; set; } = "ui_cancel";

    [Export] public string SavePath { get; set; } = "user://tuning.cfg";

    /// <summary>Whether changes are saved to <see cref="SavePath"/> and <see cref="LoadSaved"/> reads them (off for automated runs).</summary>
    [Export] public bool Persist { get; set; } = true;

    /// <summary>Theme type variations for the frame (a PanelContainer) and the title (a Label).</summary>
    [Export] public string FrameVariation { get; set; } = DefaultFrameVariation;
    [Export] public string TitleVariation { get; set; } = DefaultTitleVariation;

    public const string DefaultFrameVariation = "TuningFrame", DefaultTitleVariation = "TuningTitle";

    /// <summary>Raised when the panel opens (true) or closes (false): e.g. to free the mouse cursor while it is open.</summary>
    public event Action<bool>? OpenChanged;

    public TuningSpec Spec { get; private set; } = TuningSpec.Empty;
    public TuningState State { get; } = new();

    /// <summary>What did not work out: spec errors, paths that lead nowhere, preset values that do not fit. Also pushed as warnings.</summary>
    public IReadOnlyList<string> Problems => _problems;

    private readonly List<string> _problems = new();
    private readonly Dictionary<string, Func<string, TuningBinding?>> _schemes = new() { ["global"] = TuningResolvers.Global };
    private readonly Dictionary<string, Func<Variant>> _defaults = new();
    private readonly Dictionary<string, SliderScale> _scales = new();
    private readonly HashSet<string> _excluded = new();
    private readonly List<Control> _headerControls = new();
    /// <summary>Per auto section's material path: its uniforms the layout does not place, by group.</summary>
    private readonly Dictionary<string, List<(string Group, string Path, string Label)>> _auto = new();
    /// <summary>Per material of <see cref="TuningSpec.Complete"/>: its uniforms no row or auto section shows.</summary>
    private readonly Dictionary<string, List<string>> _unplaced = new();
    /// <summary>Paths that rows' <see cref="TuningRow.When"/> depend on: a change rebuilds the open panel.</summary>
    private readonly HashSet<string> _conditionPaths = new();
    private readonly TuningRows _rows = new();
    /// <summary>Folded state per "tab/section", kept across rebuilds.</summary>
    private readonly Dictionary<string, bool> _folded = new();
    /// <summary>Per path shown as a slider or check box: shows a value set by code (<see cref="TuningState.Set"/>) in the open panel.</summary>
    private readonly Dictionary<string, Action<Variant>> _shown = new();
    /// <summary>Tab pages and sections with an <c>enabledWhen</c> in the open panel (tab: its index in the tab bar, else -1).</summary>
    private readonly List<(CanvasItem Item, TuningCondition When, int Tab)> _enabled = new();
    /// <summary>Tab bar indices of the tabs whose <c>enabledWhen</c> does not hold (drawn dimmed).</summary>
    private readonly HashSet<int> _dimmedTabs = new();

    /// <summary>Modulate of a tab page or section whose <c>enabledWhen</c> does not hold.</summary>
    public static readonly Color DimmedModulate = new(1, 1, 1, 0.45f);
    /// <summary>Drawn over the title of a tab whose <c>enabledWhen</c> does not hold.</summary>
    public static readonly Color DimmedTabOverlay = new(0, 0, 0, 0.55f);

    private Node _root = null!;
    private HBoxContainer? _header;
    private Label? _title;
    private TabContainer? _tabs;
    private OptionButton? _presetList;
    private string _tabTitle = "";
    /// <summary>The tab to show when the panel next opens (any case).</summary>
    private string? _startTab;
    private bool _ready;

    // --- Configuration (before the panel is ready) ----------------------------

    /// <summary>
    /// Binds the paths "scheme:key" for values that are not properties: <paramref name="resolve"/>
    /// gets the key and returns the binding, or null for an unknown key. Replaces a
    /// built-in scheme of that name ("global").
    /// </summary>
    public void AddScheme(string scheme, Func<string, TuningBinding?> resolve) => _schemes[scheme] = resolve;

    /// <summary>Gives a value a default that follows the game (e.g. a lighting preset's colour) instead of its value at start.</summary>
    public void SetDefault(string path, Func<Variant> @default)
    {
        _defaults[path] = @default;
        if (_ready && !State.SetDefault(path, @default))
            Problem($"SetDefault: the panel has no value {path}");
    }

    /// <summary>Gives a value's slider a travel and readout of its own (e.g. logarithmic). Call it before the panel opens.</summary>
    public void SetScale(string path, SliderScale scale) => _scales[path] = scale;

    /// <summary>Leaves values out of auto sections and the completeness check: uniforms that code drives.</summary>
    public void Exclude(IEnumerable<string> paths) => _excluded.UnionWith(paths);

    /// <summary>Puts a control in the header, after the title (e.g. a view toggle that is no tuned value).</summary>
    public void AddHeaderControl(Control control)
    {
        _headerControls.Add(control);
        if (_header != null)
            AddToHeader(control);
    }

    /// <summary>Called first in <see cref="_Ready"/>: the place for a subclass to configure the panel.</summary>
    protected virtual void Configure() { }

    // --- Lifecycle ------------------------------------------------------------

    public override void _Ready()
    {
        Configure();
        _root = !Root.IsEmpty ? GetNode(Root) : Owner ?? GetTree().CurrentScene;
        var errors = new List<string>();
        Spec = SpecPath.Length > 0 ? TuningSpec.Load(SpecPath, errors) : TuningSpec.Empty;
        if (SpecPath.Length == 0)
            errors.Add("no SpecPath set");
        foreach (string error in errors)
            Problem(error);
        if (ToggleAction != null && !ToggleAction.IsEmpty && !InputMap.HasAction(ToggleAction))
        {
            InputMap.AddAction(ToggleAction);
            InputMap.ActionAddEvent(ToggleAction, new InputEventKey { Keycode = ToggleKey });
        }
        _rows.CancelAction = CancelAction;
        Theme ??= TuningTheme.Create();
        Resolve();
        BuildFrame();
        State.ValueSet += path =>
        {
            if (!Visible)
                return;
            if (_conditionPaths.Contains(path))
                CallDeferred(MethodName.Rebuild);
            else if (_shown.TryGetValue(path, out var show))
                show(State.Value(path));
        };
        Visible = false;
        _ready = true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (ToggleAction != null && !ToggleAction.IsEmpty && @event.IsActionPressed(ToggleAction))
            SetOpen(!Visible);
        else if (Visible && @event.IsActionPressed(CancelAction))
            SetOpen(false);
        else
            return;
        GetViewport().SetInputAsHandled();
    }

    public override void _Input(InputEvent @event) => _rows.Input(@event);

    public override void _Process(double delta)
    {
        if (Visible)
            UpdateEnabled();
    }

    public override void _ExitTree() => Save();

    /// <summary>Shows or hides the panel, on <paramref name="tab"/> (a tab title, any case) if given.</summary>
    public void SetOpen(bool open, string? tab = null)
    {
        if (tab != null)
            _startTab = tab;
        Visible = open;
        OpenChanged?.Invoke(open);
        if (open)
            Rebuild();
        else
            Save();
    }

    private void Problem(string message)
    {
        _problems.Add(message);
        GD.PushWarning($"TuningPanel: {message}");
    }

    // --- Resolving the spec ------------------------------------------------------

    /// <summary>The binding of a path, or null when it leads nowhere.</summary>
    public TuningBinding? Bind(string path)
    {
        int colon = path.IndexOf(':');
        if (colon > 0 && _schemes.TryGetValue(path[..colon], out var resolve))
            return resolve(path[(colon + 1)..]);
        return TuningResolvers.Property(_root, path);
    }

    private void Resolve()
    {
        foreach (TuningRow row in Spec.Rows)
        {
            AddValue(row.Path, row.Saved);
            if (row.When != null)
            {
                AddValue(row.When.Path, saved: true);
                _conditionPaths.Add(row.When.Path);
            }
        }
        // Tabs' and sections' enabledWhen: polled while open (the value may change without the panel, see UpdateEnabled).
        foreach (TuningCondition condition in Spec.EnabledConditions)
            AddValue(condition.Path, saved: true);
        var placed = Spec.PlacedPaths.ToHashSet();
        foreach (string material in Spec.AutoPaths.Distinct())
        {
            var list = new List<(string, string, string)>();
            foreach (var (name, group, path) in Uniforms(material).Where(u => !placed.Contains(u.Path)))
            {
                if (AddValue(path, saved: true))
                    list.Add((group, path, name.Capitalize().ToLowerInvariant()));
            }
            _auto[material] = list;
        }
        var auto = Spec.AutoPaths.ToHashSet();
        foreach (string material in Spec.Complete.Where(m => !auto.Contains(m)).Distinct())
        {
            var missing = Uniforms(material).Select(u => u.Path).Where(p => !placed.Contains(p)).ToList();
            _unplaced[material] = missing.Where(p => AddValue(p, saved: true)).ToList();
        }
        foreach (var (path, @default) in _defaults)
        {
            if (!State.SetDefault(path, @default))
                Problem($"SetDefault: the panel has no value {path}");
        }
        foreach (TuningPresetSpec preset in Spec.Presets)
            foreach (string problem in State.AddPreset(preset))
                Problem(problem);
    }

    /// <summary>Adds a path's value to the state; false (and a problem) when it leads nowhere.</summary>
    private bool AddValue(string path, bool saved)
    {
        if (State.Has(path))
        {
            State.Add(path, State.Binding(path), saved);
            return true;
        }
        if (Bind(path) is not TuningBinding binding)
        {
            Problem($"{path} leads nowhere");
            return false;
        }
        State.Add(path, binding, saved);
        return true;
    }

    /// <summary>The uniforms of the material at <paramref name="material"/> that are not excluded, with their paths.</summary>
    private IEnumerable<(string Name, string Group, string Path)> Uniforms(string material)
    {
        if (TuningResolvers.Object(_root, material) is not ShaderMaterial { Shader: Shader shader })
        {
            Problem($"{material} is no ShaderMaterial with a shader");
            return Array.Empty<(string, string, string)>();
        }
        return TuningResolvers.Uniforms(shader)
            .Select(u => (u.Name, u.Group, Path: $"{material}:shader_parameter/{u.Name}"))
            .Where(u => !_excluded.Contains(u.Path));
    }

    /// <summary>Uniforms of <see cref="TuningSpec.Complete"/>'s materials that no row or auto section shows (on the "Other" tab).</summary>
    public IEnumerable<string> Unplaced => _unplaced.Values.SelectMany(p => p);

    // --- Building -----------------------------------------------------------------

    private void BuildFrame()
    {
        var frame = new PanelContainer
        {
            ThemeTypeVariation = FrameVariation,
            AnchorRight = 1f, AnchorBottom = 1f,
            // Wider than the node when the tabs need it, growing as the node does.
            GrowHorizontal = GrowHorizontal, GrowVertical = GrowVertical,
        };
        AddChild(frame);
        var layout = new VBoxContainer();
        frame.AddChild(layout);

        _header = new HBoxContainer();
        layout.AddChild(_header);
        _title = new Label
        {
            Text = Spec.Title, MouseFilter = MouseFilterEnum.Pass, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = TitleVariation,
            TooltipText = "Changes are kept for the next run; Copy values puts them on the clipboard, to make them the defaults",
        };
        _header.AddChild(_title);
        _presetList = new OptionButton { FocusMode = FocusModeEnum.None, TooltipText = "Preset: resets every value, then applies the preset's" };
        foreach (string preset in State.PresetNames)
            _presetList.AddItem(preset);
        _presetList.ItemSelected += i => ApplyPreset((int)i);
        _header.AddChild(_presetList);
        AddButton(_header, "Copy values", CopyValues);
        AddButton(_header, "Reset all", ResetToPreset);
        foreach (Control control in _headerControls)
            AddToHeader(control);
        // The close button ("✕"), always last in the header (header controls added later go before it, see AddToHeader).
        var close = new Button { Text = "✕", Flat = true, FocusMode = FocusModeEnum.None, TooltipText = "Close" };
        close.Pressed += () => SetOpen(false);
        _header.AddChild(close);

        // Every tab visible at once: the panel widens instead of scrolling the tab row.
        _tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill, ClipTabs = false };
        layout.AddChild(_tabs);
        // A tab bar has no per-tab colour: a disabled tab could not be selected, so a dimmed tab's title is drawn over instead.
        TabBar bar = _tabs.GetTabBar();
        bar.Draw += () =>
        {
            foreach (int tab in _dimmedTabs.Where(t => t < bar.TabCount))
                bar.DrawRect(bar.GetTabRect(tab), DimmedTabOverlay);
        };
    }

    /// <summary>After the title and the header controls added before.</summary>
    private void AddToHeader(Control control)
    {
        _header!.AddChild(control);
        _header.MoveChild(control, _headerControls.IndexOf(control) + 1);
    }

    private static void AddButton(Container parent, string text, Action action)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None };
        button.Pressed += action;
        parent.AddChild(button);
    }

    private void Rebuild()
    {
        if (_tabs == null)
            return;
        int selected = _tabs.CurrentTab;
        _presetList!.Select(State.Preset);
        _shown.Clear();
        _enabled.Clear();
        foreach (Node child in _tabs.GetChildren())
        {
            _tabs.RemoveChild(child);
            child.QueueFree();
        }

        foreach (TuningTab tab in Spec.Tabs)
        {
            VBoxContainer? page = null;
            foreach (TuningSection section in tab.Sections)
            {
                if (section.Auto != null)
                {
                    foreach (var group in _auto.GetValueOrDefault(section.Auto, new()).GroupBy(u => u.Group))
                    {
                        page ??= BeginTab(tab);
                        Enabled(BeginSection(page, group.Key.Length > 0 ? group.Key.Capitalize() : "General", folded: true), section.EnabledWhen);
                        foreach (var (_, path, label) in group)
                            AddRow(new TuningRow(path, label));
                    }
                    continue;
                }
                TuningRow[] rows = section.Rows.Where(r => State.Has(r.Path)).ToArray();
                if (rows.Length == 0)
                    continue;
                page ??= BeginTab(tab);
                Enabled(BeginSection(page, section.Title, section.Folded), section.EnabledWhen);
                foreach (TuningRow row in rows.Where(Shown))
                    AddRow(row);
            }
        }
        VBoxContainer? other = null;
        foreach (var (material, paths) in _unplaced.Where(u => u.Value.Count > 0))
        {
            other ??= BeginTab("Other");
            BeginSection(other, $"{material} (not in the layout)", folded: false);
            foreach (string path in paths)
                AddRow(new TuningRow(path, path[(path.LastIndexOf('/') + 1)..]));
        }
        _rows.FitLabels();

        if (_startTab != null)
        {
            int asked = Enumerable.Range(0, _tabs.GetTabCount()).FirstOrDefault(i => string.Equals(_tabs.GetTabTitle(i), _startTab, StringComparison.OrdinalIgnoreCase), -1);
            if (asked < 0)
                GD.PushWarning($"TuningPanel: no tab '{_startTab}'");
            else
                selected = asked;
            _startTab = null;
        }
        _tabs.CurrentTab = Mathf.Clamp(selected, 0, _tabs.GetTabCount() - 1);
        _dimmedTabs.Clear();
        UpdateEnabled(force: true);
    }

    /// <summary>Whether a row's condition holds (a row without one always shows).</summary>
    private bool Shown(TuningRow row) => Holds(row.When);

    /// <summary>Whether a condition holds (no condition, or one whose path leads nowhere, always does).</summary>
    private bool Holds(TuningCondition? condition) =>
        condition is null || !State.Has(condition.Path)
        || TuningValues.EqualApprox(State.Value(condition.Path), TuningValues.Convert(condition.Is, State.Type(condition.Path)));

    /// <summary>Notes a tab page or section with an <c>enabledWhen</c> for <see cref="UpdateEnabled"/>.</summary>
    private void Enabled(CanvasItem item, TuningCondition? when, int tab = -1)
    {
        if (when != null)
            _enabled.Add((item, when, tab));
    }

    /// <summary>
    /// Dims the tab pages and sections whose <c>enabledWhen</c> does not hold. Polled every frame while
    /// open: the value may be changed by the game without the panel (a key, a command line switch).
    /// </summary>
    private void UpdateEnabled(bool force = false)
    {
        bool tabsChanged = force;
        foreach (var (item, when, tab) in _enabled)
        {
            bool on = Holds(when);
            item.Modulate = on ? Colors.White : DimmedModulate;
            if (tab >= 0 && (on ? _dimmedTabs.Remove(tab) : _dimmedTabs.Add(tab)))
                tabsChanged = true;
        }
        if (tabsChanged)
            _tabs?.GetTabBar().QueueRedraw();
    }

    private VBoxContainer BeginTab(TuningTab tab)
    {
        VBoxContainer page = BeginTab(tab.Title);
        if (tab.EnabledWhen != null)
        {
            int index = _tabs!.GetTabCount() - 1;
            _tabs.GetTabBar().SetTabTooltip(index, $"Inactive while {tab.EnabledWhen.Path} is not {tab.EnabledWhen.Is}; its values still apply when it is.");
            Enabled(_tabs.GetChild<CanvasItem>(index), tab.EnabledWhen, index);
        }
        return page;
    }

    private VBoxContainer BeginTab(string title)
    {
        _tabTitle = title;
        var scroll = new ScrollContainer { Name = title, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(page);
        _tabs!.AddChild(scroll);
        _tabs.SetTabTitle(_tabs.GetTabCount() - 1, title);
        return page;
    }

    private FoldableContainer BeginSection(VBoxContainer page, string title, bool folded)
    {
        string key = $"{_tabTitle}/{title}";
        var fold = new FoldableContainer { Title = title, Folded = _folded.GetValueOrDefault(key, folded), FocusMode = FocusModeEnum.None };
        fold.FoldingChanged += isFolded => _folded[key] = isFolded;
        _rows.Section = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        fold.AddChild(_rows.Section);
        page.AddChild(fold);
        return fold;
    }

    private void AddRow(TuningRow row)
    {
        string path = row.Path;
        TuningBinding binding = State.Binding(path);
        Variant.Type type = State.Type(path);
        Variant value = State.Value(path);
        Variant reset = row.Default is Variant own ? TuningValues.Convert(own, type) : State.ResetTarget(path);
        string tooltip = row.Tooltip.Length > 0 ? $"{row.Tooltip}\n{path}" : path;
        var choices = row.Choices != null
            ? (Labels: row.Choices, Values: Enumerable.Range(0, row.Choices.Length).Select(i => (long)i).ToArray())
            : TuningValues.EnumChoices(binding.Hint, binding.HintString);
        string control = row.Control ?? type switch
        {
            Variant.Type.Color => "color",
            Variant.Type.Vector3 when binding.Hint == PropertyHint.ColorNoAlpha => "color",
            Variant.Type.Bool => "check",
            Variant.Type.Int or Variant.Type.Float when choices != null => "choice",
            Variant.Type.Int or Variant.Type.Float => "slider",
            _ => "",
        };
        void Set(Variant v) => State.Set(path, v);
        switch (control)
        {
            case "color":
            {
                Color Shown(Variant v) => TuningValues.ToColor(v) is Color c ? (row.Linear ? c.LinearToSrgb() : c) : Colors.Black;
                Color shownReset = Shown(reset);
                _rows.AddColor(row.Label, tooltip, Shown(value), () => shownReset, c => Set(row.Linear ? c.SrgbToLinear() : c), alpha: row.Alpha);
                break;
            }
            case "check":
            {
                Action<bool> show = _rows.AddCheck(row.Label, tooltip, IsOn(value), IsOn(reset), on => Set(type == Variant.Type.Bool ? on : on ? 1 : 0));
                _shown[path] = v => show(IsOn(v));
                break;
            }
            case "choice" when choices is { } choice:
                _rows.AddChoice(row.Label, tooltip, choice.Labels, choice.Values, value.AsInt64(), reset.AsInt64(), v => Set(v));
                break;
            case "slider":
            {
                TuningValues.Range hinted = TuningValues.SliderRange(binding.Hint, binding.HintString, reset.AsDouble());
                double step = row.Step ?? hinted.Step;
                if (type == Variant.Type.Int)
                    step = Math.Max(1, Math.Round(step));
                Action<double> show = _rows.AddSlider(row.Label, tooltip, row.Min ?? hinted.Min, row.Max ?? hinted.Max, step,
                    () => State.Value(path).AsDouble(), reset.AsDouble(), v => Set(v), _scales.GetValueOrDefault(path));
                _shown[path] = v => show(v.AsDouble());
                break;
            }
            default:
                Problem($"{path}: no control for a {type}{(row.Control != null ? $" as '{row.Control}'" : "")}");
                break;
        }
    }

    /// <summary>A check box's state: a bool, or a number other than 0 (a two-value enum).</summary>
    private static bool IsOn(Variant value) => value.VariantType == Variant.Type.Bool ? value.AsBool() : value.AsDouble() != 0;

    // --- Values -------------------------------------------------------------------

    /// <summary>Every value back to its default, the preset list to the first.</summary>
    public void ResetAll() => ApplyPreset(0);

    /// <summary>"Reset all": every value back to the picked preset's (its default where the preset has none).</summary>
    public void ResetToPreset() => ApplyPreset(State.Preset);

    /// <summary>Resets every value, then applies the preset's (an index into <see cref="TuningState.PresetNames"/>).</summary>
    public void ApplyPreset(int index)
    {
        State.ApplyPreset(index);
        if (Visible)
            Rebuild();
    }

    /// <summary>Applies the preset named (any case, '-' for ' '); false if there is none.</summary>
    public bool ApplyPreset(string name)
    {
        int index = State.PresetIndex(name);
        if (index < 0)
            return false;
        ApplyPreset(index);
        return true;
    }

    private void CopyValues()
    {
        string text = State.CopyText();
        DisplayServer.ClipboardSet(text);
        GD.Print(text);
    }

    /// <summary>Applies the values a previous run saved, if any (only with <see cref="Persist"/>).</summary>
    public virtual void LoadSaved()
    {
        if (!Persist)
            return;
        var config = new ConfigFile();
        if (config.Load(SavePath) == Error.Ok)
            State.ApplyValues(config);
    }

    /// <summary>Saves the changed values (with <see cref="Persist"/>); with none, removes the file.</summary>
    public void Save()
    {
        if (!Persist || !_ready)
            return;
        ConfigFile config = State.ChangedValues();
        if (config.GetSections().Length > 0)
        {
            Error error = config.Save(SavePath);
            if (error != Error.Ok)
                GD.PushWarning($"TuningPanel: could not save {SavePath}: {error}");
        }
        else if (FileAccess.FileExists(SavePath))
        {
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(SavePath));
        }
    }
}
