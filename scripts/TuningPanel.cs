using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;

namespace Meadow;

/// <summary>
/// Live tuning overlay (F7), one tab per subject: every float/colour/bool
/// uniform of the active grass material, the terrain and the motes (plus their
/// count and lifetime), read from the shaders themselves so new uniforms appear
/// automatically; sliders for the meadow colour globals; colour pickers for the
/// sky colour globals. Each row has a reset button (lit while the value differs)
/// back to its default: the value in main.tscn as loaded, project.godot for the
/// meadow globals, the current lighting preset for the sky. "Copy" puts the
/// changed values on the clipboard in .tscn / project.godot syntax. Changes are
/// not saved; paste them into the scene to keep them.
/// </summary>
public partial class TuningPanel : Control
{
    [Export] public GrassComparison? Grass { get; set; }
    [Export] public GpuParticles3D? Motes { get; set; }
    [Export] public Terrain? Terrain { get; set; }
    /// <summary>Its current lighting preset is the default of the sky colours.</summary>
    [Export] public SceneSettings? Settings { get; set; }
    [Export] public int FontSize { get; set; } = 13;

    /// <summary>Global shader parameters offered as colour pickers (stored as sRGB vec3).</summary>
    private static readonly string[] SkyGlobals = { "sky_zenith_color", "sky_horizon_color", "sky_sunset_color" };

    /// <summary>Meadow colour globals (meadow.gdshaderinc) offered as sliders, with their ranges.</summary>
    private static readonly (string Name, float Min, float Max, float Step)[] MeadowGlobals =
    {
        ("meadow_dryness", 0f, 2f, 0.01f),
        ("meadow_hue_cool", 0f, 360f, 1f),
        ("meadow_hue_warm", 0f, 360f, 1f),
        ("meadow_hue_amount", 0f, 1.5f, 0.01f),
        ("meadow_saturation_amount", 0f, 1f, 0.01f),
        ("meadow_lightness_amount", 0f, 1f, 0.01f),
        ("meadow_octave_10cm", 0f, 2f, 0.05f),
        ("meadow_octave_1m", 0f, 2f, 0.05f),
        ("meadow_octave_10m", 0f, 2f, 0.05f),
        ("meadow_octave_100m", 0f, 2f, 0.05f),
    };

    public readonly record struct Range(float Min, float Max, float Step);

    private TabContainer? _tabs;
    private VBoxContainer? _rows; // the tab being filled
    private Label? _title;
    private int _initialMoteAmount;
    private double _initialMoteLifetime;
    /// <summary>Uniform values of each material as first seen (as loaded from main.tscn): the reset targets.</summary>
    private readonly Dictionary<ShaderMaterial, Dictionary<string, Variant>> _defaults = new();

    private ShaderMaterial? GrassMaterial => Grass?.Active?.GrassMaterial;
    private ShaderMaterial? TerrainMaterial => Terrain?.TerrainMaterial;
    private ShaderMaterial? MoteMaterial => Motes?.ProcessMaterial as ShaderMaterial;

    public override void _Ready()
    {
        InputActions.Register();
        _initialMoteAmount = Motes?.Amount ?? 0;
        _initialMoteLifetime = Motes?.Lifetime ?? 0.0;
        // Before anything can change them.
        foreach (ShaderMaterial? material in new[] { GrassMaterial, TerrainMaterial, MoteMaterial })
            if (material != null)
                Defaults(material);
        BuildFrame();
        // `-- --tune` starts with the panel open.
        Visible = Array.Exists(OS.GetCmdlineUserArgs(), a => a == "--tune");
        if (Visible)
            CallDeferred(MethodName.Rebuild);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.ToggleTuning))
            return;
        Visible = !Visible;
        Input.MouseMode = Visible ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        if (Visible)
            Rebuild();
        GetViewport().SetInputAsHandled();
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

    private void BuildFrame()
    {
        var panel = new PanelContainer
        {
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0f, AnchorBottom = 1f,
            OffsetLeft = -500f, OffsetRight = -10f, OffsetTop = 10f, OffsetBottom = -80f,
        };
        AddChild(panel);
        var layout = new VBoxContainer();
        panel.AddChild(layout);

        _title = new Label();
        _title.AddThemeFontSizeOverride("font_size", FontSize + 2);
        layout.AddChild(_title);

        var buttons = new HBoxContainer();
        layout.AddChild(buttons);
        AddButton(buttons, "Copy values", CopyValues);
        AddButton(buttons, "Reset all", ResetAll);

        _tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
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
        if (_tabs == null || _title == null)
            return;
        int selected = _tabs.CurrentTab;
        foreach (Node child in _tabs.GetChildren())
        {
            _tabs.RemoveChild(child);
            child.QueueFree();
        }

        _title.Text = $"Tuning: {Grass?.ActiveName ?? "no grass"}  (F7 closes, changes are not saved)";
        if (GrassMaterial is ShaderMaterial grass)
        {
            BeginTab("Grass");
            AddMaterialRows(grass, GrassField.DrivenShaderParameters);
        }

        if (TerrainMaterial is ShaderMaterial terrain)
        {
            BeginTab("Terrain");
            AddMaterialRows(terrain, Array.Empty<string>());
        }

        if (Motes != null)
        {
            BeginTab("Motes");
            AddSliderRow("count", 0, 20000, 100, () => Motes.Amount, _initialMoteAmount, v => Motes.Amount = Mathf.Max(1, (int)v));
            AddSliderRow("lifetime (s)", 1, 40, 0.5, () => Motes.Lifetime, _initialMoteLifetime, v => Motes.Lifetime = v);
            if (MoteMaterial is ShaderMaterial motes)
                AddMaterialRows(motes, Array.Empty<string>());
        }

        BeginTab("Meadow");
        AddHeader("meadow colour (global)");
        foreach (var (name, min, max, step) in MeadowGlobals)
        {
            AddSliderRow(name, min, max, step, () => ShaderGlobals.Get(name).AsDouble(),
                ShaderGlobals.ProjectValue(name).AsDouble(), v => ShaderGlobals.Set(name, (float)v));
        }

        BeginTab("Sky");
        AddHeader("sky colours (global)");
        foreach (string name in SkyGlobals)
        {
            AddColorRow(name, ToColor(ShaderGlobals.Get(name)), () => ToColor(SkyDefault(name)),
                c => ShaderGlobals.Set(name, new Vector3(c.R, c.G, c.B)));
        }

        _tabs.CurrentTab = Mathf.Clamp(selected, 0, _tabs.GetTabCount() - 1);
    }

    private void BeginTab(string title)
    {
        var scroll = new ScrollContainer { Name = title, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(_rows);
        _tabs!.AddChild(scroll);
    }

    /// <summary>The material's uniform values as first seen, captured on the first call.</summary>
    private Dictionary<string, Variant> Defaults(ShaderMaterial material)
    {
        if (_defaults.TryGetValue(material, out var defaults))
            return defaults;
        defaults = new Dictionary<string, Variant>();
        if (material.Shader is Shader shader)
        {
            foreach (Variant entry in shader.GetShaderUniformList())
            {
                var info = entry.AsGodotDictionary();
                string name = info["name"].AsString();
                if ((Variant.Type)info["type"].AsInt64() != Variant.Type.Object)
                    defaults[name] = CurrentValue(material, shader, name);
            }
        }
        _defaults[material] = defaults;
        return defaults;
    }

    private Variant SkyDefault(string name)
    {
        if (Settings == null || Settings.Lighting >= Settings.Lightings.Count)
            return ShaderGlobals.ProjectValue(name);
        LightingPreset preset = Settings.Lightings[Settings.Lighting];
        return name switch
        {
            "sky_zenith_color" => preset.SkyZenith,
            "sky_horizon_color" => preset.SkyHorizon,
            "sky_sunset_color" => preset.SkySunset,
            _ => ShaderGlobals.ProjectValue(name),
        };
    }

    /// <summary>A row per uniform of <paramref name="material"/>'s shader (groups as headers), except <paramref name="skip"/>.</summary>
    private void AddMaterialRows(ShaderMaterial material, string[] skip)
    {
        if (material.Shader is not Shader shader)
            return;
        Dictionary<string, Variant> defaults = Defaults(material);
        foreach (Variant entry in shader.GetShaderUniformList(true))
        {
            var info = entry.AsGodotDictionary();
            string name = info["name"].AsString();
            var usage = (PropertyUsageFlags)info["usage"].AsInt64();
            if ((usage & (PropertyUsageFlags.Group | PropertyUsageFlags.Subgroup)) != 0)
            {
                if (name.Length > 0)
                    AddHeader(name);
                continue;
            }
            if (Array.IndexOf(skip, name) >= 0 || !defaults.TryGetValue(name, out Variant initial))
                continue;
            AddUniformRow(material, shader, name, initial, (Variant.Type)info["type"].AsInt64(), (PropertyHint)info["hint"].AsInt64(), info["hint_string"].AsString());
        }
    }

    private static Variant CurrentValue(ShaderMaterial material, Shader shader, string name)
    {
        Variant value = material.GetShaderParameter(name);
        return value.VariantType != Variant.Type.Nil ? value : RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name);
    }

    private void AddHeader(string text)
    {
        var label = new Label { Text = text.Capitalize() };
        label.AddThemeFontSizeOverride("font_size", FontSize + 1);
        label.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.5f));
        _rows!.AddChild(label);
    }

    private HBoxContainer AddRow(string name)
    {
        var row = new HBoxContainer();
        var label = new Label { Text = name, CustomMinimumSize = new Vector2(190f, 0f), ClipText = true, TooltipText = name, MouseFilter = MouseFilterEnum.Pass };
        label.AddThemeFontSizeOverride("font_size", FontSize);
        row.AddChild(label);
        _rows!.AddChild(row);
        return row;
    }

    /// <summary>The row's reset button: enabled while the value differs from its default.</summary>
    private Button AddResetButton(HBoxContainer row, Action reset)
    {
        var button = new Button { Text = "\u21BA", TooltipText = "Reset to default", FocusMode = FocusModeEnum.None, Flat = true };
        button.AddThemeFontSizeOverride("font_size", FontSize);
        button.Pressed += reset;
        row.AddChild(button);
        return button;
    }

    private void AddSliderRow(string name, double min, double max, double step, Func<double> current, double initial, Action<double> changed)
    {
        HBoxContainer row = AddRow(name);
        double value = current();
        var slider = new HSlider
        {
            MinValue = Math.Min(min, Math.Min(value, initial)), MaxValue = Math.Max(max, Math.Max(value, initial)), Step = step, Value = value,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
        };
        var readout = new Label { Text = Format((float)value), CustomMinimumSize = new Vector2(56f, 0f), HorizontalAlignment = HorizontalAlignment.Right };
        readout.AddThemeFontSizeOverride("font_size", FontSize);
        row.AddChild(slider);
        row.AddChild(readout);
        Button reset = AddResetButton(row, () =>
        {
            // Step snapping could move the default off; set it exactly afterwards.
            slider.SetValueNoSignal(initial);
            changed(initial);
            readout.Text = Format((float)initial);
        });
        reset.Disabled = Mathf.IsEqualApprox(value, initial);
        slider.ValueChanged += v =>
        {
            changed(v);
            readout.Text = Format((float)v);
            reset.Disabled = Mathf.IsEqualApprox(v, initial);
        };
    }

    private void AddColorRow(string name, Color value, Func<Color> initial, Action<Color> changed)
    {
        HBoxContainer row = AddRow(name);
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

    private void AddCheckRow(string name, bool value, bool initial, Action<bool> changed)
    {
        HBoxContainer row = AddRow(name);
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

    private void AddUniformRow(ShaderMaterial material, Shader shader, string name, Variant initial, Variant.Type type, PropertyHint hint, string hintString)
    {
        Variant value = CurrentValue(material, shader, name);
        switch (type)
        {
            case Variant.Type.Float:
            {
                Range range = SliderRange(hint, hintString, (float)initial.AsDouble());
                AddSliderRow(name, range.Min, range.Max, range.Step, () => CurrentValue(material, shader, name).AsDouble(),
                    initial.AsDouble(), v => material.SetShaderParameter(name, (float)v));
                break;
            }
            case Variant.Type.Color:
            case Variant.Type.Vector3 when hint == PropertyHint.ColorNoAlpha:
                AddColorRow(name, ToColor(value), () => ToColor(initial),
                    c => material.SetShaderParameter(name, type == Variant.Type.Color ? c : new Vector3(c.R, c.G, c.B)));
                break;
            case Variant.Type.Bool:
                AddCheckRow(name, value.AsBool(), initial.AsBool(), on => material.SetShaderParameter(name, on));
                break;
        }
    }

    private static Color ToColor(Variant value) => value.VariantType == Variant.Type.Vector3
        ? new Color(value.AsVector3().X, value.AsVector3().Y, value.AsVector3().Z)
        : value.AsColor();

    /// <summary>Every value back to its default (see the class summary).</summary>
    private void ResetAll()
    {
        foreach (ShaderMaterial? material in new[] { GrassMaterial, TerrainMaterial, MoteMaterial })
        {
            if (material == null)
                continue;
            foreach (var (name, value) in Defaults(material))
                material.SetShaderParameter(name, value);
        }
        if (Motes != null)
        {
            Motes.Amount = _initialMoteAmount;
            Motes.Lifetime = _initialMoteLifetime;
        }
        foreach (var (name, _, _, _) in MeadowGlobals)
            ShaderGlobals.Reset(name);
        foreach (string name in SkyGlobals)
            ShaderGlobals.Set(name, SkyDefault(name));
        Rebuild();
    }

    /// <summary>Copies the values that differ from their defaults, ready to paste.</summary>
    private void CopyValues()
    {
        var text = new StringBuilder();
        if (GrassMaterial != null)
            AppendChanged(text, GrassMaterial, Defaults(GrassMaterial), GrassField.DrivenShaderParameters, $"; material of {Grass?.ActiveName} (main.tscn sub_resource)");
        if (TerrainMaterial != null)
            AppendChanged(text, TerrainMaterial, Defaults(TerrainMaterial), Array.Empty<string>(), "; Mat_terrain (main.tscn sub_resource)");
        if (Motes != null)
        {
            text.AppendLine("; Motes node (main.tscn)");
            if (Motes.Amount != _initialMoteAmount)
                text.AppendLine($"amount = {Motes.Amount}");
            if (!Mathf.IsEqualApprox(Motes.Lifetime, _initialMoteLifetime))
                text.AppendLine($"lifetime = {Format((float)Motes.Lifetime)}");
            if (MoteMaterial != null)
                AppendChanged(text, MoteMaterial, Defaults(MoteMaterial), Array.Empty<string>(), "; Mat_mote_process (main.tscn sub_resource)");
        }
        text.AppendLine("; project.godot [shader_globals]");
        foreach (string name in SkyGlobals)
        {
            if (!ToColor(ShaderGlobals.Get(name)).IsEqualApprox(ToColor(SkyDefault(name))))
                text.AppendLine($"{name} = {Serialize(ShaderGlobals.Get(name))}");
        }
        foreach (var (name, _, _, _) in MeadowGlobals)
        {
            if (!Mathf.IsEqualApprox(ShaderGlobals.Get(name).AsDouble(), ShaderGlobals.ProjectValue(name).AsDouble()))
                text.AppendLine($"{name} = {Serialize(ShaderGlobals.Get(name))}");
        }

        DisplayServer.ClipboardSet(text.ToString());
        GD.Print(text.ToString());
    }

    /// <summary>Appends the uniforms that differ from their defaults, in .tscn syntax.</summary>
    private static void AppendChanged(StringBuilder text, ShaderMaterial material, Dictionary<string, Variant> defaults, string[] skip, string heading)
    {
        if (material.Shader is not Shader shader)
            return;
        text.AppendLine(heading);
        foreach (var (name, initial) in defaults)
        {
            if (Array.IndexOf(skip, name) >= 0)
                continue;
            Variant value = CurrentValue(material, shader, name);
            if (!value.Equals(initial))
                text.AppendLine($"shader_parameter/{name} = {Serialize(value)}");
        }
    }

    private static string Serialize(Variant value) => value.VariantType switch
    {
        Variant.Type.Float => Format((float)value.AsDouble()),
        Variant.Type.Color => FormattableString.Invariant($"Color({value.AsColor().R:0.###}, {value.AsColor().G:0.###}, {value.AsColor().B:0.###}, 1)"),
        Variant.Type.Vector3 => FormattableString.Invariant($"Vector3({value.AsVector3().X:0.###}, {value.AsVector3().Y:0.###}, {value.AsVector3().Z:0.###})"),
        _ => value.ToString(),
    };

    private static string Format(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
