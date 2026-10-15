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
/// Each row has a reset button (lit while the value differs) back to its
/// default: the value in main.tscn as loaded, project.godot for the globals,
/// the current lighting preset for the sky. "Copy" puts the changed values on
/// the clipboard in .tscn / project.godot syntax, to make them the defaults.
/// Changed values are also saved to <see cref="SavePath"/> when the panel
/// closes and when the game exits, and loaded at startup (by
/// <see cref="SettingsMenu"/>, after the lighting preset); "Reset all" and
/// closing clears the file. Automated runs skip both.
/// </summary>
public partial class TuningPanel : Control
{
    [Export] public GrassField? Grass { get; set; }
    [Export] public GpuParticles3D? Motes { get; set; }
    [Export] public Terrain? Terrain { get; set; }
    [Export] public GrassField? Flowers { get; set; }
    /// <summary>Its current lighting preset is the default of the sky colours.</summary>
    [Export] public SceneSettings? Settings { get; set; }
    [Export] public GrassDistanceMarkers? DistanceMarkers { get; set; }
    [Export] public CanopyShadow? CanopyShadow { get; set; }
    [Export] public int FontSize { get; set; } = 13;

    public const string SavePath = "user://tuning.cfg";

    public readonly record struct Range(float Min, float Max, float Step);

    /// <summary>
    /// One tunable value with its default: <see cref="Section"/>/<see cref="Key"/> in
    /// the saved file, <see cref="Heading"/> and <see cref="CopyKey"/> where Copy puts it.
    /// </summary>
    private sealed record Tunable(string Section, string Key, string Heading, string CopyKey,
        Func<Variant> Get, Func<Variant> Default, Action<Variant> Set)
    {
        public bool Changed => !SameValue(Get(), Default());
    }

    private readonly record struct UniformInfo(Variant.Type Type, PropertyHint Hint, string HintString);

    private TabContainer? _tabs;
    private CheckBox? _markers;
    private VBoxContainer? _rows; // the section being filled
    private string _tabTitle = "";
    private int _initialMoteAmount;
    private double _initialMoteLifetime;
    /// <summary>Plants per square metre of each grass field as loaded.</summary>
    private readonly Dictionary<GrassField, float> _initialDensity = new();
    private readonly Dictionary<GrassField, float> _initialCardHeight = new();
    private readonly Dictionary<GrassField, float> _initialShadowDistance = new();
    /// <summary>Environment properties of the layout as loaded (defaults unless a lighting preset sets them).</summary>
    private readonly Dictionary<string, Variant> _initialEnvironment = new();

    private Godot.Environment? Environment => Settings?.WorldEnvironment?.Environment;
    private bool _initialValleyMist;
    private bool _initialCanopyShadow;
    private float _initialCanopyFactor;

    /// <summary>The current lighting preset's valley mist strength.</summary>
    private float ValleyMistDensityDefault => Settings != null && Settings.Lighting < Settings.Lightings.Count
        ? Settings.Lightings[Settings.Lighting].FogHeightDensity
        : 0f;
    /// <summary>Uniform values of each material as first seen (as loaded from main.tscn): the reset targets.</summary>
    private readonly Dictionary<ShaderMaterial, Dictionary<string, Variant>> _defaults = new();
    /// <summary>Folded state per "tab/section", kept across rebuilds.</summary>
    private readonly Dictionary<string, bool> _folded = new();

    private ShaderMaterial? GrassMaterial => Grass?.GrassMaterial;
    private ShaderMaterial? TerrainMaterial => Terrain?.TerrainMaterial;
    private ShaderMaterial? FlowerMaterial => Flowers?.GrassMaterial;
    private ShaderMaterial? MoteMaterial => Motes?.ProcessMaterial as ShaderMaterial;

    private ShaderMaterial? Material(TuningTarget target) => target switch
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
        _initialMoteAmount = Motes?.Amount ?? 0;
        _initialMoteLifetime = Motes?.Lifetime ?? 0.0;
        _initialValleyMist = Settings?.ValleyMist ?? false;
        _initialCanopyShadow = CanopyShadow?.Enabled ?? false;
        _initialCanopyFactor = CanopyShadow?.Factor ?? 0f;
        if (Environment is Godot.Environment env)
        {
            foreach (EnvironmentEntry entry in TuningLayout.Entries.OfType<EnvironmentEntry>())
                _initialEnvironment[entry.Property] = env.Get(entry.Property);
        }
        // Before anything can change them.
        foreach (var (target, _) in Materials)
            if (Material(target) is ShaderMaterial material)
                Defaults(material);
        foreach (GrassField? field in new[] { Grass, Flowers })
        {
            if (field == null)
                continue;
            _initialDensity[field] = field.BladesPerSquareMeter;
            _initialCardHeight[field] = field.CardHeight;
            _initialShadowDistance[field] = field.ShadowCastingDistance;
        }
        BuildFrame();
        // `-- --tune` starts with the panel open.
        Visible = false;
        if (Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--tune"))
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
        var panel = new PanelContainer
        {
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0f, AnchorBottom = 1f,
            OffsetLeft = -540f, OffsetRight = -10f, OffsetTop = 10f, OffsetBottom = -80f,
            // Wider than 530 px when the tabs need it, growing to the left.
            GrowHorizontal = GrowDirection.Begin,
        };
        AddChild(panel);
        var layout = new VBoxContainer();
        panel.AddChild(layout);

        var header = new HBoxContainer();
        layout.AddChild(header);
        var title = new Label { Text = "Tuning", TooltipText = "F7 closes; changes are kept for your next run (Copy values to make them the scene defaults)", MouseFilter = MouseFilterEnum.Pass, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", FontSize + 2);
        header.AddChild(title);
        // A view toggle for every tab, not a tuned value (also in the Esc menu).
        _markers = new CheckBox { Text = "distance markers", FocusMode = FocusModeEnum.None, TooltipText = "Grass distance markers" };
        _markers.AddThemeFontSizeOverride("font_size", FontSize);
        _markers.Toggled += on => { if (DistanceMarkers != null) DistanceMarkers.Shown = on; };
        header.AddChild(_markers);
        AddButton(header, "Copy values", CopyValues);
        AddButton(header, "Reset all", ResetAll);

        // Every tab visible at once: the panel widens instead of scrolling the tab row.
        _tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill, ClipTabs = false };
        _tabs.AddThemeFontSizeOverride("font_size", FontSize);
        layout.AddChild(_tabs);
    }

    private void AddButton(Container parent, string text, Action action)
    {
        var button = new Button { Text = text, FocusMode = FocusModeEnum.None };
        button.AddThemeFontSizeOverride("font_size", FontSize);
        button.Pressed += action;
        parent.AddChild(button);
    }

    private void Rebuild()
    {
        if (_tabs == null)
            return;
        int selected = _tabs.CurrentTab;
        _markers!.SetPressedNoSignal(DistanceMarkers?.Shown ?? false);
        _markers.Visible = DistanceMarkers != null;
        foreach (Node child in _tabs.GetChildren())
        {
            _tabs.RemoveChild(child);
            child.QueueFree();
        }

        foreach (TuningTab tab in TuningLayout.Tabs)
        {
            if (tab.AutoMaterial is TuningTarget auto && Material(auto) == null)
                continue;
            VBoxContainer page = BeginTab(tab.Title);
            foreach (TuningSection section in tab.Sections)
            {
                BeginSection(page, section.Title, section.Folded);
                foreach (TuningEntry entry in section.Entries)
                    AddEntry(entry);
            }
            if (tab.AutoMaterial is TuningTarget target && Material(target) is ShaderMaterial material)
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
        page.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(page);
        _tabs!.AddChild(scroll);
        return page;
    }

    private void BeginSection(VBoxContainer page, string title, bool folded)
    {
        string key = $"{_tabTitle}/{title}";
        var fold = new FoldableContainer { Title = title, Folded = _folded.GetValueOrDefault(key, folded), FocusMode = FocusModeEnum.None };
        fold.AddThemeFontSizeOverride("font_size", FontSize + 1);
        fold.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.5f));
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
            if (Material(target) is not ShaderMaterial { Shader: Shader shader } material)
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
            case UniformEntry u when Material(u.Target) is ShaderMaterial material:
                AddUniformRow(u.Target, material, u.Name, u.Label);
                break;
            case GlobalFloatEntry g:
                AddSliderRow(g.Label, g.Name, g.Min, g.Max, g.Step, () => ShaderGlobals.Get(g.Name).AsDouble(),
                    ShaderGlobals.ProjectValue(g.Name).AsDouble(), v => ShaderGlobals.Set(g.Name, (float)v));
                break;
            case GlobalColorEntry c:
                AddColorRow(c.Label, c.Name, ToColor(ShaderGlobals.Get(c.Name)), () => ToColor(GlobalColorDefault(c)),
                    color => ShaderGlobals.Set(c.Name, new Vector3(color.R, color.G, color.B)));
                break;
            case EnvironmentEntry e when Environment is Godot.Environment env:
                AddEnvironmentRow(e, env);
                break;
            case NodeEntry n:
                AddNodeRow(n);
                break;
        }
    }

    private void AddNodeRow(NodeEntry entry)
    {
        switch (entry.Key)
        {
            case TuningLayout.GrassDensity when Grass != null:
                AddDensityRow(entry.Label, Grass, 200);
                break;
            case TuningLayout.GrassShadowDistance when Grass != null:
                // Measured against each chunk's nearest point, so it acts in chunk steps (ChunkSize).
                AddSliderRow(entry.Label, "Grass.ShadowCastingDistance", 0, 60, 1, () => Grass.ShadowCastingDistance, _initialShadowDistance[Grass],
                    v => { Grass.ShadowCastingDistance = (float)v; Grass.ForceUpdate(); });
                break;
            case TuningLayout.FlowerDensity when Flowers != null:
                AddDensityRow(entry.Label, Flowers, 5);
                break;
            case TuningLayout.FlowerCardHeight when Flowers != null:
                AddSliderRow(entry.Label, "Flowers.CardHeight", 0.1, 2, 0.025, () => Flowers.CardHeight, _initialCardHeight[Flowers],
                    v => { Flowers.CardHeight = (float)v; Flowers.CallDeferred(GrassField.MethodName.Rebuild); });
                break;
            case TuningLayout.MoteCount when Motes != null:
                AddSliderRow(entry.Label, "Motes.amount", 0, 20000, 100, () => Motes.Amount, _initialMoteAmount, v => Motes.Amount = Mathf.Max(1, (int)v));
                break;
            case TuningLayout.CanopyShadowOn when CanopyShadow != null:
                AddCheckRow(entry.Label, "CanopyShadow.Enabled: a second sun casts the canopy's shadow", CanopyShadow.Enabled, _initialCanopyShadow, on => CanopyShadow.Enabled = on);
                break;
            case TuningLayout.CanopyShadowFactor when CanopyShadow != null:
                AddSliderRow(entry.Label, "CanopyShadow.Factor: share of the sun the canopy's shadow takes", 0, 1, 0.01,
                    () => CanopyShadow.Factor, _initialCanopyFactor, v => CanopyShadow.Factor = (float)v);
                break;
            case TuningLayout.ValleyMist when Settings != null:
                AddCheckRow(entry.Label, "SceneSettings.ValleyMist", Settings.ValleyMist, _initialValleyMist, on => Settings.ValleyMist = on);
                break;
            case TuningLayout.ValleyMistDensity when Settings != null:
                AddSliderRow(entry.Label, "fog_height_density while the mist is on (lighting preset)", 0, 0.1, 0.001,
                    () => Settings.ValleyMistDensity, ValleyMistDensityDefault, v => Settings.ValleyMistDensity = (float)v);
                break;
            case TuningLayout.LimiterEnabled:
                AddCheckRow(entry.Label, RoughnessLimiter.Setting + "enabled", RoughnessLimiter.Enabled, RoughnessLimiter.ProjectEnabled, on => RoughnessLimiter.Enabled = on);
                break;
            case TuningLayout.LimiterAmount:
                AddSliderRow(entry.Label, RoughnessLimiter.Setting + "amount", 0, 1, 0.01, () => RoughnessLimiter.Amount, RoughnessLimiter.ProjectAmount, v => RoughnessLimiter.Amount = (float)v);
                break;
            case TuningLayout.LimiterLimit:
                AddSliderRow(entry.Label, RoughnessLimiter.Setting + "limit", 0, 1, 0.01, () => RoughnessLimiter.Limit, RoughnessLimiter.ProjectLimit, v => RoughnessLimiter.Limit = (float)v);
                break;
            case TuningLayout.MoteLifetime when Motes != null:
                AddSliderRow(entry.Label, "Motes.lifetime", 1, 40, 0.5, () => Motes.Lifetime, _initialMoteLifetime, v => Motes.Lifetime = v);
                break;
        }
    }

    /// <summary>Plants per square metre of a field; changes rebuild it.</summary>
    private void AddDensityRow(string label, GrassField field, double maxDensity) =>
        AddSliderRow(label, $"{field.Name}.BladesPerSquareMeter", 0, maxDensity, maxDensity / 1000, () => field.BladesPerSquareMeter, _initialDensity[field],
            v => { field.BladesPerSquareMeter = (float)v; field.CallDeferred(GrassField.MethodName.Rebuild); });

    // --- Rows ----------------------------------------------------------------

    private HBoxContainer AddRow(string label, string tooltip)
    {
        var row = new HBoxContainer();
        var text = new Label { Text = label, CustomMinimumSize = new Vector2(170f, 0f), ClipText = true, TooltipText = tooltip, MouseFilter = MouseFilterEnum.Pass };
        text.AddThemeFontSizeOverride("font_size", FontSize);
        row.AddChild(text);
        _rows!.AddChild(row);
        return row;
    }

    /// <summary>The row's reset button: enabled while the value differs from its default.</summary>
    private Button AddResetButton(HBoxContainer row, Action reset)
    {
        var button = new Button { Text = "↺", TooltipText = "Reset to default", FocusMode = FocusModeEnum.None, Flat = true };
        button.AddThemeFontSizeOverride("font_size", FontSize);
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
        };
        var readout = new Label { Text = Format((float)value, step), CustomMinimumSize = new Vector2(56f, 0f), HorizontalAlignment = HorizontalAlignment.Right };
        readout.AddThemeFontSizeOverride("font_size", FontSize);
        row.AddChild(slider);
        row.AddChild(readout);
        Button reset = AddResetButton(row, () =>
        {
            // Step snapping could move the default off; set it exactly afterwards.
            slider.SetValueNoSignal(initial);
            changed(initial);
            readout.Text = Format((float)initial, step);
        });
        reset.Disabled = Mathf.IsEqualApprox(value, initial);
        slider.ValueChanged += v =>
        {
            changed(v);
            readout.Text = Format((float)v, step);
            reset.Disabled = Mathf.IsEqualApprox(v, initial);
        };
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

    private void AddUniformRow(TuningTarget target, ShaderMaterial material, string name, string label)
    {
        if (material.Shader is not Shader shader || !Defaults(material).TryGetValue(name, out Variant initial)
            || Info(shader, name) is not UniformInfo info)
            return;
        string tooltip = $"{name}  ({Materials.First(m => m.Target == target).Scene})";
        Variant value = CurrentValue(material, shader, name);
        switch (info.Type)
        {
            case Variant.Type.Float:
            {
                Range range = SliderRange(info.Hint, info.HintString, (float)initial.AsDouble());
                AddSliderRow(label, tooltip, range.Min, range.Max, range.Step, () => CurrentValue(material, shader, name).AsDouble(),
                    initial.AsDouble(), v => material.SetShaderParameter(name, (float)v));
                break;
            }
            case Variant.Type.Color:
            case Variant.Type.Vector3 when info.Hint == PropertyHint.ColorNoAlpha:
                AddColorRow(label, tooltip, ToColor(value), () => ToColor(initial),
                    c => material.SetShaderParameter(name, info.Type == Variant.Type.Color ? c : new Vector3(c.R, c.G, c.B)));
                break;
            case Variant.Type.Bool:
                AddCheckRow(label, tooltip, value.AsBool(), initial.AsBool(), on => material.SetShaderParameter(name, on));
                break;
            case Variant.Type.Int:
            {
                Range range = SliderRange(info.Hint, info.HintString, initial.AsInt64());
                AddSliderRow(label, tooltip, range.Min, range.Max, Math.Max(1.0, Math.Round(range.Step)), () => CurrentValue(material, shader, name).AsInt64(),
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
                defaults[name] = CurrentValue(material, shader, name);
        }
        _defaults[material] = defaults;
        return defaults;
    }

    private static Variant CurrentValue(ShaderMaterial material, Shader shader, string name)
    {
        Variant value = material.GetShaderParameter(name);
        return value.VariantType != Variant.Type.Nil ? value : RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name);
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
            && Settings != null && Settings.Lighting < Settings.Lightings.Count)
            return Settings.Lightings[Settings.Lighting].EnvironmentValue(entry.Property);
        return _initialEnvironment.GetValueOrDefault(entry.Property);
    }

    private void AddEnvironmentRow(EnvironmentEntry entry, Godot.Environment env)
    {
        Variant value = env.Get(entry.Property);
        string tooltip = $"{entry.Property}  (Env_main)";
        // In depth fog, the density is the fog amount where the fog is full (0..1).
        bool depthDensity = entry.Property == "fog_density" && env.FogMode == Godot.Environment.FogModeEnum.Depth;
        switch (value.VariantType)
        {
            case Variant.Type.Float when depthDensity:
                AddSliderRow("amount when full", tooltip, 0, 1, 0.01, () => env.FogDensity, 1, v => env.FogDensity = (float)v);
                break;
            case Variant.Type.Float:
                AddSliderRow(entry.Label, tooltip, entry.Min, entry.Max, entry.Step, () => env.Get(entry.Property).AsDouble(),
                    EnvironmentDefault(entry).AsDouble(), v => SetEnvironment(env, entry.Property, v));
                break;
            case Variant.Type.Bool:
                AddCheckRow(entry.Label, tooltip, value.AsBool(), EnvironmentDefault(entry).AsBool(), on => SetEnvironment(env, entry.Property, on));
                break;
            case Variant.Type.Int: // a two-value enum, such as fog_mode
                AddCheckRow(entry.Label, tooltip, value.AsInt64() != 0, EnvironmentDefault(entry).AsInt64() != 0, on => SetEnvironment(env, entry.Property, on ? 1 : 0));
                break;
            case Variant.Type.Color:
                AddColorRow(entry.Label, tooltip, value.AsColor(), () => EnvironmentDefault(entry).AsColor(), c => SetEnvironment(env, entry.Property, c));
                break;
        }
    }

    private Variant GlobalColorDefault(GlobalColorEntry entry)
    {
        if (!entry.FromLightingPreset || Settings == null || Settings.Lighting >= Settings.Lightings.Count)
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

    private static Color ToColor(Variant value) => value.VariantType == Variant.Type.Vector3
        ? new Color(value.AsVector3().X, value.AsVector3().Y, value.AsVector3().Z)
        : value.AsColor();

    /// <summary>Every value back to its default (see the class summary).</summary>
    internal void ResetAll()
    {
        foreach (var (target, _) in Materials)
        {
            if (Material(target) is not ShaderMaterial material)
                continue;
            foreach (var (name, value) in Defaults(material))
                material.SetShaderParameter(name, value);
        }
        if (Motes != null)
        {
            Motes.Amount = _initialMoteAmount;
            Motes.Lifetime = _initialMoteLifetime;
        }
        foreach (var (field, density) in _initialDensity)
        {
            float height = _initialCardHeight[field];
            if (field.BladesPerSquareMeter == density && field.CardHeight == height)
                continue;
            field.BladesPerSquareMeter = density;
            field.CardHeight = height;
            field.Rebuild();
        }
        foreach (var (field, distance) in _initialShadowDistance)
        {
            field.ShadowCastingDistance = distance;
            field.ForceUpdate();
        }
        foreach (GlobalFloatEntry entry in TuningLayout.Entries.OfType<GlobalFloatEntry>())
            ShaderGlobals.Reset(entry.Name);
        RoughnessLimiter.Reset();
        if (CanopyShadow != null)
        {
            CanopyShadow.Enabled = _initialCanopyShadow;
            CanopyShadow.Factor = _initialCanopyFactor;
        }
        if (Settings != null)
        {
            Settings.ValleyMist = _initialValleyMist;
            Settings.ValleyMistDensity = ValleyMistDensityDefault;
        }
        if (Environment is Godot.Environment env)
        {
            foreach (EnvironmentEntry entry in EnvironmentEntries)
                SetEnvironment(env, entry.Property, EnvironmentDefault(entry));
        }
        foreach (GlobalColorEntry entry in TuningLayout.Entries.OfType<GlobalColorEntry>())
            ShaderGlobals.Set(entry.Name, GlobalColorDefault(entry));
        Rebuild();
    }

    /// <summary>Every tunable value: material uniforms, node settings, the roughness limiter and the globals.</summary>
    private IEnumerable<Tunable> Tunables()
    {
        foreach (var (target, scene) in Materials)
        {
            if (Material(target) is not ShaderMaterial { Shader: Shader shader } material)
                continue;
            IReadOnlyCollection<string> skip = TuningLayout.Untunable(target);
            foreach (var (name, initial) in Defaults(material))
            {
                if (!skip.Contains(name))
                    yield return new Tunable(scene, name, $"; {scene} (main.tscn sub_resource)", $"shader_parameter/{name} = ",
                        () => CurrentValue(material, shader, name), () => initial, v => material.SetShaderParameter(name, v));
            }
        }
        foreach (var (field, density) in _initialDensity)
        {
            string heading = $"; {field.Name} node (main.tscn)";
            yield return new Tunable(field.Name, "BladesPerSquareMeter", heading, "BladesPerSquareMeter = ",
                () => field.BladesPerSquareMeter, () => density,
                v => { field.BladesPerSquareMeter = (float)v.AsDouble(); field.CallDeferred(GrassField.MethodName.Rebuild); });
            float height = _initialCardHeight[field];
            yield return new Tunable(field.Name, "CardHeight", heading, "CardHeight = ",
                () => field.CardHeight, () => height,
                v => { field.CardHeight = (float)v.AsDouble(); field.CallDeferred(GrassField.MethodName.Rebuild); });
            float shadows = _initialShadowDistance[field];
            yield return new Tunable(field.Name, "ShadowCastingDistance", heading, "ShadowCastingDistance = ",
                () => field.ShadowCastingDistance, () => shadows,
                v => { field.ShadowCastingDistance = (float)v.AsDouble(); field.ForceUpdate(); });
        }
        if (Motes != null)
        {
            const string heading = "; Motes node (main.tscn)";
            yield return new Tunable("Motes", "amount", heading, "amount = ",
                () => Motes.Amount, () => _initialMoteAmount, v => Motes.Amount = Mathf.Max(1, (int)v.AsInt64()));
            yield return new Tunable("Motes", "lifetime", heading, "lifetime = ",
                () => Motes.Lifetime, () => _initialMoteLifetime, v => Motes.Lifetime = v.AsDouble());
        }
        if (CanopyShadow != null)
        {
            const string heading = "; CanopySun node (main.tscn)";
            yield return new Tunable("CanopyShadow", "Enabled", heading, "Enabled = ",
                () => CanopyShadow.Enabled, () => _initialCanopyShadow, v => CanopyShadow.Enabled = v.AsBool());
            yield return new Tunable("CanopyShadow", "Factor", heading, "Factor = ",
                () => CanopyShadow.Factor, () => _initialCanopyFactor, v => CanopyShadow.Factor = (float)v.AsDouble());
        }
        if (Settings != null)
        {
            yield return new Tunable("SceneSettings", "ValleyMist", "; SceneSettings node (main.tscn)", "ValleyMist = ",
                () => Settings.ValleyMist, () => _initialValleyMist, v => Settings.ValleyMist = v.AsBool());
            yield return new Tunable("SceneSettings", "ValleyMistDensity", "; the lighting preset (golden hour: Env_main fog_height_density)",
                "fog_height_density = ", () => Settings.ValleyMistDensity, () => ValleyMistDensityDefault,
                v => Settings.ValleyMistDensity = (float)v.AsDouble());
        }
        const string rendering = "; project.godot [rendering]";
        yield return new Tunable("roughness_limiter", "enabled", rendering, RoughnessLimiter.Setting + "enabled=",
            () => RoughnessLimiter.Enabled, () => RoughnessLimiter.ProjectEnabled, v => RoughnessLimiter.Enabled = v.AsBool());
        yield return new Tunable("roughness_limiter", "amount", rendering, RoughnessLimiter.Setting + "amount=",
            () => RoughnessLimiter.Amount, () => RoughnessLimiter.ProjectAmount, v => RoughnessLimiter.Amount = (float)v.AsDouble());
        yield return new Tunable("roughness_limiter", "limit", rendering, RoughnessLimiter.Setting + "limit=",
            () => RoughnessLimiter.Limit, () => RoughnessLimiter.ProjectLimit, v => RoughnessLimiter.Limit = (float)v.AsDouble());
        if (Environment is Godot.Environment environment)
        {
            const string heading = "; Env_main (main.tscn sub_resource; fog colour, density and height: the lighting preset)";
            foreach (EnvironmentEntry entry in EnvironmentEntries)
                yield return new Tunable("environment", entry.Property, heading, $"{entry.Property} = ",
                    () => environment.Get(entry.Property), () => EnvironmentDefault(entry), v => SetEnvironment(environment, entry.Property, v));
        }
        const string globals = "; project.godot [shader_globals]";
        foreach (GlobalColorEntry entry in TuningLayout.Entries.OfType<GlobalColorEntry>())
            yield return new Tunable("shader_globals", entry.Name, globals, $"{entry.Name} = ",
                () => ShaderGlobals.Get(entry.Name), () => GlobalColorDefault(entry), v => ShaderGlobals.Set(entry.Name, v));
        foreach (GlobalFloatEntry entry in TuningLayout.Entries.OfType<GlobalFloatEntry>())
            yield return new Tunable("shader_globals", entry.Name, globals, $"{entry.Name} = ",
                () => ShaderGlobals.Get(entry.Name), () => ShaderGlobals.ProjectValue(entry.Name), v => ShaderGlobals.Set(entry.Name, (float)v.AsDouble()));
    }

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

    /// <summary>The changed values, as saved (empty when nothing changed).</summary>
    internal ConfigFile ChangedValues()
    {
        var config = new ConfigFile();
        foreach (Tunable tunable in Tunables().Where(t => t.Changed))
            config.SetValue(tunable.Section, tunable.Key, tunable.Get());
        return config;
    }

    /// <summary>
    /// Sets every tunable the file has a usable value for: same type as its default
    /// (whole floats may come back as ints). Unknown keys, such as a uniform since
    /// removed, are ignored.
    /// </summary>
    internal void ApplyValues(ConfigFile config)
    {
        foreach (Tunable tunable in Tunables().ToList())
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

    /// <summary>Equal up to float precision: the scene stores doubles, sliders write floats back.</summary>
    private static bool SameValue(Variant a, Variant b) => (a.VariantType, b.VariantType) switch
    {
        (Variant.Type.Float, Variant.Type.Float) => Mathf.IsEqualApprox((float)a.AsDouble(), (float)b.AsDouble()),
        (Variant.Type.Color or Variant.Type.Vector3, Variant.Type.Color or Variant.Type.Vector3) => ToColor(a).IsEqualApprox(ToColor(b)),
        _ => a.Equals(b),
    };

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
