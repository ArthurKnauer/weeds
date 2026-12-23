using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the terrain: CPU/GPU height and slope parity, tile UVs, canopy globals; marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>
    /// grass_canopy.gdshaderinc has one value per uniform for the blades, the
    /// flowers and the ground: global shader parameters, each in project.godot
    /// and on a global row of the tuning panel. No shader that includes it
    /// redeclares one as a material uniform (only the cards keep their own dry_growth).
    /// </summary>
    [Test("The far ground plane past the ring leans its normal by the slope the ring's ground has")]
    private static void FarPlaneSlope()
    {
        string code = FileAccess.GetFileAsString("res://shaders/far_meadow_light.gdshaderinc");
        var match = System.Text.RegularExpressions.Regex.Match(code, @"FAR_MEADOW_SLOPE = ([0-9.]+);");
        Check(match.Success, "FAR_MEADOW_SLOPE is gone");
        float told = float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        const float half = 12f; // over a cell of the ring (Terrain.FarStep)
        var random = new RandomNumberGenerator { Seed = 5 };
        double squares = 0.0;
        const int samples = 20000;
        for (int i = 0; i < samples; i++)
        {
            float x = random.RandfRange(-60000f, 60000f), z = random.RandfRange(-60000f, 60000f);
            float dx = (WorldNoise.Height(x + half, z) - WorldNoise.Height(x - half, z)) / (2f * half);
            float dz = (WorldNoise.Height(x, z + half) - WorldNoise.Height(x, z - half)) / (2f * half);
            squares += (dx * dx + dz * dz) / 2f;
        }
        double slope = System.Math.Sqrt(squares / samples);
        Check(System.Math.Abs(told / slope - 1.0) < 0.05, $"the shader says {told}, the ground has {slope:0.0000}");
    }

    [Test("Canopy uniforms are project globals with a tuning row")]
    private static void CanopyUniformsAreGlobals()
    {
        string source = FileAccess.GetFileAsString("res://shaders/grass_canopy.gdshaderinc");
        var options = System.Text.RegularExpressions.RegexOptions.Multiline;
        string[] local = System.Text.RegularExpressions.Regex.Matches(source, @"^\s*uniform \w+ (\w+)", options)
            .Select(m => m.Groups[1].Value).ToArray();
        Check(local.Length == 0, $"grass_canopy.gdshaderinc declares material uniforms: {string.Join(", ", local)}");
        string[] globals = System.Text.RegularExpressions.Regex.Matches(source, @"^\s*global uniform \w+ (\w+)", options)
            .Select(m => m.Groups[1].Value).Where(n => n != "sun_direction").ToArray(); // SunGlobals publishes the sun
        Check(globals.Length > 0, "no global uniforms found in grass_canopy.gdshaderinc");
        var tuned = GameTuningSpec().PlacedPaths.Where(p => p.StartsWith("global:")).Select(p => p["global:".Length..]).ToHashSet();
        foreach (string name in globals)
        {
            Check(ShaderGlobals.Exists(name), $"project.godot lacks the canopy global '{name}'");
            Check(tuned.Contains(name), $"the tuning panel has no global row for '{name}'");
        }
        foreach (string path in new[] { "res://shaders/grass.gdshader", "res://shaders/grass_cards.gdshader", "res://shaders/terrain.gdshader" })
        {
            var uniforms = TuningKit.TuningResolvers.Uniforms(GD.Load<Shader>(path)).Select(u => u.Name).ToHashSet();
            Check(uniforms.Count > 0, $"{path}: no uniforms found (does it compile?)");
            string[] shadowed = globals.Where(uniforms.Contains).Where(n => !(path.EndsWith("grass_cards.gdshader") && n == "dry_growth")).ToArray();
            Check(shadowed.Length == 0, $"{path} has canopy values as material uniforms: {string.Join(", ", shadowed)}");
        }
    }

    /// <summary>The fields size their chunks from the canopy globals; the flowers' own dry_growth wins over the global.</summary>
    [Test("Grass fields read the canopy globals, flowers their own dry growth")]
    private static void GrassFieldsReadCanopyGlobals()
    {
        var grass = new GrassField { GrassMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/grass.gdshader") } };
        var cardMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/grass_cards.gdshader") };
        cardMaterial.SetShaderParameter("dry_growth", 0.1f);
        var flowers = new GrassField { GrassMaterial = cardMaterial, Shape = GrassField.GrassShape.StarCards };
        try
        {
            Check(Mathf.IsEqualApprox(grass.MaterialFloat("blade_height", -1f), (float)ShaderGlobals.ProjectValue("blade_height").AsDouble()),
                $"the grass reads blade_height {grass.MaterialFloat("blade_height", -1f)}, not the global");
            float tall = grass.MaxPlantHeight();
            ShaderGlobals.Set("blade_height", 1.4f);
            ShaderGlobals.Set("dry_growth", 0.4f);
            Check(Mathf.IsEqualApprox(grass.MaterialFloat("blade_height", -1f), 1.4f), "a tuned global must reach the grass");
            Check(grass.MaxPlantHeight() > tall, "taller blades must raise the chunk bounds");
            Check(Mathf.IsEqualApprox(flowers.MaterialFloat("dry_growth", -1f), 0.1f), "the flowers keep their own dry_growth");
            Check(Mathf.IsEqualApprox(flowers.MaterialFloat("height_spread", -1f), (float)ShaderGlobals.Get("height_spread").AsDouble()),
                "the flowers read the global height_spread");
        }
        finally
        {
            ShaderGlobals.Reset("blade_height");
            ShaderGlobals.Reset("dry_growth");
            grass.Free();
            flowers.Free();
        }
    }

    private const float HeightTolerance = 1e-3f; // metres

    [Test("GPU world_height matches WorldNoise.Height")]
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

    [Test("GPU world_height_d slope matches finite differences")]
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

    [Test("GPU world_tile_uv stays exact far from the start")]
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

    [Test("The far ground's glints stay on their ground over an origin shift")]
    private async Task GlintCellsStayPut()
    {
        // The same ground from each origin; past 1024 m the cells were once numbered anew.
        var origins = new Vector2I[] { new(0, 0), new(256, 0), new(1024, 0), new(-1024, 2048), new(-3328, -512) };
        var levels = new[] { -3f, 0f, 1f, 5f };
        var cases = levels.SelectMany(l => origins.Select(o => (Level: l, Origin: o))).ToList();
        const float spacing = 0.75f;
        Vector2I previous = WorldOrigin.Offset;
        float[] first = System.Array.Empty<float>();
        try
        {
            await GpuFloatGrid("res://tests/glint_cell_parity.gdshader",
                cases.Select(k => (Action<ShaderMaterial>)(m =>
                {
                    RenderingServer.GlobalShaderParameterSet(WorldOrigin.ShaderGlobal, new Vector2(k.Origin.X, k.Origin.Y));
                    m.SetShaderParameter("sample_origin", new Vector2(990.28125f, -37.21875f) - (Vector2)k.Origin); // exact, and off the cells' edges
                    m.SetShaderParameter("sample_spacing", spacing);
                    m.SetShaderParameter("level", k.Level);
                })),
                (index, values) =>
                {
                    var k = cases[index];
                    if (k.Origin == Vector2I.Zero)
                    {
                        first = values.ToArray();
                        Check(first.Distinct().Count() > 1, $"level {k.Level}: every sample in one cell");
                        return;
                    }
                    int moved = first.Zip(values).Count(p => p.First != p.Second);
                    Check(moved == 0, $"level {k.Level}, origin {k.Origin}: {moved} of {first.Length} samples in another cell");
                });
        }
        finally
        {
            RenderingServer.GlobalShaderParameterSet(WorldOrigin.ShaderGlobal, new Vector2(previous.X, previous.Y));
        }
    }

    [Test("CPU slope matches finite differences of the CPU height")]
    private static void CpuSlopeMatchesHeight()
    {
        const float e = 0.1f;
        var rng = new RandomNumberGenerator { Seed = 7 };
        for (int i = 0; i < 500; i++)
        {
            float x = rng.RandfRange(-5000f, 5000f), z = rng.RandfRange(-5000f, 5000f);
            Vector2 slope = WorldNoise.Slope(x, z);
            var expected = new Vector2(
                (WorldNoise.Height(x + e, z) - WorldNoise.Height(x - e, z)) / (2f * e),
                (WorldNoise.Height(x, z + e) - WorldNoise.Height(x, z - e)) / (2f * e));
            Check((slope - expected).Length() <= 2e-3f + 0.01f * expected.Length(), $"slope at ({x}, {z}) is {slope}, finite differences give {expected}");
        }
    }

    /// <summary>Samples of <c>world_sample</c> (tests/world_data_parity.gdshader) on the grid
    /// from <paramref name="origin"/> (scene xz), compared with <paramref name="expected"/>
    /// at the same scene position per component (all of world_sample's by default;
    /// 5 is <c>world_node_height</c>).</summary>
    private async Task WorldSampleGrid(Vector2 origin, float spacing, string label, Func<int, Vector2, float> expected, Func<int, float> tolerance,
        int[]? components = null)
    {
        string[] names = { "height", "dh/dx", "dh/dz", "dryness noise", "clump", "node height" };
        components ??= Enumerable.Range(0, 5).ToArray();
        await GpuFloatGrid("res://tests/world_data_parity.gdshader",
            components.Select(c => (Action<ShaderMaterial>)(m =>
            {
                m.SetShaderParameter("sample_origin", origin);
                m.SetShaderParameter("sample_spacing", spacing);
                m.SetShaderParameter("component", c);
            })),
            (index, values) =>
            {
                int component = components[index];
                float worst = 0f;
                Vector2 at = default;
                for (int y = 0; y < Grid; y++)
                {
                    for (int x = 0; x < Grid; x++)
                    {
                        var p = new Vector2(origin.X + x * spacing, origin.Y + y * spacing);
                        float gpu = values[y * Grid + x];
                        float error = float.IsFinite(gpu) ? Mathf.Abs(gpu - expected(component, p)) : float.PositiveInfinity;
                        if (error > worst)
                            (worst, at) = (error, p);
                    }
                }
                Check(worst <= tolerance(component), $"{label}: {names[component]} off by {worst:G3} at scene {at} (tolerance {tolerance(component)})");
            });
    }

    private static float Analytic(int component, Vector2 world) => component switch
    {
        0 => WorldNoise.Height(world.X, world.Y),
        1 => WorldNoise.Slope(world.X, world.Y).X,
        2 => WorldNoise.Slope(world.X, world.Y).Y,
        3 => WorldNoise.DrynessNoise(world.X, world.Y),
        _ => WorldNoise.Clump(world.X, world.Y),
    };

    [Test("GPU slope, dryness and clump match WorldNoise")]
    private async Task WorldNoiseParity()
    {
        // Nothing baked (world_data_nodes is 0 in project.godot): the analytic fallback.
        foreach (var (origin, spacing) in new[] { (new Vector2(-37.1f, -12.9f), 0.731f), (new Vector2(9000.5f, -15000.25f), 7.9f) })
            await WorldSampleGrid(origin, spacing, $"analytic from {origin}", Analytic, c => c == 0 ? HeightTolerance : 1e-3f);
    }

    [Test("Terrain mesh splits its cells as WorldData assumes")]
    private static void TerrainMeshDiagonal()
    {
        // A small grid like Terrain's (centred, even cell count): every triangle
        // must lie on one side of the cell's (0, 1)-(1, 0) diagonal.
        const float step = 3f;
        PlaneMesh mesh = Terrain.CreateMesh(4 * step, 4);
        var arrays = mesh.GetMeshArrays();
        Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        Check(indices.Length == 4 * 4 * 6, $"expected two triangles per cell, got {indices.Length / 3} triangles");
        for (int t = 0; t < indices.Length; t += 3)
        {
            Vector3 a = vertices[indices[t]], b = vertices[indices[t + 1]], c = vertices[indices[t + 2]];
            Vector3 centroid = (a + b + c) / 3f;
            Vector2 cell = new(Mathf.Floor(centroid.X / step), Mathf.Floor(centroid.Z / step));
            foreach (Vector3 v in new[] { a, b, c })
            {
                Vector2 local = new Vector2(v.X, v.Z) / step - cell;
                Check(Mathf.IsEqualApprox(local.X, Mathf.Round(local.X)) && Mathf.IsEqualApprox(local.Y, Mathf.Round(local.Y)),
                    $"vertex {v} is not on the {step} m grid");
            }
            float side = (centroid.X / step - cell.X) + (centroid.Z / step - cell.Y) - 1f;
            foreach (Vector3 v in new[] { a, b, c })
            {
                float vertexSide = (v.X / step - cell.X) + (v.Z / step - cell.Y) - 1f;
                Check(vertexSide * side >= -1e-4f, $"triangle {a} {b} {c} crosses the (0, 1)-(1, 0) diagonal of its cell");
            }
        }
    }

    [Test("Far ring faces up like the terrain grid and splits cells the same way")]
    private static void TerrainRingWinding()
    {
        // Godot culls back faces: the ring must wind as the PlaneMesh grid does
        // (wound the other way it is culled and the ground beyond the grid vanishes).
        static float Facing(Vector3[] v, int[] idx, int t) =>
            (v[idx[t + 1]] - v[idx[t]]).Cross(v[idx[t + 2]] - v[idx[t]]).Y;
        var grid = Terrain.CreateMesh(12f, 4).GetMeshArrays();
        Vector3[] gv = grid[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        int[] gi = grid[(int)Mesh.ArrayType.Index].AsInt32Array();
        float gridSign = Mathf.Sign(Facing(gv, gi, 0));
        Check(gridSign != 0f, "grid triangle is degenerate");

        const float step = 3f;
        var ring = Terrain.CreateRingMesh(8 * step, 4 * step, step).SurfaceGetArrays(0);
        Vector3[] rv = ring[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        int[] ri = ring[(int)Mesh.ArrayType.Index].AsInt32Array();
        Check(ri.Length == (64 - 16) * 6, $"expected two triangles per ring cell, got {ri.Length / 3}");
        for (int t = 0; t < ri.Length; t += 3)
        {
            Check(Mathf.Sign(Facing(rv, ri, t)) == gridSign, $"ring triangle {t / 3} winds against the grid");
            Vector3 centroid = (rv[ri[t]] + rv[ri[t + 1]] + rv[ri[t + 2]]) / 3f;
            Vector2 cell = new(Mathf.Floor(centroid.X / step), Mathf.Floor(centroid.Z / step));
            float side = (centroid.X / step - cell.X) + (centroid.Z / step - cell.Y) - 1f;
            for (int k = 0; k < 3; k++)
            {
                Vector3 v = rv[ri[t + k]];
                float vertexSide = (v.X / step - cell.X) + (v.Z / step - cell.Y) - 1f;
                Check(vertexSide * side >= -1e-4f, $"ring triangle {t / 3} crosses the (0, 1)-(1, 0) diagonal of its cell");
            }
        }
    }

    [Test("GPU world_sample reads the baked world data")]
    private async Task WorldDataParity()
    {
        // A bake far from the start, seen through a shifted floating origin; the
        // sampled square reaches past the bake on two sides (the fallback).
        var data = new WorldData();
        WorldData.Bake bake = WorldData.Compute(WorldData.OriginFor(new Vector2(1000f, -2000f), 3, 41), 3, 41);
        var offset = new Vector2I(900, -2100);
        try
        {
            WorldOrigin.Shift(offset);
            data.Use(bake);
            Vector2 sceneOrigin = bake.Origin - offset + new Vector2(-20.3f, -15.1f);
            float Expected(int component, Vector2 scene)
            {
                Vector2 world = scene + offset;
                Vector2 rel = world - bake.Origin;
                bool inside = rel.X >= 0f && rel.Y >= 0f && rel.X < (bake.Nodes - 1) * bake.Step && rel.Y < (bake.Nodes - 1) * bake.Step;
                if (!inside)
                    return Analytic(component, world);
                return component == 0 ? WorldData.TerrainHeight(world.X, world.Y, bake.Step) : Analytic(component, world);
            }
            // Inside, the field is bilinear over 1 m texels of half floats: close, not exact.
            await WorldSampleGrid(sceneOrigin, 1.53f, "baked", Expected, c => c == 0 ? HeightTolerance : c < 3 ? 0.01f : 0.02f);
            // The terrain's vertices: grid nodes, exactly the baked heights inside
            // (a wrong node would be off by far more), the analytic ones outside.
            await WorldSampleGrid(bake.Origin - offset - new Vector2(4, 5) * bake.Step, bake.Step, "terrain nodes",
                (_, scene) => WorldNoise.Height(scene.X + offset.X, scene.Y + offset.Y), _ => HeightTolerance, new[] { 5 });
        }
        finally
        {
            WorldOrigin.Reset();
            ShaderGlobals.ResetAll();
            data.Free();
        }
    }

    [Test("World data rebakes into reused arrays like a fresh bake")]
    private static void WorldDataReusesArrays()
    {
        WorldData.Bake old = WorldData.Compute(WorldData.OriginFor(new Vector2(-300f, 700f), 3, 41), 3, 41);
        Vector2I origin = WorldData.OriginFor(new Vector2(1000f, -2000f), 3, 41);
        WorldData.Bake fresh = WorldData.Compute(origin, 3, 41);
        WorldData.Bake reused = WorldData.Compute(origin, 3, 41, old);
        Check(ReferenceEquals(reused.Heights, old.Heights) && ReferenceEquals(reused.Field, old.Field), "a fitting bake's arrays must be reused");
        Check(reused.Heights.AsSpan().SequenceEqual(fresh.Heights) && reused.Field.AsSpan().SequenceEqual(fresh.Field),
            "a bake into reused arrays must match a fresh one");
        WorldData.Bake other = WorldData.Compute(origin, 3, 21, old);
        Check(!ReferenceEquals(other.Heights, old.Heights) && other.Heights.Length == 21 * 21 * 4, "arrays of another size must not be reused");
    }

    [Test("World data reaches past the farthest grass")]
    private static void WorldDataReachesFarthestGrass()
    {
        // Past the baked square plants fall back to the analytic functions:
        // correct, but their roots leave the terrain mesh by a few centimetres.
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        try
        {
            var data = main.GetNode<WorldData>("WorldData");
            var terrain = main.GetNode<Terrain>("Terrain");
            float farthest = new[] { "Grass", "Flowers" }.Max(n => main.GetNode<GrassField>(n).MaxDistance);
            Check(data.Reach(terrain.GridStep) >= farthest,
                $"the world data reaches {data.Reach(terrain.GridStep)} m, the grass up to {farthest} m");
        }
        finally
        {
            main.Free();
        }
    }
}
