using System;
using System.Collections.Generic;
using Godot;

namespace TuningKit;

/// <summary>The width a changing text needs, so what shows it can keep one size (and its neighbours their place).</summary>
public static class TextFit
{
    /// <summary>The widest of <paramref name="samples"/> in <paramref name="control"/>'s font, whatever their digits are:
    /// in a proportional font "11" is narrower than "00". Call it with the control in the tree (the theme's font).</summary>
    public static float Width(Control control, IEnumerable<string> samples)
    {
        Font font = control.GetThemeFont("font");
        int size = control.GetThemeFontSize("font_size");
        float width = 0f;
        foreach (string sample in samples)
            for (char digit = '0'; digit <= '9'; digit++)
                width = Math.Max(width, font.GetStringSize(WithDigits(sample, digit), HorizontalAlignment.Left, -1, size).X);
        return Mathf.Ceil(width);
    }

    /// <summary><paramref name="text"/> with every digit replaced by <paramref name="digit"/>.</summary>
    private static string WithDigits(string text, char digit) =>
        string.Create(text.Length, (text, digit), static (span, s) =>
        {
            for (int i = 0; i < span.Length; i++)
                span[i] = char.IsAsciiDigit(s.text[i]) ? s.digit : s.text[i];
        });
}
