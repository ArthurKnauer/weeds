using System;
using Godot;

namespace Meadow;

/// <summary>
/// Short notes at the top centre about what a key just did to the world
/// ("Grass and flowers: off"), stacked like a chat, newest at the bottom.
/// Each stays <see cref="Duration"/> seconds and fades out at the end.
/// Anything can <see cref="Post"/> one without a reference to the overlay;
/// the <see cref="Hud"/> adds it. It keeps running while the game is paused.
/// </summary>
public partial class Toasts : VBoxContainer
{
    public const double Duration = 3.0;
    private const double FadeTime = 0.4;
    private const int MaxShown = 5;

    private static event Action<string, string?>? Posted;

    /// <summary>Shows a note (does nothing when no overlay is in the scene, as in the tests). A note with a
    /// <paramref name="topic"/> replaces the last one of that topic, so a value changed step by step fills no stack.</summary>
    public static void Post(string text, string? topic = null) => Posted?.Invoke(text, topic);

    /// <summary>"on" or "off", for toggle notes.</summary>
    public static string OnOff(bool on) => on ? "on" : "off";

    public override void _EnterTree()
    {
        Posted += Add;
        ProcessMode = ProcessModeEnum.Always;
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = UiTheme.Toast;
        AnchorLeft = 0.5f;
        AnchorRight = 0.5f;
        OffsetTop = 16f;
        GrowHorizontal = GrowDirection.Both;
        AddThemeConstantOverride("separation", 4);
    }

    public override void _ExitTree() => Posted -= Add;

    private void Add(string text, string? topic)
    {
        if (topic != null)
            foreach (Node child in GetChildren())
                if (child.GetMeta(TopicMeta, "").AsString() == topic)
                {
                    RemoveChild(child);
                    child.QueueFree();
                }
        if (GetChildCount() >= MaxShown)
        {
            Node oldest = GetChild(0);
            RemoveChild(oldest);
            oldest.QueueFree();
        }
        var panel = new PanelContainer { ThemeTypeVariation = UiTheme.OverlayPanel, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        panel.AddChild(new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center });
        panel.SetMeta(AgeMeta, 0.0);
        panel.SetMeta(TopicMeta, topic ?? "");
        AddChild(panel);
    }

    private static readonly StringName AgeMeta = "toast_age", TopicMeta = "toast_topic";

    public override void _Process(double delta)
    {
        foreach (Node child in GetChildren())
        {
            if (child is not Control toast)
                continue;
            double age = toast.GetMeta(AgeMeta).AsDouble() + GameTime.Unscaled(delta);
            if (age >= Duration)
            {
                RemoveChild(toast);
                toast.QueueFree();
                continue;
            }
            toast.SetMeta(AgeMeta, age);
            toast.Modulate = new Color(1f, 1f, 1f, (float)Math.Clamp((Duration - age) / FadeTime, 0.0, 1.0));
        }
    }
}
