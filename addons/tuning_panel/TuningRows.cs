using System;
using System.Globalization;
using Godot;

namespace TuningKit;

/// <summary>A slider that travels otherwise than its value (logarithmic, or with a stop), and how the value reads.</summary>
/// <param name="ToTravel">The value's place on the slider, 0 to 1.</param>
/// <param name="FromTravel">The value at a place; a stretch at the low end may be one value (a stop), whose place is 0.</param>
/// <param name="Text">The readout. A typed value is still the plain number.</param>
/// <param name="Widest">The longest texts, any digits (<see cref="TextFit"/>).</param>
public sealed record SliderScale(Func<double, double> ToTravel, Func<double, double> FromTravel, Func<double, string> Text, string[] Widest);

/// <summary>
/// The row widgets of the <see cref="TuningPanel"/>: a label, the control
/// (slider with a typed-number readout, colour picker, check box or
/// dropdown) and a reset button, lit while the value differs from its
/// default. Rows go into <see cref="Section"/>, the section being filled.
/// The labels share one column, as wide as the longest label up to
/// <see cref="MaxLabelWidth"/> (<see cref="FitLabels"/>).
/// </summary>
public sealed class TuningRows
{
    /// <summary>The section the next rows go into.</summary>
    public VBoxContainer? Section { get; set; }

    /// <summary>The input action that discards a typed number (and nothing else: the panel stays open).</summary>
    public StringName CancelAction { get; set; } = "ui_cancel";

    /// <summary>Narrowest and widest label column (px at the 1600x900 base). Longer
    /// labels end in an ellipsis and show in full in their tooltip.</summary>
    public const float MinLabelWidth = 150f, MaxLabelWidth = 240f;

    /// <summary>The labels added since the last <see cref="FitLabels"/>.</summary>
    private readonly System.Collections.Generic.List<Label> _labels = new();

    /// <summary>The slider readouts added since then, with the longest texts they show.</summary>
    private readonly System.Collections.Generic.List<(Button Readout, string[] Widest)> _readouts = new();

    /// <summary>Narrowest readout (px).</summary>
    private const float MinReadoutWidth = 56f;

    /// <summary>The open number field, if any: a click outside it applies it.</summary>
    private LineEdit? _numberEdit;

    private HBoxContainer AddRow(string label, string tooltip)
    {
        var row = new HBoxContainer();
        var text = new Label
        {
            Text = label, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            TooltipText = tooltip, MouseFilter = Control.MouseFilterEnum.Pass,
        };
        row.AddChild(text);
        Section!.AddChild(row);
        _labels.Add(text);
        return row;
    }

    /// <summary>
    /// Gives the labels added since the last call one column width: the
    /// longest label's, within <see cref="MinLabelWidth"/>..<see cref="MaxLabelWidth"/>.
    /// The slider readouts get the width of their longest text, so a slider keeps its size while it is dragged.
    /// Call once the rows are in the tree (the font comes from the theme).
    /// </summary>
    public void FitLabels()
    {
        float width = MinLabelWidth;
        foreach (Label label in _labels)
            width = Mathf.Max(width, TextWidth(label) + 8f);
        width = Mathf.Min(width, MaxLabelWidth);
        foreach (Label label in _labels)
        {
            label.CustomMinimumSize = new Vector2(width, 0f);
            if (TextWidth(label) + 8f > width)
                label.TooltipText = $"{label.Text}\n{label.TooltipText}";
        }
        _labels.Clear();
        foreach (var (readout, widest) in _readouts)
            readout.CustomMinimumSize = new Vector2(
                Mathf.Max(MinReadoutWidth, TextFit.Width(readout, widest) + readout.GetThemeStylebox("normal").GetMinimumSize().X), 0f);
        _readouts.Clear();
    }

    private static float TextWidth(Label label) =>
        label.GetThemeFont("font").GetStringSize(label.Text, HorizontalAlignment.Left, -1, label.GetThemeFontSize("font_size")).X;

    /// <summary>The row's reset button: enabled while the value differs from its default.</summary>
    private static Button AddResetButton(HBoxContainer row, Action reset)
    {
        var button = new Button { Text = "↺", TooltipText = "Reset to default", FocusMode = Control.FocusModeEnum.None, Flat = true };
        button.Pressed += reset;
        row.AddChild(button);
        return button;
    }

    /// <summary>Adds a slider row; returns what shows a value set elsewhere (without calling <paramref name="changed"/>).</summary>
    public Action<double> AddSlider(string label, string tooltip, double min, double max, double step, Func<double> current, double initial, Action<double> changed,
        SliderScale? scale = null)
    {
        HBoxContainer row = AddRow(label, tooltip);
        double value = current();
        var slider = new HSlider
        {
            MinValue = scale != null ? 0.0 : Math.Min(min, Math.Min(value, initial)),
            MaxValue = scale != null ? 1.0 : Math.Max(max, Math.Max(value, initial)),
            Step = scale != null ? 0.001 : step, Value = scale?.ToTravel(value) ?? value,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.None,
            Scrollable = false, // the wheel scrolls the page, not the slider under the cursor
        };
        string Shown(double v) => scale != null ? scale.Text(v) : Format((float)v, step);
        // Puts the slider at a value set elsewhere.
        void Place(double v)
        {
            if (scale == null)
            {
                slider.MinValue = Math.Min(slider.MinValue, v);
                slider.MaxValue = Math.Max(slider.MaxValue, v);
            }
            slider.SetValueNoSignal(scale?.ToTravel(v) ?? v);
        }
        // Click the number to type one.
        var readout = new Button
        {
            Text = Shown(value), CustomMinimumSize = new Vector2(MinReadoutWidth, 0f), Alignment = HorizontalAlignment.Right,
            Flat = true, FocusMode = Control.FocusModeEnum.None, TooltipText = "Click to type a value", MouseDefaultCursorShape = Control.CursorShape.Ibeam,
        };
        row.AddChild(slider);
        row.AddChild(readout);
        _readouts.Add((readout, scale?.Widest ?? WidestNumbers(slider.MinValue, slider.MaxValue, step)));
        Button reset = null!;
        // Sets the value exactly: the slider snaps to its step, a reset or typed value need not.
        void SetExactly(double v)
        {
            Place(v);
            changed(v);
            if (scale != null)
                Place(v = current()); // as its owner limits it
            readout.Text = Shown(v);
            reset.Disabled = Same(v, initial);
        }
        reset = AddResetButton(row, () => SetExactly(initial));
        reset.Disabled = Same(value, initial);
        slider.ValueChanged += travel =>
        {
            double v = scale?.FromTravel(travel) ?? travel;
            // A stop is a stretch of the travel at the low end: the grabber snaps to the end.
            if (scale != null && scale.ToTravel(v) <= 0.0)
                slider.SetValueNoSignal(0.0);
            changed(v);
            readout.Text = Shown(v);
            reset.Disabled = Same(v, initial);
        };
        readout.Pressed += () => EditNumber(readout, current(), step, SetExactly);
        return v =>
        {
            Place(v);
            readout.Text = Shown(v);
            reset.Disabled = Same(v, initial);
        };
    }

    /// <summary>The longest numbers a slider shows at its own steps.</summary>
    private static string[] WidestNumbers(double min, double max, double step)
    {
        // As many decimals as the steps and the start need, within what Format shows.
        int decimals = 0;
        while (decimals < 6 && !(Whole(step * Math.Pow(10, decimals)) && Whole(min * Math.Pow(10, decimals))))
            decimals++;
        string fraction = decimals > 0 ? "." + new string('0', decimals) : "";
        string Widest(double v) => Math.Abs(Math.Truncate(v)).ToString("0", CultureInfo.InvariantCulture) + fraction;
        return new[] { (min < 0.0 ? "-" : "") + Widest(min), (max < 0.0 ? "-" : "") + Widest(max) };

        static bool Whole(double v) => Math.Abs(v - Math.Round(v)) < 1e-4;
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
            if (accept && TuningValues.ParseNumber(edit.Text) is double typed)
                apply(typed);
            readout.Visible = true;
            _numberEdit = null;
            edit.QueueFree();
        }
        edit.TextSubmitted += _ => Finish(true);
        edit.FocusExited += () => Finish(true);
        edit.GuiInput += e =>
        {
            if (e.IsActionPressed(CancelAction))
            {
                edit.AcceptEvent(); // Esc: closes the field, not the panel
                Finish(false);
            }
        };
        _numberEdit = edit;
        edit.GrabFocus();
    }

    /// <summary>The panel's <see cref="Node._Input"/>: clicks on unfocusable controls (sliders,
    /// the page) would not take the focus away from an open number field.</summary>
    public void Input(InputEvent @event)
    {
        if (_numberEdit is LineEdit edit && @event is InputEventMouseButton { Pressed: true } click
            && !edit.GetGlobalRect().HasPoint(click.Position))
            edit.ReleaseFocus();
    }

    /// <param name="alpha">The picker edits alpha too (a colour whose alpha is a strength).</param>
    public void AddColor(string label, string tooltip, Color value, Func<Color> initial, Action<Color> changed, bool alpha = false)
    {
        HBoxContainer row = AddRow(label, tooltip);
        var picker = new ColorPickerButton { Color = value, EditAlpha = alpha, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 22f) };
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

    /// <summary>Adds a check box row; returns what shows a value set elsewhere (without calling <paramref name="changed"/>).</summary>
    public Action<bool> AddCheck(string label, string tooltip, bool value, bool initial, Action<bool> changed)
    {
        HBoxContainer row = AddRow(label, tooltip);
        var check = new CheckBox { ButtonPressed = value, FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddChild(check);
        Button reset = AddResetButton(row, () => check.ButtonPressed = initial);
        reset.Disabled = value == initial;
        check.Toggled += on =>
        {
            changed(on);
            reset.Disabled = on == initial;
        };
        return on =>
        {
            check.SetPressedNoSignal(on);
            reset.Disabled = on == initial;
        };
    }

    /// <summary>A dropdown over <paramref name="labels"/>, which stand for <paramref name="values"/>
    /// (a value not among them shows no item).</summary>
    public void AddChoice(string label, string tooltip, string[] labels, long[] values, long value, long initial, Action<long> changed)
    {
        HBoxContainer row = AddRow(label, tooltip);
        var list = new OptionButton { FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (string choice in labels)
            list.AddItem(choice.Trim());
        list.Selected = Array.IndexOf(values, value);
        row.AddChild(list);
        Button reset = null!;
        reset = AddResetButton(row, () =>
        {
            list.Selected = Array.IndexOf(values, initial);
            changed(initial);
            reset.Disabled = true;
        });
        reset.Disabled = value == initial;
        list.ItemSelected += i =>
        {
            changed(values[i]);
            reset.Disabled = values[i] == initial;
        };
    }

    /// <summary>Equal at float precision: values stored as floats (0.1f reads back as
    /// 0.10000000149) must match their double source (0.1 from JSON).</summary>
    private static bool Same(double a, double b) => Mathf.IsEqualApprox((float)a, (float)b);

    /// <summary>A slider readout: at least three decimals, more when the slider's step is finer.</summary>
    private static string Format(float v, double step)
    {
        int decimals = 3;
        while (decimals < 6 && step > 0 && step < Math.Pow(10, -decimals) * 0.999)
            decimals++;
        return v.ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture);
    }
}
