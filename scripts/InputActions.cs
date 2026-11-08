using Godot;

namespace Meadow;

/// <summary>
/// Registers the game's input actions in code so the bindings live next to
/// the code that uses them. Physical keycodes keep WASD layout-independent.
/// An autoload (project.godot), so the actions exist before any scene's
/// <c>_Ready</c>. The names are <see cref="StringName"/>s: a string would be
/// converted into a new (finalizable) StringName on every per-frame input check.
/// </summary>
public partial class InputActions : Node
{
    public static readonly StringName MoveForward = "move_forward";
    public static readonly StringName MoveBack = "move_back";
    public static readonly StringName MoveLeft = "move_left";
    public static readonly StringName MoveRight = "move_right";
    public static readonly StringName Sprint = "sprint";
    public static readonly StringName SoccerForward = "soccer_forward", SoccerBack = "soccer_back",
        SoccerLeft = "soccer_left", SoccerRight = "soccer_right", SoccerPass = "soccer_pass",
        SoccerShoot = "soccer_shoot", SoccerSlide = "soccer_slide";
    /// <summary>Space.</summary>
    public static readonly StringName Jump = "jump";
    /// <summary>Left mouse button: the player's hit, which stuns skeletons (<see cref="PlayerController.AttackedThisFrame"/>).</summary>
    public static readonly StringName Attack = "attack";
    /// <summary>Right mouse button: a short fast flight forward (<see cref="PlayerDash"/>).</summary>
    public static readonly StringName Dash = "dash";
    public static readonly StringName PauseMenu = "pause_menu";
    public static readonly StringName ToggleFullscreen = "toggle_fullscreen";
    public static readonly StringName ToggleStats = "toggle_stats";
    public static readonly StringName Screenshot = "screenshot";
    public static readonly StringName TogglePerf = "toggle_perf";
    public static readonly StringName MeasureGpuCosts = "measure_gpu_costs";
    public static readonly StringName ToggleGrass = "toggle_grass";
    public static readonly StringName ToggleWindView = "toggle_wind_view";
    public static readonly StringName ToggleTrampleView = "toggle_trample_view";
    /// <summary>B: the ball debug view (<see cref="Pumpkins.DebugView"/>): what touches the ball, and the dribble's spring.</summary>
    public static readonly StringName ToggleBallDebug = "toggle_ball_debug";
    public static readonly StringName ToggleCanopySim = "toggle_canopy_sim";
    public static readonly StringName ToggleFadeBall = "toggle_fade_ball";
    public static readonly StringName ToggleDistanceMarkers = "toggle_distance_markers";
    public static readonly StringName ToggleFadeCoverage = "toggle_fade_coverage";
    public static readonly StringName ToggleBlurTaming = "toggle_blur_taming";
    public static readonly StringName ToggleTufts = "toggle_tufts";
    public static readonly StringName ToggleWindTurn = "toggle_wind_turn";
    public static readonly StringName ToggleTimeFreeze = "toggle_time_freeze";
    public static readonly StringName ToggleCullFreeze = "toggle_cull_freeze";
    public static readonly StringName CycleHzbView = "cycle_hzb_view";
    public static readonly StringName ToggleOcclusion = "toggle_occlusion";
    public static readonly StringName ToggleCullRadii = "toggle_cull_radii";
    public static readonly StringName ToggleFly = "toggle_fly";
    /// <summary>Third person (the default in play) or first person (<see cref="PlayerController.ThirdPerson"/>).</summary>
    public static readonly StringName ToggleView = "toggle_view";
    /// <summary>100 m to the right and turned around: a jump the occlusion culling must survive.</summary>
    public static readonly StringName TeleportSide = "teleport_side";
    public static readonly StringName ToggleTuning = "toggle_tuning";
    /// <summary>Held: crouches on foot, moves down while flying.</summary>
    public static readonly StringName Crouch = "crouch";
    public static readonly StringName CycleShadingView = "cycle_shading_view";
    public static readonly StringName CycleShadingViewBack = "cycle_shading_view_back";
    public static readonly StringName ResetShadingView = "reset_shading_view";

    public override void _EnterTree()
    {
        BackgroundRun.Apply(this); // the one autoload: before any scene
        Add(MoveForward, Key.W, Key.Up);
        Add(MoveBack, Key.S, Key.Down);
        Add(MoveLeft, Key.A, Key.Left);
        Add(MoveRight, Key.D, Key.Right);
        // The assisted preset uses WASD only; the camera follows the ball or attacking goal.
        Add(SoccerForward, Key.W);
        Add(SoccerBack, Key.S);
        Add(SoccerLeft, Key.A);
        Add(SoccerRight, Key.D);
        Add(SoccerPass, Key.J);
        Add(SoccerShoot, Key.K);
        Add(SoccerSlide, Key.L);
        Add(Sprint, Key.Shift);
        Add(Jump, Key.Space);
        AddMouse(Dash, MouseButton.Right);
        AddMouse(Attack, MouseButton.Left);
        Add(PauseMenu, Key.Escape);
        Add(ToggleFullscreen, Key.F11);
        Add(ToggleStats, Key.F3);
        Add(TogglePerf, Key.F4);
        Add(MeasureGpuCosts, Key.F5);
        Add(ToggleGrass, Key.Key1);
        Add(ToggleWindView, Key.Key2);
        Add(ToggleCanopySim, Key.Key3);
        Add(ToggleWindTurn, Key.Key4);
        Add(ToggleFadeBall, Key.Key5);
        Add(ToggleDistanceMarkers, Key.Key6);
        Add(ToggleFadeCoverage, Key.Key7);
        Add(ToggleBlurTaming, Key.Key8);
        Add(ToggleTufts, Key.Key9);
        Add(ToggleTrampleView, Key.Key0);
        Add(ToggleBallDebug, Key.B);
        Add(ToggleFly, Key.F);
        Add(ToggleView, Key.V);
        Add(TeleportSide, Key.G);
        Add(ToggleTimeFreeze, Key.T);
        Add(ToggleCullFreeze, Key.H);
        Add(ToggleOcclusion, Key.O);
        Add(ToggleTuning, Key.F7);
        Add(Crouch, Key.Ctrl, Key.C);
        Add(Screenshot, Key.F12);
        Add(CycleShadingView, Key.P);
        AddWithModifier(CycleShadingViewBack, Key.P, shift: true);
        AddWithModifier(ResetShadingView, Key.P, ctrl: true);
        AddWithModifier(CycleHzbView, Key.H, shift: true);
        AddWithModifier(ToggleCullRadii, Key.H, ctrl: true);
    }

    /// <summary>Shift+key or Ctrl+key. The plain key's action matches it too: check this one first.</summary>
    private static void AddWithModifier(StringName action, Key key, bool shift = false, bool ctrl = false)
    {
        if (!InputMap.HasAction(action))
            InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key, ShiftPressed = shift, CtrlPressed = ctrl });
    }

    private static void AddMouse(StringName action, MouseButton button)
    {
        if (!InputMap.HasAction(action))
            InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }

    private static void Add(StringName action, params Key[] keys)
    {
        if (!InputMap.HasAction(action))
            InputMap.AddAction(action);

        foreach (Key key in keys)
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }
}
