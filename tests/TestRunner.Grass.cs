using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the grass: LOD plan, settings, density curve, chunk streaming, star cards; marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>main.tscn's grass material is shared by every instance of the scene, so a
    /// field must recognise the coverage variant another field put on it.</summary>
    [Test("Near fade coverage swaps the shared material's shader and back")]
    private static void NearFadeCoverageOnSharedMaterial()
    {
        Shader blades = GD.Load<Shader>("res://shaders/grass.gdshader");
        var material = new ShaderMaterial { Shader = blades };
        material.SetShaderParameter("blade_width", 0.05f);
        var first = new GrassField { GrassMaterial = material };
        var second = new GrassField { GrassMaterial = material };
        try
        {
            Check(!first.NearFadeCoverage, "off until set");
            first.NearFadeCoverage = true;
            Shader variant = material.Shader;
            Check(variant != blades && variant.Code.StartsWith($"#define {GrassField.NearFadeCoverageDefine}\n"), "on: the variant with the define");
            Check(second.NearFadeCoverage, "another field on the same material sees it on");
            second.NearFadeCoverage = true;
            Check(material.Shader == variant, "setting it again builds no variant of the variant");
            Check(Mathf.IsEqualApprox(MaterialValues.Float(material, "blade_width", 0f), 0.05f), "the material keeps its parameters");
            second.NearFadeCoverage = false;
            Check(material.Shader == blades && !first.NearFadeCoverage, "off: back to the scene's shader");
            first.NearFadeCoverage = true;
            Check(material.Shader == variant, "the variant is built once");
        }
        finally
        {
            first.Free();
            second.Free();
        }
    }

    [Test("LOD plan halves down to a last level at the minimum fraction")]
    private static void LodPlanHalvesToMinimum()
    {
        var plan = GrassLod.PlanLods(100, 0.1f, 0.5f);
        int[] expected = { 100, 50, 25, 13, 10 };
        Check(plan.Count == expected.Length, $"expected {expected.Length} levels, got {plan.Count}");
        for (int i = 0; i < expected.Length; i++)
            Check(plan[i].Count == expected[i], $"level {i}: expected {expected[i]} blades, got {plan[i].Count}");
        // Far chunks (most of the field) need exactly the minimum: a coarsest level
        // above it submits more than they show, one below could never be selected.
        Check(plan[^1].Fraction == 0.1f, "coarsest level must be exactly the minimum fraction");
        Check(GrassLod.PlanLods(100, 0.125f, 0.5f).Count == 4, "a step landing on the minimum adds no extra level");
        Check(GrassLod.PlanLods(100, 1f, 0.5f).Count == 1, "minimum fraction 1 needs only the full level");
    }

    [Test("LOD plan steps by the given ratio")]
    private static void LodPlanStepsByRatio()
    {
        var plan = GrassLod.PlanLods(1000, 0.2f, 0.7f);
        int[] expected = { 1000, 700, 490, 343, 241, 200 }; // 0.7^4 = 0.2401, then the 0.2 minimum
        Check(plan.Count == expected.Length, $"expected {expected.Length} levels, got {plan.Count}");
        for (int i = 0; i < Math.Min(plan.Count, expected.Length); i++)
            Check(plan[i].Count == expected[i], $"level {i}: expected {expected[i]} blades, got {plan[i].Count}");
        // A chunk submits at most 1/step times what its far edge needs.
        for (int i = 1; i < plan.Count - 1; i++)
            Check(Math.Abs(plan[i].Fraction / plan[i - 1].Fraction - 0.7f) < 1e-5f, $"level {i} must be 0.7x the previous");
    }

    [Test("Sorting within LOD bands keeps every prefix and each blade's data")]
    private static void SortWithinBandsKeepsPrefixes()
    {
        const int n = 1000;
        const int stride = GrassInstances.FloatsPerInstance;
        float[] original = GrassInstances.Generate(n, 16f, 7);
        float[] sorted = (float[])original.Clone();
        var plan = GrassLod.PlanLods(n, 0.1f, 0.5f);
        GrassInstances.SortWithinBands(sorted, plan.ConvertAll(l => l.Count), 16f);

        // Each instance is the original one with that seed index, unchanged.
        int moved = 0;
        for (int i = 0; i < n; i++)
        {
            int from = (int)sorted[i * stride + 13];
            moved += from != i ? 1 : 0;
            for (int f = 0; f < stride; f++)
                Check(sorted[i * stride + f] == original[from * stride + f], $"instance {i} (seed {from}) changed in float {f}");
        }
        Check(moved > n / 2, $"expected the order to change, only {moved} instances moved");
        // Every LOD prefix holds exactly the instances it held before.
        foreach (var (count, _) in plan)
        {
            var seeds = Enumerable.Range(0, count).Select(i => (int)sorted[i * stride + 13]).ToHashSet();
            Check(seeds.SetEquals(Enumerable.Range(0, count)), $"the first {count} instances changed set");
        }
    }

    [Test("LOD plan is empty without blades")]
    private static void LodPlanEmptyWithoutBlades()
    {
        Check(GrassLod.PlanLods(0, 0.03f, 0.7f).Count == 0, "zero blades must produce no LODs");
    }

    [Test("LOD start distance inverts the density curve")]
    private static void LodStartDistanceInvertsDensity()
    {
        // Base density (full / d)^2: a quarter of the blades at twice the full distance.
        float d = GrassLod.StartDistance(0.25f, 16f, 0.03f, 1f, 5f, 10f, 180f);
        Check(Mathf.Abs(d - 32f) < 0.01f, $"25 % should start at 32 m, got {d}");
        Check(GrassLod.StartDistance(1f, 16f, 0.03f, 1f, 5f, 10f, 180f) == 0f, "the full level starts at the viewer");
        Check(GrassLod.StartDistance(0.01f, 16f, 0.03f, 1f, 5f, 10f, 180f) < 0f, "a level below the density floor is never used");
    }

    [Test("Grass settings reject degenerate values")]
    private static void GrassSettingsRejectDegenerateValues()
    {
        var defaults = new GrassField();
        Check(defaults.ValidateSettings().Count == 0, "defaults must be valid");
        defaults.Free();

        var cases = new (string Name, Action<GrassField> Apply)[]
        {
            ("ChunkSize = 0", f => f.ChunkSize = 0f),
            ("BladesPerSquareMeter < 0", f => f.BladesPerSquareMeter = -1f),
            ("BladesPerSquareMeter too high", f => f.BladesPerSquareMeter = 1e9f),
            ("FullDensityDistance = 0", f => f.FullDensityDistance = 0f),
            ("MinDensityFraction = 0", f => f.MinDensityFraction = 0f),
            ("MinDensityFraction > 1", f => f.MinDensityFraction = 1.5f),
            ("MaxDistance = 0", f => f.MaxDistance = 0f),
            ("UpdateDistance < 0", f => f.UpdateDistance = -1f),
            ("LodStep = 0", f => f.LodStep = 0f),
            ("LodStep = 1", f => f.LodStep = 1f),
            ("TierSegments has a 0", f => f.TierSegments = new[] { 5, 0 }),
            ("TierEnds missing", f => f.TierEnds = System.Array.Empty<float>()),
            ("TierEnds falling", f => { f.TierSegments = new[] { 8, 4, 2 }; f.TierEnds = new[] { 20f, 10f }; }),
            ("too many tiers", f => { f.TierSegments = new int[9]; System.Array.Fill(f.TierSegments, 1); f.TierEnds = new float[8]; for (int i = 0; i < 8; i++) f.TierEnds[i] = i + 1; }),
        };
        foreach (var (name, apply) in cases)
        {
            var field = new GrassField();
            apply(field);
            Check(field.ValidateSettings().Count > 0, $"{name} should be rejected");
            field.Free();
        }
    }

    [Test("Grass height noise bound matches the chunk bounds")]
    private static void HeightNoiseBoundMatches()
    {
        string source = FileAccess.GetFileAsString("res://shaders/grass_canopy.gdshaderinc");
        var match = System.Text.RegularExpressions.Regex.Match(source, @"const float HEIGHT_NOISE_MAX = ([0-9.]+);");
        Check(match.Success, "HEIGHT_NOISE_MAX not found in grass_canopy.gdshaderinc");
        float shader = float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Check(shader == GrassField.MaxHeightNoiseFactor,
            $"HEIGHT_NOISE_MAX is {shader} but GrassField.MaxHeightNoiseFactor is {GrassField.MaxHeightNoiseFactor}: chunk bounds would clip tall grass");
    }

    [Test("Grass fade start matches GrassLod.FadeStartFraction")]
    private static void FadeStartMatches()
    {
        string source = FileAccess.GetFileAsString("res://shaders/grass_common.gdshaderinc");
        var match = System.Text.RegularExpressions.Regex.Match(source, @"const float FADE_START = ([0-9.]+);");
        Check(match.Success, "FADE_START not found in grass_common.gdshaderinc");
        float shader = float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Check(shader == GrassLod.FadeStartFraction,
            $"FADE_START is {shader} but GrassLod.FadeStartFraction is {GrassLod.FadeStartFraction}: the distance markers would lie");
    }

    [Test("Zero grass density streams no chunks")]
    private async Task ZeroDensityStreamsNothing()
    {
        var target = new Node3D();
        var field = new GrassField
        {
            Target = target,
            GrassMaterial = new ShaderMaterial(),
            BladesPerSquareMeter = 0f,
        };
        AddChild(target);
        AddChild(field);
        await NextFrame();
        await NextFrame();

        try
        {
            Check(field.ActiveChunkCount == 0, $"expected no chunks, got {field.ActiveChunkCount}");
            Check(field.ActiveBladeCount == 0, $"expected no blades, got {field.ActiveBladeCount}");
        }
        finally
        {
            field.QueueFree();
            target.QueueFree();
        }
    }

    [Test("GPU density_fraction matches GrassLod.DensityFraction")]
    private async Task DensityParity()
    {
        // (full distance, min fraction, near multiplier, near fade start, end): plain
        // falloff, the near boost, a zero fade start, and a fade of zero length.
        var settings = new (float Full, float Min, float Mult, float NearStart, float NearEnd)[]
        {
            (16f, 0.03f, 1f, 5f, 10f),
            (16f, 0.03f, 2f, 5f, 10f),
            (10f, 0.1f, 3f, 0f, 4f),
            (16f, 0.03f, 2f, 6f, 6f),
        };
        const float spacing = 0.03f; // 96 x 96 samples cover 0 .. 276 m

        await GpuFloatGrid("res://tests/density_parity.gdshader",
            settings.Select(c => (Action<ShaderMaterial>)(m =>
            {
                m.SetShaderParameter("sample_origin", 0f);
                m.SetShaderParameter("sample_spacing", spacing);
                m.SetShaderParameter("lod_full_distance", c.Full);
                m.SetShaderParameter("lod_min_fraction", c.Min);
                m.SetShaderParameter("lod_near_multiplier", c.Mult);
                m.SetShaderParameter("lod_near_fade_start", c.NearStart);
                m.SetShaderParameter("lod_near_fade_end", c.NearEnd);
            })),
            (index, values) =>
            {
                var c = settings[index];
                for (int i = 0; i < values.Length; i++)
                {
                    float d = i * spacing;
                    float cpu = GrassLod.DensityFraction(d, c.Full, c.Min, c.Mult, c.NearStart, c.NearEnd);
                    Check(float.IsFinite(values[i]) && Mathf.Abs(values[i] - cpu) <= 1e-4f,
                        $"settings {index}, d = {d} m: gpu {values[i]}, cpu {cpu}; " +
                        "density_fraction (grass_common.gdshaderinc) and GrassLod.DensityFraction have drifted apart");
                }
            });
    }

    [Test("Near density boost doubles only the near field")]
    private static void NearDensityBoost()
    {
        static float F(float d) => GrassLod.DensityFraction(d, 16f, 0.03f, 2f, 5f, 10f);
        Check(Mathf.IsEqualApprox(F(0f), 1f) && Mathf.IsEqualApprox(F(5f), 1f), "all instances shown up to the fade start");
        Check(Mathf.IsEqualApprox(F(7.5f), 0.75f), "halfway through the fade, halfway to the base density");
        Check(Mathf.IsEqualApprox(F(10f), 0.5f) && Mathf.IsEqualApprox(F(16f), 0.5f), "base density (half the instances) from the fade end");
        Check(Mathf.IsEqualApprox(F(64f), 0.5f / 16f), "far falloff matches the base curve");
        Check(Mathf.IsEqualApprox(GrassLod.DensityFraction(64f, 16f, 0.03f, 1f, 5f, 10f), 1f / 16f), "multiplier 1 keeps the plain curve");
        Check(Mathf.IsEqualApprox(GrassLod.DensityFraction(6.01f, 16f, 0.03f, 2f, 6f, 6f), 0.5f), "a fade of zero length is a step");
        for (float d = 0f; d < 200f; d += 0.25f)
            Check(F(d + 0.25f) <= F(d) + 1e-6f, $"density must not grow with distance (at {d} m)");
    }

    private static readonly GrassStrip[] TestStrips =
    {
        new(new Vector4(0f, 0f, 1f, 0.5f), 4f),
        new(new Vector4(0f, 0.5f, 0.8f, 1f), 3f),
    };

    private const int CardVertsPerQuad = (GrassCardMesh.Columns + 1) * (GrassCardMesh.Rows + 1);

    /// <summary>Per quad: horizontal direction along it and the midpoint of its root edge.</summary>
    private static List<(Vector3 Along, Vector3 RootMid)> CardQuads(float height, out Vector3[] verts)
    {
        var mesh = GrassCardMesh.Create(TestStrips, height);
        verts = mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var quads = new List<(Vector3, Vector3)>();
        for (int q = 0; q < GrassCardMesh.QuadCount; q++)
        {
            Vector3 first = verts[q * CardVertsPerQuad];
            Vector3 last = verts[q * CardVertsPerQuad + GrassCardMesh.Columns];
            quads.Add(((last - first).Normalized(), (first + last) * 0.5f));
        }
        return quads;
    }

    [Test("Grass star cards cross at the centre, 60 degrees apart")]
    private static void GrassStarCardGeometry()
    {
        const float height = 0.6f;
        var quads = CardQuads(height, out Vector3[] verts);
        Check(verts.Length == GrassCardMesh.QuadCount * CardVertsPerQuad, $"unexpected vertex count {verts.Length}");
        foreach (Vector3 v in verts)
            Check(v.Y >= -1e-5f && v.Y <= height + 1e-5f, $"vertex {v} outside [0, height]");
        for (int i = 0; i < quads.Count; i++)
        {
            Check(quads[i].RootMid.Length() < 1e-4f, $"star quad {i} must be centred on the origin");
            float angle = Mathf.RadToDeg(quads[i].Along.AngleTo(quads[(i + 1) % quads.Count].Along));
            Check(Mathf.Abs(angle - 60f) < 0.01f || Mathf.Abs(angle - 120f) < 0.01f, $"quads {i}/{i + 1} meet at {angle} deg");
        }
    }

    [Test("Grass card stretch keeps width")]
    private static void GrassCardStretch()
    {
        // Stretching the texture vertically makes cards taller, not wider.
        Vector3[] plain = GrassCardMesh.Create(TestStrips, 0.6f).SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        Vector3[] tall = GrassCardMesh.Create(TestStrips, 1.2f, 2f).SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        for (int i = 0; i < plain.Length; i++)
        {
            Check(Mathf.IsEqualApprox(tall[i].X, plain[i].X) && Mathf.IsEqualApprox(tall[i].Z, plain[i].Z), $"vertex {i}: width changed");
            Check(Mathf.IsEqualApprox(tall[i].Y, plain[i].Y * 2f), $"vertex {i}: height {tall[i].Y}, expected {plain[i].Y * 2f}");
        }
    }

    [Test("Grass card UVs map roots to the strip bottom")]
    private static void GrassCardUvs()
    {
        var arrays = GrassCardMesh.Create(TestStrips, 1f).SurfaceGetArrays(0);
        Vector3[] verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        Vector2[] uv2s = arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array();
        for (int i = 0; i < verts.Length; i++)
        {
            GrassStrip strip = TestStrips[i / CardVertsPerQuad % TestStrips.Length];
            Vector4 r = strip.Rect;
            Check(uvs[i].X >= r.X - 1e-5f && uvs[i].X <= r.Z + 1e-5f && uvs[i].Y >= r.Y - 1e-5f && uvs[i].Y <= r.W + 1e-5f,
                $"vertex {i}: uv {uvs[i]} outside its strip {r}");
            Check(Mathf.IsEqualApprox(uv2s[i].X, verts[i].Y) && Mathf.IsEqualApprox(uv2s[i].Y, 1f), $"vertex {i}: bad UV2 {uv2s[i]}");
            if (verts[i].Y == 0f)
                Check(Mathf.IsEqualApprox(uvs[i].Y, r.W), $"vertex {i}: roots must sample the strip's bottom edge");
        }
    }

    [Test("Segment tiers: parse, tier of a blade, tiers a chunk may hold")]
    private static void SegmentTiersWork()
    {
        SegmentTiers t = SegmentTiers.Parse("10@8, 5@25,2");
        Check(t.Segments.SequenceEqual(new[] { 10, 5, 2 }) && t.Ends.SequenceEqual(new[] { 8f, 25f }), $"parsed {t}");
        Check(t.Validate().Count == 0, string.Join("; ", t.Validate()));
        Check(t.TierOf(0f, 0.7f) == 0 && t.TierOf(7.9f, 0.1f) == 0 && t.TierOf(8f, 0.7f) == 1 && t.TierOf(30f, 2f) == 2, "by distance only, any height");
        Check(t.TiersBetween(0f, 5f, 2f) == (0, 0) && t.TiersBetween(5f, 10f, 2f) == (0, 1) && t.TiersBetween(30f, 90f, 2f) == (2, 2), "chunk tiers by distance");
        Check(SegmentTiers.Parse("3").Count == 1 && SegmentTiers.Parse("3").TierOf(100f, 1f) == 0, "a single tier");

        var h = SegmentTiers.Parse("10@8,5@25,2", 0.5f);
        Check(h.TierOf(12f, 1f) == 0 && h.TierOf(12f, 0.5f) == 1 && h.TierOf(5f, 0.25f) == 1, "a blade twice as tall keeps its tier twice as far");
        Check(h.TierOf(30f, 100f) == 0 && h.TierOf(7f, 0.001f) == 2, $"height scale clamped to {SegmentTiers.HeightRange}x");
        // A chunk's range must hold every blade in it, of any height up to the tallest.
        foreach (float near in new[] { 0f, 3f, 9f, 20f, 60f })
        {
            var (first, last) = h.TiersBetween(near, near + 17f, 1.2f);
            for (float d = near; d <= near + 17f; d += 0.5f)
                for (float height = 0.01f; height <= 1.2f; height += 0.05f)
                {
                    int tier = h.TierOf(d, height);
                    if (tier < first || tier > last)
                    {
                        Check(false, $"blade at {d} m, {height} m tall: tier {tier} outside the chunk's {first}..{last}");
                        return;
                    }
                }
        }

        foreach (string bad in new[] { "", "5@", "5@x,2", "5,2", "a" })
        {
            bool threw = false;
            try { SegmentTiers.Parse(bad); }
            catch (FormatException) { threw = true; }
            Check(threw, $"'{bad}' must not parse");
        }
    }

    [Test("Grass blade ends in one tip vertex")]
    private static void GrassBladeEndsInOneTipVertex()
    {
        foreach (int segments in new[] { 1, 2, 5 })
        {
            var arrays = GrassBladeMesh.Create(segments).SurfaceGetArrays(0);
            Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            Check(uvs.Length == segments * 2 + 1, $"{segments} segments: expected {segments * 2 + 1} vertices, got {uvs.Length}");
            Check(indices.Length == (segments * 2 - 1) * 3, $"{segments} segments: expected {segments * 2 - 1} triangles, got {indices.Length / 3}");
            // The shader tapers the width to 0 at t = 1 and offsets by UV.x - 0.5: one centred tip.
            Check(uvs.Count(uv => uv.Y == 1f) == 1 && uvs[^1] == new Vector2(0.5f, 1f), $"{segments} segments: tip must be a single vertex at UV (0.5, 1)");
            for (int k = 0; k < indices.Length; k += 3)
            {
                Vector2 a = uvs[indices[k]], b = uvs[indices[k + 1]], c = uvs[indices[k + 2]];
                float area = (b - a).Cross(c - a);
                // The winding of the original quads (negative UV area), none degenerate.
                Check(area < -1e-6f, $"{segments} segments: triangle {k / 3} is degenerate or flipped (UV area {area})");
            }
        }
    }

    [Test("Flower strip atlas metadata loads")]
    private static void GrassStripsLoad()
    {
        var strips = GrassCardMesh.LoadStrips("res://assets/tansy_cards/tansy_strips.json");
        Check(strips.Count == 3, $"expected 3 strips, got {strips.Count}; run tools/build_plant_cards.py");
        foreach (GrassStrip s in strips)
            Check(s.Aspect > 0.2f && s.Aspect < 0.4f && s.Rect.Z <= 1f && s.Rect.W <= 1f, $"implausible strip {s}");
        Check(GD.Load<Texture2D>("res://assets/tansy_cards/tansy_strips.png") != null, "strip atlas texture must import");
    }
}
