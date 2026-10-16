using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;

namespace Meadow;

/// <summary>
/// A shader compiled again with preprocessor defines prepended, built once
/// per base shader and set of defines. Materials can be shared by several scene
/// instances (main.tscn's sub-resources are), so which variant a material
/// holds is answered from the shader itself, not from the node that swapped it.
/// </summary>
public static class ShaderVariants
{
    private sealed record Variant(Shader Base, string[] Defines);

    private static readonly ConditionalWeakTable<Shader, Variant> Origins = new();
    private static readonly ConditionalWeakTable<Shader, Dictionary<string, Shader>> Built = new();

    /// <summary><paramref name="shader"/>'s variant with <paramref name="define"/> defined too.</summary>
    public static Shader With(Shader shader, string define) =>
        Get(BaseOf(shader), DefinesOf(shader).Append(define));

    /// <summary><paramref name="shader"/>'s variant without <paramref name="define"/> (the base shader once none is left).</summary>
    public static Shader Without(Shader shader, string define) =>
        Get(BaseOf(shader), DefinesOf(shader).Where(d => d != define));

    /// <summary>Whether <paramref name="shader"/> is a variant built with <paramref name="define"/>.</summary>
    public static bool Has(Shader? shader, string define) =>
        shader != null && Origins.TryGetValue(shader, out Variant? v) && v.Defines.Contains(define);

    /// <summary>The shader a variant was built from; any other shader is its own base.</summary>
    public static Shader BaseOf(Shader shader) => Origins.TryGetValue(shader, out Variant? v) ? v.Base : shader;

    private static IEnumerable<string> DefinesOf(Shader shader) =>
        Origins.TryGetValue(shader, out Variant? v) ? v.Defines : Enumerable.Empty<string>();

    private static Shader Get(Shader baseShader, IEnumerable<string> defines)
    {
        string[] sorted = defines.Distinct().OrderBy(d => d, System.StringComparer.Ordinal).ToArray();
        if (sorted.Length == 0)
            return baseShader;
        string key = string.Join(' ', sorted);
        var byDefines = Built.GetValue(baseShader, _ => new());
        if (!byDefines.TryGetValue(key, out Shader? variant))
        {
            string header = string.Concat(sorted.Select(d => $"#define {d}\n"));
            variant = new Shader { Code = header + baseShader.Code };
            Origins.Add(variant, new Variant(baseShader, sorted));
            byDefines[key] = variant;
        }
        return variant;
    }
}
