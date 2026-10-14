using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the terrain: CPU/GPU height and slope parity, tile UVs, canopy uniforms; registered in TestRunner._Ready.
public partial class TestRunner
{
    private static void CanopyParametersMatch()
    {
        string source = FileAccess.GetFileAsString("res://shaders/grass_canopy.gdshaderinc");
        var uniforms = System.Text.RegularExpressions.Regex.Matches(source, @"^uniform \w+ (\w+)", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).OrderBy(n => n).ToArray();
        string[] copied = Terrain.CanopyParameters.OrderBy(n => n).ToArray();
        Check(uniforms.Length > 0, "no uniforms found in grass_canopy.gdshaderinc");
        Check(uniforms.SequenceEqual(copied),
            $"grass_canopy.gdshaderinc has [{string.Join(", ", uniforms)}] but Terrain.CanopyParameters copies [{string.Join(", ", copied)}]");
    }

    private static void TerrainCopiesCanopyChanges()
    {
        var grassMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/grass.gdshader") };
        var terrainMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/terrain.gdshader") };
        var grass = new GrassField { GrassMaterial = grassMaterial };
        var terrain = new Terrain { TerrainMaterial = terrainMaterial, Grass = grass };
        try
        {
            terrain._Process(0.0);
            Check(terrainMaterial.GetShaderParameter("fuzz_color").VariantType != Variant.Type.Nil, "the first frame must copy the grass values");
            grassMaterial.SetShaderParameter("fuzz_strength", 0.123f);
            grassMaterial.SetShaderParameter("fuzz_color", new Color(0.1f, 0.2f, 0.3f));
            terrain._Process(0.0);
            Check(Mathf.IsEqualApprox((float)terrainMaterial.GetShaderParameter("fuzz_strength"), 0.123f), "a tuned float must reach the terrain");
            Check(terrainMaterial.GetShaderParameter("fuzz_color").AsColor().IsEqualApprox(new Color(0.1f, 0.2f, 0.3f)), "a tuned colour must reach the terrain");
        }
        finally
        {
            terrain.Free();
            grass.Free();
        }
    }

    private const float HeightTolerance = 1e-3f; // metres

    private async Task HeightParity()
    {
        // Wide sweep (hills, negative coordinates, far from the origin) and a
        // fine sweep that crosses many noise cells of the small-scale swell.
        var regions = new (Vector2 Origin, float Spacing)[]
        {
            (new Vector2(-4000f, -4000f), 83.3f),
            (new Vector2(-37.1f, -12.9f), 0.731f),
            (new Vector2(9000.5f, -15000.25f), 2.9f),
        };

        await GpuFloatGrid("res://tests/height_parity.gdshader",
            regions.Select(r => (Action<ShaderMaterial>)(m =>
            {
                m.SetShaderParameter("sample_origin", r.Origin);
                m.SetShaderParameter("sample_spacing", r.Spacing);
            })),
            (index, values) =>
            {
                var (origin, spacing) = regions[index];
                float maxError = 0f;
                Vector2 worst = default;
                for (int y = 0; y < Grid; y++)
                {
                    for (int x = 0; x < Grid; x++)
                    {
                        float gpu = values[y * Grid + x];
                        float cpu = WorldNoise.Height(origin.X + x * spacing, origin.Y + y * spacing);
                        float error = float.IsFinite(gpu) ? Mathf.Abs(gpu - cpu) : float.PositiveInfinity;
                        if (error > maxError)
                        {
                            maxError = error;
                            worst = new Vector2(origin.X + x * spacing, origin.Y + y * spacing);
                        }
                    }
                }

                GD.Print($"       region {origin}: max |gpu - cpu| = {maxError:G3} m");
                Check(maxError <= HeightTolerance,
                    $"height mismatch of {maxError} m at {worst} (tolerance {HeightTolerance} m); " +
                    "shaders/world.gdshaderinc and scripts/WorldNoise.cs have drifted apart");
            });
    }

    private async Task GradientParity()
    {
        // The analytic slope (chain rule through four octaves and two scales)
        // against central differences of the CPU height. e is small next to the
        // finest octave (27 m) yet large enough for float positions far out.
        const float e = 0.1f;
        var regions = new (Vector2 Origin, float Spacing)[]
        {
            (new Vector2(-4000f, -4000f), 83.3f),
            (new Vector2(-37.1f, -12.9f), 0.731f),
            (new Vector2(9000.5f, -15000.25f), 2.9f),
        };
        var cases = (from r in regions from c in new[] { 0, 1 } select (Region: r, Component: c)).ToArray();

        await GpuFloatGrid("res://tests/gradient_parity.gdshader",
            cases.Select(k => (Action<ShaderMaterial>)(m =>
            {
                m.SetShaderParameter("sample_origin", k.Region.Origin);
                m.SetShaderParameter("sample_spacing", k.Region.Spacing);
                m.SetShaderParameter("component", k.Component);
            })),
            (index, values) =>
            {
                var ((origin, spacing), component) = cases[index];
                float worst = 0f, steepest = 0f;
                for (int y = 0; y < Grid; y++)
                {
                    for (int x = 0; x < Grid; x++)
                    {
                        float px = origin.X + x * spacing, pz = origin.Y + y * spacing;
                        float expected = component == 0
                            ? (WorldNoise.Height(px + e, pz) - WorldNoise.Height(px - e, pz)) / (2f * e)
                            : (WorldNoise.Height(px, pz + e) - WorldNoise.Height(px, pz - e)) / (2f * e);
                        float gpu = values[y * Grid + x];
                        float error = float.IsFinite(gpu) ? Mathf.Abs(gpu - expected) - 0.01f * Mathf.Abs(expected) : float.PositiveInfinity;
                        worst = Mathf.Max(worst, error);
                        steepest = Mathf.Max(steepest, Mathf.Abs(expected));
                    }
                }
                Check(steepest > 0.01f, $"region {origin}: no slope to compare (steepest {steepest})");
                Check(worst <= 1e-3f, $"region {origin}, d/d{(component == 0 ? 'x' : 'z')}: off by {worst:G3} beyond 1 %");
            });
    }

    private async Task TileUvExactFarAway()
    {
        // Floating origins up to the 16,700 km limit, and tile periods of the
        // meadow noise octaves (0.1 .. 100 m texels x 256), the ground detail
        // and an odd one (grass height noise at 0.37 m per texel).
        var origins = new[] { new Vector2I(0, 0), new Vector2I(250_112, -199_936), new Vector2I(-16_000_000, 16_700_000) };
        var periods = new[] { 25.6f, 256f, 2560f, 25600f, 2f, 94.72f };
        var cases = (from o in origins from p in periods from c in new[] { 0, 1 } select (Origin: o, Period: p, Component: c)).ToArray();
        var sampleOrigin = new Vector2(-30.3f, 17.9f);
        const float spacing = 0.613f;
        Vector2I previous = WorldOrigin.Offset;

        try
        {
            await GpuFloatGrid("res://tests/tile_uv_parity.gdshader",
                cases.Select(k => (Action<ShaderMaterial>)(m =>
                {
                    RenderingServer.GlobalShaderParameterSet(WorldOrigin.ShaderGlobal, new Vector2(k.Origin.X, k.Origin.Y));
                    m.SetShaderParameter("sample_origin", sampleOrigin);
                    m.SetShaderParameter("sample_spacing", spacing);
                    m.SetShaderParameter("period", k.Period);
                    m.SetShaderParameter("component", k.Component);
                })),
                (index, values) =>
                {
                    var k = cases[index];
                    double worst = 0.0;
                    for (int y = 0; y < Grid; y++)
                    {
                        for (int x = 0; x < Grid; x++)
                        {
                            // Same float scene position as the shader, then exact world maths.
                            float scene = k.Component == 0 ? sampleOrigin.X + x * spacing : sampleOrigin.Y + y * spacing;
                            double world = (double)scene + (k.Component == 0 ? k.Origin.X : k.Origin.Y);
                            double period = Math.Round(k.Period * 100.0) / 100.0; // whole cm, as the shader
                            double expected = world / period - Math.Floor(world / period);
                            double error = Math.Abs(values[y * Grid + x] - expected);
                            worst = Math.Max(worst, Math.Min(error, 1.0 - error)); // circular: 0 and 1 are one place
                        }
                    }
                    Check(worst <= 2e-5,
                        $"origin {k.Origin}, period {k.Period} m, uv.{(k.Component == 0 ? 'x' : 'y')}: off by {worst:G3} tiles");
                });
        }
        finally
        {
            RenderingServer.GlobalShaderParameterSet(WorldOrigin.ShaderGlobal, new Vector2(previous.X, previous.Y));
        }
    }
}
