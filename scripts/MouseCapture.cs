using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The one owner of the mouse mode. Overlays that need the cursor (pause menu,
/// tuning panel) hold it free while they are open; when none does, the mouse
/// is captured for mouse look. So closing one overlay never steals the cursor
/// from another, and a click in the world never recaptures it while one is open.
/// </summary>
public static class MouseCapture
{
    private static readonly HashSet<Node> Holders = new();

    /// <summary>True while any open overlay needs the cursor.</summary>
    public static bool CursorWanted
    {
        get
        {
            Holders.RemoveWhere(n => !GodotObject.IsInstanceValid(n) || !n.IsInsideTree());
            return Holders.Count > 0;
        }
    }

    public static void SetCursorWanted(Node holder, bool wanted)
    {
        if (wanted)
            Holders.Add(holder);
        else
            Holders.Remove(holder);
        Apply();
    }

    /// <summary>Captures the mouse unless an overlay needs the cursor, or never in a <see cref="BackgroundRun"/>.</summary>
    public static void Apply() =>
        Input.MouseMode = CursorWanted || BackgroundRun.Active ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
}
