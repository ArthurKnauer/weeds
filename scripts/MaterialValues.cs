using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace Meadow;

/// <summary>Shader parameters of a material as it renders, and a comparison of their values.</summary>
public static class MaterialValues
{
    /// <summary>A float parameter of any material, or its shader's default, or <paramref name="fallback"/>.</summary>
    public static float Float(ShaderMaterial? material, string name, float fallback)
    {
        Variant value = Value(material, name);
        return value.VariantType == Variant.Type.Nil ? fallback : (float)value.AsDouble();
    }

    /// <summary>
    /// A parameter of a material as it renders: its own value, else its shader's
    /// default; for a name the shader does not declare as a material uniform, the
    /// global shader parameter of that name (a <c>global uniform</c>, such as the
    /// canopy uniforms of grass_canopy.gdshaderinc). Nil if none of these.
    /// </summary>
    public static Variant Value(ShaderMaterial? material, string name)
    {
        if (material?.Shader is not Shader shader)
            return default;
        Variant value = material.GetShaderParameter(name);
        if (value.VariantType != Variant.Type.Nil)
            return value;
        // Godot answers a default of zero for a global uniform: ask the shader first.
        if (MaterialUniforms(shader).Contains(name))
            return RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name);
        return ShaderGlobals.Exists(name) ? ShaderGlobals.Get(name) : default;
    }

    private static readonly ConditionalWeakTable<Shader, HashSet<string>> Declared = new();

    /// <summary>Names of the shader's material uniforms (no globals or instance uniforms), cached per shader.</summary>
    private static HashSet<string> MaterialUniforms(Shader shader) => Declared.GetValue(shader, s =>
    {
        var names = new HashSet<string>();
        foreach (Variant entry in s.GetShaderUniformList())
            names.Add(entry.AsGodotDictionary()["name"].AsString());
        return names;
    });

    /// <summary>
    /// Equal up to float precision, a colour matching a Vector3 of the same
    /// components: the scene stores doubles, sliders write floats back.
    /// </summary>
    public static bool EqualApprox(Variant a, Variant b) => (a.VariantType, b.VariantType) switch
    {
        (Variant.Type.Float or Variant.Type.Int, Variant.Type.Float or Variant.Type.Int) => Mathf.IsEqualApprox((float)a.AsDouble(), (float)b.AsDouble()),
        (Variant.Type.Color or Variant.Type.Vector3, Variant.Type.Color or Variant.Type.Vector3) => ToColor(a).IsEqualApprox(ToColor(b)),
        _ => a.Equals(b),
    };

    /// <summary>A colour uniform as a <see cref="Color"/>; a Vector3 (<c>source_color</c> vec3) gets alpha 1.</summary>
    public static Color ToColor(Variant value) => value.VariantType == Variant.Type.Vector3
        ? new Color(value.AsVector3().X, value.AsVector3().Y, value.AsVector3().Z)
        : value.AsColor();
}
