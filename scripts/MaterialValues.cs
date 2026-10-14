using Godot;

namespace Meadow;

/// <summary>Shader parameters of a material as it renders.</summary>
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
}
