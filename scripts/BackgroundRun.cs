using Godot;

namespace Meadow;

/// <summary>
/// `--background`: a launch made for the user's benefit that should stay out of their way (tests,
/// benches, screenshots run by an agent). The window is minimised and never takes focus, the master bus
/// is muted, and the mouse is never captured (<see cref="MouseCapture"/>). Applied by the one autoload
/// (<see cref="InputActions"/>), before any scene, so the test scenes get it too.
/// </summary>
public static class BackgroundRun
{
    public static bool Active { get; } = CommandLine.Has("--background");

    public static void Apply(Node autoload)
    {
        if (!Active)
            return;
        // Godot draws nothing while every window is minimised: a 1x1 window keeps it drawing.
        // A native window, not one drawn inside the minimised one. Embedding stays off for the run
        // (Godot can't switch it back while the window is shown): popups open as their own windows.
        autoload.GetTree().Root.GuiEmbedSubwindows = false;
        autoload.CallDeferred(Node.MethodName.AddChild, new Window
        {
            Size = Vector2I.One, Borderless = true, Unfocusable = true, Transient = false,
            Position = new Vector2I(0, 0), Title = "background run",
        });
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.NoFocus, true);
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Minimized);
        AudioServer.SetBusMute(0, true);
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }
}
