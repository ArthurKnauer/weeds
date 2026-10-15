using Godot;

namespace Meadow;

/// <summary>Shader parameters of a material as it renders, and comparisons of their values.</summary>
public static class MaterialValues
{
    /// <summary>A float parameter of any material, or its shader's default, or <paramref name="fallback"/>.</summary>
    public static float Float(ShaderMaterial? material, string name, float fallback)
    {
        Variant value = Value(material, name);
        return value.VariantType == Variant.Type.Nil ? fallback : (float)value.AsDouble();
    }

    /// <summary>A parameter of a material as it renders: its own value, else its shader's default (Nil if neither).</summary>
    public static Variant Value(ShaderMaterial? material, string name)
    {
        if (material?.Shader is not Shader shader)
            return default;
        Variant value = material.GetShaderParameter(name);
        return value.VariantType == Variant.Type.Nil ? RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name) : value;
    }

    /// <summary>
    /// Exactly equal uniform values (floats, colours, bools, ints); anything
    /// else, or a type mismatch, counts as different. For change detection.
    /// </summary>
    public static bool EqualExact(Variant a, Variant b) => a.VariantType == b.VariantType && a.VariantType switch
    {
        Variant.Type.Float => a.AsDouble() == b.AsDouble(),
        Variant.Type.Color => a.AsColor() == b.AsColor(),
        Variant.Type.Bool => a.AsBool() == b.AsBool(),
        Variant.Type.Int => a.AsInt64() == b.AsInt64(),
        _ => false,
    };

    /// <summary>
    /// Equal up to float precision, a colour matching a Vector3 of the same
    /// components: the scene stores doubles, sliders write floats back.
    /// </summary>
    public static bool EqualApprox(Variant a, Variant b) => (a.VariantType, b.VariantType) switch
    {
        (Variant.Type.Float, Variant.Type.Float) => Mathf.IsEqualApprox((float)a.AsDouble(), (float)b.AsDouble()),
        (Variant.Type.Color or Variant.Type.Vector3, Variant.Type.Color or Variant.Type.Vector3) => ToColor(a).IsEqualApprox(ToColor(b)),
        _ => a.Equals(b),
    };

    /// <summary>A colour uniform as a <see cref="Color"/>; a Vector3 (<c>source_color</c> vec3) gets alpha 1.</summary>
    public static Color ToColor(Variant value) => value.VariantType == Variant.Type.Vector3
        ? new Color(value.AsVector3().X, value.AsVector3().Y, value.AsVector3().Z)
        : value.AsColor();
}
