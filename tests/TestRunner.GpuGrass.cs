using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the GPU-driven grass: the include translator, the uniform block, shader variants,
// frustum maths, the compute passes and the field in the main scene; marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Shader translator inlines includes once and takes out every uniform")]
    private static void TranslatorInlinesAndCollects()
    {
        var files = new Dictionary<string, string>
        {
            ["res://a.gdshaderinc"] = "#include \"res://b.gdshaderinc\"\nglobal uniform vec3 sun; // toward the sun\ngroup_uniforms wind;\n" +
                "uniform float bend : hint_range(0.0, 2.0, 0.05) = 1.0;\nuniform sampler2D noise : hint_default_white, filter_linear, repeat_enable;\n" +
                "group_uniforms;\nfloat twice(float x) { return x * bend; }\n",
            ["res://b.gdshaderinc"] = "uniform bool on = true;\nfloat b_fn() { return 1.0; }\n",
        };
        var result = GdShaderGlsl.Translate("#include \"res://a.gdshaderinc\"\n#include \"res://b.gdshaderinc\"\nvoid main() {}\n", p => files[p]);
        Check(result.Uniforms.Select(u => u.Name).SequenceEqual(new[] { "on", "sun", "bend", "noise" }), $"uniforms in order: {string.Join(", ", result.Uniforms.Select(u => u.Name))}");
        Check(result.Uniforms[1].Global && !result.Uniforms[2].Global, "global and material uniforms told apart");
        Check(result.Uniforms[3].IsSampler && result.Uniforms[3].Hints.Contains("filter_linear"), "sampler hints kept");
        Check(result.Code.Split("b_fn").Length == 2, "an include inlined twice");
        Check(!result.Code.Contains("uniform") && !result.Code.Contains("group_uniforms"), "a Godot declaration was left in the code");
        Check(result.Code.Contains("float twice(float x)"), "function bodies are kept");

        string decl = GdShaderGlsl.Declarations(result.Uniforms);
        Check(decl.Contains("bool on;") && decl.Contains("vec3 sun;") && decl.Contains("float bend;"), "values declared in the block");
        Check(decl.Contains($"binding = {GdShaderGlsl.FirstSamplerBinding}) uniform sampler2D noise;"), "samplers bound after the block");

        Check(Throws(() => GdShaderGlsl.Translate("uniform float a\n\t= 1.0;\n", _ => "")), "a declaration over two lines is refused");
        Check(Throws(() => GdShaderGlsl.Translate("instance uniform ivec2 cell;\n", _ => "")), "an instance uniform is refused");
        Check(Throws(() => GdShaderGlsl.Translate("uniform float a;\nuniform float a;\n", _ => "")), "a uniform declared twice is refused");

        var (linear, mipmaps, repeat) = GdShaderGlsl.SamplerState("hint_default_black, filter_nearest, repeat_disable");
        Check(!linear && !mipmaps && !repeat, "nearest, no repeat");
        Check(GdShaderGlsl.SamplerState("") == (true, true, true), "Godot's 3D default: linear with mipmaps, repeating");
        Check(GdShaderGlsl.DefaultWhite("hint_default_white") && !GdShaderGlsl.DefaultWhite("hint_default_black"), "default colours");
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (FormatException)
        {
            return true;
        }
    }

    [Test("std140 layout packs scalars after a vec3 and aligns vectors")]
    private static void Std140Layout()
    {
        var (offsets, size) = Std140.Layout(new[] { "float", "vec3", "float", "vec2", "vec4", "bool", "ivec2" });
        int[] expected = { 0, 16, 28, 32, 48, 64, 72 };
        Check(offsets.SequenceEqual(expected), $"offsets {string.Join(", ", offsets)}, expected {string.Join(", ", expected)}");
        Check(size == 80, $"size {size}, expected 80 (a multiple of 16)");
        Check(Throws(() => Std140.Layout(new[] { "mat4" })), "an unsupported type is refused");

        var bytes = new byte[16];
        ShaderUniformValues.Write(bytes, "vec3", new Color(0.25f, 0.5f, 0.75f));
        Check(BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(8)) == 0.75f, "a colour fills a vec3");
        ShaderUniformValues.Write(bytes, "bool", true);
        Check(BinaryPrimitives.ReadInt32LittleEndian(bytes) == 1, "true is 1");
        ShaderUniformValues.Write(bytes, "float", 3);
        Check(BinaryPrimitives.ReadSingleLittleEndian(bytes) == 3f, "an int fills a float");
        ShaderUniformValues.Write(bytes, "ivec2", new Vector2I(-2, 7));
        Check(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)) == 7, "ivec2");
    }

    [Test("Shader variants combine defines and undo them one by one")]
    private static void ShaderVariantsCombine()
    {
        var shader = new Shader { Code = "shader_type spatial;\n" };
        Shader gpu = ShaderVariants.With(shader, "B_DEFINE");
        Shader both = ShaderVariants.With(gpu, "A_DEFINE");
        Check(both.Code.StartsWith("#define A_DEFINE\n#define B_DEFINE\n"), "defines sorted, each once");
        Check(ShaderVariants.Has(both, "A_DEFINE") && ShaderVariants.Has(both, "B_DEFINE"), "both defines known");
        Check(ShaderVariants.With(ShaderVariants.With(shader, "A_DEFINE"), "B_DEFINE") == both, "the same set gives the same shader");
        Check(ShaderVariants.Without(both, "A_DEFINE") == gpu, "taking one out leaves the other's variant");
        Check(ShaderVariants.Without(gpu, "B_DEFINE") == shader, "taking the last out gives the base");
        Check(ShaderVariants.BaseOf(both) == shader, "the base of a variant of a variant");
    }

    [Test("Frustum planes face in; boxes and spheres outside are culled")]
    private static void FrustumCulling()
    {
        var projection = Projection.CreatePerspective(70f, 16f / 9f, 0.05f, 500f, false);
        // A camera at (10, 2, 0) looking along +x (Godot cameras look along -z).
        var camera = new Transform3D(new Basis(Vector3.Up, -Mathf.Pi / 2f), new Vector3(10f, 2f, 0f));
        Span<Vector4> planes = stackalloc Vector4[6];
        GrassGpuCulling.FrustumPlanes(projection, camera, planes);
        Check(GrassGpuCulling.Intersects(planes, new Vector3(30f, 2f, 0f), 0.01f), "a point ahead is inside");
        Check(!GrassGpuCulling.Intersects(planes, new Vector3(-10f, 2f, 0f), 0.5f), "a point behind is outside");
        Check(!GrassGpuCulling.Intersects(planes, new Vector3(30f, 2f, 60f), 0.5f), "a point far to the side is outside");
        Check(GrassGpuCulling.Intersects(planes, new Vector3(30f, 2f, 60f), 60f), "a sphere reaching into the view is inside");
        Check(GrassGpuCulling.Intersects(planes, new Aabb(new Vector3(0f, 0f, -5f), new Vector3(12f, 1f, 10f))), "a box around the camera is inside");
        Check(!GrassGpuCulling.Intersects(planes, new Aabb(new Vector3(-30f, 0f, -5f), new Vector3(10f, 1f, 10f))), "a box behind is outside");
    }

    [Test("GPU-driven grass: every compute pass compiles from the shared includes")]
    private static void GpuGrassPassesCompile()
    {
        RenderingDevice rd = RenderingServer.GetRenderingDevice();
        Check(rd != null, "no RenderingDevice");
        // One segment tier, two, and the most there may be.
        foreach (int classes in new[] { 2, 4, GrassGpuField.MaxClasses })
            for (int pass = 1; pass <= 3; pass++)
            {
                var source = new RDShaderSource { SourceCompute = GrassGpuField.BuildPassSource(pass, classes), Language = RenderingDevice.ShaderLanguage.Glsl };
                RDShaderSpirV spirv = rd!.ShaderCompileSpirVFromSource(source);
                Check(string.IsNullOrEmpty(spirv.CompileErrorCompute), $"pass {pass}, {classes} classes: {spirv.CompileErrorCompute}");
            }
    }

    [Test("GPU-driven grass draws in the main scene, within its buffers")]
    private async Task GpuGrassDraws()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var grass = main.GetNode<GrassField>("Grass");
        AddChild(main);
        try
        {
            Check(grass.UsesGpu && grass.GpuField != null, "the main scene's blades are GPU-driven");
            GrassGpuField field = grass.GpuField!;
            // The counts are read back every 30 frames, a frame or two late.
            for (int i = 0; i < 70 && field.DrawnBlades < 0; i++)
                await NextFrame();
            int drawn = field.DrawnBlades;
            Check(drawn > 0, $"no blades drawn ({drawn})");
            Check(drawn <= grass.ActiveBladeCount, $"{drawn} blades drawn, more than the {grass.ActiveBladeCount} submitted");
            for (int c = 0; c < field.Classes; c++)
                Check(field.DrawnInClass(c) <= field.Capacity[c], $"class {c}: {field.DrawnInClass(c)} blades, its buffer holds {field.Capacity[c]}");
            string classes = string.Join(" / ", Enumerable.Range(0, field.Classes).Select(field.DrawnInClass));
            int InTier(int t) => field.DrawnInClass(2 * t) + field.DrawnInClass(2 * t + 1);
            Check(field.Classes >= 4 && InTier(0) > 0 && InTier(field.Classes / 2 - 1) > 0, $"near and far blades are drawn: classes {classes}");
            // The main scene's blades cast no shadows (the canopy shadow stands in for them).
            int casters = Enumerable.Range(0, field.Classes).Where(GrassGpuField.ClassCasts).Sum(field.DrawnInClass);
            Check(grass.ShadowCastingDistance > 0f || casters == 0, $"no shadow casters without grass shadows: classes {classes}");

            // The most tiers draw every blade one tier draws (the same segments, so the
            // same image; without occlusion, which reads last frame's depth).
            async Task<int> DrawnWith(int[] segments, float[] ends)
            {
                grass.TierSegments = segments;
                grass.TierEnds = ends;
                grass.Rebuild();
                GrassGpuField f = grass.GpuField!;
                f.Occlusion = GrassGpuField.OcclusionMode.Off;
                for (int i = 0; i < 70 && f.DrawnBlades < 0; i++)
                    await NextFrame();
                // A read made after occlusion was switched off.
                for (int i = 0; i < 35; i++)
                    await NextFrame();
                return f.DrawnBlades;
            }
            int one = await DrawnWith(new[] { 2 }, System.Array.Empty<float>());
            int most = await DrawnWith(Enumerable.Repeat(2, SegmentTiers.MaxTiers).ToArray(), new[] { 1f, 2f, 4f, 8f, 16f, 32f, 64f });
            Check(one > 0 && most == one, $"{SegmentTiers.MaxTiers} tiers draw {most} blades, one tier {one}");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
