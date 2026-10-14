using Godot;

namespace Meadow;

/// <summary>
/// Registers the game's input actions in code so the bindings live next to
/// the code that uses them. Physical keycodes keep WASD layout-independent.
/// </summary>
public static class InputActions
{
    public const string MoveForward = "move_forward";
    public const string MoveBack = "move_back";
    public const string MoveLeft = "move_left";
    public const string MoveRight = "move_right";
    public const string Sprint = "sprint";
    public const string Jump = "jump";
    public const string PauseMenu = "pause_menu";
    public const string ToggleFullscreen = "toggle_fullscreen";
    public const string ToggleStats = "toggle_stats";
    public const string Screenshot = "screenshot";
    public const string TogglePerf = "toggle_perf";
    public const string MeasureGpuCosts = "measure_gpu_costs";
    public const string WindUp = "wind_up";
    public const string WindDown = "wind_down";
    public const string ToggleGrass = "toggle_grass";
    public const string ToggleFly = "toggle_fly";
    public const string ToggleTuning = "toggle_tuning";
    public const string Descend = "descend";

    private static bool _registered;

    public static void Register()
    {
        if (_registered)
            return;
        _registered = true;

        Add(MoveForward, Key.W, Key.Up);
        Add(MoveBack, Key.S, Key.Down);
        Add(MoveLeft, Key.A, Key.Left);
        Add(MoveRight, Key.D, Key.Right);
        Add(Sprint, Key.Shift);
        Add(Jump, Key.Space);
        Add(PauseMenu, Key.Escape);
        Add(ToggleFullscreen, Key.F11);
        Add(ToggleStats, Key.F3);
        Add(TogglePerf, Key.F4);
        Add(MeasureGpuCosts, Key.F5);
        Add(ToggleGrass, Key.Key1);
        Add(ToggleFly, Key.F);
        Add(ToggleTuning, Key.F7);
        Add(Descend, Key.Ctrl, Key.C);
        Add(Screenshot, Key.F12);
        Add(WindUp, Key.Equal, Key.KpAdd);
        Add(WindDown, Key.Minus, Key.KpSubtract);
    }

    private static void Add(string action, params Key[] keys)
    {
        if (!InputMap.HasAction(action))
            InputMap.AddAction(action);

        foreach (Key key in keys)
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }
}
