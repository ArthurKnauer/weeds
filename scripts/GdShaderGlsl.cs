using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Meadow;

/// <summary>
/// Turns Godot shader includes into GLSL a compute shader can compile, so a
/// compute shader runs the very functions the spatial shaders run (one copy
/// of the maths): <c>#include "res://…"</c> lines are inlined (each file once),
/// and every <c>uniform</c> and <c>global uniform</c> declaration is taken out
/// and returned as a <see cref="ShaderUniform"/>. <see cref="Declarations"/>
/// then declares the values in one std140 block (set 0, binding 0) and the
/// textures as combined samplers (set 0, bindings 1…), under their own names,
/// so the function bodies compile unchanged; <see cref="ShaderUniformValues"/>
/// fills the block from the material and the global shader parameters.
///
/// Limits: declarations must fit on one line, and the include's Godot-only
/// syntax must stay in them (hints, <c>group_uniforms</c>); function bodies
/// must be plain GLSL, using no stage built-in but <c>TIME</c> (and
/// <c>texture()</c>, sampled at level 0 as in a vertex shader). A declaration
/// inside <c>#if</c> is taken out whatever the condition.
/// </summary>
public static class GdShaderGlsl
{
    /// <summary>One uniform of the includes. Hints: the text after the colon (filter and repeat for samplers).</summary>
    public sealed record ShaderUniform(string Name, string Type, bool Global, string Hints)
    {
        public bool IsSampler => Type == "sampler2D";
    }

    /// <summary>The translated code and its uniforms, in declaration order.</summary>
    public sealed record Result(string Code, IReadOnlyList<ShaderUniform> Uniforms);

    private static readonly Regex Include = new(@"^\s*#include\s+""([^""]+)""\s*$");
    private static readonly Regex Uniform = new(
        @"^\s*(global\s+|instance\s+)?uniform\s+(\w+)\s+(\w+)\s*(?::\s*([^=;]*?))?\s*(?:=\s*[^;]*)?;\s*(//.*)?$");
    private static readonly Regex Group = new(@"^\s*group_uniforms\b[^;]*;\s*(//.*)?$");

    /// <summary>
    /// Translates <paramref name="source"/> (GLSL with Godot includes), reading
    /// each include through <paramref name="read"/> (a res:// path to its text).
    /// </summary>
    public static Result Translate(string source, Func<string, string> read)
    {
        var uniforms = new List<ShaderUniform>();
        var names = new HashSet<string>();
        var included = new HashSet<string>();
        var code = new StringBuilder();
        Append(source, "<source>", read, code, uniforms, names, included);
        return new Result(code.ToString(), uniforms);
    }

    private static void Append(string text, string file, Func<string, string> read, StringBuilder code,
        List<ShaderUniform> uniforms, HashSet<string> names, HashSet<string> included)
    {
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            Match include = Include.Match(line);
            if (include.Success)
            {
                string path = include.Groups[1].Value;
                if (included.Add(path))
                    Append(read(path), path, read, code, uniforms, names, included);
                code.Append('\n');
                continue;
            }
            if (Group.IsMatch(line))
            {
                code.Append('\n');
                continue;
            }
            Match uniform = Uniform.Match(line);
            if (uniform.Success)
            {
                string kind = uniform.Groups[1].Value.Trim();
                if (kind == "instance")
                    throw new FormatException($"{file}:{i + 1}: instance uniforms have no compute equivalent");
                string name = uniform.Groups[3].Value;
                if (!names.Add(name))
                    throw new FormatException($"{file}:{i + 1}: uniform {name} declared twice");
                uniforms.Add(new ShaderUniform(name, uniform.Groups[2].Value, kind == "global", uniform.Groups[4].Value.Trim()));
                code.Append('\n');
                continue;
            }
            if (Regex.IsMatch(line, @"^\s*(global\s+|instance\s+)?uniform\b"))
                throw new FormatException($"{file}:{i + 1}: a uniform declaration must fit on one line: {line.Trim()}");
            code.Append(line).Append('\n');
        }
    }

    /// <summary>Binding of the first sampler in set 0 (the value block is binding 0).</summary>
    public const int FirstSamplerBinding = 1;

    /// <summary>
    /// GLSL declarations of the uniforms: the values as members of one std140
    /// block (no instance name, so the code reads them by name), the samplers
    /// in order from <see cref="FirstSamplerBinding"/>.
    /// </summary>
    public static string Declarations(IReadOnlyList<ShaderUniform> uniforms)
    {
        var text = new StringBuilder();
        text.Append("layout(set = 0, binding = 0, std140) uniform GodotUniforms {\n");
        bool any = false;
        foreach (ShaderUniform u in uniforms)
        {
            if (u.IsSampler)
                continue;
            Std140.Check(u.Type);
            text.Append('\t').Append(u.Type).Append(' ').Append(u.Name).Append(";\n");
            any = true;
        }
        if (!any)
            text.Append("\tfloat godot_uniforms_unused;\n");
        text.Append("};\n");
        int binding = FirstSamplerBinding;
        foreach (ShaderUniform u in uniforms)
            if (u.IsSampler)
                text.Append($"layout(set = 0, binding = {binding++}) uniform sampler2D {u.Name};\n");
        return text.ToString();
    }

    /// <summary>The value uniforms (not samplers), in block order.</summary>
    public static List<ShaderUniform> Values(IReadOnlyList<ShaderUniform> uniforms) => uniforms.Where(u => !u.IsSampler).ToList();

    /// <summary>The sampler uniforms, in binding order.</summary>
    public static List<ShaderUniform> Samplers(IReadOnlyList<ShaderUniform> uniforms) => uniforms.Where(u => u.IsSampler).ToList();

    /// <summary>A sampler's filter and repeat from its hints, with Godot's defaults for 3D (linear with mipmaps, repeating).</summary>
    public static (bool Linear, bool Mipmaps, bool Repeat) SamplerState(string hints)
    {
        bool linear = true, mipmaps = true, repeat = true;
        foreach (string hint in hints.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (hint)
            {
                case "filter_nearest": linear = false; mipmaps = false; break;
                case "filter_linear": linear = true; mipmaps = false; break;
                case "filter_nearest_mipmap" or "filter_nearest_mipmap_anisotropic": linear = false; mipmaps = true; break;
                case "filter_linear_mipmap" or "filter_linear_mipmap_anisotropic": linear = true; mipmaps = true; break;
                case "repeat_enable": repeat = true; break;
                case "repeat_disable": repeat = false; break;
            }
        }
        return (linear, mipmaps, repeat);
    }

    /// <summary>Whether a sampler falls back to white (<c>hint_default_white</c>) rather than black when no texture is set.</summary>
    public static bool DefaultWhite(string hints) => hints.Contains("hint_default_white");
}

/// <summary>Byte offsets of a std140 block's scalar and vector members.</summary>
public static class Std140
{
    /// <summary>(size, alignment) in bytes of a member type.</summary>
    public static (int Size, int Align) Of(string type) => type switch
    {
        "float" or "int" or "uint" or "bool" => (4, 4),
        "vec2" or "ivec2" or "uvec2" or "bvec2" => (8, 8),
        "vec3" or "ivec3" or "uvec3" or "bvec3" => (12, 16),
        "vec4" or "ivec4" or "uvec4" or "bvec4" => (16, 16),
        _ => throw new FormatException($"uniform type {type} is not supported in the compute block"),
    };

    public static void Check(string type) => Of(type);

    /// <summary>Offsets of the members in order, and the block size (a multiple of 16).</summary>
    public static (int[] Offsets, int Size) Layout(IReadOnlyList<string> types)
    {
        var offsets = new int[types.Count];
        int offset = 0;
        for (int i = 0; i < types.Count; i++)
        {
            var (size, align) = Of(types[i]);
            offset = (offset + align - 1) / align * align;
            offsets[i] = offset;
            offset += size;
        }
        return (offsets, Math.Max((offset + 15) / 16 * 16, 16));
    }
}
