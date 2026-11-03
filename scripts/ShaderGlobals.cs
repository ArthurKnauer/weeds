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
    /// <summary>sRGB colour globals and the linear copy of each the shaders read (sky_common.gdshaderinc).
    /// project.godot declares the copies with the converted values too, for the editor (checked by a unit test).</summary>
    public static readonly IReadOnlyDictionary<string, string> LinearCopies = new Dictionary<string, string>
    {
        ["sky_zenith_color"] = "sky_zenith_linear",
        ["sky_horizon_color"] = "sky_horizon_linear",
        ["sky_sunset_color"] = "sky_sunset_linear",
    };
    // Converting a string to a StringName makes finalizable garbage: once per name.
    private static readonly Dictionary<string, StringName> Names = new();
    private static readonly Dictionary<StringName, StringName> LinearCopyNames =
        LinearCopies.ToDictionary(p => Name(p.Key), p => Name(p.Value));
    /// <summary>The night's colour of each linear copy (<see cref="NightSky"/>), by its sRGB global.</summary>
    private static readonly Dictionary<StringName, Vector3> NightLinear =
        NightSky.Colors.ToDictionary(p => Name(p.Key), p => Linear(p.Value));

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
        if (LinearCopyNames.TryGetValue(name, out StringName? copy))
        {
            Vector3 linear = Linear(value.AsVector3());
            if (NightSky.Amount > 0f && NightLinear.TryGetValue(name, out Vector3 night))
                linear = linear.Lerp(night, NightSky.Amount);
            Publish(copy, linear);
        }
    }

    /// <summary>Publishes the linear copies again, after the night changed.</summary>
    public static void RefreshLinearCopies()
    {
        foreach (StringName name in LinearCopyNames.Keys)
            Apply(name, Get(name));
    }

    /// <summary>An sRGB colour global (vec3) in linear, as Godot converts colours.</summary>
    public static Vector3 Linear(Vector3 srgb)
    {
        Color c = new Color(srgb.X, srgb.Y, srgb.Z).SrgbToLinear();
        return new Vector3(c.R, c.G, c.B);
    }
}
