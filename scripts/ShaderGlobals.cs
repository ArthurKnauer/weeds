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
        Values.TryGetValue(name, out Variant value) ? value : ProjectValue(name);

    /// <summary>Whether project.godot declares this global.</summary>
    public static bool Exists(string name) => ProjectSettings.HasSetting($"shader_globals/{name}");

    /// <summary>The value set in project.godot.</summary>
    public static Variant ProjectValue(string name) =>
        ProjectSettings.GetSetting($"shader_globals/{name}").AsGodotDictionary()["value"];

    /// <summary>Back to the project.godot value.</summary>
    public static void Reset(string name)
    {
        Values.Remove(name);
        RenderingServer.GlobalShaderParameterSet(name, ProjectValue(name));
    }

    /// <summary>Every global set through here back to its project.godot value.</summary>
    public static void ResetAll()
    {
        foreach (string name in new List<string>(Values.Keys))
            Reset(name);
    }

    public static void Set(string name, Variant value)
    {
        Values[name] = value;
        RenderingServer.GlobalShaderParameterSet(name, value);
    }
}
