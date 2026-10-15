using Godot;

namespace Meadow;

/// <summary>
/// The one look of the game's own UI (pause menu, tuning panel, perf panel):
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

    // --- Themes --------------------------------------------------------------

    /// <summary>The pause menu.</summary>
    public static Theme Menu { get; } = Build(fontSize: 15, titleSize: 25);
    /// <summary>The F7 tuning panel: dense rows.</summary>
    public static Theme Tuning { get; } = Build(fontSize: 13, titleSize: 15);
    /// <summary>The F4 perf panel.</summary>
    public static Theme Perf { get; } = Build(fontSize: 14, titleSize: 14);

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
        return theme;
    }

}
