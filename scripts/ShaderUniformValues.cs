using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The values a compute shader built with <see cref="GdShaderGlsl"/> needs for
/// its uniforms, as the material renders them: material uniforms from the
/// material (else its shader's default), globals from <see cref="ShaderGlobals"/>.
/// <see cref="Update"/> writes the value block (std140) and the textures'
/// RenderingServer RIDs once a frame, without allocating.
/// </summary>
public sealed class ShaderUniformValues
{
    private readonly GdShaderGlsl.ShaderUniform[] _values;
    private readonly StringName[] _valueNames;
    private readonly int[] _offsets;
    private readonly GdShaderGlsl.ShaderUniform[] _samplers;
    private readonly StringName[] _samplerNames;
    private readonly Variant[] _defaults;
    private readonly Variant[] _samplerDefaults;
    private Shader? _defaultsOf;

    /// <summary>The value block, std140, as the shader declares it (binding 0).</summary>
    public byte[] Block { get; }

    /// <summary>RenderingServer texture of each sampler (binding <see cref="GdShaderGlsl.FirstSamplerBinding"/> on); invalid when unset.</summary>
    public Rid[] Textures { get; }

    /// <summary>The samplers, in binding order.</summary>
    public IReadOnlyList<GdShaderGlsl.ShaderUniform> Samplers => _samplers;

    public ShaderUniformValues(IReadOnlyList<GdShaderGlsl.ShaderUniform> uniforms)
    {
        _values = GdShaderGlsl.Values(uniforms).ToArray();
        _samplers = GdShaderGlsl.Samplers(uniforms).ToArray();
        _valueNames = Array.ConvertAll(_values, u => new StringName(u.Name));
        _samplerNames = Array.ConvertAll(_samplers, u => new StringName(u.Name));
        var (offsets, size) = Std140.Layout(Array.ConvertAll(_values, u => u.Type));
        _offsets = offsets;
        Block = new byte[size];
        Textures = new Rid[_samplers.Length];
        _defaults = new Variant[_values.Length];
        _samplerDefaults = new Variant[_samplers.Length];
    }

    /// <summary>
    /// Reads every value as <paramref name="material"/> renders it into
    /// <see cref="Block"/>, and with <paramref name="textures"/> the
    /// <see cref="Textures"/> too: a texture read from a material comes
    /// wrapped in finalizable garbage, so read them only when they may have changed.
    /// </summary>
    public void Update(ShaderMaterial material, bool textures)
    {
        Shader? shader = material.Shader;
        if (shader != _defaultsOf)
            ReadDefaults(shader);
        Span<byte> block = Block;
        for (int i = 0; i < _values.Length; i++)
        {
            GdShaderGlsl.ShaderUniform u = _values[i];
            Variant value = u.Global ? ShaderGlobals.Get(_valueNames[i]) : material.GetShaderParameter(_valueNames[i]);
            if (value.VariantType == Variant.Type.Nil)
                value = _defaults[i];
            Write(block[_offsets[i]..], u.Type, value);
        }
        for (int i = 0; textures && i < _samplers.Length; i++)
        {
            Variant value = _samplers[i].Global ? ShaderGlobals.Get(_samplerNames[i]) : material.GetShaderParameter(_samplerNames[i]);
            if (value.VariantType == Variant.Type.Nil)
                value = _samplerDefaults[i];
            Textures[i] = value.VariantType == Variant.Type.Object && value.AsGodotObject() is Texture texture ? texture.GetRid() : default;
        }
    }

    // Godot answers a default of zero for a global uniform, so only material uniforms ask the shader.
    private void ReadDefaults(Shader? shader)
    {
        _defaultsOf = shader;
        Rid rid = shader?.GetRid() ?? default;
        for (int i = 0; i < _values.Length; i++)
            _defaults[i] = shader != null && !_values[i].Global ? RenderingServer.ShaderGetParameterDefault(rid, _valueNames[i]) : default;
        for (int i = 0; i < _samplers.Length; i++)
            _samplerDefaults[i] = shader != null && !_samplers[i].Global ? RenderingServer.ShaderGetParameterDefault(rid, _samplerNames[i]) : default;
    }

    /// <summary>Writes one value as std140 bytes of <paramref name="type"/>; a missing or mismatched value writes zeros.</summary>
    public static void Write(Span<byte> at, string type, Variant value)
    {
        switch (type)
        {
            case "float":
                WriteFloats(at, Number(value));
                break;
            case "int" or "uint":
                BinaryPrimitives.WriteInt32LittleEndian(at, value.VariantType switch
                {
                    Variant.Type.Int => value.AsInt32(),
                    Variant.Type.Float => (int)value.AsDouble(),
                    Variant.Type.Bool => value.AsBool() ? 1 : 0,
                    _ => 0,
                });
                break;
            case "bool":
                BinaryPrimitives.WriteInt32LittleEndian(at, value.VariantType switch
                {
                    Variant.Type.Bool => value.AsBool() ? 1 : 0,
                    Variant.Type.Int => value.AsInt32() != 0 ? 1 : 0,
                    _ => 0,
                });
                break;
            case "vec2":
            {
                Vector2 v = value.VariantType == Variant.Type.Vector2 ? value.AsVector2() : default;
                WriteFloats(at, v.X, v.Y);
                break;
            }
            case "vec3":
            {
                Vector3 v = value.VariantType switch
                {
                    Variant.Type.Vector3 => value.AsVector3(),
                    Variant.Type.Color => new Vector3(value.AsColor().R, value.AsColor().G, value.AsColor().B),
                    _ => default,
                };
                WriteFloats(at, v.X, v.Y, v.Z);
                break;
            }
            case "vec4":
            {
                Vector4 v = value.VariantType switch
                {
                    Variant.Type.Vector4 => value.AsVector4(),
                    Variant.Type.Color => new Vector4(value.AsColor().R, value.AsColor().G, value.AsColor().B, value.AsColor().A),
                    Variant.Type.Quaternion => new Vector4(value.AsQuaternion().X, value.AsQuaternion().Y, value.AsQuaternion().Z, value.AsQuaternion().W),
                    _ => default,
                };
                WriteFloats(at, v.X, v.Y, v.Z, v.W);
                break;
            }
            case "ivec2":
            {
                Vector2I v = value.VariantType == Variant.Type.Vector2I ? value.AsVector2I() : default;
                BinaryPrimitives.WriteInt32LittleEndian(at, v.X);
                BinaryPrimitives.WriteInt32LittleEndian(at[4..], v.Y);
                break;
            }
            default:
                throw new FormatException($"uniform type {type} has no compute writer");
        }
    }

    private static float Number(Variant value) => value.VariantType switch
    {
        Variant.Type.Float => (float)value.AsDouble(),
        Variant.Type.Int => value.AsInt64(),
        Variant.Type.Bool => value.AsBool() ? 1f : 0f,
        _ => 0f,
    };

    private static void WriteFloats(Span<byte> at, float x) => BinaryPrimitives.WriteSingleLittleEndian(at, x);

    private static void WriteFloats(Span<byte> at, float x, float y)
    {
        BinaryPrimitives.WriteSingleLittleEndian(at, x);
        BinaryPrimitives.WriteSingleLittleEndian(at[4..], y);
    }

    private static void WriteFloats(Span<byte> at, float x, float y, float z)
    {
        WriteFloats(at, x, y);
        BinaryPrimitives.WriteSingleLittleEndian(at[8..], z);
    }

    private static void WriteFloats(Span<byte> at, float x, float y, float z, float w)
    {
        WriteFloats(at, x, y, z);
        BinaryPrimitives.WriteSingleLittleEndian(at[12..], w);
    }
}
