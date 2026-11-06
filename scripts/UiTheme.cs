using Godot;

namespace Meadow;

/// <summary>
/// The one look of the game's own UI (pause menu, tuning panel, perf panel, toasts):
/// palette, font sizes, panel styles and spacing. Each panel sets one of the
/// themes below on its root, so its controls need no per-control overrides.
/// The themes differ only in their font sizes. Sizes are in pixels at the base
/// resolution (1600x900); the <c>canvas_items</c> stretch mode in project.godot
/// scales them with the window.
/// </summary>
public static class UiTheme
{
    // --- Palette -------------------------------------------------------------

    public static readonly Color Text = new(0.92f, 0.93f, 0.9f);
    public static readonly Color Bright = new(1f, 0.97f, 0.9f);
    public static readonly Color Muted = new(0.7f, 0.72f, 0.76f);
    /// <summary>Section headings.</summary>
    public static readonly Color Accent = new(1f, 0.85f, 0.5f);
    /// <summary>Dims the world behind the pause menu.</summary>
    public static readonly Color Scrim = new(0f, 0f, 0f, 0.35f);

    // --- Type variations (set as ThemeTypeVariation) -------------------------

    /// <summary>Label: the panel's title.</summary>
    public const string Title = "Title";
    /// <summary>Label: a section heading.</summary>
    public const string Heading = "Heading";
    /// <summary>Label: secondary text.</summary>
    public const string Note = "Note";
    /// <summary>PanelContainer: an opaque, framed dialog (the pause menu).</summary>
    public const string DialogPanel = "DialogPanel";
    /// <summary>PanelContainer: a see-through debug overlay beside the world.</summary>
    public const string OverlayPanel = "OverlayPanel";
    /// <summary>TabContainer: tabs without a frame around the page.</summary>
    public const string PlainTabs = "PlainTabs";
    /// <summary>Box container: wide gaps between its children.</summary>
    public const string Spaced = "Spaced";
    /// <summary>Box container: settings rows, close together.</summary>
    public const string Rows = "Rows";

    /// <summary>Button: a big picture button of the kids' menu (<see cref="KidMenu"/>), its icon drawn on it.</summary>
    public const string KidButton = "KidButton";
    /// <summary>Button: the kids' menu button of the team being played, framed in the accent colour.</summary>
    public const string KidButtonPlayed = "KidButtonPlayed";
    /// <summary>Label: the short caption under a kids' menu button.</summary>
    public const string KidLabel = "KidLabel";

    // --- Themes --------------------------------------------------------------

    /// <summary>The pause menu.</summary>
    public static Theme Menu { get; } = Build(fontSize: 15, titleSize: 25);
    /// <summary>The F7 tuning panel: dense rows.</summary>
    public static Theme Tuning { get; } = Build(fontSize: 13, titleSize: 15);
    /// <summary>The F4 perf panel.</summary>
    public static Theme Perf { get; } = Build(fontSize: 14, titleSize: 14);
    /// <summary>The toast notes at the top (<see cref="Toasts"/>).</summary>
    public static Theme Toast { get; } = Build(fontSize: 15, titleSize: 15);

    private static Theme Build(int fontSize, int titleSize)
    {
        var theme = new Theme { DefaultFontSize = fontSize };
        theme.SetColor("font_color", "Label", Text);

        theme.SetTypeVariation(Title, "Label");
        theme.SetFontSize("font_size", Title, titleSize);
        theme.SetColor("font_color", Title, Bright);

        // The top margin sets a heading off from the rows above it.
        theme.SetTypeVariation(Heading, "Label");
        theme.SetFontSize("font_size", Heading, fontSize + 1);
        theme.SetColor("font_color", Heading, Accent);
        theme.SetStylebox("normal", Heading, new StyleBoxEmpty { ContentMarginTop = 7f });

        theme.SetTypeVariation(Note, "Label");
        theme.SetColor("font_color", Note, Muted);

        // Foldable sections read as headings too.
        theme.SetFontSize("font_size", "FoldableContainer", fontSize + 1);
        theme.SetColor("font_color", "FoldableContainer", Accent);

        var dialog = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.08f, 0.07f, 0.94f),
            BorderColor = new Color(1f, 0.9f, 0.7f, 0.18f),
            ContentMarginLeft = 24f, ContentMarginRight = 24f, ContentMarginTop = 20f, ContentMarginBottom = 20f,
        };
        dialog.SetCornerRadiusAll(8);
        dialog.SetBorderWidthAll(1);
        theme.SetTypeVariation(DialogPanel, "PanelContainer");
        theme.SetStylebox("panel", DialogPanel, dialog);

        var overlay = new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.06f, 0.08f, 0.78f),
            ContentMarginLeft = 10f, ContentMarginRight = 10f, ContentMarginTop = 10f, ContentMarginBottom = 10f,
        };
        overlay.SetCornerRadiusAll(4);
        theme.SetTypeVariation(OverlayPanel, "PanelContainer");
        theme.SetStylebox("panel", OverlayPanel, overlay);

        theme.SetTypeVariation(PlainTabs, "TabContainer");
        theme.SetStylebox("panel", PlainTabs, new StyleBoxEmpty { ContentMarginTop = 8f });

        theme.SetTypeVariation(Spaced, "BoxContainer");
        theme.SetConstant("separation", Spaced, 10);
        theme.SetTypeVariation(Rows, "BoxContainer");
        theme.SetConstant("separation", Rows, 3);

        theme.SetTypeVariation(KidLabel, "Label");
        theme.SetFontSize("font_size", KidLabel, 30);
        theme.SetColor("font_color", KidLabel, Bright);
        theme.SetTypeVariation(KidButton, "Button");
        theme.SetTypeVariation(KidButtonPlayed, "Button");
        foreach ((string name, Color border, int width) in new[] { (KidButton, new Color(1f, 0.9f, 0.7f, 0.25f), 3), (KidButtonPlayed, Accent, 8) })
        {
            StyleBoxFlat Box(Color fill)
            {
                var box = new StyleBoxFlat { BgColor = fill, BorderColor = border };
                box.SetCornerRadiusAll(28);
                box.SetBorderWidthAll(width);
                return box;
            }
            theme.SetStylebox("normal", name, Box(new Color(0.16f, 0.2f, 0.18f)));
            theme.SetStylebox("hover", name, Box(new Color(0.24f, 0.3f, 0.26f)));
            theme.SetStylebox("pressed", name, Box(new Color(0.3f, 0.36f, 0.3f)));
            theme.SetStylebox("focus", name, new StyleBoxFlat { DrawCenter = false, BorderColor = Bright, ExpandMarginLeft = 4f, ExpandMarginRight = 4f, ExpandMarginTop = 4f, ExpandMarginBottom = 4f, CornerRadiusTopLeft = 32, CornerRadiusTopRight = 32, CornerRadiusBottomLeft = 32, CornerRadiusBottomRight = 32, BorderWidthLeft = 3, BorderWidthRight = 3, BorderWidthTop = 3, BorderWidthBottom = 3 });
        }

        // Godot's unchecked box is a faint outline, lost on the dark panels.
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
