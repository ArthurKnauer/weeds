using System;
using Godot;

namespace Meadow;

/// <summary>Which clouds the sky shows (<see cref="Clouds.Mode"/>).</summary>
public enum CloudMode
{
    /// <summary>The sky shader's clouds: photographed cards and the noise layer (<see cref="CloudField"/>).</summary>
    Photo,
    /// <summary>A clear sky.</summary>
    None,
}

/// <summary>
/// Picks the cloud system, so each can be compared with the others or left
/// out: one mode is shown, the others draw and cost nothing.
/// `-- --clouds=photo|none` picks one at startup.
/// </summary>
public partial class Clouds : Node
{
    [Export] public CloudField Photo { get; set; } = null!;

    private CloudMode _mode = CloudMode.Photo;

    [Export]
    public CloudMode Mode
    {
        get => _mode;
        set
        {
            _mode = value;
            if (IsNodeReady())
                Apply();
        }
    }

    /// <summary>Labels for <see cref="CloudMode"/>, by value.</summary>
    public static string[] ModeNames => Enum.GetNames<CloudMode>();

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        if (CommandLine.Value("--clouds") is string name)
        {
            if (Enum.TryParse(name, ignoreCase: true, out CloudMode mode) && Enum.IsDefined(mode))
                _mode = mode;
            else
                GD.PushWarning($"Clouds: no cloud mode '{name}' (have: {string.Join(", ", ModeNames)}).");
        }
        Apply();
    }

    private void Apply() => Photo.Shown = _mode == CloudMode.Photo;
}
