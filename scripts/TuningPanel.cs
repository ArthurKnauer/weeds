using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;

namespace Meadow;

/// <summary>
/// Live tuning overlay (F7): sliders for every float/colour/bool uniform of the
/// active grass material and of the motes (plus their count and lifetime), read
/// from the shaders themselves so new uniforms appear automatically, and colour
/// pickers for the sky colour globals. "Copy" puts the values on the clipboard
/// in .tscn / project.godot syntax. Changes are not saved; paste them into the
/// scene to keep them.
/// </summary>
public partial class TuningPanel : Control
{
    [Export] public GrassComparison? Grass { get; set; }
    [Export] public GpuParticles3D? Motes { get; set; }
    [Export] public int FontSize { get; set; } = 13;

    /// <summary>Global shader parameters offered as colour pickers (stored as sRGB vec3).</summary>
    private static readonly string[] SkyGlobals = { "sky_zenith_color", "sky_horizon_color", "sky_sunset_color" };

    /// <summary>Meadow colour globals (world.gdshaderinc) offered as sliders, with their ranges.</summary>
    private static readonly (string Name, float Min, float Max, float Step)[] MeadowGlobals =
    {
        ("meadow_dryness", 0f, 2f, 0.01f),
        ("meadow_variation_scale_low", 0.001f, 0.1f, 0.001f),
        ("meadow_variation_scale_high", 0.01f, 1f, 0.005f),
        ("meadow_hue_low", 0f, 0.25f, 0.005f),
        ("meadow_hue_high", 0f, 0.25f, 0.005f),
        ("meadow_saturation_low", 0f, 1f, 0.01f),
        ("meadow_saturation_high", 0f, 1f, 0.01f),
        ("meadow_lightness_low", 0f, 1f, 0.01f),
        ("meadow_lightness_high", 0f, 1f, 0.01f),
    };

    public readonly record struct Range(float Min, float Max, float Step);

    private VBoxContainer? _rows;
    private Label? _title;
    private int _initialMoteAmount;
    private double _initialMoteLifetime;

    private ShaderMaterial? GrassMaterial => Grass?.Active?.GrassMaterial;
    private ShaderMaterial? MoteMaterial => Motes?.ProcessMaterial as ShaderMaterial;

    public override void _Ready()
    {
        InputActions.Register();
        _initialMoteAmount = Motes?.Amount ?? 0;
        _initialMoteLifetime = Motes?.Lifetime ?? 0.0;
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
            OffsetLeft = -470f, OffsetRight = -10f, OffsetTop = 10f, OffsetBottom = -80f,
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

        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        layout.AddChild(scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(_rows);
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
        if (_rows == null || _title == null)
            return;
        foreach (Node child in _rows.GetChildren())
            child.QueueFree();

        _title.Text = $"Tuning: {Grass?.ActiveName ?? "no grass"}  (F7 closes, changes are not saved)";
        if (GrassMaterial is ShaderMaterial grass)
            AddMaterialRows(grass, GrassField.DrivenShaderParameters);

        if (Motes != null)
        {
            AddSectionTitle("Motes");
            AddNodeSlider("count", 0, 20000, 100, Motes.Amount, v => Motes.Amount = Mathf.Max(1, (int)v));
            AddNodeSlider("lifetime (s)", 1, 40, 0.5, Motes.Lifetime, v => Motes.Lifetime = v);
            if (MoteMaterial is ShaderMaterial motes)
                AddMaterialRows(motes, Array.Empty<string>());
        }

        AddSectionTitle("Meadow colour (global)");
        foreach (var (name, min, max, step) in MeadowGlobals)
            AddNodeSlider(name, min, max, step, ShaderGlobals.Get(name).AsDouble(), v => ShaderGlobals.Set(name, (float)v));

        AddSectionTitle("Sky colours (global)");
        foreach (string name in SkyGlobals)
            AddGlobalColorRow(name);
    }

    /// <summary>A row per uniform of <paramref name="material"/>'s shader (groups as headers), except <paramref name="skip"/>.</summary>
    private void AddMaterialRows(ShaderMaterial material, string[] skip)
    {
        if (material.Shader is not Shader shader)
            return;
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
            if (Array.IndexOf(skip, name) >= 0)
                continue;
            AddUniformRow(material, shader, name, (Variant.Type)info["type"].AsInt64(), (PropertyHint)info["hint"].AsInt64(), info["hint_string"].AsString());
        }
    }

    private static Variant CurrentValue(ShaderMaterial material, Shader shader, string name)
    {
        Variant value = material.GetShaderParameter(name);
        return value.VariantType != Variant.Type.Nil ? value : RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name);
    }

    private void AddSectionTitle(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", FontSize + 3);
        label.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.85f));
        _rows!.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 8f) });
        _rows.AddChild(label);
    }

    private void AddNodeSlider(string name, double min, double max, double step, double current, Action<double> changed)
    {
        HBoxContainer row = AddRow(name);
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step, Value = current,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
        };
        var readout = new Label { Text = Format((float)current), CustomMinimumSize = new Vector2(64f, 0f), HorizontalAlignment = HorizontalAlignment.Right };
        readout.AddThemeFontSizeOverride("font_size", FontSize);
        slider.ValueChanged += v =>
        {
            changed(v);
            readout.Text = Format((float)v);
        };
        row.AddChild(slider);
        row.AddChild(readout);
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
        var label = new Label { Text = name, CustomMinimumSize = new Vector2(190f, 0f), ClipText = true };
        label.AddThemeFontSizeOverride("font_size", FontSize);
        row.AddChild(label);
        _rows!.AddChild(row);
        return row;
    }

    private void AddUniformRow(ShaderMaterial material, Shader shader, string name, Variant.Type type, PropertyHint hint, string hintString)
    {
        Variant value = CurrentValue(material, shader, name);
        switch (type)
        {
            case Variant.Type.Float:
            {
                HBoxContainer row = AddRow(name);
                float current = value.VariantType == Variant.Type.Nil ? 0f : (float)value.AsDouble();
                Range range = SliderRange(hint, hintString, current);
                var slider = new HSlider
                {
                    MinValue = range.Min, MaxValue = range.Max, Step = range.Step, Value = current,
                    SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter,
                    FocusMode = FocusModeEnum.None,
                };
                var readout = new Label { Text = Format(current), CustomMinimumSize = new Vector2(64f, 0f), HorizontalAlignment = HorizontalAlignment.Right };
                readout.AddThemeFontSizeOverride("font_size", FontSize);
                slider.ValueChanged += v =>
                {
                    material.SetShaderParameter(name, (float)v);
                    readout.Text = Format((float)v);
                };
                row.AddChild(slider);
                row.AddChild(readout);
                break;
            }
            case Variant.Type.Color:
            case Variant.Type.Vector3 when hint == PropertyHint.ColorNoAlpha:
            {
                HBoxContainer row = AddRow(name);
                Color color = value.VariantType == Variant.Type.Vector3
                    ? new Color(value.AsVector3().X, value.AsVector3().Y, value.AsVector3().Z)
                    : value.AsColor();
                var picker = new ColorPickerButton { Color = color, EditAlpha = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 22f) };
                picker.ColorChanged += c => material.SetShaderParameter(name, type == Variant.Type.Color ? c : new Vector3(c.R, c.G, c.B));
                row.AddChild(picker);
                break;
            }
            case Variant.Type.Bool:
            {
                HBoxContainer row = AddRow(name);
                var check = new CheckBox { ButtonPressed = value.AsBool(), FocusMode = FocusModeEnum.None };
                check.Toggled += on => material.SetShaderParameter(name, on);
                row.AddChild(check);
                break;
            }
        }
    }

    private void AddGlobalColorRow(string name)
    {
        HBoxContainer row = AddRow(name);
        Vector3 v = ShaderGlobals.Get(name).AsVector3();
        var picker = new ColorPickerButton { Color = new Color(v.X, v.Y, v.Z), EditAlpha = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 22f) };
        picker.ColorChanged += c => ShaderGlobals.Set(name, new Vector3(c.R, c.G, c.B));
        row.AddChild(picker);
    }

    /// <summary>Back to the shader defaults (and the motes' count and lifetime at startup).</summary>
    private void ResetAll()
    {
        ResetMaterial(GrassMaterial, GrassField.DrivenShaderParameters);
        ResetMaterial(MoteMaterial, Array.Empty<string>());
        if (Motes != null)
        {
            Motes.Amount = _initialMoteAmount;
            Motes.Lifetime = _initialMoteLifetime;
        }
        foreach (var (name, _, _, _) in MeadowGlobals)
            ShaderGlobals.Reset(name);
        Rebuild();
    }

    private static void ResetMaterial(ShaderMaterial? material, string[] skip)
    {
        if (material?.Shader is not Shader shader)
            return;
        foreach (Variant entry in shader.GetShaderUniformList())
        {
            string name = entry.AsGodotDictionary()["name"].AsString();
            if (Array.IndexOf(skip, name) < 0 && (Variant.Type)entry.AsGodotDictionary()["type"].AsInt64() != Variant.Type.Object)
                material.SetShaderParameter(name, RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name));
        }
    }

    /// <summary>Copies values that differ from the shader defaults, ready to paste.</summary>
    private void CopyValues()
    {
        var text = new StringBuilder();
        AppendChanged(text, GrassMaterial, GrassField.DrivenShaderParameters, $"; material of {Grass?.ActiveName} (main.tscn sub_resource, or shader defaults)");
        if (Motes != null)
        {
            text.AppendLine("; Motes node (main.tscn)");
            text.AppendLine($"amount = {Motes.Amount}");
            text.AppendLine($"lifetime = {Format((float)Motes.Lifetime)}");
            AppendChanged(text, MoteMaterial, Array.Empty<string>(), "; Mat_mote_process (main.tscn sub_resource, or shader defaults)");
        }
        text.AppendLine("; project.godot [shader_globals]");
        foreach (string name in SkyGlobals)
            text.AppendLine($"{name} = {Serialize(ShaderGlobals.Get(name))}");
        foreach (var (name, _, _, _) in MeadowGlobals)
            text.AppendLine($"{name} = {Serialize(ShaderGlobals.Get(name))}");

        DisplayServer.ClipboardSet(text.ToString());
        GD.Print(text.ToString());
    }

    /// <summary>Appends the uniforms that differ from the shader defaults, in .tscn syntax.</summary>
    private static void AppendChanged(StringBuilder text, ShaderMaterial? material, string[] skip, string heading)
    {
        if (material?.Shader is not Shader shader)
            return;
        text.AppendLine(heading);
        foreach (Variant entry in shader.GetShaderUniformList())
        {
            var info = entry.AsGodotDictionary();
            string name = info["name"].AsString();
            var type = (Variant.Type)info["type"].AsInt64();
            if (type == Variant.Type.Object || Array.IndexOf(skip, name) >= 0)
                continue;
            Variant value = material.GetShaderParameter(name);
            if (value.VariantType == Variant.Type.Nil || value.Equals(RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name)))
                continue;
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
