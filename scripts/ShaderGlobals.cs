using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// Global shader parameters with their current values. Godot can only read
/// globals back in the editor, so values set through here are remembered and
/// the rest come from the project settings. Everything that changes a global
/// another system displays (tuning panel, lighting presets) goes through
/// <see cref="Set(string, Variant)"/>, so they never disagree; the values the
/// game drives every frame (wind, player, origin) go through
/// <see cref="Publish"/>, so compute shaders that read the same globals
/// (<see cref="ShaderUniformValues"/>) see them too, but resets leave them alone.
/// </summary>
public static class ShaderGlobals
{
    private static readonly Dictionary<StringName, Variant> Values = new();
    private static readonly Dictionary<StringName, Variant> Driven = new();
    private static readonly Dictionary<StringName, Variant> ProjectValues = new();
    // Converting a string to a StringName makes finalizable garbage: once per name.
    private static readonly Dictionary<string, StringName> Names = new();
    private static StringName Name(string name)
    {
        if (!Names.TryGetValue(name, out StringName? sname))
            Names[name] = sname = name;
        return sname;
    }

    public static Variant Get(string name) => Get(Name(name));

    /// <summary>The current value: set, else published, else the project's.</summary>
    public static Variant Get(StringName name) =>
        Values.TryGetValue(name, out Variant value) || Driven.TryGetValue(name, out value) ? value : ProjectValue(name);

    /// <summary>Whether project.godot declares this global.</summary>
    public static bool Exists(string name) => ProjectSettings.HasSetting($"shader_globals/{name}");

    /// <summary>The value set in project.godot.</summary>
    public static Variant ProjectValue(string name) => ProjectValue(Name(name));

    private static Variant ProjectValue(StringName name)
    {
        if (!ProjectValues.TryGetValue(name, out Variant value))
        {
            string key = $"shader_globals/{name}";
            value = ProjectSettings.HasSetting(key) ? ProjectSettings.GetSetting(key).AsGodotDictionary()["value"] : default;
            ProjectValues[name] = value;
        }
        return value;
    }

    /// <summary>Back to the project.godot value.</summary>
    public static void Reset(string name) => Reset(Name(name));

    private static void Reset(StringName name)
    {
        Values.Remove(name);
        Apply(name, ProjectValue(name));
    }

    /// <summary>Every global set through <see cref="Set(string, Variant)"/> back to its project.godot value.</summary>
    public static void ResetAll()
    {
        foreach (StringName name in new List<StringName>(Values.Keys))
            Reset(name);
    }

    public static void Set(string name, Variant value) => Set(Name(name), value);

    public static void Set(StringName name, Variant value)
    {
        Values[name] = value;
        Apply(name, value);
    }

    /// <summary>A value the game drives (every frame, or on events): set and remembered, but never reset.</summary>
    public static void Publish(StringName name, Variant value)
    {
        Driven[name] = value;
        Apply(name, value);
    }

    private static void Apply(StringName name, Variant value)
    {
        RenderingServer.GlobalShaderParameterSet(name, value);
    }
}
