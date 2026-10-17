using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;

namespace Meadow;

/// <summary>
/// Live tuning overlay (F7). Tabs by topic, as laid out in <see cref="TuningLayout"/>:
/// collapsible sections of readable rows (hover a row for the uniform behind
/// it), mixing grass, ground and global settings where they belong together.
/// The flower and mote materials are listed whole, by shader uniform group;
/// grass or terrain uniforms the layout misses appear on an "Other" tab.
///
/// Each value has a default: the value in main.tscn as loaded, project.godot for
/// the globals, the current lighting preset for the sky. The preset list
/// (<see cref="TuningPresets"/>) resets everything, then applies the preset's values.
/// Each row has a reset button (lit while the value differs) back to the picked
/// preset's value, else the default; "Reset all" does it for every row. "Copy"
/// puts the values that differ from the defaults (the preset's too) on the
/// clipboard in .tscn / project.godot syntax, to make them the defaults.
/// Changed values are also saved to <see cref="SavePath"/> when the panel
/// closes and when the game exits, and loaded at startup (by
/// <see cref="SettingsMenu"/>, after the lighting preset), with the picked
/// preset; with every value at its default, closing clears the file. Automated runs skip both.
/// </summary>
public partial class TuningPanel : Control
{
    [Export] public GrassField Grass { get; set; } = null!;
    [Export] public GpuParticles3D Motes { get; set; } = null!;
    [Export] public Terrain Terrain { get; set; } = null!;
    [Export] public GrassField Flowers { get; set; } = null!;
    /// <summary>Its current lighting preset is the default of the sky colours.</summary>
    [Export] public SceneSettings Settings { get; set; } = null!;
    [Export] public GrassDistanceMarkers DistanceMarkers { get; set; } = null!;
    [Export] public CanopyShadow CanopyShadow { get; set; } = null!;
    [Export] public WindController Wind { get; set; } = null!;
    [Export] public CanopySim CanopySim { get; set; } = null!;

    public const string SavePath = "user://tuning.cfg";
    /// <summary>The saved file's section for the global shader parameters.</summary>
    public const string GlobalsSection = "shader_globals";
    /// <summary>The saved file's section for the environment properties.</summary>
    private const string EnvironmentSection = "environment";
    /// <summary>The saved file's entry for the picked preset (its name).</summary>
    private const string PanelSection = "tuning_panel", PresetKey = "preset";

    public readonly record struct Range(float Min, float Max, float Step);

    /// <summary>
    /// One tunable value with its default: <see cref="Section"/>/<see cref="Key"/> in
    /// the saved file, <see cref="Heading"/> and <see cref="CopyKey"/> where Copy puts it.
    /// A node setting also describes its own row: <see cref="Row"/> is its
    /// <see cref="NodeEntry"/> key in the layout (null: no row), a slider over
    /// <see cref="Slider"/> or, without one, a check box. Saving, Copy and Reset all
    /// go through the same description, so a setting cannot miss one of them.
    /// <see cref="Saved"/> false: another owner saves it (a player setting); the
    /// panel still shows, copies and resets it.
    /// </summary>
    private sealed record Tunable(string Section, string Key, string Heading, string CopyKey,
        Func<Variant> Get, Func<Variant> Default, Action<Variant> Set,
        string? Row = null, string Tooltip = "", (double Min, double Max, double Step)? Slider = null, bool Saved = true)
    {
        public bool Changed => !MaterialValues.EqualApprox(Get(), Default());
    }

    private readonly record struct UniformInfo(Variant.Type Type, PropertyHint Hint, string HintString);

    private TabContainer? _tabs;
    private CheckBox? _markers;
    private OptionButton? _presetList;
    /// <summary>Index into <see cref="TuningPresets.All"/> of the preset last picked.</summary>
    private int _preset;
    private VBoxContainer? _rows; // the section being filled
    private string _tabTitle = "";
    /// <summary>The node and project settings (<see cref="NodeTunables"/>), their defaults captured in <see cref="_Ready"/>.</summary>
    private List<Tunable> _nodeTunables = new();
    /// <summary>Environment properties of the layout as loaded (defaults unless a lighting preset sets them).</summary>
    private readonly Dictionary<string, Variant> _initialEnvironment = new();

    private Godot.Environment? Environment => Settings.WorldEnvironment.Environment;

    /// <summary>The current lighting preset's valley mist strength.</summary>
    private float ValleyMistDensityDefault => Settings.Lighting < Settings.Lightings.Count
        ? Settings.Lightings[Settings.Lighting].FogHeightDensity
        : 0f;
    /// <summary>Uniform values of each material as first seen (as loaded from main.tscn): the reset targets.</summary>
    private readonly Dictionary<ShaderMaterial, Dictionary<string, Variant>> _defaults = new();
    /// <summary>Folded state per "tab/section", kept across rebuilds.</summary>
    private readonly Dictionary<string, bool> _folded = new();

    private ShaderMaterial? GrassMaterial => Grass.GrassMaterial;
    private ShaderMaterial? TerrainMaterial => Terrain.TerrainMaterial;
    private ShaderMaterial? FlowerMaterial => Flowers.GrassMaterial;
    private ShaderMaterial? MoteMaterial => Motes.ProcessMaterial as ShaderMaterial;

    private ShaderMaterial? MaterialOf(TuningTarget target) => target switch
    {
        TuningTarget.Grass => GrassMaterial,
        TuningTarget.Terrain => TerrainMaterial,
        TuningTarget.Flowers => FlowerMaterial,
        _ => MoteMaterial,
    };

    private static readonly (TuningTarget Target, string Scene)[] Materials =
    {
        (TuningTarget.Grass, "Mat_grass"), (TuningTarget.Flowers, "Mat_flowers"),
        (TuningTarget.Terrain, "Mat_terrain"), (TuningTarget.Motes, "Mat_mote_process"),
    };

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (Environment is Godot.Environment env)
        {
            foreach (EnvironmentEntry entry in TuningLayout.Entries.OfType<EnvironmentEntry>())
                _initialEnvironment[entry.Property] = env.Get(entry.Property);
        }
        // Before anything can change them.
        foreach (var (target, _) in Materials)
            if (MaterialOf(target) is ShaderMaterial material)
                Defaults(material);
        _nodeTunables = NodeTunables().ToList();
        BuildFrame();
        // `-- --tune` starts with the panel open.
        Visible = false;
        if (CommandLine.Has("--tune"))
            CallDeferred(MethodName.SetOpen, true);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.ToggleTuning))
            return;
        SetOpen(!Visible);
        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree()
    {
        MouseCapture.SetCursorWanted(this, false);
        SaveTuning();
    }

    /// <summary>Shows or hides the panel; it keeps the cursor free while open.</summary>
    public void SetOpen(bool open)
    {
        Visible = open;
        MouseCapture.SetCursorWanted(this, open);
        if (open)
            Rebuild();
        else
            SaveTuning();
    }

    /// <summary>Slider range for a float uniform: its hint_range, else 0..2x its value.</summary>
    public static Range SliderRange(PropertyHint hint, string hintString, float value)
    {
        if (hint == PropertyHint.Range)
        {
            string[] parts = hintString.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2
                && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float min)
                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float max)
                && max > min)
            {
                float step = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float s) && s > 0f
                    ? s
                    : (max - min) / 1000f;
                return new Range(min, max, step);
            }
        }
        float span = Mathf.Max(Mathf.Abs(value) * 2f, 1f);
        return value < 0f ? new Range(-span, 0f, span / 1000f) : new Range(0f, span, span / 1000f);
    }

    /// <summary>Tunable uniforms of a shader (no textures), in declaration order, with the
    /// uniform group each belongs to ("" before the first group).</summary>
    public static List<(string Name, string Group)> TunableUniforms(Shader shader)
    {
        var list = new List<(string, string)>();
        string group = "";
        foreach (Variant entry in shader.GetShaderUniformList(true))
        {
            var info = entry.AsGodotDictionary();
            string name = info["name"].AsString();
            if (((PropertyUsageFlags)info["usage"].AsInt64() & (PropertyUsageFlags.Group | PropertyUsageFlags.Subgroup)) != 0)
                group = name;
            else if ((Variant.Type)info["type"].AsInt64() != Variant.Type.Object)
                list.Add((name, group));
        }
        return list;
    }

    // --- Building ------------------------------------------------------------

    private void BuildFrame()
    {
        Theme = UiTheme.Tuning;
        var panel = new PanelContainer
        {
            ThemeTypeVariation = UiTheme.OverlayPanel,
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0f, AnchorBottom = 1f,
            OffsetLeft = -560f, OffsetRight = -10f, OffsetTop = 10f, OffsetBottom = -80f,
            // Wider than 550 px when the tabs need it, growing to the left.
            GrowHorizontal = GrowDirection.Begin,
        };
        AddChild(panel);
        var layout = new VBoxContainer();
        panel.AddChild(layout);

        var header = new HBoxContainer();
        layout.AddChild(header);
        var title = new Label { Text = "Tuning", TooltipText = "F7 closes; changes are kept for your next run (Copy values to make them the scene defaults)", MouseFilter = MouseFilterEnum.Pass, SizeFlagsHorizontal = SizeFlags.ExpandFill, ThemeTypeVariation = UiTheme.Title };
        header.AddChild(title);
        // A view toggle for every tab, not a tuned value (also in the Esc menu).
        _markers = new CheckBox { Text = "distance markers", FocusMode = FocusModeEnum.None, TooltipText = "Grass distance markers" };
        _markers.Toggled += on => DistanceMarkers.Shown = on;
        header.AddChild(_markers);
        _presetList = new OptionButton { FocusMode = FocusModeEnum.None, TooltipText = "Preset: resets every value, then applies the preset's" };
        foreach (TuningPreset preset in TuningPresets.All)
            _presetList.AddItem(preset.Name);
        _presetList.ItemSelected += i => ApplyPreset((int)i);
        header.AddChild(_presetList);
        AddButton(header, "Copy values", CopyValues);
        AddButton(header, "Reset all", ResetToPreset);

        // Every tab visible at once: the panel widens instead of scrolling the tab row.
        _tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill, ClipTabs = false };
        layout.AddChild(_tabs);
    }

    private void AddButton(Container parent, string text, Action action)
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
        _markers!.SetPressedNoSignal(DistanceMarkers.Shown);
        _presetList!.Select(_preset);
        foreach (Node child in _tabs.GetChildren())
        {
            _tabs.RemoveChild(child);
            child.QueueFree();
        }

        foreach (TuningTab tab in TuningLayout.Tabs)
        {
            if (tab.AutoMaterial is TuningTarget auto && MaterialOf(auto) == null)
                continue;
            VBoxContainer page = BeginTab(tab.Title);
            foreach (TuningSection section in tab.Sections)
            {
                BeginSection(page, section.Title, section.Folded);
                foreach (TuningEntry entry in section.Entries)
                    AddEntry(entry);
            }
            if (tab.AutoMaterial is TuningTarget target && MaterialOf(target) is ShaderMaterial material)
                AddMaterialSections(page, target, material);
        }
        AddUnplaced();

        _tabs.CurrentTab = Mathf.Clamp(selected, 0, _tabs.GetTabCount() - 1);
    }

    private VBoxContainer BeginTab(string title)
    {
        _tabTitle = title;
        var scroll = new ScrollContainer { Name = title, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(page);
        _tabs!.AddChild(scroll);
        return page;
    }

    private void BeginSection(VBoxContainer page, string title, bool folded)
    {
        string key = $"{_tabTitle}/{title}";
        var fold = new FoldableContainer { Title = title, Folded = _folded.GetValueOrDefault(key, folded), FocusMode = FocusModeEnum.None };
        fold.FoldingChanged += isFolded => _folded[key] = isFolded;
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        fold.AddChild(_rows);
        page.AddChild(fold);
    }

    /// <summary>Every uniform of a material (bar the untunable ones), one folded section per uniform group.</summary>
    private void AddMaterialSections(VBoxContainer page, TuningTarget target, ShaderMaterial material)
    {
        if (material.Shader is not Shader shader)
            return;
        IReadOnlyCollection<string> skip = TuningLayout.Untunable(target);
        var placed = TuningLayout.PlacedUniforms(target).ToHashSet(); // already in the tab's own sections
        foreach (var group in TunableUniforms(shader).Where(u => !skip.Contains(u.Name) && !placed.Contains(u.Name)).GroupBy(u => u.Group))
        {
            BeginSection(page, group.Key.Length > 0 ? group.Key.Capitalize() : "General", folded: true);
            foreach (var (name, _) in group)
                AddUniformRow(target, material, name, name.Capitalize().ToLowerInvariant());
        }
    }

    /// <summary>Grass and terrain uniforms the layout misses, so a new uniform is never hidden.</summary>
    private void AddUnplaced()
    {
        VBoxContainer? page = null;
        foreach (TuningTarget target in new[] { TuningTarget.Grass, TuningTarget.Terrain })
        {
            if (MaterialOf(target) is not ShaderMaterial { Shader: Shader shader } material)
                continue;
            var placed = TuningLayout.PlacedUniforms(target).ToHashSet();
            IReadOnlyCollection<string> skip = TuningLayout.Untunable(target);
            string[] missing = TunableUniforms(shader).Select(u => u.Name).Where(n => !placed.Contains(n) && !skip.Contains(n)).ToArray();
            if (missing.Length == 0)
                continue;
            page ??= BeginTab("Other");
            BeginSection(page, $"{target} (not in TuningLayout)", folded: false);
            foreach (string name in missing)
                AddUniformRow(target, material, name, name);
        }
    }

    private void AddEntry(TuningEntry entry)
    {
        switch (entry)
        {
            case UniformEntry u when MaterialOf(u.Target) is ShaderMaterial material:
                AddUniformRow(u.Target, material, u.Name, u.Label);
                break;
            case GlobalFloatEntry g:
                AddSliderRow(g.Label, g.Name, g.Min, g.Max, g.Step, () => ShaderGlobals.Get(g.Name).AsDouble(),
                    RowDefault(GlobalsSection, g.Name, ShaderGlobals.ProjectValue(g.Name)).AsDouble(), v => ShaderGlobals.Set(g.Name, (float)v));
                break;
            case GlobalColorEntry c:
                AddColorRow(c.Label, c.Name, PickerColor(c, ShaderGlobals.Get(c.Name)), () => PickerColor(c, RowDefault(GlobalsSection, c.Name, GlobalColorDefault(c))),
                    color => ShaderGlobals.Set(c.Name, GlobalColorValue(c, color)));
                break;
            case EnvironmentEntry e when Environment is Godot.Environment env:
                AddEnvironmentRow(e, env);
                break;
            case NodeEntry n when _nodeTunables.Find(t => t.Row == n.Key) is Tunable tunable:
                AddNodeRow(n.Label, tunable);
                break;
        }
    }

    private void AddNodeRow(string label, Tunable tunable)
    {
        Variant initial = RowDefault(tunable.Section, tunable.Key, tunable.Default());
        if (tunable.Slider is (double min, double max, double step))
            AddSliderRow(label, tunable.Tooltip, min, max, step, () => tunable.Get().AsDouble(), initial.AsDouble(), v => tunable.Set(v));
        else
            AddCheckRow(label, tunable.Tooltip, tunable.Get().AsBool(), initial.AsBool(), on => tunable.Set(on));
    }

    /// <summary>What a row's reset button goes back to: the picked preset's value, else <paramref name="fallback"/> (the default).</summary>
    private Variant RowDefault(string section, string key, Variant fallback) =>
        TuningPresets.All[_preset].TryGet(section, key, out Variant value) ? value : fallback;

    // --- Rows ----------------------------------------------------------------

    private HBoxContainer AddRow(string label, string tooltip)
    {
        var row = new HBoxContainer();
        var text = new Label { Text = label, CustomMinimumSize = new Vector2(170f, 0f), ClipText = true, TooltipText = tooltip, MouseFilter = MouseFilterEnum.Pass };
        row.AddChild(text);
        _rows!.AddChild(row);
        return row;
    }

    /// <summary>The row's reset button: enabled while the value differs from its default.</summary>
    private Button AddResetButton(HBoxContainer row, Action reset)
    {
        var button = new Button { Text = "↺", TooltipText = "Reset to default", FocusMode = FocusModeEnum.None, Flat = true };
        button.Pressed += reset;
        row.AddChild(button);
        return button;
    }

    private void AddSliderRow(string label, string tooltip, double min, double max, double step, Func<double> current, double initial, Action<double> changed)
    {
        HBoxContainer row = AddRow(label, tooltip);
        double value = current();
        var slider = new HSlider
        {
            MinValue = Math.Min(min, Math.Min(value, initial)), MaxValue = Math.Max(max, Math.Max(value, initial)), Step = step, Value = value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
            Scrollable = false, // the wheel scrolls the page, not the slider under the cursor
        };
        // Click the number to type one.
        var readout = new Button
        {
            Text = Format((float)value, step), CustomMinimumSize = new Vector2(56f, 0f), Alignment = HorizontalAlignment.Right,
            Flat = true, FocusMode = FocusModeEnum.None, TooltipText = "Click to type a value", MouseDefaultCursorShape = CursorShape.Ibeam,
        };
        row.AddChild(slider);
        row.AddChild(readout);
        Button reset = null!;
        // Sets the value exactly: the slider snaps to its step, a reset or typed value need not.
        void SetExactly(double v)
        {
            slider.MinValue = Math.Min(slider.MinValue, v);
            slider.MaxValue = Math.Max(slider.MaxValue, v);
            slider.SetValueNoSignal(v);
            changed(v);
            readout.Text = Format((float)v, step);
            reset.Disabled = Mathf.IsEqualApprox(v, initial);
        }
        reset = AddResetButton(row, () => SetExactly(initial));
        reset.Disabled = Mathf.IsEqualApprox(value, initial);
        slider.ValueChanged += v =>
        {
            changed(v);
            readout.Text = Format((float)v, step);
            reset.Disabled = Mathf.IsEqualApprox(v, initial);
        };
        readout.Pressed += () => EditNumber(readout, current(), step, SetExactly);
    }

    /// <summary>
    /// Swaps a slider's readout for a text field holding the value. Enter or
    /// clicking elsewhere applies a valid number (an invalid one is dropped),
    /// Esc discards it.
    /// </summary>
    private void EditNumber(Button readout, double value, double step, Action<double> apply)
    {
        var edit = new LineEdit
        {
            Text = Format((float)value, step), CustomMinimumSize = readout.Size, Alignment = HorizontalAlignment.Right,
            SelectAllOnFocus = true, CaretBlink = true,
        };
        readout.AddSibling(edit);
        readout.Visible = false;
        bool done = false;
        void Finish(bool accept)
        {
            if (done)
                return;
            done = true;
            if (accept && ParseNumber(edit.Text) is double typed)
                apply(typed);
            readout.Visible = true;
            _numberEdit = null;
            edit.QueueFree();
        }
        edit.TextSubmitted += _ => Finish(true);
        edit.FocusExited += () => Finish(true);
        edit.GuiInput += e =>
        {
            if (e.IsActionPressed(InputActions.PauseMenu))
            {
                edit.AcceptEvent(); // Esc: closes the field, not the panel
                Finish(false);
            }
        };
        _numberEdit = edit;
        edit.GrabFocus();
    }

    /// <summary>The open number field, if any: a click outside it applies it.</summary>
    private LineEdit? _numberEdit;

    public override void _Input(InputEvent @event)
    {
        // Clicks on unfocusable controls (sliders, the page) would not take the focus away.
        if (_numberEdit is LineEdit edit && @event is InputEventMouseButton { Pressed: true } click
            && !edit.GetGlobalRect().HasPoint(click.Position))
            edit.ReleaseFocus();
    }

    /// <summary>A typed number: invariant, a decimal comma also accepted; null unless finite.</summary>
    public static double? ParseNumber(string text)
    {
        text = text.Trim();
        if (text.Contains(',') && text.Contains('.'))
            return null;
        return double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v)
            ? v
            : null;
    }

    private void AddColorRow(string label, string tooltip, Color value, Func<Color> initial, Action<Color> changed)
    {
        HBoxContainer row = AddRow(label, tooltip);
        var picker = new ColorPickerButton { Color = value, EditAlpha = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 22f) };
        row.AddChild(picker);
        Button reset = null!;
        reset = AddResetButton(row, () =>
        {
            picker.Color = initial(); // does not emit ColorChanged
            changed(picker.Color);
            reset.Disabled = true;
        });
        reset.Disabled = value.IsEqualApprox(initial());
        picker.ColorChanged += c =>
        {
            changed(c);
            reset.Disabled = c.IsEqualApprox(initial());
        };
    }

    private void AddCheckRow(string label, string tooltip, bool value, bool initial, Action<bool> changed)
    {
        HBoxContainer row = AddRow(label, tooltip);
        var check = new CheckBox { ButtonPressed = value, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(check);
        Button reset = AddResetButton(row, () => check.ButtonPressed = initial);
        reset.Disabled = value == initial;
        check.Toggled += on =>
        {
            changed(on);
            reset.Disabled = on == initial;
        };
    }

    /// <summary>A dropdown over <paramref name="choices"/> (an enum uniform: index = value).</summary>
    private void AddChoiceRow(string label, string tooltip, string[] choices, int value, int initial, Action<int> changed)
    {
        HBoxContainer row = AddRow(label, tooltip);
        var list = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (string choice in choices)
            list.AddItem(choice.Trim());
        list.Selected = value;
        row.AddChild(list);
        Button reset = null!;
        reset = AddResetButton(row, () =>
        {
            list.Selected = initial;
            changed(initial);
            reset.Disabled = true;
        });
        reset.Disabled = value == initial;
        list.ItemSelected += i =>
        {
            changed((int)i);
            reset.Disabled = i == initial;
        };
    }

    private void AddUniformRow(TuningTarget target, ShaderMaterial material, string name, string label)
    {
        if (material.Shader is not Shader shader || !Defaults(material).TryGetValue(name, out Variant initial)
            || Info(shader, name) is not UniformInfo info)
            return;
        string scene = Materials.First(m => m.Target == target).Scene;
        initial = RowDefault(scene, name, initial);
        string tooltip = $"{name}  ({scene})";
        Variant value = MaterialValues.Value(material, name);
        switch (info.Type)
        {
            case Variant.Type.Float:
            {
                Range range = SliderRange(info.Hint, info.HintString, (float)initial.AsDouble());
                AddSliderRow(label, tooltip, range.Min, range.Max, range.Step, () => MaterialValues.Value(material, name).AsDouble(),
                    initial.AsDouble(), v => material.SetShaderParameter(name, (float)v));
                break;
            }
            case Variant.Type.Color:
            case Variant.Type.Vector3 when info.Hint == PropertyHint.ColorNoAlpha:
                AddColorRow(label, tooltip, MaterialValues.ToColor(value), () => MaterialValues.ToColor(initial),
                    c => material.SetShaderParameter(name, info.Type == Variant.Type.Color ? c : new Vector3(c.R, c.G, c.B)));
                break;
            case Variant.Type.Bool:
                AddCheckRow(label, tooltip, value.AsBool(), initial.AsBool(), on => material.SetShaderParameter(name, on));
                break;
            case Variant.Type.Int when info.Hint == PropertyHint.Enum:
                AddChoiceRow(label, tooltip, info.HintString.Split(','), (int)value.AsInt64(), (int)initial.AsInt64(),
                    i => material.SetShaderParameter(name, i));
                break;
            case Variant.Type.Int:
            {
                Range range = SliderRange(info.Hint, info.HintString, initial.AsInt64());
                AddSliderRow(label, tooltip, range.Min, range.Max, Math.Max(1.0, Math.Round(range.Step)), () => MaterialValues.Value(material, name).AsInt64(),
                    initial.AsInt64(), v => material.SetShaderParameter(name, (int)Math.Round(v)));
                break;
            }
        }
    }

    // --- Values --------------------------------------------------------------

    private static UniformInfo? Info(Shader shader, string name)
    {
        foreach (Variant entry in shader.GetShaderUniformList())
        {
            var info = entry.AsGodotDictionary();
            if (info["name"].AsString() == name)
                return new UniformInfo((Variant.Type)info["type"].AsInt64(), (PropertyHint)info["hint"].AsInt64(), info["hint_string"].AsString());
        }
        return null;
    }

    /// <summary>The material's uniform values as first seen, captured on the first call.</summary>
    private Dictionary<string, Variant> Defaults(ShaderMaterial material)
    {
        if (_defaults.TryGetValue(material, out var defaults))
            return defaults;
        defaults = new Dictionary<string, Variant>();
        if (material.Shader is Shader shader)
        {
            foreach (var (name, _) in TunableUniforms(shader))
                defaults[name] = MaterialValues.Value(material, name);
        }
        _defaults[material] = defaults;
        return defaults;
    }

    /// <summary>The layout's environment entries, <c>fog_mode</c> first: setting it resets the density.</summary>
    private static IEnumerable<EnvironmentEntry> EnvironmentEntries =>
        TuningLayout.Entries.OfType<EnvironmentEntry>().OrderBy(e => e.Property == FogMode ? 0 : 1);

    private const string FogMode = "fog_mode";

    /// <summary>The distance-fog density while depth fog is on, to restore when it goes off.</summary>
    private float? _distanceFogDensity;

    /// <summary>
    /// Sets an environment property. Godot resets <c>fog_density</c> whenever
    /// <c>fog_mode</c> is set (to 1.0, the depth fog's full amount), even to the
    /// mode it already has: so the mode is only set when it changes, and the
    /// distance-fog density comes back when depth fog goes off. The fog rows
    /// are rebuilt, since the density means something else in each mode.
    /// </summary>
    private void SetEnvironment(Godot.Environment env, string property, Variant value)
    {
        if (property != FogMode)
        {
            env.Set(property, value);
            return;
        }
        if (env.Get(property).AsInt64() == value.AsInt64())
            return;
        bool depth = value.AsInt64() != 0;
        if (depth)
            _distanceFogDensity = env.FogDensity;
        env.Set(property, value);
        if (!depth && _distanceFogDensity is float density)
            env.FogDensity = density;
        if (Visible)
            CallDeferred(MethodName.Rebuild);
    }

    /// <summary>The current lighting preset's value for the properties it sets, else the scene's.</summary>
    private Variant EnvironmentDefault(EnvironmentEntry entry)
    {
        if (Array.IndexOf(LightingPreset.EnvironmentProperties, entry.Property) >= 0
            && Settings.Lighting < Settings.Lightings.Count)
            return Settings.Lightings[Settings.Lighting].EnvironmentValue(entry.Property);
        return _initialEnvironment.GetValueOrDefault(entry.Property);
    }

    private void AddEnvironmentRow(EnvironmentEntry entry, Godot.Environment env)
    {
        Variant value = env.Get(entry.Property);
        string tooltip = $"{entry.Property}  (Env_main)";
        // In depth fog, the density is the fog amount where the fog is full (0..1).
        bool depthDensity = entry.Property == "fog_density" && env.FogMode == Godot.Environment.FogModeEnum.Depth;
        Variant initial = RowDefault(EnvironmentSection, entry.Property, EnvironmentDefault(entry));
        switch (value.VariantType)
        {
            case Variant.Type.Float when depthDensity:
                AddSliderRow("amount when full", tooltip, 0, 1, 0.01, () => env.FogDensity, 1, v => env.FogDensity = (float)v);
                break;
            case Variant.Type.Float:
                AddSliderRow(entry.Label, tooltip, entry.Min, entry.Max, entry.Step, () => env.Get(entry.Property).AsDouble(),
                    initial.AsDouble(), v => SetEnvironment(env, entry.Property, v));
                break;
            case Variant.Type.Bool:
                AddCheckRow(entry.Label, tooltip, value.AsBool(), initial.AsBool(), on => SetEnvironment(env, entry.Property, on));
                break;
            case Variant.Type.Int when entry.Choices != null:
                AddChoiceRow(entry.Label, tooltip, entry.Choices, (int)value.AsInt64(), (int)initial.AsInt64(), i => SetEnvironment(env, entry.Property, i));
                break;
            case Variant.Type.Int: // a two-value enum, such as fog_mode
                AddCheckRow(entry.Label, tooltip, value.AsInt64() != 0, initial.AsInt64() != 0, on => SetEnvironment(env, entry.Property, on ? 1 : 0));
                break;
            case Variant.Type.Color:
                AddColorRow(entry.Label, tooltip, value.AsColor(), () => initial.AsColor(), c => SetEnvironment(env, entry.Property, c));
                break;
        }
    }

    /// <summary>A colour global as the picker shows it: sRGB.</summary>
    private static Color PickerColor(GlobalColorEntry entry, Variant value) =>
        entry.Linear ? MaterialValues.ToColor(value).LinearToSrgb() : MaterialValues.ToColor(value);

    /// <summary>A picked (sRGB) colour as the global stores it.</summary>
    private static Vector3 GlobalColorValue(GlobalColorEntry entry, Color picked)
    {
        Color c = entry.Linear ? picked.SrgbToLinear() : picked;
        return new Vector3(c.R, c.G, c.B);
    }

    private Variant GlobalColorDefault(GlobalColorEntry entry)
    {
        if (!entry.FromLightingPreset || Settings.Lighting >= Settings.Lightings.Count)
            return ShaderGlobals.ProjectValue(entry.Name);
        LightingPreset preset = Settings.Lightings[Settings.Lighting];
        return entry.Name switch
        {
            "sky_zenith_color" => preset.SkyZenith,
            "sky_horizon_color" => preset.SkyHorizon,
            "sky_sunset_color" => preset.SkySunset,
            _ => ShaderGlobals.ProjectValue(entry.Name),
        };
    }

    /// <summary>Every value back to its default (see the class summary), the preset list to the first.</summary>
    internal void ResetAll() => ApplyPreset(0);

    /// <summary>"Reset all": every value back to the picked preset's (its default where the preset has none).</summary>
    internal void ResetToPreset() => ApplyPreset(_preset);

    /// <summary>Resets every value, then applies the preset's (an index into <see cref="TuningPresets.All"/>).</summary>
    internal void ApplyPreset(int index)
    {
        ResetValues();
        _preset = Mathf.Clamp(index, 0, TuningPresets.All.Length - 1);
        ApplyValues(TuningPresets.All[_preset].ToConfig(), includePlayerSettings: true);
        Rebuild();
    }

    private void ResetValues()
    {
        foreach (var (target, _) in Materials)
        {
            if (MaterialOf(target) is not ShaderMaterial material)
                continue;
            foreach (var (name, value) in Defaults(material))
                material.SetShaderParameter(name, value);
        }
        foreach (Tunable tunable in _nodeTunables)
            tunable.Set(tunable.Default());
        foreach (GlobalFloatEntry entry in TuningLayout.Entries.OfType<GlobalFloatEntry>())
            ShaderGlobals.Reset(entry.Name);
        if (Environment is Godot.Environment env)
        {
            foreach (EnvironmentEntry entry in EnvironmentEntries)
                SetEnvironment(env, entry.Property, EnvironmentDefault(entry));
        }
        foreach (GlobalColorEntry entry in TuningLayout.Entries.OfType<GlobalColorEntry>())
            ShaderGlobals.Set(entry.Name, GlobalColorDefault(entry));
    }

    /// <summary>Every tunable value: material uniforms, node settings, the roughness limiter and the globals.</summary>
    private IEnumerable<Tunable> Tunables()
    {
        foreach (var (target, scene) in Materials)
        {
            if (MaterialOf(target) is not ShaderMaterial { Shader: not null } material)
                continue;
            IReadOnlyCollection<string> skip = TuningLayout.Untunable(target);
            foreach (var (name, initial) in Defaults(material))
            {
                if (!skip.Contains(name))
                    yield return new Tunable(scene, name, $"; {scene} (main.tscn sub_resource)", $"shader_parameter/{name} = ",
                        () => MaterialValues.Value(material, name), () => initial, v => material.SetShaderParameter(name, v));
            }
        }
        foreach (Tunable tunable in _nodeTunables)
            yield return tunable;
        if (Environment is Godot.Environment environment)
        {
            const string heading = "; Env_main (main.tscn sub_resource; fog colour, density and height: the lighting preset)";
            foreach (EnvironmentEntry entry in EnvironmentEntries)
                yield return new Tunable(EnvironmentSection, entry.Property, heading, $"{entry.Property} = ",
                    () => environment.Get(entry.Property), () => EnvironmentDefault(entry), v => SetEnvironment(environment, entry.Property, v));
        }
        const string globals = "; project.godot [shader_globals]";
        foreach (GlobalColorEntry entry in TuningLayout.Entries.OfType<GlobalColorEntry>())
            yield return new Tunable(GlobalsSection, entry.Name, globals, $"{entry.Name} = ",
                () => ShaderGlobals.Get(entry.Name), () => GlobalColorDefault(entry), v => ShaderGlobals.Set(entry.Name, v));
        foreach (GlobalFloatEntry entry in TuningLayout.Entries.OfType<GlobalFloatEntry>())
            yield return new Tunable(GlobalsSection, entry.Name, globals, $"{entry.Name} = ",
                () => ShaderGlobals.Get(entry.Name), () => ShaderGlobals.ProjectValue(entry.Name), v => ShaderGlobals.Set(entry.Name, (float)v.AsDouble()));
    }

    /// <summary>
    /// The settings of the scene's nodes and the roughness limiter. Their default is
    /// the value as loaded (captured as this is enumerated), the lighting preset's for
    /// the valley mist density and project.godot's for the limiter.
    /// </summary>
    private IEnumerable<Tunable> NodeTunables()
    {
        var fields = new (GrassField Field, double MaxDensity, string DensityRow, string? CardHeightRow, string? ShadowRow)[]
        {
            (Grass, 200, TuningLayout.GrassDensity, null, TuningLayout.GrassShadowDistance),
            (Flowers, 5, TuningLayout.FlowerDensity, TuningLayout.FlowerCardHeight, null),
        };
        foreach (var (field, maxDensity, densityRow, cardHeightRow, shadowRow) in fields)
        {
            string heading = $"; {field.Name} node (main.tscn)";
            yield return new Tunable(field.Name, "BladesPerSquareMeter", heading, "BladesPerSquareMeter = ",
                () => field.BladesPerSquareMeter, Loaded(field.BladesPerSquareMeter),
                Rebuilding(field, () => field.BladesPerSquareMeter, v => field.BladesPerSquareMeter = v),
                densityRow, $"{field.Name}.BladesPerSquareMeter", (0, maxDensity, maxDensity / 1000));
            yield return new Tunable(field.Name, "CardHeight", heading, "CardHeight = ",
                () => field.CardHeight, Loaded(field.CardHeight),
                Rebuilding(field, () => field.CardHeight, v => field.CardHeight = v),
                cardHeightRow, $"{field.Name}.CardHeight", (0.1, 2, 0.025));
            // Measured against each chunk's nearest point, so it acts in chunk steps (ChunkSize).
            yield return new Tunable(field.Name, "ShadowCastingDistance", heading, "ShadowCastingDistance = ",
                () => field.ShadowCastingDistance, Loaded(field.ShadowCastingDistance),
                v => { field.ShadowCastingDistance = (float)v.AsDouble(); field.ForceUpdate(); },
                shadowRow, $"{field.Name}.ShadowCastingDistance", (0, 60, 1));
        }
        const string grassHeading = "; Grass node (main.tscn)";
        yield return new Tunable(Grass.Name, "NearDensityFadeStart", grassHeading, "NearDensityFadeStart = ",
            () => Grass.NearDensityFadeStart, Loaded(Grass.NearDensityFadeStart),
            Rebuilding(Grass, () => Grass.NearDensityFadeStart, v => Grass.NearDensityFadeStart = v),
            TuningLayout.GrassNearFadeStart, "Grass.NearDensityFadeStart: the near density boost starts to blend out here", (0, 32, 0.5));
        yield return new Tunable(Grass.Name, "NearDensityFadeEnd", grassHeading, "NearDensityFadeEnd = ",
            () => Grass.NearDensityFadeEnd, Loaded(Grass.NearDensityFadeEnd),
            Rebuilding(Grass, () => Grass.NearDensityFadeEnd, v => Grass.NearDensityFadeEnd = v),
            TuningLayout.GrassNearFadeEnd, "Grass.NearDensityFadeEnd: back to the base density from here", (0, 32, 0.5));
        const string motesHeading = "; Motes node (main.tscn)";
        yield return new Tunable("Motes", "amount", motesHeading, "amount = ",
            () => Motes.Amount, Loaded(Motes.Amount), v => Motes.Amount = Mathf.Max(1, (int)v.AsInt64()),
            TuningLayout.MoteCount, "Motes.amount", (0, 20000, 100));
        yield return new Tunable("Motes", "lifetime", motesHeading, "lifetime = ",
            () => Motes.Lifetime, Loaded(Motes.Lifetime), v => Motes.Lifetime = v.AsDouble(),
            TuningLayout.MoteLifetime, "Motes.lifetime", (1, 40, 0.5));
        const string canopyHeading = "; CanopySun node (main.tscn)";
        yield return new Tunable("CanopyShadow", "Enabled", canopyHeading, "Enabled = ",
            () => CanopyShadow.Enabled, Loaded(CanopyShadow.Enabled), v => CanopyShadow.Enabled = v.AsBool(),
            TuningLayout.CanopyShadowOn, "CanopyShadow.Enabled: the canopy shadows the sun");
        yield return new Tunable("CanopyShadow", "DepthShadow", canopyHeading, "DepthShadow = ",
            () => CanopyShadow.DepthShadow, Loaded(CanopyShadow.DepthShadow), v => CanopyShadow.DepthShadow = v.AsBool(),
            TuningLayout.CanopyDepthShadow, "CanopyShadow.DepthShadow: shadow from the depth in the canopy (light()); off: a second sun with a shadow map");
        yield return new Tunable("CanopyShadow", "Factor", canopyHeading, "Factor = ",
            () => CanopyShadow.Factor, Loaded(CanopyShadow.Factor), v => CanopyShadow.Factor = (float)v.AsDouble(),
            TuningLayout.CanopyShadowFactor, "CanopyShadow.Factor: share of the sun the canopy's shadow takes", (0, 1, 0.01));
        yield return new Tunable("CanopyShadow", "FadeEnd", canopyHeading, "FadeEnd = ",
            () => CanopyShadow.FadeEnd, Loaded(CanopyShadow.FadeEnd), v => CanopyShadow.FadeEnd = (float)v.AsDouble(),
            TuningLayout.CanopyShadowEnd, "CanopyShadow.FadeEnd: the canopy caster is gone at this distance (terrain canopy_shadow_end)", (0, 100, 0.5));
        yield return new Tunable("CanopyShadow", "SingleCascade", canopyHeading, "SingleCascade = ",
            () => CanopyShadow.SingleCascade, Loaded(CanopyShadow.SingleCascade), v => CanopyShadow.SingleCascade = v.AsBool(),
            TuningLayout.CanopySingleCascade, "CanopyShadow.SingleCascade: one shadow cascade (two end the shadow at a tenth of the range)");
        // Godot's defaults (0.1, 1.0) swallow the ~0.5 m gap between the canopy and the ground.
        yield return new Tunable("CanopyShadow", "shadow_bias", canopyHeading, "shadow_bias = ",
            () => CanopyShadow.ShadowBias, Loaded(CanopyShadow.ShadowBias), v => CanopyShadow.ShadowBias = (float)v.AsDouble(),
            TuningLayout.CanopyBias, "CanopySun.shadow_bias", (0, 0.2, 0.005));
        yield return new Tunable("CanopyShadow", "shadow_normal_bias", canopyHeading, "shadow_normal_bias = ",
            () => CanopyShadow.ShadowNormalBias, Loaded(CanopyShadow.ShadowNormalBias), v => CanopyShadow.ShadowNormalBias = (float)v.AsDouble(),
            TuningLayout.CanopyNormalBias, "CanopySun.shadow_normal_bias", (0, 2, 0.05));
        yield return new Tunable("SceneSettings", "ValleyMist", "; SceneSettings node (main.tscn)", "ValleyMist = ",
            () => Settings.ValleyMist, Loaded(Settings.ValleyMist), v => Settings.ValleyMist = v.AsBool(),
            TuningLayout.ValleyMist, "SceneSettings.ValleyMist");
        yield return new Tunable("SceneSettings", "ValleyMistDensity", "; the lighting preset (golden hour: Env_main fog_height_density)",
            "fog_height_density = ", () => Settings.ValleyMistDensity, () => ValleyMistDensityDefault,
            v => Settings.ValleyMistDensity = (float)v.AsDouble(),
            TuningLayout.ValleyMistDensity, "fog_height_density while the mist is on (lighting preset)", (0, 0.1, 0.001));
        const string windHeading = "; Wind node (main.tscn)";
        // A player setting: the pause menu saves it.
        yield return new Tunable("Wind", "Strength", windHeading, "Strength = ",
            () => Wind.Strength, Loaded(Wind.Strength), v => Wind.Strength = (float)v.AsDouble(),
            TuningLayout.WindStrength, "Wind.Strength: how hard the wind blows (the pause menu's Wind, saved with the player settings)",
            (0, WindController.MaxStrength, 0.05), Saved: false);
        yield return new Tunable("Wind", "Speed", windHeading, "Speed = ",
            () => Wind.Speed, Loaded(Wind.Speed), v => Wind.Speed = (float)v.AsDouble(),
            TuningLayout.WindSpeed, "Wind.Speed: how fast the gusts travel across the field", (0, 30, 0.1));
        yield return new Tunable("Wind", "Scale", windHeading, "Scale = ",
            () => Wind.Scale, Loaded(Wind.Scale), v => Wind.Scale = (float)v.AsDouble(),
            TuningLayout.WindScale, "Wind.Scale: noise texture repeats per metre across the wind (smaller: larger gusts; 0.011 is one tile per 91 m)", (0.001, 0.05, 0.0005));
        yield return new Tunable("Wind", "DirectionDegrees", windHeading, "DirectionDegrees = ",
            () => Wind.DirectionDegrees, Loaded(Wind.DirectionDegrees), v => Wind.DirectionDegrees = (float)v.AsDouble(),
            TuningLayout.WindDirection, "Wind.DirectionDegrees: mean direction the wind blows towards", (-180, 180, 1));
        yield return new Tunable("Wind", "DirectionWanderDegrees", windHeading, "DirectionWanderDegrees = ",
            () => Wind.DirectionWanderDegrees, Loaded(Wind.DirectionWanderDegrees), v => Wind.DirectionWanderDegrees = (float)v.AsDouble(),
            TuningLayout.WindWander, "Wind.DirectionWanderDegrees: how far the direction slowly swings either side", (0, 90, 1));
        yield return new Tunable("Wind", "Breathing", windHeading, "Breathing = ",
            () => Wind.Breathing, Loaded(Wind.Breathing), v => Wind.Breathing = (float)v.AsDouble(),
            TuningLayout.WindBreathing, "Wind.Breathing: how much the strength swells and fades over time", (0, 1, 0.05));
        Tunable WindFloat(string property, Func<float> get, Action<float> set, string row, string tooltip, (double, double, double) slider)
        {
            float loaded = get();
            return new Tunable("Wind", property, windHeading, $"{property} = ", () => get(), () => loaded,
                v => set((float)v.AsDouble()), row, $"Wind.{property}: {tooltip}", slider);
        }
        yield return WindFloat("GustStretch", () => Wind.GustStretch, v => Wind.GustStretch = v,
            TuningLayout.GustStretch, "gust length along the wind over their width across it", (0.5, 4, 0.05));
        yield return WindFloat("GustEvolution", () => Wind.GustEvolution, v => Wind.GustEvolution = v,
            TuningLayout.GustEvolution, "speed of the second gust sample relative to the first; lower: gusts change faster as they travel", (0, 1, 0.01));
        yield return WindFloat("WaveLength", () => Wind.WaveLength, v => Wind.WaveLength = v,
            TuningLayout.WaveLength, "distance between honami crests", (0.5, 10, 0.05));
        yield return WindFloat("WaveFrequency", () => Wind.WaveFrequency, v => Wind.WaveFrequency = v,
            TuningLayout.WaveFrequency, "crests per second: the plants' sway frequency, independent of the wind strength", (0.1, 3, 0.01));
        yield return WindFloat("WaveStrength", () => Wind.WaveStrength, v => Wind.WaveStrength = v,
            TuningLayout.WaveStrength, "wave bend relative to the gusts'", (0, 2, 0.01));
        yield return WindFloat("WaveGroupSize", () => Wind.WaveGroupSize, v => Wind.WaveGroupSize = v,
            TuningLayout.WaveGroupSize, "tile size of the noise that breaks the crests into groups", (5, 300, 1));
        yield return WindFloat("WaveFadeEnd", () => Wind.WaveFadeEnd, v => Wind.WaveFadeEnd = v,
            TuningLayout.WaveFadeEnd, "the waves fade out from half this distance to it (they alias on sparse far blades)", (5, 200, 1));
        const string simHeading = "; CanopySim node (main.tscn)";
        yield return new Tunable("CanopySim", "Enabled", simHeading, "Enabled = ",
            () => CanopySim.Enabled, Loaded(CanopySim.Enabled), v => CanopySim.Enabled = v.AsBool(),
            TuningLayout.SimOn, "CanopySim.Enabled: grass near the player swings with inertia and passes waves on (key 3); off: it follows the wind field directly");
        yield return new Tunable("CanopySim", "DampingRatio", simHeading, "DampingRatio = ",
            () => CanopySim.DampingRatio, Loaded(CanopySim.DampingRatio), v => CanopySim.DampingRatio = (float)v.AsDouble(),
            TuningLayout.SimDamping, "CanopySim.DampingRatio: 1 follows the wind without overshoot, lower swings back further (natural frequency: the honami frequency)", (0.05, 1.5, 0.01));
        yield return new Tunable("CanopySim", "CouplingSpeed", simHeading, "CouplingSpeed = ",
            () => CanopySim.CouplingSpeed, Loaded(CanopySim.CouplingSpeed), v => CanopySim.CouplingSpeed = (float)v.AsDouble(),
            TuningLayout.SimCoupling, "CanopySim.CouplingSpeed: speed of waves passing from plant to plant; 0: every patch on its own", (0, 4, 0.05));
        yield return new Tunable("CanopySim", "TrampleDepth", simHeading, "TrampleDepth = ",
            () => CanopySim.TrampleDepth, Loaded(CanopySim.TrampleDepth), v => CanopySim.TrampleDepth = (float)v.AsDouble(),
            TuningLayout.TrampleDepth, "CanopySim.TrampleDepth: bend (in plant heights) of plants where you walk, pushed to either side of your path; 0: no trail", (0, 1.25, 0.01));
        yield return new Tunable("CanopySim", "TrampleRadius", simHeading, "TrampleRadius = ",
            () => CanopySim.TrampleRadius, Loaded(CanopySim.TrampleRadius), v => CanopySim.TrampleRadius = (float)v.AsDouble(),
            TuningLayout.TrampleRadius, "CanopySim.TrampleRadius: plants within it are pressed down, deepest at your position, none at the rim", (0.1, 2, 0.05));
        yield return new Tunable("CanopySim", "TrampleRecovery", simHeading, "TrampleRecovery = ",
            () => CanopySim.TrampleRecovery, Loaded(CanopySim.TrampleRecovery), v => CanopySim.TrampleRecovery = (float)v.AsDouble(),
            TuningLayout.TrampleRecovery, "CanopySim.TrampleRecovery: seconds until trampled plants have risen to a third of their bend", (0.5, 60, 0.5));
        // A change regenerates the texture (a moment later); WindController then refreshes its CPU copy.
        if (Wind.NoiseGenerator is FastNoiseLite noise)
        {
            const string noiseHeading = "; Noise_wind (main.tscn sub_resource)";
            yield return new Tunable("Noise_wind", "seed", noiseHeading, "seed = ",
                () => noise.Seed, Loaded(noise.Seed), v => noise.Seed = (int)Math.Round(v.AsDouble()),
                TuningLayout.NoiseSeed, "Noise_wind.seed: a different gust pattern of the same character", (0, 100, 1));
            yield return new Tunable("Noise_wind", "frequency", noiseHeading, "frequency = ",
                () => noise.Frequency, Loaded(noise.Frequency), v => noise.Frequency = (float)v.AsDouble(),
                TuningLayout.NoiseFrequency, "Noise_wind.frequency: noise cells per texel of the 512 px texture (higher: more, smaller gusts per tile)", (0.002, 0.05, 0.0005));
            yield return new Tunable("Noise_wind", "fractal_octaves", noiseHeading, "fractal_octaves = ",
                () => noise.FractalOctaves, Loaded(noise.FractalOctaves), v => noise.FractalOctaves = (int)Math.Round(v.AsDouble()),
                TuningLayout.NoiseOctaves, "Noise_wind.fractal_octaves: layers of finer detail on the gusts", (1, 8, 1));
            yield return new Tunable("Noise_wind", "fractal_lacunarity", noiseHeading, "fractal_lacunarity = ",
                () => noise.FractalLacunarity, Loaded(noise.FractalLacunarity), v => noise.FractalLacunarity = (float)v.AsDouble(),
                TuningLayout.NoiseLacunarity, "Noise_wind.fractal_lacunarity: how much finer each octave is", (1, 4, 0.05));
            yield return new Tunable("Noise_wind", "fractal_gain", noiseHeading, "fractal_gain = ",
                () => noise.FractalGain, Loaded(noise.FractalGain), v => noise.FractalGain = (float)v.AsDouble(),
                TuningLayout.NoiseGain, "Noise_wind.fractal_gain: how strong each finer octave is (higher: choppier gusts)", (0, 1, 0.01));
        }
        const string rendering = "; project.godot [rendering]";
        yield return new Tunable("roughness_limiter", "enabled", rendering, RoughnessLimiter.Setting + "enabled=",
            () => RoughnessLimiter.Enabled, () => RoughnessLimiter.ProjectEnabled, v => RoughnessLimiter.Enabled = v.AsBool(),
            TuningLayout.LimiterEnabled, RoughnessLimiter.Setting + "enabled");
        yield return new Tunable("roughness_limiter", "amount", rendering, RoughnessLimiter.Setting + "amount=",
            () => RoughnessLimiter.Amount, () => RoughnessLimiter.ProjectAmount, v => RoughnessLimiter.Amount = (float)v.AsDouble(),
            TuningLayout.LimiterAmount, RoughnessLimiter.Setting + "amount", (0, 1, 0.01));
        yield return new Tunable("roughness_limiter", "limit", rendering, RoughnessLimiter.Setting + "limit=",
            () => RoughnessLimiter.Limit, () => RoughnessLimiter.ProjectLimit, v => RoughnessLimiter.Limit = (float)v.AsDouble(),
            TuningLayout.LimiterLimit, RoughnessLimiter.Setting + "limit", (0, 1, 0.01));
    }

    /// <summary>A default fixed at the value passed: the setting as loaded.</summary>
    private static Func<Variant> Loaded(Variant value) => () => value;

    /// <summary>Sets a grass field property its chunks are built from; a change rebuilds the field.</summary>
    private static Action<Variant> Rebuilding(GrassField field, Func<float> get, Action<float> set) => v =>
    {
        float value = (float)v.AsDouble();
        if (get() == value)
            return;
        set(value);
        field.CallDeferred(GrassField.MethodName.Rebuild);
    };

    /// <summary>The layout keys of the node settings with a row (for the tests).</summary>
    internal IEnumerable<string> NodeRows => _nodeTunables.Select(t => t.Row).OfType<string>();

    /// <summary>Copies the values that differ from their defaults, ready to paste.</summary>
    private void CopyValues()
    {
        var text = new StringBuilder();
        string? heading = null;
        foreach (Tunable tunable in Tunables().Where(t => t.Changed))
        {
            if (tunable.Heading != heading)
                text.AppendLine(heading = tunable.Heading);
            text.AppendLine(tunable.CopyKey + Serialize(tunable.Get()));
        }
        DisplayServer.ClipboardSet(text.ToString());
        GD.Print(text.ToString());
    }

    /// <summary>The changed values and the picked preset, as saved (empty when nothing changed).</summary>
    internal ConfigFile ChangedValues()
    {
        var config = new ConfigFile();
        foreach (Tunable tunable in Tunables().Where(t => t.Saved && t.Changed))
            config.SetValue(tunable.Section, tunable.Key, tunable.Get());
        if (_preset > 0 && config.GetSections().Length > 0)
            config.SetValue(PanelSection, PresetKey, TuningPresets.All[_preset].Name);
        return config;
    }

    /// <summary>Whether a saved value of <paramref name="section"/>/<paramref name="key"/> would be applied (for the tests).</summary>
    internal bool IsTunable(string section, string key) => Tunables().Any(t => t.Section == section && t.Key == key);

    /// <summary>The current value of a tunable, by its saved section and key.</summary>
    internal Variant TunableValue(string section, string key) => Tunables().First(t => t.Section == section && t.Key == key).Get();

    /// <summary>
    /// Sets every tunable the file has a usable value for: same type as its default
    /// (whole floats may come back as ints), and selects the preset it names. Unknown
    /// keys, such as a uniform since removed, are ignored. Player settings
    /// (<see cref="Tunable.Saved"/> false) only with <paramref name="includePlayerSettings"/>:
    /// a preset sets them, the saved file leaves them to their owner.
    /// </summary>
    internal void ApplyValues(ConfigFile config, bool includePlayerSettings = false)
    {
        if (config.HasSectionKey(PanelSection, PresetKey))
        {
            string name = config.GetValue(PanelSection, PresetKey).AsString();
            _preset = Math.Max(0, Array.FindIndex(TuningPresets.All, p => p.Name == name));
        }
        foreach (Tunable tunable in Tunables().Where(t => t.Saved || includePlayerSettings).ToList())
        {
            if (!config.HasSectionKey(tunable.Section, tunable.Key))
                continue;
            Variant value = config.GetValue(tunable.Section, tunable.Key);
            if (Compatible(value.VariantType, tunable.Default().VariantType))
                tunable.Set(value.VariantType == Variant.Type.Int && tunable.Default().VariantType == Variant.Type.Float ? (double)value.AsInt64() : value);
        }
    }

    private static bool Compatible(Variant.Type saved, Variant.Type expected) =>
        saved == expected || (saved == Variant.Type.Int && expected == Variant.Type.Float);

    /// <summary>Applies the values saved by a previous run, if any (does nothing in automated runs and tests).</summary>
    public void LoadSaved()
    {
        if (!PlayerSettings.Persist)
            return;
        var config = new ConfigFile();
        if (config.Load(SavePath) == Error.Ok)
            ApplyValues(config);
    }

    private void SaveTuning()
    {
        if (!PlayerSettings.Persist)
            return;
        ConfigFile config = ChangedValues();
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

    private static string Serialize(Variant value) => value.VariantType switch
    {
        Variant.Type.Bool => value.AsBool() ? "true" : "false",
        Variant.Type.Float => Format((float)value.AsDouble()),
        Variant.Type.Color => FormattableString.Invariant($"Color({value.AsColor().R:0.###}, {value.AsColor().G:0.###}, {value.AsColor().B:0.###}, 1)"),
        Variant.Type.Vector3 => FormattableString.Invariant($"Vector3({value.AsVector3().X:0.###}, {value.AsVector3().Y:0.###}, {value.AsVector3().Z:0.###})"),
        _ => value.ToString(),
    };

    private static string Format(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A slider readout: at least three decimals, more when the slider's step is finer.</summary>
    private static string Format(float v, double step)
    {
        int decimals = 3;
        while (decimals < 6 && step > 0 && step < Math.Pow(10, -decimals) * 0.999)
            decimals++;
        return v.ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture);
    }
}
