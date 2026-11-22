using Godot;

namespace TuningKit;

/// <summary>
/// The panel's look when the game sets no <see cref="Control.Theme"/> on it: a
/// see-through dark frame, small type, accent-coloured section titles and check
/// boxes that stand out on the dark ground. A game theme styles the panel through
/// the type variations named by <see cref="TuningPanel.FrameVariation"/> (a
/// PanelContainer) and <see cref="TuningPanel.TitleVariation"/> (a Label).
/// </summary>
public static class TuningTheme
{
    public static readonly Color Text = new(0.92f, 0.93f, 0.9f);
    public static readonly Color Bright = new(1f, 0.97f, 0.9f);
    public static readonly Color Accent = new(1f, 0.85f, 0.5f);

    public static Theme Create(int fontSize = 13, int titleSize = 15)
    {
        var theme = new Theme { DefaultFontSize = fontSize };
        theme.SetColor("font_color", "Label", Text);

        theme.SetTypeVariation(TuningPanel.DefaultTitleVariation, "Label");
        theme.SetFontSize("font_size", TuningPanel.DefaultTitleVariation, titleSize);
        theme.SetColor("font_color", TuningPanel.DefaultTitleVariation, Bright);

        theme.SetFontSize("font_size", "FoldableContainer", fontSize + 1);
        theme.SetColor("font_color", "FoldableContainer", Accent);

        var frame = new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.06f, 0.08f, 0.78f),
            ContentMarginLeft = 10f, ContentMarginRight = 10f, ContentMarginTop = 10f, ContentMarginBottom = 10f,
        };
        frame.SetCornerRadiusAll(4);
        theme.SetTypeVariation(TuningPanel.DefaultFrameVariation, "PanelContainer");
        theme.SetStylebox("panel", TuningPanel.DefaultFrameVariation, frame);

        int box = fontSize + 3;
        theme.SetIcon("unchecked", "CheckBox", CheckIcon(box, on: false, enabled: true));
        theme.SetIcon("checked", "CheckBox", CheckIcon(box, on: true, enabled: true));
        theme.SetIcon("unchecked_disabled", "CheckBox", CheckIcon(box, on: false, enabled: false));
        theme.SetIcon("checked_disabled", "CheckBox", CheckIcon(box, on: true, enabled: false));
        return theme;
    }

    /// <summary>A check box icon: a clearly framed empty box, or an accent box with a tick.</summary>
    private static ImageTexture CheckIcon(int size, bool on, bool enabled)
    {
        string Hex(Color c) => "#" + c.ToHtml(false);
        string alpha = enabled ? "1" : "0.4";
        string body = on
            ? $"<rect x='1' y='1' width='14' height='14' rx='3' fill='{Hex(Accent)}'/>"
              + "<path d='M4 8.2 L6.8 11 L12 5.2' fill='none' stroke='#1a1712' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'/>"
            : $"<rect x='1.5' y='1.5' width='13' height='13' rx='2.5' fill='#000' fill-opacity='0.35' stroke='{Hex(Text)}' stroke-opacity='0.8' stroke-width='1.5'/>";
        string svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='16' height='16' viewBox='0 0 16 16' opacity='{alpha}'>{body}</svg>";
        var image = new Image();
        image.LoadSvgFromString(svg, size / 16f);
        return ImageTexture.CreateFromImage(image);
    }
}
