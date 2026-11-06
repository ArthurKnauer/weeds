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
    [Export] public Boulders Boulders { get; set; } = null!;
    [Export] public Mobs Mobs { get; set; } = null!;
    /// <summary>Its current lighting preset is the default of the sky colours.</summary>
    [Export] public SceneSettings Settings { get; set; } = null!;
    [Export] public GrassDistanceMarkers DistanceMarkers { get; set; } = null!;
    [Export] public CanopyShadow CanopyShadow { get; set; } = null!;
    [Export] public WindController Wind { get; set; } = null!;
    [Export] public CanopySim CanopySim { get; set; } = null!;
    [Export] public SunShafts SunShafts { get; set; } = null!;
    [Export] public Clouds Clouds { get; set; } = null!;

    public const string SavePath = "user://tuning.cfg";
    /// <summary>The saved file's section for the global shader parameters.</summary>
    public const string GlobalsSection = "shader_globals";
    /// <summary>The saved file's section for the environment properties.</summary>
    private const string EnvironmentSection = "environment";
    /// <summary>The saved file's entry for the picked preset (its name).</summary>
    private const string PanelSection = "tuning_panel", PresetKey = "preset";

    public readonly record struct Range(float Min, float Max, float Step);

    private readonly record struct UniformInfo(Variant.Type Type, PropertyHint Hint, string HintString);

    private TabContainer? _tabs;
    private CheckBox? _markers;
    private OptionButton? _presetList;
    /// <summary>Index into <see cref="TuningPresets.All"/> of the preset last picked.</summary>
    private int _preset;
    private readonly TuningRows _rows = new();
    private string _tabTitle = "";
    /// <summary>The node and project settings (<see cref="NodeTunables"/>), their defaults captured in <see cref="_Ready"/>.</summary>
    private List<Tunable> _nodeTunables = new();
    /// <summary>Environment properties of the layout as loaded (defaults unless a lighting preset sets them).</summary>
    private readonly Dictionary<string, Variant> _initialEnvironment = new();

    private Godot.Environment? Environment => Settings.WorldEnvironment.Environment;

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
        // `-- --tune` starts with the panel open, `-- --tune=wind` on that tab.
        Visible = false;
        _startTab = CommandLine.Value("--tune");
        _onlySection = CommandLine.Value("--tune-section");
        if (CommandLine.Has("--tune") || _startTab != null)
            CallDeferred(MethodName.SetOpen, true);
        // `-- --preset=large-rocks` starts with that preset, in automated runs too.
        if (StartPreset() is int preset)
            CallDeferred(MethodName.ApplyPreset, preset);
    }

    /// <summary>The preset `--preset=NAME` asks for, or null (warns about an unknown name).</summary>
    private static int? StartPreset()
    {
        if (CommandLine.Value("--preset") is not string name)
            return null;
        int index = TuningPresets.IndexOf(name);
        if (index >= 0)
            return index;
        GD.PushWarning($"TuningPanel: no preset '{name}' for --preset; known: {string.Join(", ", TuningPresets.All.Select(p => p.Name))}.");
        return null;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.ToggleTuning))
            return;
        SetOpen(!Visible);
        GetViewport().SetInputAsHandled();
    }

    public override void _Input(InputEvent @event) => _rows.Input(@event);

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

    /// <summary>The tab `--tune=TITLE` asks for (any case), until the panel first opens.</summary>
    private string? _startTab;

    /// <summary>`--tune-section=TEXT`: every section whose title does not start with TEXT (any case) starts folded, for screenshots of one section.</summary>
    private string? _onlySection;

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
            if (tab.Pages is TuningTab[] pages)
            {
                // A second tab bar inside the tab, one page per sub-tab; the page shown is kept across rebuilds.
                var inner = new TabContainer { Name = tab.Title, ClipTabs = false };
                _tabs.AddChild(inner);
                foreach (TuningTab sub in pages)
                    AddTabPage(BeginTab(sub.Title, inner, $"{tab.Title}/{sub.Title}"), sub);
                inner.CurrentTab = Mathf.Clamp(_pageShown.GetValueOrDefault(tab.Title), 0, inner.GetTabCount() - 1);
                inner.TabChanged += page => { if (inner.IsInsideTree()) _pageShown[tab.Title] = (int)page; };
                continue;
            }
            AddTabPage(BeginTab(tab.Title, _tabs, tab.Title), tab);
        }
        AddUnplaced();
        _rows.FitLabels();

        if (_startTab != null)
        {
            if (!ShowStartTab(_startTab, ref selected))
                GD.PushWarning($"TuningPanel: no tab '{_startTab}' for --tune");
            _startTab = null;
        }
        _tabs.CurrentTab = Mathf.Clamp(selected, 0, _tabs.GetTabCount() - 1);
    }

    /// <summary>The page shown in each tab with pages (<see cref="TuningTab.Pages"/>), by the tab's title.</summary>
    private readonly Dictionary<string, int> _pageShown = new();

    /// <summary>
    /// Selects the tab or page titled <paramref name="title"/> (any case): a top-level tab
    /// into <paramref name="selected"/>, a page also on its tab's own bar. False if none is.
    /// </summary>
    private bool ShowStartTab(string title, ref int selected)
    {
        bool Is(TabContainer tabs, int i) => string.Equals(tabs.GetTabTitle(i), title, StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < _tabs!.GetTabCount(); i++)
        {
            if (Is(_tabs, i))
            {
                selected = i;
                return true;
            }
            if (_tabs.GetTabControl(i) is TabContainer inner)
            {
                for (int p = 0; p < inner.GetTabCount(); p++)
                {
                    if (!Is(inner, p))
                        continue;
                    selected = i;
                    inner.CurrentTab = p; // TabChanged remembers it
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Fills a page with the tab's sections (and its material's other uniforms).</summary>
    private void AddTabPage(VBoxContainer page, TuningTab tab)
    {
        foreach (TuningSection section in tab.Sections)
        {
            BeginSection(page, section.Title, section.Folded);
            foreach (TuningEntry entry in section.Entries)
                AddEntry(entry);
        }
        if (tab.AutoMaterial is TuningTarget target && MaterialOf(target) is ShaderMaterial material)
            AddMaterialSections(page, target, material);
    }

    /// <param name="path">Names the page's sections' folded state: the title, "Tab/Page" for a page.</param>
    private VBoxContainer BeginTab(string title, TabContainer tabs, string path)
    {
        _tabTitle = path;
        var scroll = new ScrollContainer { Name = title, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(page);
        tabs.AddChild(scroll);
        return page;
    }

    private void BeginSection(VBoxContainer page, string title, bool folded)
    {
        string key = $"{_tabTitle}/{title}";
        if (_onlySection != null)
            folded = !title.StartsWith(_onlySection, StringComparison.OrdinalIgnoreCase);
        var fold = new FoldableContainer { Title = title, Folded = _folded.GetValueOrDefault(key, folded), FocusMode = FocusModeEnum.None };
        fold.FoldingChanged += isFolded => _folded[key] = isFolded;
        _rows.Section = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        fold.AddChild(_rows.Section);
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
            page ??= BeginTab("Other", _tabs!, "Other");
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
                _rows.AddSlider(g.Label, g.Name, g.Min, g.Max, g.Step, () => ShaderGlobals.Get(g.Name).AsDouble(),
                    RowDefault(GlobalsSection, g.Name, ShaderGlobals.ProjectValue(g.Name)).AsDouble(), v => ShaderGlobals.Set(g.Name, (float)v));
                break;
            case GlobalColorEntry c:
                _rows.AddColor(c.Label, c.Name, PickerColor(c, ShaderGlobals.Get(c.Name)), () => PickerColor(c, RowDefault(GlobalsSection, c.Name, GlobalColorDefault(c))),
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
        if (tunable.Get().VariantType == Variant.Type.Color)
            _rows.AddColor(label, tunable.Tooltip, tunable.Get().AsColor(), () => initial.AsColor(), c => tunable.Set(c), alpha: true);
        else if (tunable.Choices is string[] choices)
            _rows.AddChoice(label, tunable.Tooltip, choices, tunable.Get().AsInt32(), initial.AsInt32(), i => tunable.Set(i));
        else if (tunable.Slider is (double min, double max, double step))
            _rows.AddSlider(label, tunable.Tooltip, min, max, step, () => tunable.Get().AsDouble(), initial.AsDouble(), v => tunable.Set(v));
        else
            _rows.AddCheck(label, tunable.Tooltip, tunable.Get().AsBool(), initial.AsBool(), on => tunable.Set(on));
    }

    /// <summary>What a row's reset button goes back to: the picked preset's value, else <paramref name="fallback"/> (the default).</summary>
    private Variant RowDefault(string section, string key, Variant fallback) =>
        TuningPresets.All[_preset].TryGet(section, key, out Variant value) ? value : fallback;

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
                _rows.AddSlider(label, tooltip, range.Min, range.Max, range.Step, () => MaterialValues.Value(material, name).AsDouble(),
                    initial.AsDouble(), v => material.SetShaderParameter(name, (float)v));
                break;
            }
            case Variant.Type.Color:
            case Variant.Type.Vector3 when info.Hint == PropertyHint.ColorNoAlpha:
                _rows.AddColor(label, tooltip, MaterialValues.ToColor(value), () => MaterialValues.ToColor(initial),
                    c => material.SetShaderParameter(name, info.Type == Variant.Type.Color ? c : new Vector3(c.R, c.G, c.B)));
                break;
            case Variant.Type.Bool:
                _rows.AddCheck(label, tooltip, value.AsBool(), initial.AsBool(), on => material.SetShaderParameter(name, on));
                break;
            case Variant.Type.Int when info.Hint == PropertyHint.Enum:
                _rows.AddChoice(label, tooltip, info.HintString.Split(','), (int)value.AsInt64(), (int)initial.AsInt64(),
                    i => material.SetShaderParameter(name, i));
                break;
            case Variant.Type.Int:
            {
                Range range = SliderRange(info.Hint, info.HintString, initial.AsInt64());
                _rows.AddSlider(label, tooltip, range.Min, range.Max, Math.Max(1.0, Math.Round(range.Step)), () => MaterialValues.Value(material, name).AsInt64(),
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
                _rows.AddSlider("amount when full", tooltip, 0, 1, 0.01, () => env.FogDensity, 1, v => env.FogDensity = (float)v);
                break;
            case Variant.Type.Float:
                _rows.AddSlider(entry.Label, tooltip, entry.Min, entry.Max, entry.Step, () => env.Get(entry.Property).AsDouble(),
                    initial.AsDouble(), v => SetEnvironment(env, entry.Property, v));
                break;
            case Variant.Type.Bool:
                _rows.AddCheck(entry.Label, tooltip, value.AsBool(), initial.AsBool(), on => SetEnvironment(env, entry.Property, on));
                break;
            case Variant.Type.Int when entry.Choices != null:
                _rows.AddChoice(entry.Label, tooltip, entry.Choices, (int)value.AsInt64(), (int)initial.AsInt64(), i => SetEnvironment(env, entry.Property, i));
                break;
            case Variant.Type.Int: // a two-value enum, such as fog_mode
                _rows.AddCheck(entry.Label, tooltip, value.AsInt64() != 0, initial.AsInt64() != 0, on => SetEnvironment(env, entry.Property, on ? 1 : 0));
                break;
            case Variant.Type.Color:
                _rows.AddColor(entry.Label, tooltip, value.AsColor(), () => initial.AsColor(), c => SetEnvironment(env, entry.Property, c));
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
    /// keys, such as a uniform since removed, are ignored; old mob keys move first
    /// (<see cref="MigrateOldMobKeys"/>, which changes <paramref name="config"/>). Player settings
    /// (<see cref="Tunable.Saved"/> false) only with <paramref name="includePlayerSettings"/>:
    /// a preset sets them, the saved file leaves them to their owner.
    /// </summary>
    internal void ApplyValues(ConfigFile config, bool includePlayerSettings = false)
    {
        MigrateOldMobKeys(config);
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

    /// <summary>Applies the values saved by a previous run, if any (does nothing in automated runs and tests,
    /// nor with `--preset`).</summary>
    public void LoadSaved()
    {
        // A preset asked for on the command line wins over the saved values.
        if (!PlayerSettings.Persist || StartPreset() != null)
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
}
