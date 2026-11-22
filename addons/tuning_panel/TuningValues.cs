using System;
using System.Globalization;
using System.Linq;
using Godot;

namespace TuningKit;

/// <summary>Value conversions and hint parsing for the tuning panel: no scene, no UI.</summary>
public static class TuningValues
{
    public readonly record struct Range(double Min, double Max, double Step);

    /// <summary>Slider range from a <see cref="PropertyHint.Range"/> hint ("min,max[,step][,or_greater…]"),
    /// else 0..2x <paramref name="value"/> (or -2x..0 for a negative value).</summary>
    public static Range SliderRange(PropertyHint hint, string hintString, double value)
    {
        if (hint == PropertyHint.Range)
        {
            string[] parts = hintString.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double min)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double max)
                && max > min)
            {
                double step = parts.Length >= 3 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double s) && s > 0
                    ? s
                    : (max - min) / 1000;
                return new Range(min, max, step);
            }
        }
        double span = Math.Max(Math.Abs(value) * 2, 1);
        return value < 0 ? new Range(-span, 0, span / 1000) : new Range(0, span, span / 1000);
    }

    /// <summary>Labels and values of an <see cref="PropertyHint.Enum"/> hint ("A,B" or "A:3,B:7"), or null.</summary>
    public static (string[] Labels, long[] Values)? EnumChoices(PropertyHint hint, string hintString)
    {
        if (hint != PropertyHint.Enum || hintString.Length == 0)
            return null;
        string[] items = hintString.Split(',');
        var labels = new string[items.Length];
        var values = new long[items.Length];
        long next = 0;
        for (int i = 0; i < items.Length; i++)
        {
            string item = items[i];
            int colon = item.LastIndexOf(':');
            if (colon > 0 && long.TryParse(item[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
            {
                labels[i] = item[..colon].Trim();
                values[i] = value;
            }
            else
            {
                labels[i] = item.Trim();
                values[i] = next;
            }
            next = values[i] + 1;
        }
        return (labels, values);
    }

    /// <summary>
    /// <paramref name="value"/> as <paramref name="type"/>, or Nil when it cannot be one.
    /// Numbers and bools convert into each other (JSON has one number type; saved
    /// whole floats may come back as ints); a colour is a Color, a Vector3, a
    /// list of 3 or 4 numbers or an HTML string ("#rrggbb").
    /// </summary>
    public static Variant Convert(Variant value, Variant.Type type)
    {
        Variant.Type from = value.VariantType;
        if (from == type || type == Variant.Type.Nil)
            return value;
        bool number = from is Variant.Type.Float or Variant.Type.Int or Variant.Type.Bool;
        switch (type)
        {
            case Variant.Type.Float when number:
                return value.AsDouble();
            case Variant.Type.Int when number:
                return (long)Math.Round(value.AsDouble());
            case Variant.Type.Bool when from is Variant.Type.Float or Variant.Type.Int:
                return value.AsDouble() != 0;
            case Variant.Type.Color or Variant.Type.Vector3:
                if (ToColor(value) is not Color color)
                    return default;
                return type == Variant.Type.Color ? color : new Vector3(color.R, color.G, color.B);
            default:
                return default;
        }
    }

    /// <summary>A colour value as a Color (a Vector3 gets alpha 1), or null if it is none.</summary>
    public static Color? ToColor(Variant value)
    {
        switch (value.VariantType)
        {
            case Variant.Type.Color:
                return value.AsColor();
            case Variant.Type.Vector3:
                Vector3 v = value.AsVector3();
                return new Color(v.X, v.Y, v.Z);
            case Variant.Type.String when Color.HtmlIsValid(value.AsString()):
                return Color.FromHtml(value.AsString());
            case Variant.Type.Array:
                var items = value.AsGodotArray();
                if (items.Count is not (3 or 4) || items.Any(i => i.VariantType is not (Variant.Type.Float or Variant.Type.Int)))
                    return null;
                return new Color((float)items[0].AsDouble(), (float)items[1].AsDouble(), (float)items[2].AsDouble(),
                    items.Count == 4 ? (float)items[3].AsDouble() : 1f);
            default:
                return null;
        }
    }

    /// <summary>Equal up to float precision, a Color matching a Vector3 of the same components:
    /// scenes store doubles, sliders write floats back.</summary>
    public static bool EqualApprox(Variant a, Variant b) => (a.VariantType, b.VariantType) switch
    {
        (Variant.Type.Float or Variant.Type.Int, Variant.Type.Float or Variant.Type.Int) => Mathf.IsEqualApprox((float)a.AsDouble(), (float)b.AsDouble()),
        (Variant.Type.Color or Variant.Type.Vector3, Variant.Type.Color or Variant.Type.Vector3) => ToColor(a)!.Value.IsEqualApprox(ToColor(b)!.Value),
        _ => a.Equals(b),
    };

    /// <summary>A value as .tscn / project.godot text, floats to three decimals.</summary>
    public static string Format(Variant value) => value.VariantType switch
    {
        Variant.Type.Bool => value.AsBool() ? "true" : "false",
        Variant.Type.Float => Number(value.AsDouble()),
        Variant.Type.Color => $"Color({Number(value.AsColor().R)}, {Number(value.AsColor().G)}, {Number(value.AsColor().B)}, {Number(value.AsColor().A)})",
        Variant.Type.Vector3 => $"Vector3({Number(value.AsVector3().X)}, {Number(value.AsVector3().Y)}, {Number(value.AsVector3().Z)})",
        _ => GD.VarToStr(value),
    };

    private static string Number(double v) => ((float)v).ToString("0.###", CultureInfo.InvariantCulture);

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
}
