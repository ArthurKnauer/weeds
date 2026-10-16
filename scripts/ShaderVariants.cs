using System.Runtime.CompilerServices;
using Godot;

namespace Meadow;

/// <summary>
/// A shader compiled again with one preprocessor define prepended, built once
/// per base shader and define. Materials can be shared by several scene
/// instances (main.tscn's sub-resources are), so which variant a material
/// holds is answered from the shader itself, not from the node that swapped it.
/// </summary>
public static class ShaderVariants
{
    private sealed record Variant(Shader Base, string Define);

    private static readonly ConditionalWeakTable<Shader, Variant> Origins = new();
    private static readonly ConditionalWeakTable<Shader, System.Collections.Generic.Dictionary<string, Shader>> Built = new();

    /// <summary>The variant of <paramref name="baseShader"/> with <paramref name="define"/> defined.</summary>
    public static Shader With(Shader baseShader, string define)
    {
        var byDefine = Built.GetValue(baseShader, _ => new());
        if (!byDefine.TryGetValue(define, out Shader? variant))
        {
            variant = new Shader { Code = $"#define {define}\n{baseShader.Code}" };
            Origins.Add(variant, new Variant(baseShader, define));
            byDefine[define] = variant;
        }
        return variant;
    }

    /// <summary>Whether <paramref name="shader"/> is a variant built with <paramref name="define"/>.</summary>
    public static bool Has(Shader? shader, string define) =>
        shader != null && Origins.TryGetValue(shader, out Variant? v) && v.Define == define;

    /// <summary>The shader a variant was built from; any other shader is its own base.</summary>
    public static Shader BaseOf(Shader shader) => Origins.TryGetValue(shader, out Variant? v) ? v.Base : shader;
}
