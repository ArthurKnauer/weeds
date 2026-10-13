using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Global shader parameters with their current values. Godot can only read
/// globals back in the editor, so values set through here are remembered and
/// the rest come from the project settings. Everything that changes a global
/// another system displays (tuning panel, lighting presets) goes through here,
/// so they never disagree.
/// </summary>
public static class ShaderGlobals
{
    private static readonly Dictionary<string, Variant> Values = new();

    public static Variant Get(string name) =>
        Values.TryGetValue(name, out Variant value)
            ? value
            : ProjectSettings.GetSetting($"shader_globals/{name}").AsGodotDictionary()["value"];

    public static void Set(string name, Variant value)
    {
        Values[name] = value;
        RenderingServer.GlobalShaderParameterSet(name, value);
    }
}
