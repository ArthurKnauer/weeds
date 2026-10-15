using System.Collections.Generic;
using System.Reflection;
using Godot;

namespace Meadow;

/// <summary>
/// Checks a node's references once, in <c>_Ready</c>, so a missing wire in a
/// scene is a clear error instead of a feature that silently does nothing.
///
/// The declaration is the single source of truth: an export declared
/// non-nullable is required (<c>[Export] public Terrain Terrain { get; set; } = null!;</c>),
/// one declared nullable (<c>Terrain?</c>) is optional and says why in its doc
/// comment. After <see cref="Validate"/> passes, the node uses its required
/// references without null checks; when it fails, the node reports what is
/// missing and stops processing, and <c>_Ready</c> returns early.
/// </summary>
public static class NodeRefs
{
    /// <summary>Names of the required (non-nullable) exports of <paramref name="owner"/> that are unset.</summary>
    public static List<string> Missing(GodotObject owner)
    {
        var missing = new List<string>();
        var nullability = new NullabilityInfoContext();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (PropertyInfo property in owner.GetType().GetProperties(flags))
        {
            if (property.PropertyType.IsValueType || property.GetCustomAttribute<ExportAttribute>() == null)
                continue;
            if (nullability.Create(property).ReadState == NullabilityState.NotNull && property.GetValue(owner) == null)
                missing.Add(property.Name);
        }
        foreach (FieldInfo field in owner.GetType().GetFields(flags))
        {
            if (field.FieldType.IsValueType || field.GetCustomAttribute<ExportAttribute>() == null)
                continue;
            if (nullability.Create(field).ReadState == NullabilityState.NotNull && field.GetValue(owner) == null)
                missing.Add(field.Name);
        }
        return missing;
    }

    /// <summary>
    /// True when every required export of <paramref name="owner"/> is set;
    /// otherwise <see cref="Fail"/>s with the missing ones.
    /// </summary>
    public static bool Validate(Node owner)
    {
        List<string> missing = Missing(owner);
        if (missing.Count == 0)
            return true;
        Fail(owner, $"required export{(missing.Count > 1 ? "s" : "")} not set: {string.Join(", ", missing)}");
        return false;
    }

    /// <summary>Reports a broken setup of <paramref name="owner"/> and stops its processing and input.</summary>
    public static void Fail(Node owner, string problem)
    {
        GD.PushError($"{owner.GetType().Name} '{owner.Name}': {problem}. The node is disabled.");
        owner.SetProcess(false);
        owner.SetPhysicsProcess(false);
        owner.SetProcessInput(false);
        owner.SetProcessShortcutInput(false);
        owner.SetProcessUnhandledInput(false);
        owner.SetProcessUnhandledKeyInput(false);
    }
}
