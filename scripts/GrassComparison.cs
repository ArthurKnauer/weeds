using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Switches between alternative grass implementations (its GrassField
/// children) for side-by-side comparison: only the active one streams and
/// renders. F6 cycles; <c>-- --grass=Name</c> picks one at startup.
/// </summary>
public partial class GrassComparison : Node3D
{
    private readonly List<GrassField> _variants = new();
    private int _active;

    public GrassField? Active => _variants.Count > 0 ? _variants[_active] : null;
    public string ActiveName => Active?.Name ?? "none";
    public IReadOnlyList<GrassField> Variants => _variants;
    public int ActiveIndex => _active;

    public override void _Ready()
    {
        InputActions.Register();
        foreach (Node child in GetChildren())
        {
            if (child is GrassField field)
                _variants.Add(field);
        }

        int start = 0;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (!arg.StartsWith("--grass=", StringComparison.Ordinal))
                continue;
            string name = arg["--grass=".Length..];
            int index = _variants.FindIndex(v => v.Name.ToString().Equals(name, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
                start = index;
            else
                GD.PushWarning($"GrassComparison: no variant named '{name}'.");
        }
        Activate(start);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.CycleGrass) && _variants.Count > 0)
            Activate((_active + 1) % _variants.Count);
    }

    public void Activate(int index)
    {
        _active = index;
        for (int i = 0; i < _variants.Count; i++)
        {
            bool on = i == index;
            _variants[i].Visible = on;
            _variants[i].ProcessMode = on ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        }
        // Its chunks are stale if the player moved while it was switched off.
        if (index < _variants.Count)
            _variants[index].ForceUpdate();
    }
}
