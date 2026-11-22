using System;
using System.Linq;
using Godot;

namespace TuningKit;

/// <summary>
/// Where a tuned value lives: how to read and write it, its default, its type
/// and property hint (for the control and its range), and where Copy puts it.
/// The panel makes one per path; a game can supply its own for values that are
/// not properties (<see cref="TuningPanel.AddScheme"/>).
/// </summary>
public sealed class TuningBinding(Func<Variant> get, Action<Variant> set)
{
    public Func<Variant> Get { get; } = get;

    /// <summary>Gets the value converted to <see cref="Type"/>.</summary>
    public Action<Variant> Set { get; } = set;

    /// <summary>The value's default; null: its value when the panel first resolves it.</summary>
    public Func<Variant>? Default { get; init; }

    /// <summary>The value's type; Nil: the type of the value it has.</summary>
    public Variant.Type Type { get; init; }

    public PropertyHint Hint { get; init; }
    public string HintString { get; init; } = "";

    /// <summary>Copy's heading line for the value (e.g. "; Grass (the scene file)"), and its
    /// key, which Copy puts before " = value".</summary>
    public string CopyHeading { get; init; } = "";
    public string CopyKey { get; init; } = "";

    /// <summary>Values with a lower order are set first when many are set at once
    /// (a reset, a preset, the saved file): for a setting that resets others.</summary>
    public int Order { get; init; }
}

/// <summary>The panel's built-in path forms: node properties and global shader parameters.</summary>
public static class TuningResolvers
{
    /// <summary>
    /// The object holding the last property of <paramref name="path"/> ("Node/Path:prop:sub")
    /// and that property's name, or null. Properties before the last must hold objects
    /// (a material, a resource), which are taken as they are now.
    /// </summary>
    public static (GodotObject Owner, string Property)? Target(Node root, string path)
    {
        var nodePath = new NodePath(path);
        if (nodePath.GetSubNameCount() == 0)
            return null;
        string names = nodePath.GetConcatenatedNames();
        GodotObject? owner = names.Length == 0 ? root : root.GetNodeOrNull(names);
        for (int i = 0; owner != null && i < nodePath.GetSubNameCount() - 1; i++)
            owner = owner.Get(nodePath.GetSubName(i)).AsGodotObject();
        return owner == null ? null : (owner, nodePath.GetSubName(nodePath.GetSubNameCount() - 1));
    }

    /// <summary>The object at <paramref name="path"/> (whose last part is an object property), or null.</summary>
    public static GodotObject? Object(Node root, string path) =>
        Target(root, path) is var (owner, property) ? owner.Get(property).AsGodotObject() : null;

    /// <summary>
    /// A property of a node or of an object a node holds, by path: "Grass:MaxDistance",
    /// "Grass:material:shader_parameter/width", "WorldEnvironment:environment:fog_density".
    /// The type and hint come from the property list (exported properties, built-in
    /// ones, shader uniforms); an unset shader uniform reads as its shader's default.
    /// The path is followed again on every read and write, so a swapped material or a
    /// reloaded node is found; while it leads nowhere, reads give Nil and writes do nothing.
    /// Null when the path leads nowhere now.
    /// </summary>
    public static TuningBinding? Property(Node root, string path)
    {
        if (Target(root, path) is not var (owner, property))
            return null;
        GodotObject? Owner() => GodotObject.IsInstanceValid(root) && Target(root, path) is var (o, _) ? o : null;
        string heading = CopyHeading(root, path);
        if (owner is ShaderMaterial material && property.StartsWith(ShaderParameterPrefix))
            return ShaderParameter(material, property[ShaderParameterPrefix.Length..], heading, () => Owner() as ShaderMaterial);
        Godot.Collections.Dictionary? info = owner.GetPropertyList().FirstOrDefault(p => p["name"].AsString() == property);
        Variant value = owner.Get(property);
        if (info == null && value.VariantType == Variant.Type.Nil)
            return null;
        Variant.Type type = info != null ? (Variant.Type)info["type"].AsInt64() : value.VariantType;
        if (owner is Godot.Environment && property == "fog_mode")
            return FogMode(() => Owner() as Godot.Environment, heading);
        return new TuningBinding(() => Owner()?.Get(property) ?? default, v => Owner()?.Set(property, v))
        {
            Type = type,
            Hint = info != null ? (PropertyHint)info["hint"].AsInt64() : PropertyHint.None,
            HintString = info?["hint_string"].AsString() ?? "",
            CopyHeading = heading,
            CopyKey = property,
        };
    }

    private const string ShaderParameterPrefix = "shader_parameter/";

    private static TuningBinding? ShaderParameter(ShaderMaterial material, string name, string heading, Func<ShaderMaterial?> current)
    {
        if (material.Shader is not Shader shader)
            return null;
        Godot.Collections.Dictionary? info = shader.GetShaderUniformList().Select(u => u.AsGodotDictionary()).FirstOrDefault(u => u["name"].AsString() == name);
        if (info == null)
            return null;
        return new TuningBinding(() => current() is ShaderMaterial m ? ShaderValue(m, name) : default, v => current()?.SetShaderParameter(name, v))
        {
            Type = (Variant.Type)info["type"].AsInt64(),
            Hint = (PropertyHint)info["hint"].AsInt64(),
            HintString = info["hint_string"].AsString(),
            CopyHeading = heading,
            CopyKey = ShaderParameterPrefix + name,
        };
    }

    /// <summary>A uniform as the material renders it: its own value, else its shader's default.</summary>
    public static Variant ShaderValue(ShaderMaterial material, string name)
    {
        Variant value = material.GetShaderParameter(name);
        return value.VariantType != Variant.Type.Nil || material.Shader is not Shader shader
            ? value
            : RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name);
    }

    /// <summary>
    /// Tunable uniforms of a shader (no textures, nor arrays of them), in declaration order,
    /// with the uniform group each belongs to ("" before the first group).
    /// </summary>
    public static (string Name, string Group)[] Uniforms(Shader shader)
    {
        var list = new System.Collections.Generic.List<(string, string)>();
        string group = "";
        foreach (Godot.Collections.Dictionary info in shader.GetShaderUniformList(true))
        {
            string name = info["name"].AsString();
            var usage = (PropertyUsageFlags)info["usage"].AsInt64();
            var type = (Variant.Type)info["type"].AsInt64();
            if ((usage & (PropertyUsageFlags.Group | PropertyUsageFlags.Subgroup)) != 0)
                group = name;
            else if (type is not (Variant.Type.Object or Variant.Type.Array))
                list.Add((name, group));
        }
        return list.ToArray();
    }

    /// <summary>
    /// Godot resets <c>fog_density</c> whenever <c>fog_mode</c> is set (to 1, the depth
    /// fog's full amount), even to the mode it has: so the mode is only set when it
    /// changes, and the distance fog's density comes back when depth fog goes off.
    /// Set first, so a density set with it is not lost.
    /// </summary>
    private static TuningBinding FogMode(Func<Godot.Environment?> current, string heading)
    {
        float? distanceDensity = null;
        return new TuningBinding(() => current() is Godot.Environment env ? (long)env.FogMode : default, v =>
        {
            if (current() is not Godot.Environment env)
                return;
            var mode = (Godot.Environment.FogModeEnum)v.AsInt64();
            if (env.FogMode == mode)
                return;
            bool depth = mode != Godot.Environment.FogModeEnum.Exponential;
            if (depth)
                distanceDensity = env.FogDensity;
            env.FogMode = mode;
            if (!depth && distanceDensity is float density)
                env.FogDensity = density;
        })
        {
            Type = Variant.Type.Int,
            Hint = PropertyHint.Enum,
            HintString = "Exponential,Depth",
            CopyHeading = heading,
            CopyKey = "fog_mode",
            Order = -1,
        };
    }

    /// <summary>"; Node/Path" or "; Node/Path:resource", with the scene file when the root has one.</summary>
    private static string CopyHeading(Node root, string path)
    {
        var nodePath = new NodePath(path);
        string where = nodePath.GetConcatenatedNames();
        for (int i = 0; i < nodePath.GetSubNameCount() - 1; i++)
            where += ":" + nodePath.GetSubName(i);
        if (where.Length == 0)
            where = root.Name;
        return root.SceneFilePath.Length > 0 ? $"; {where} ({root.SceneFilePath})" : $"; {where}";
    }

    /// <summary>
    /// A global shader parameter (project.godot's [shader_globals]), by name: the
    /// "global:" paths. Its default is the project's value.
    /// </summary>
    public static TuningBinding? Global(string name)
    {
        string setting = "shader_globals/" + name;
        if (!ProjectSettings.HasSetting(setting))
            return null;
        Variant Project() => ProjectSettings.GetSetting(setting).AsGodotDictionary()["value"];
        return new TuningBinding(() => RenderingServer.GlobalShaderParameterGet(name), v => RenderingServer.GlobalShaderParameterSet(name, v))
        {
            Default = Project,
            Type = Project().VariantType,
            CopyHeading = "; project.godot [shader_globals]",
            CopyKey = name,
        };
    }
}
