using System;
using Godot;

namespace Meadow;

/// <summary>
/// Freezing the whole world (Shift+T, the bench, tests): <see cref="Engine.TimeScale"/> 0 halts everything
/// driven by the frame step, the shaders' TIME (wind, sway, clouds, motes),
/// the canopy simulation and the wind state. The player, the camera's motion
/// blur and the UI keep running on <see cref="Unscaled"/>, so you can walk
/// and look around the frozen meadow. T alone stops only the time of day
/// (<see cref="SceneSettings.DayStopped"/>); wind, clouds and grass go on.
/// </summary>
public static class GameTime
{
    public static bool Frozen
    {
        get => Engine.TimeScale == 0.0;
        set => Engine.TimeScale = value ? 0.0 : 1.0;
    }

    /// <summary>A frame step without the time scale: the step itself while time runs,
    /// the frame time measured over the last second while it stands still.</summary>
    public static double Unscaled(double delta) =>
        Engine.TimeScale > 0.0 ? delta / Engine.TimeScale : 1.0 / Math.Max(Engine.GetFramesPerSecond(), 1.0);
}
