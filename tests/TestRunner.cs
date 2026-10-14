using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

/// <summary>
/// Minimal in-engine test runner. Needs a rendering device (the height parity
/// test runs a shader), so run it with a display:
///
///     godot --path . res://tests/run_tests.tscn
///
/// Exits with code 0 when every test passes, 1 otherwise.
/// </summary>
public partial class TestRunner : Node
{
    private readonly List<string> _failures = new();
    private int _passed;

    public override async void _Ready()
    {
        PlayerSettings.Enabled = false; // tests load the main scene: never read or write the player's settings
        Run("LOD plan halves down to a last level at the minimum fraction", LodPlanHalvesToMinimum);
        Run("LOD plan steps by the given ratio", LodPlanStepsByRatio);
        Run("LOD plan is empty without blades", LodPlanEmptyWithoutBlades);
        Run("LOD start distance inverts the density curve", LodStartDistanceInvertsDensity);
        Run("Far LOD levels get the coarse blade mesh", FarLevelsGetCoarseBlades);
        Run("Grass settings reject degenerate values", GrassSettingsRejectDegenerateValues);
        Run("Grass height noise bound matches the chunk bounds", HeightNoiseBoundMatches);
        Run("Grass fade start matches GrassField.FadeStartFraction", FadeStartMatches);
        Run("Terrain copies every canopy uniform", CanopyParametersMatch);
        Run("Terrain copies canopy changes from the grass", TerrainCopiesCanopyChanges);
        Run("Player settings round-trip through a config file", PlayerSettingsRoundTrip);
        Run("Player settings leave missing or broken values unset", PlayerSettingsTolerateGaps);
        Run("Input autoload binds every action", InputActionsBound);
        await RunAsync("Zero grass density streams no chunks", ZeroDensityStreamsNothing);
        await RunAsync("Player stands on any IGround", PlayerStandsOnInjectedGround);
        await RunAsync("Main scene starts from project globals, not a previous run's", MainSceneResetsGlobals);
        await RunAsync("GPU world_height matches WorldNoise.Height", HeightParity);
        await RunAsync("GPU world_height_d slope matches finite differences", GradientParity);
        await RunAsync("GPU world_tile_uv stays exact far from the start", TileUvExactFarAway);
        Run("Near density boost doubles only the near field", NearDensityBoost);
        await RunAsync("GPU density_fraction matches GrassField.DensityFraction", DensityParity);
        Run("Grass star cards cross at the centre, 60 degrees apart", GrassStarCardGeometry);
        Run("Grass card stretch keeps width", GrassCardStretch);
        Run("Grass card UVs map roots to the strip bottom", GrassCardUvs);
        Run("Flower strip atlas metadata loads", GrassStripsLoad);
        Run("Tuning slider range follows the shader hint", TuningSliderRange);
        Run("Tuning layout places every grass and terrain uniform once", TuningLayoutComplete);
        Run("Wind field samples like a repeating bilinear texture", WindFieldSampling);
        Run("Wind offset wraps without changing the field", WindOffsetWrap);
        await RunAsync("GPU wind_amount matches WindField.Amount", WindParity);
        Run("Rustle weights follow a real field of grass", RustleWeightsArePhysical);
        Run("Wind sound levels rise by the exponent around the reference wind", WindLevelExponents);
        Run("Wind synth is silent without wind", WindSynthSilent);
        Run("Wind synth layers grow louder with their gain", WindSynthLoudness);
        Run("Wind synth whoosh rises in pitch", WindSynthPitch);
        Run("Wind synth pans the rustle", WindSynthPan);
        Run("Wind synth output stays bounded", WindSynthBounded);
        Run("Wind synth pitch scale shifts the whole sound down", WindSynthPitchScale);
        Run("Wind synth high cut softens the top, not the level", WindSynthHighCut);
        Run("Cloud elevation includes Earth curvature", CloudElevationIncludesCurvature);
        Run("Horizon dip matches the tangent ray", HorizonDipMatchesTangent);
        Run("Far cloud bands sink below the horizon", FarCloudsSinkBelowHorizon);
        Run("Cloud card base rests on the base altitude", CloudCardBaseRestsOnAltitude);
        Run("Cloud offsets wrap around the viewer", CloudOffsetsWrap);
        Run("Cloud scatter is deterministic and varied", CloudScatterDeterministicAndVaried);
        Run("Cloud band fade dissolves at both ends", CloudBandFade);
        Run("Cloud metadata matches the shader contract", CloudMetadataMatchesShader);
        Run("Main scene materials have every texture assigned", MainSceneTexturesAssigned);
        Run("Footstep synth is deterministic, varied and bounded", FootstepSynthShape);
        Run("Footstep synth has a low thud and a high swish", FootstepSynthSpectrum);
        Run("Gait lands a footfall per whole phase at a natural cadence", GaitCadence);
        Run("Floating origin shifts by whole quanta past the rebase distance", FloatingOriginShiftFor);
        Run("World origin converts scene and world positions", WorldOriginConversions);
        await RunAsync("Origin shift keeps the player's world position", OriginShiftKeepsPlayer);
        await RunAsync("Origin shift keeps grass chunks in place", OriginShiftKeepsGrassChunks);
        await RunAsync("Origin shift keeps the terrain grid and height", OriginShiftKeepsTerrain);

        GD.Print($"\n{_passed} passed, {_failures.Count} failed");
        foreach (string failure in _failures)
            GD.PrintErr("  FAIL " + failure);
        GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }

    private void Run(string name, Action test) => RunAsync(name, () => { test(); return Task.CompletedTask; }).Wait();

    private async Task RunAsync(string name, Func<Task> test)
    {
        try
        {
            await test();
            _passed++;
            GD.Print("  ok   " + name);
        }
        catch (Exception e)
        {
            _failures.Add($"{name}: {e.Message}");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private async Task NextFrame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    // --- Grass ---------------------------------------------------------------

    private static void LodPlanHalvesToMinimum()
    {
        var plan = GrassField.PlanLods(100, 0.1f, 0.5f);
        int[] expected = { 100, 50, 25, 13, 10 };
        Check(plan.Count == expected.Length, $"expected {expected.Length} levels, got {plan.Count}");
        for (int i = 0; i < expected.Length; i++)
            Check(plan[i].Count == expected[i], $"level {i}: expected {expected[i]} blades, got {plan[i].Count}");
        // Far chunks (most of the field) need exactly the minimum: a coarsest level
        // above it submits more than they show, one below could never be selected.
        Check(plan[^1].Fraction == 0.1f, "coarsest level must be exactly the minimum fraction");
        Check(GrassField.PlanLods(100, 0.125f, 0.5f).Count == 4, "a step landing on the minimum adds no extra level");
        Check(GrassField.PlanLods(100, 1f, 0.5f).Count == 1, "minimum fraction 1 needs only the full level");
    }

    private static void LodPlanStepsByRatio()
    {
        var plan = GrassField.PlanLods(1000, 0.2f, 0.7f);
        int[] expected = { 1000, 700, 490, 343, 241, 200 }; // 0.7^4 = 0.2401, then the 0.2 minimum
        Check(plan.Count == expected.Length, $"expected {expected.Length} levels, got {plan.Count}");
        for (int i = 0; i < Math.Min(plan.Count, expected.Length); i++)
            Check(plan[i].Count == expected[i], $"level {i}: expected {expected[i]} blades, got {plan[i].Count}");
        // A chunk submits at most 1/step times what its far edge needs.
        for (int i = 1; i < plan.Count - 1; i++)
            Check(Math.Abs(plan[i].Fraction / plan[i - 1].Fraction - 0.7f) < 1e-5f, $"level {i} must be 0.7x the previous");
    }

    private static void LodPlanEmptyWithoutBlades()
    {
        Check(GrassField.PlanLods(0, 0.03f, 0.7f).Count == 0, "zero blades must produce no LODs");
    }

    private static void LodStartDistanceInvertsDensity()
    {
        // Base density (full / d)^2: a quarter of the blades at twice the full distance.
        float d = GrassField.LodStartDistance(0.25f, 16f, 0.03f, 1f, 5f, 180f);
        Check(Mathf.Abs(d - 32f) < 0.01f, $"25 % should start at 32 m, got {d}");
        Check(GrassField.LodStartDistance(1f, 16f, 0.03f, 1f, 5f, 180f) == 0f, "the full level starts at the viewer");
        Check(GrassField.LodStartDistance(0.01f, 16f, 0.03f, 1f, 5f, 180f) < 0f, "a level below the density floor is never used");
    }

    private static void FarLevelsGetCoarseBlades()
    {
        int[] segments = GrassField.PlanSegments(new[] { 0f, 20f, 25f, 40f }, 5, 2, 25f);
        Check(segments.SequenceEqual(new[] { 5, 5, 2, 2 }), $"expected 5, 5, 2, 2, got {string.Join(", ", segments)}");
        Check(GrassField.PlanSegments(new[] { 0f, 30f }, 5, 7, 25f).All(n => n == 5), "far blades are never finer than near ones");
        Check(GrassField.PlanSegments(new[] { 0f, -1f }, 5, 2, 25f)[1] == 2, "an unused level may use the coarse mesh");
    }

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
            ("FarBladeSegments = 0", f => f.FarBladeSegments = 0),
        };
        foreach (var (name, apply) in cases)
        {
            var field = new GrassField();
            apply(field);
            Check(field.ValidateSettings().Count > 0, $"{name} should be rejected");
            field.Free();
        }
    }

    private static void HeightNoiseBoundMatches()
    {
        string source = FileAccess.GetFileAsString("res://shaders/grass_common.gdshaderinc");
        var match = System.Text.RegularExpressions.Regex.Match(source, @"const float HEIGHT_NOISE_MAX = ([0-9.]+);");
        Check(match.Success, "HEIGHT_NOISE_MAX not found in grass_common.gdshaderinc");
        float shader = float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Check(shader == GrassField.MaxHeightNoiseFactor,
            $"HEIGHT_NOISE_MAX is {shader} but GrassField.MaxHeightNoiseFactor is {GrassField.MaxHeightNoiseFactor}: chunk bounds would clip tall grass");
    }

    private static void FadeStartMatches()
    {
        string source = FileAccess.GetFileAsString("res://shaders/grass_common.gdshaderinc");
        var match = System.Text.RegularExpressions.Regex.Match(source, @"const float FADE_START = ([0-9.]+);");
        Check(match.Success, "FADE_START not found in grass_common.gdshaderinc");
        float shader = float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Check(shader == GrassField.FadeStartFraction,
            $"FADE_START is {shader} but GrassField.FadeStartFraction is {GrassField.FadeStartFraction}: the distance markers would lie");
    }

    private static void TuningLayoutComplete()
    {
        foreach (var (target, path) in new[] { (TuningTarget.Grass, "res://shaders/grass.gdshader"), (TuningTarget.Terrain, "res://shaders/terrain.gdshader") })
        {
            var uniforms = TuningPanel.TunableUniforms(GD.Load<Shader>(path)).Select(u => u.Name).ToHashSet();
            Check(uniforms.Count > 0, $"{path}: no uniforms found");
            var placed = TuningLayout.PlacedUniforms(target).ToList();
            var skip = TuningLayout.Untunable(target);
            string[] twice = placed.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            string[] missing = uniforms.Where(n => !placed.Contains(n) && !skip.Contains(n)).ToArray();
            string[] unknown = placed.Where(n => !uniforms.Contains(n)).ToArray();
            string[] untunable = placed.Where(skip.Contains).ToArray();
            Check(twice.Length == 0, $"{target}: placed twice: {string.Join(", ", twice)}");
            Check(missing.Length == 0, $"{target}: not in TuningLayout (shown on the Other tab): {string.Join(", ", missing)}");
            Check(unknown.Length == 0, $"{target}: TuningLayout names uniforms {path} lacks: {string.Join(", ", unknown)}");
            Check(untunable.Length == 0, $"{target}: TuningLayout places driven or copied uniforms: {string.Join(", ", untunable)}");
        }
        foreach (string name in TuningLayout.Entries.OfType<GlobalFloatEntry>().Select(e => e.Name)
            .Concat(TuningLayout.Entries.OfType<GlobalColorEntry>().Select(e => e.Name)))
            Check(ProjectSettings.HasSetting($"shader_globals/{name}"), $"TuningLayout names global '{name}', which project.godot lacks");
        Check(TuningLayout.Tabs.Select(t => t.Title).Distinct().Count() == TuningLayout.Tabs.Length, "tab titles must be unique");
    }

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

    private async Task MainSceneResetsGlobals()
    {
        // A previous run (or test) left a tuned sky and limiter behind.
        const string zenith = "sky_zenith_color";
        ShaderGlobals.Set(zenith, new Vector3(1f, 0f, 1f));
        RoughnessLimiter.Enabled = !RoughnessLimiter.ProjectEnabled;

        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            await NextFrame();
            var settings = main.GetNode<SceneSettings>("SceneSettings");
            Vector3 project = ShaderGlobals.ProjectValue(zenith).AsVector3();
            Check(settings.Lightings[0].SkyZenith.IsEqualApprox(project),
                $"golden hour captured the leftover sky {settings.Lightings[0].SkyZenith} instead of the project's {project}");
            Check(RoughnessLimiter.Enabled == RoughnessLimiter.ProjectEnabled, "the roughness limiter kept a previous run's setting");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        Check(ShaderGlobals.Get(zenith).AsVector3().IsEqualApprox(ShaderGlobals.ProjectValue(zenith).AsVector3()),
            "leaving the main scene must not leave its globals behind");
    }

    private static void InputActionsBound()
    {
        var actions = typeof(InputActions).GetFields()
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();
        Check(actions.Count > 10, $"expected the action constants, found {actions.Count}");
        foreach (string action in actions)
            Check(InputMap.HasAction(action) && InputMap.ActionGetEvents(action).Count > 0, $"{action} has no binding");
    }

    private static void PlayerSettingsRoundTrip()
    {
        var saved = new PlayerSettings(Detail: "Ultra", Lighting: "Morning", Wind: 1.75f, MotionBlur: false, Fullscreen: true,
            Sound: false, Volume: 0.4f, Sensitivity: 1.5f, HeadBob: false);
        var config = new ConfigFile();
        saved.WriteTo(config);
        var parsed = new ConfigFile();
        Check(parsed.Parse(config.EncodeToText()) == Error.Ok, "the written settings must parse");
        PlayerSettings loaded = PlayerSettings.ReadFrom(parsed);
        Check(loaded == saved, $"round trip changed the settings: {loaded}");
    }

    private static void PlayerSettingsTolerateGaps()
    {
        var config = new ConfigFile();
        Check(config.Parse("[world]\nwind=1.2\nmotion_blur=\"yes\"\n") == Error.Ok, "test config must parse");
        PlayerSettings loaded = PlayerSettings.ReadFrom(config);
        Check(loaded.Wind == 1.2f, $"wind must load, got {loaded.Wind}");
        Check(loaded.MotionBlur == null, "a value of the wrong type must stay unset");
        Check(loaded.Detail == null && loaded.Volume == null && loaded.Sensitivity == null, "missing values must stay unset");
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

    // --- Player --------------------------------------------------------------

    private sealed partial class FlatGround : Node, IGround
    {
        public float Elevation;

        public bool TryGetHeight(Vector3 position, out float height)
        {
            height = Elevation;
            return true;
        }
    }

    private async Task PlayerStandsOnInjectedGround()
    {
        var ground = new FlatGround { Elevation = 123.5f };
        var player = new PlayerController { Ground = ground };
        AddChild(ground);
        AddChild(player);
        await NextFrame();
        await NextFrame();

        try
        {
            Check(Mathf.IsEqualApprox(player.GlobalPosition.Y, 123.5f),
                $"expected player at y = 123.5, got {player.GlobalPosition.Y}");
        }
        finally
        {
            player.QueueFree();
            ground.QueueFree();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    // --- Terrain -------------------------------------------------------------

    private const int Grid = 96;
    private const float HeightTolerance = 1e-3f; // metres

    /// <summary>
    /// Renders a test shader that writes one float's raw bits per pixel into a
    /// Grid x Grid viewport, once per configuration (which sets uniforms), and
    /// passes the values (row-major) to <paramref name="check"/>.
    /// </summary>
    private async Task GpuFloatGrid(string shaderPath, IEnumerable<Action<ShaderMaterial>> configurations, Action<int, float[]> check)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>(shaderPath) };
        material.SetShaderParameter("grid_size", (float)Grid);

        var viewport = new SubViewport
        {
            Size = new Vector2I(Grid, Grid),
            TransparentBg = true,
            Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        viewport.AddChild(new ColorRect { Size = new Vector2(Grid, Grid), Material = material });
        AddChild(viewport);

        try
        {
            int index = 0;
            foreach (Action<ShaderMaterial> configure in configurations)
            {
                configure(material);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

                byte[] pixels = viewport.GetTexture().GetImage().GetData();
                var values = new float[Grid * Grid];
                for (int i = 0; i < values.Length; i++)
                    values[i] = BitConverter.ToSingle(pixels, i * 4);
                check(index++, values);
            }
        }
        finally
        {
            viewport.QueueFree();
        }
    }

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

    private async Task DensityParity()
    {
        // (full distance, min fraction, near multiplier, near distance): plain
        // falloff, the near boost, and a zero near distance.
        var settings = new (float Full, float Min, float Mult, float Near)[]
        {
            (16f, 0.03f, 1f, 5f),
            (16f, 0.03f, 2f, 5f),
            (10f, 0.1f, 3f, 0f),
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
                m.SetShaderParameter("lod_near_distance", c.Near);
            })),
            (index, values) =>
            {
                var c = settings[index];
                for (int i = 0; i < values.Length; i++)
                {
                    float d = i * spacing;
                    float cpu = GrassField.DensityFraction(d, c.Full, c.Min, c.Mult, c.Near);
                    Check(float.IsFinite(values[i]) && Mathf.Abs(values[i] - cpu) <= 1e-4f,
                        $"settings {index}, d = {d} m: gpu {values[i]}, cpu {cpu}; " +
                        "density_fraction (grass_common.gdshaderinc) and GrassField.DensityFraction have drifted apart");
                }
            });
    }

    private static void NearDensityBoost()
    {
        static float F(float d) => GrassField.DensityFraction(d, 16f, 0.03f, 2f, 5f);
        Check(Mathf.IsEqualApprox(F(0f), 1f) && Mathf.IsEqualApprox(F(5f), 1f), "all instances shown within the near distance");
        Check(Mathf.IsEqualApprox(F(7.6f), 0.5f) && Mathf.IsEqualApprox(F(16f), 0.5f), "base density (half the instances) past 1.5x the near distance");
        Check(Mathf.IsEqualApprox(F(64f), 0.5f / 16f), "far falloff matches the base curve");
        Check(Mathf.IsEqualApprox(GrassField.DensityFraction(64f, 16f, 0.03f, 1f, 5f), 1f / 16f), "multiplier 1 keeps the plain curve");
        for (float d = 0f; d < 200f; d += 0.25f)
            Check(F(d + 0.25f) <= F(d) + 1e-6f, $"density must not grow with distance (at {d} m)");
    }

    // --- Wind ----------------------------------------------------------------

    /// <summary>Deterministic 16x16 noise in [0, 1], the worst case for bilinear agreement.</summary>
    private static Image TestWindImage()
    {
        var image = Image.CreateEmpty(16, 16, false, Image.Format.L8);
        uint state = 12345u;
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                state = state * 1664525u + 1013904223u;
                float v = (state >> 24) / 255f;
                image.SetPixel(x, y, new Color(v, v, v));
            }
        }
        return image;
    }

    private static void WindFieldSampling()
    {
        Image image = TestWindImage();
        var field = WindField.FromImage(image);
        for (int i = 0; i < 16; i++)
        {
            var centre = new Vector2((i + 0.5f) / 16f, ((i * 7) % 16 + 0.5f) / 16f);
            float texel = image.GetPixel(i, (i * 7) % 16).R;
            Check(Mathf.Abs(field.Sample(centre) - texel) < 1e-5f, $"texel centre {centre}: {field.Sample(centre)} vs {texel}");
            Check(Mathf.Abs(field.Sample(centre + new Vector2(1f, -2f)) - texel) < 1e-5f, $"sampling must repeat ({centre})");
        }
        // Halfway between two texel centres is their average.
        float a = image.GetPixel(3, 5).R, b = image.GetPixel(4, 5).R;
        Check(Mathf.Abs(field.Sample(new Vector2(4f / 16f, 5.5f / 16f)) - (a + b) * 0.5f) < 1e-5f, "bilinear midpoint");
    }

    private static void WindOffsetWrap()
    {
        var field = WindField.FromImage(TestWindImage());
        const float scale = 0.011f;
        float period = WindField.WrapUv / scale;
        Vector2 wrapped = WindField.WrapOffset(new Vector2(period * 3.25f, -period * 0.5f), scale);
        Check(wrapped.X >= 0f && wrapped.X < period && wrapped.Y >= 0f && wrapped.Y < period, $"offset not wrapped: {wrapped}");
        for (int i = 0; i < 50; i++)
        {
            var xz = new Vector2(i * 13.7f - 300f, i * -7.3f + 40f);
            var offset = new Vector2(i * 31f, i * 17f);
            float before = field.Amount(xz, offset, scale, 1f);
            float after = field.Amount(xz, offset + new Vector2(period, -period), scale, 1f);
            Check(Mathf.Abs(before - after) < 2e-3f, $"wrapping by one period changed the field at {xz}: {before} vs {after}");
        }
    }

    private async Task WindParity()
    {
        Image image = TestWindImage();
        var field = WindField.FromImage(image);
        var texture = ImageTexture.CreateFromImage(image);
        // (offset, scale, strength) cases; samples cover several texture tiles.
        var cases = new (Vector2 Offset, float Scale, float Strength)[]
        {
            (Vector2.Zero, 0.011f, 1f),
            (new Vector2(412.3f, 87.9f), 0.011f, 2.2f),
            (new Vector2(5f, -3f), 0.03f, 0.7f),
        };
        const float spacing = 3.7f;
        var origin = new Vector2(-150f, -90f);
        try
        {
            await GpuFloatGrid("res://tests/wind_parity.gdshader",
                cases.Select(c => (Action<ShaderMaterial>)(m =>
                {
                    m.SetShaderParameter("wind_noise", texture);
                    m.SetShaderParameter("sample_origin", origin);
                    m.SetShaderParameter("sample_spacing", spacing);
                    RenderingServer.GlobalShaderParameterSet("wind_offset", c.Offset);
                    RenderingServer.GlobalShaderParameterSet("wind_scale", c.Scale);
                    RenderingServer.GlobalShaderParameterSet("wind_strength", c.Strength);
                })),
                (index, values) =>
                {
                    var c = cases[index];
                    float maxError = 0f;
                    for (int y = 0; y < Grid; y++)
                    {
                        for (int x = 0; x < Grid; x++)
                        {
                            var xz = origin + new Vector2(x, y) * spacing;
                            float gpu = values[y * Grid + x];
                            float cpu = field.Amount(xz, c.Offset, c.Scale, c.Strength);
                            maxError = Mathf.Max(maxError, float.IsFinite(gpu) ? Mathf.Abs(gpu - cpu) : float.PositiveInfinity);
                        }
                    }
                    GD.Print($"       case {index}: max |gpu - cpu| = {maxError:G3}");
                    // GPUs filter with ~8-bit sub-texel weights; on this worst-case noise
                    // that is a few thousandths of the amount's range.
                    Check(maxError <= 0.02f * c.Strength,
                        $"case {index}: wind amount mismatch {maxError}; shaders/wind.gdshaderinc and WindField.cs have drifted apart");
                });
        }
        finally
        {
            RenderingServer.GlobalShaderParameterSet("wind_offset", Vector2.Zero);
            RenderingServer.GlobalShaderParameterSet("wind_scale", 0.011f);
            RenderingServer.GlobalShaderParameterSet("wind_strength", 1f);
        }
    }

    private static void WindLevelExponents()
    {
        foreach (float exponent in new[] { 0f, 0.5f, 1f, 2f, 3f })
        {
            Check(Mathf.IsEqualApprox(WindAudio.Level(0.25f, 0.25f, 0.04f, exponent), 0.04f), $"exponent {exponent}: the reference wind must give the reference level");
            float rise = Mathf.LinearToDb(WindAudio.Level(0.5f, 0.25f, 0.04f, exponent) / 0.04f);
            Check(Mathf.Abs(rise - 6.02f * exponent) < 0.05f, $"exponent {exponent}: doubling the wind rose {rise:0.0} dB, expected {6.02f * exponent:0.0}");
        }
        Check(WindAudio.Level(0f, 0.25f, 0.04f, 1.5f) == 0f, "no wind, no sound");
    }

    private static void RustleWeightsArePhysical()
    {
        float[] radii = { 1f, 2f, 4f, 7f, 12f, 20f, 32f, 50f };
        float[] areas = WindAudio.SampleAreas(radii, 16);
        float covered = areas.Sum() * 16f;
        Check(Mathf.Abs(covered - Mathf.Pi * 62.5f * 62.5f) < 1f, $"samples must tile the disc out to 62.5 m (cover {covered:0} m²)");

        // Without ground absorption, inverse-square spreading over an area source gives
        // about equal rustle per doubling of distance: no ring dominates.
        float Ring(int i, float ear, float db) => WindAudio.RustleWeight(radii[i], areas[i], ear, db) * 16f;
        var shares = Enumerable.Range(2, 5).Select(i => Ring(i, 1.65f, 0f) / Mathf.Log(radii[i + 1] / radii[i - 1])).ToList();
        Check(shares.Max() / shares.Min() < 1.6f, $"rings from 4 to 32 m should weigh about the same per doubling: {string.Join(", ", shares.Select(v => v.ToString("0.00")))}");

        Check(Ring(7, 1.65f, 15f) < Ring(7, 1.65f, 0f) * 0.9f, "ground absorption must quieten the far field");
        Check(Ring(0, 1.65f, 15f) / Ring(0, 1.65f, 0f) > 0.89f, "ground absorption barely touches the grass at your feet (under 0.5 dB)");
        for (int i = 0; i < radii.Length; i++)
        {
            Check(Ring(i, 10f, 15f) < Ring(i, 1.65f, 15f), $"ring {radii[i]} m must get quieter as you rise");
            Check(float.IsFinite(Ring(i, 0f, 15f)), $"ring {radii[i]} m must stay finite with the ears in the grass");
        }
        Check(Ring(0, 30f, 15f) / Ring(radii.Length - 1, 30f, 15f) < Ring(0, 1.65f, 15f) / Ring(radii.Length - 1, 1.65f, 15f),
            "high above, near and far grass blend; standing, the grass at your feet stands out");
    }

    private const int SynthRate = 44100;

    /// <summary>Renders two seconds (the first discarded so filters and ramps settle).</summary>
    private static Vector2[] RenderSynth(WindSound sound, float pitchScale = 1f, float highCut = 0f)
    {
        var synth = new WindSynth(SynthRate, seed: 7) { PitchScale = pitchScale, HighCut = highCut };
        var buffer = new Vector2[SynthRate];
        synth.Render(buffer, sound);
        synth.Render(buffer, sound);
        return buffer;
    }

    private static (float Left, float Right) Rms(Vector2[] frames)
    {
        double l = 0, r = 0;
        foreach (Vector2 f in frames)
        {
            l += f.X * f.X;
            r += f.Y * f.Y;
        }
        return ((float)Math.Sqrt(l / frames.Length), (float)Math.Sqrt(r / frames.Length));
    }

    private static void WindSynthSilent()
    {
        var (l, r) = Rms(RenderSynth(default));
        Check(l < 1e-6f && r < 1e-6f, $"expected silence, got rms {l}, {r}");
    }

    private static void WindSynthLoudness()
    {
        var layers = new (string Name, Func<float, WindSound> Make)[]
        {
            ("rumble", g => new WindSound(Rumble: g)),
            ("whoosh", g => new WindSound(Whoosh: g, Pitch: 0.5f)),
            ("rustle", g => new WindSound(RustleLeft: g, RustleRight: g)),
        };
        foreach (var (name, make) in layers)
        {
            float quiet = Rms(RenderSynth(make(0.1f))).Left;
            float loud = Rms(RenderSynth(make(0.4f))).Left;
            Check(quiet > 1e-4f, $"{name} is inaudible at gain 0.1 (rms {quiet})");
            Check(loud > quiet * 2.5f, $"{name}: rms {loud} at gain 0.4 vs {quiet} at 0.1");
        }
    }

    /// <summary>Zero crossings per second, a cheap proxy for the dominant frequency.</summary>
    private static float CrossingRate(Vector2[] frames)
    {
        int crossings = 0;
        for (int i = 1; i < frames.Length; i++)
        {
            if ((frames[i - 1].X < 0f) != (frames[i].X < 0f))
                crossings++;
        }
        return crossings * (float)SynthRate / frames.Length;
    }

    private static void WindSynthPitch()
    {
        float low = CrossingRate(RenderSynth(new WindSound(Whoosh: 0.3f, Pitch: 0f)));
        float high = CrossingRate(RenderSynth(new WindSound(Whoosh: 0.3f, Pitch: 1f)));
        Check(high > low * 2f, $"whoosh pitch barely moves: {low} -> {high} crossings/s");
    }

    private static void WindSynthPitchScale()
    {
        // The rustle is broadband (its top is shaped by the high cut, not the
        // pitch), so its crossing rate moves less than the tonal whoosh's.
        var cases = new (WindSound Sound, float MaxRatio)[]
        {
            (new WindSound(Whoosh: 0.3f, Pitch: 0.5f), 0.8f),
            (new WindSound(RustleLeft: 0.4f, RustleRight: 0.4f), 0.92f),
        };
        foreach (var (sound, maxRatio) in cases)
        {
            float normal = CrossingRate(RenderSynth(sound));
            float lower = CrossingRate(RenderSynth(sound, pitchScale: 0.6f));
            Check(lower < normal * maxRatio, $"{sound}: pitch scale 0.6 gives {lower} crossings/s vs {normal}");
        }
    }

    private static void WindSynthHighCut()
    {
        var sound = new WindSound(Rumble: 0.3f, Whoosh: 0.3f, Pitch: 0.5f, RustleLeft: 0.4f, RustleRight: 0.4f);
        Vector2[] open = RenderSynth(sound), soft = RenderSynth(sound, highCut: 2500f);
        Check(CrossingRate(soft) < CrossingRate(open) * 0.7f, $"high cut barely changes the top: {CrossingRate(open)} -> {CrossingRate(soft)} crossings/s");
        float level = Rms(soft).Left / Rms(open).Left;
        Check(level > 0.6f, $"high cut must not make it much quieter (level x{level:0.00})");
    }

    private static void WindSynthPan()
    {
        var (l, r) = Rms(RenderSynth(new WindSound(RustleLeft: 0.5f, RustleRight: 0.05f)));
        Check(l > r * 4f, $"rustle not panned left: rms {l} vs {r}");
    }

    private static void WindSynthBounded()
    {
        foreach (Vector2 f in RenderSynth(new WindSound(5f, 5f, 1f, 5f, 5f)))
            Check(Mathf.Abs(f.X) <= 1f && Mathf.Abs(f.Y) <= 1f && float.IsFinite(f.X), $"sample out of range: {f}");
    }

    // --- Tuning panel --------------------------------------------------------

    private static void TuningSliderRange()
    {
        var hinted = TuningPanel.SliderRange(PropertyHint.Range, "0.1, 3.0", 0.4f);
        Check(hinted.Min == 0.1f && hinted.Max == 3f && hinted.Step > 0f && hinted.Step <= 0.01f, $"hint_range ignored: {hinted}");
        var stepped = TuningPanel.SliderRange(PropertyHint.Range, "0,1,0.05", 0.5f);
        Check(stepped.Step == 0.05f, $"explicit step ignored: {stepped}");
        var free = TuningPanel.SliderRange(PropertyHint.None, "", 7f);
        Check(free.Min == 0f && free.Max >= 14f, $"unhinted range must cover twice the value: {free}");
        var small = TuningPanel.SliderRange(PropertyHint.None, "", 0f);
        Check(small.Max >= 1f, $"unhinted zero must still get a usable range: {small}");
        var negative = TuningPanel.SliderRange(PropertyHint.None, "", -2f);
        Check(negative.Min <= -4f && negative.Max >= 0f, $"negative values need a negative range: {negative}");
    }

    // --- Clouds --------------------------------------------------------------

    private static void CloudElevationIncludesCurvature()
    {
        // 1.5 km cloud base 100 km away: atan(1.5/100) = 0.86 deg, minus a ~785 m curvature drop.
        float degrees = Mathf.RadToDeg(CloudLayout.Elevation(100_000f, 1_500f, 0f));
        Check(Mathf.Abs(degrees - 0.41f) < 0.01f, $"expected ~0.41 deg, got {degrees}");
        Check(CloudLayout.Elevation(500_000f, 1_500f, 0f) < 0f, "very distant clouds must sink below the horizon");
    }

    private static void HorizonDipMatchesTangent()
    {
        foreach (float eye in new[] { 1.7f, 20f, 300f })
        {
            // The ray grazing the Earth touches it sqrt(2Rh) away; that point (altitude 0) is the horizon.
            float tangent = Mathf.Sqrt(2f * CloudLayout.EarthRadius * eye);
            float grazing = CloudLayout.Elevation(tangent, 0f, eye);
            float dip = CloudLayout.HorizonDip(eye);
            Check(dip > 0f && Mathf.Abs(grazing + dip) < 1e-3f * dip + 1e-6f,
                $"eye {eye} m: dip {dip} rad, tangent ray at {grazing} rad");
        }
        Check(CloudLayout.HorizonDip(-5f) == 0f, "an eye below sea level has no dip");
    }

    private static void FarCloudsSinkBelowHorizon()
    {
        CloudBand farthest = CloudField.DefaultBands[0];
        foreach (CloudBand band in CloudField.DefaultBands)
            if (band.MaxDistance > farthest.MaxDistance)
                farthest = band;
        float eye = 2f;
        float baseElevation = CloudLayout.Elevation(farthest.MaxDistance, farthest.MaxAltitude, eye);
        Check(baseElevation < -CloudLayout.HorizonDip(eye),
            $"bases at {farthest.MaxDistance / 1000f} km should be hidden below the horizon, got {Mathf.RadToDeg(baseElevation)} deg");
    }

    private static void CloudCardBaseRestsOnAltitude()
    {
        var sprite = new CloudSprite(0, CloudKind.Horizon, new Vector4(0f, 0.2f, 1f, 1f), 0.8f, 2f);
        var cloud = new CloudInstance(0, Vector2.Zero, 1_500f, 4_000f, false, 0f, 1e6f, 1e6f);
        foreach (Vector2 relative in new[] { new Vector2(30_000f, 0f), new Vector2(-4_000f, 9_000f), new Vector2(0f, -80_000f) })
        {
            CloudCard card = CloudLayout.Project(cloud, sprite, relative, 2f);
            // The base line sits a quarter of the content up from the bottom: local y = -0.5.
            Vector3 right = card.Direction.Cross(Vector3.Up).Normalized();
            Vector3 up = right.Cross(card.Direction);
            Vector3 basePoint = (card.Direction + up * (-0.5f * card.HalfSize.Y)).Normalized();
            float got = Mathf.RadToDeg(Mathf.Asin(basePoint.Y));
            float want = Mathf.RadToDeg(CloudLayout.Elevation(relative.Length(), 1_500f, 2f));
            // Cards face the camera rather than standing upright, so near, high clouds
            // shift slightly; allow 1% of the card's angular height (sub-pixel).
            float tolerance = 0.01f * Mathf.RadToDeg(2f * Mathf.Atan(card.HalfSize.Y));
            Check(Mathf.Abs(got - want) < tolerance, $"at {relative}: base at {got} deg, expected {want} deg");
            Check(Mathf.IsEqualApprox(card.HalfSize.X / card.HalfSize.Y, 2f), "card must keep the sprite aspect");
        }
    }

    private static void CloudOffsetsWrap()
    {
        var cloud = new CloudInstance(0, new Vector2(100f, -50f), 1_500f, 1f, false, 0f, 500f, 1_000f);
        foreach (float drift in new[] { 0f, 499f, 501f, 12_345.6f, -98_765.4f })
        {
            Vector2 r = CloudLayout.Relative(cloud, new Vector2(drift, -drift), new Vector2(7f, 3f));
            Check(Mathf.Abs(r.X) <= 500f && Mathf.Abs(r.Y) <= 500f, $"drift {drift}: {r} left the tile");
        }
        Vector2 a = CloudLayout.Relative(cloud, new Vector2(10f, 20f), Vector2.Zero);
        Vector2 b = CloudLayout.Relative(cloud, new Vector2(10f + 1_000f, 20f - 3_000f), Vector2.Zero);
        Check(a.DistanceTo(b) < 1e-2f, "drifting a whole tile must return to the same place");
    }

    private static void CloudScatterDeterministicAndVaried()
    {
        var sprites = new List<CloudSprite>();
        for (int i = 0; i < 6; i++)
            sprites.Add(new CloudSprite(i, i < 4 ? CloudKind.Horizon : CloudKind.Wisp, new Vector4(0f, 0f, 1f, 1f), 1f, 1f));
        var bands = new[] { new CloudBand(CloudKind.Horizon, 4, 1f, 100f, 1f, 2f, 1f, 2f) };

        var first = CloudLayout.Scatter(sprites, bands, 42);
        var second = CloudLayout.Scatter(sprites, bands, 42);
        Check(first.Count == 4, $"expected 4 clouds, got {first.Count}");
        for (int i = 0; i < first.Count; i++)
            Check(first[i] == second[i], "same seed must give the same field");

        var used = new HashSet<int>();
        foreach (CloudInstance c in first)
        {
            Check(sprites[c.Sprite].Kind == CloudKind.Horizon, "band must only use sprites of its kind");
            used.Add(c.Sprite);
        }
        Check(used.Count == 4, "a band must use every sprite before repeating one");
    }

    private static void CloudBandFade()
    {
        var cloud = new CloudInstance(0, Vector2.Zero, 0f, 1f, false, 1_000f, 9_000f, 18_000f);
        Check(CloudLayout.BandFade(cloud, 1_000f, 500f) == 0f, "must vanish at the near edge");
        Check(CloudLayout.BandFade(cloud, 9_000f, 500f) == 0f, "must vanish at the far edge");
        Check(CloudLayout.BandFade(cloud, 5_000f, 500f) == 1f, "must be solid inside the band");
    }

    private static void CloudMetadataMatchesShader()
    {
        string shader = FileAccess.GetFileAsString("res://shaders/sky.gdshader");
        var match = new RegEx();
        match.Compile(@"#define MAX_CLOUDS (\d+)");
        RegExMatch? found = match.Search(shader);
        Check(found != null && found.GetString(1).ToInt() == CloudField.MaxClouds,
            "MAX_CLOUDS in sky.gdshader must equal CloudField.MaxClouds");

        var sprites = CloudField.LoadSprites("res://assets/clouds/clouds.json");
        Check(sprites.Count > 0, "no cloud sprites; run tools/build_clouds.py");
        var texture = GD.Load<TextureLayered>("res://assets/clouds/clouds.png");
        Check(texture != null && texture.GetLayers() >= sprites.Count, "clouds.png must import as a Texture2DArray holding every sprite");
        foreach (CloudSprite s in sprites)
        {
            Check(s.Rect.X < s.Rect.Z && s.Rect.Y < s.Rect.W && s.Rect.X >= 0f && s.Rect.W <= 1f, $"layer {s.Layer}: bad rect {s.Rect}");
            Check(s.BaseV > s.Rect.Y && s.BaseV <= s.Rect.W + 1e-4f, $"layer {s.Layer}: base line outside the content");
        }
        int total = 0;
        foreach (CloudBand band in CloudField.DefaultBands)
            total += band.Count;
        Check(total <= CloudField.MaxClouds, $"bands place {total} clouds, shader holds {CloudField.MaxClouds}");
    }

    // --- Footsteps -------------------------------------------------------------

    private static void FootstepSynthShape()
    {
        float[] a = FootstepSynth.Render(SynthRate, 1);
        Check(a.SequenceEqual(FootstepSynth.Render(SynthRate, 1)), "same seed must give the same step");
        Check(!a.SequenceEqual(FootstepSynth.Render(SynthRate, 2)), "different seeds must give different steps");
        for (int seed = 0; seed < 8; seed++)
        {
            float[] step = FootstepSynth.Render(SynthRate, seed);
            float peak = step.Max(v => Mathf.Abs(v));
            Check(step.All(float.IsFinite) && peak <= 1f && peak > 0.8f, $"seed {seed}: peak {peak}");
            float tail = step[^(SynthRate / 100)..].Max(v => Mathf.Abs(v));
            Check(tail < 0.01f, $"seed {seed}: does not end silent ({tail})");
        }
    }

    private static void FootstepSynthSpectrum()
    {
        // One-pole splits around 200 Hz and 1.5 kHz: the thud lives below, the swish and crackle above.
        float[] step = FootstepSynth.Render(SynthRate, 3);
        float lowCoeff = 1f - Mathf.Exp(-Mathf.Tau * 200f / SynthRate);
        float highCoeff = 1f - Mathf.Exp(-Mathf.Tau * 1500f / SynthRate);
        float low = 0f, smooth = 0f;
        double lowEnergy = 0, highEnergy = 0, total = 0;
        foreach (float v in step)
        {
            low += (v - low) * lowCoeff;
            smooth += (v - smooth) * highCoeff;
            lowEnergy += low * low;
            highEnergy += (v - smooth) * (v - smooth);
            total += v * v;
        }
        Check(lowEnergy > 0.1 * total, $"thud too weak: {lowEnergy / total:P0} of the energy below 200 Hz");
        Check(highEnergy > 0.15 * total, $"swish too weak: {highEnergy / total:P0} of the energy above 1.5 kHz");
    }

    private static void GaitCadence()
    {
        Check(PlayerController.FootfallsBetween(0.9f, 1.1f) == 1, "crossing a whole phase lands a foot");
        Check(PlayerController.FootfallsBetween(0.1f, 0.6f) == 0, "no footfall within a phase");
        Check(PlayerController.FootfallsBetween(1.95f, 2.3f) == 1, "the wrap point lands a foot");
        var player = new PlayerController();
        try
        {
            float walk = player.WalkSpeed / PlayerController.StrideLength(player.WalkSpeed);
            float sprint = player.SprintSpeed / PlayerController.StrideLength(player.SprintSpeed);
            Check(walk is > 1.8f and < 3f, $"walking cadence {walk:0.00} steps/s");
            Check(sprint > walk && sprint < 4f, $"sprinting cadence {sprint:0.00} steps/s");
            Check(PlayerController.StrideLength(player.SprintSpeed) > PlayerController.StrideLength(player.WalkSpeed), "running strides are longer");
        }
        finally
        {
            player.Free();
        }
    }

    // --- Scene -----------------------------------------------------------------

    /// <summary>Samplers that are deliberately left empty (their hint default is wanted).</summary>
    /// <summary>Samplers a material may leave empty: the cloud noise, and the card
    /// material maps (read only with use_material_maps).</summary>
    private static readonly HashSet<string> OptionalSamplers = new() { "cloud_noise", "strips_normal", "strips_material" };

    /// <summary>
    /// The editor drops shader parameters it cannot match, e.g. when it saves the
    /// scene while a shader fails to compile; an unassigned sampler then silently
    /// falls back to plain white or black (opaque cards, no gusts, box clouds).
    /// </summary>
    private static void MainSceneTexturesAssigned()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        try
        {
            var materials = new List<(string Owner, ShaderMaterial Material)>();
            var pending = new Stack<Node>();
            pending.Push(main);
            while (pending.Count > 0)
            {
                Node node = pending.Pop();
                foreach (Node child in node.GetChildren())
                    pending.Push(child);
                ShaderMaterial? material = node switch
                {
                    GrassField field => field.GrassMaterial,
                    Terrain terrain => terrain.TerrainMaterial,
                    WorldEnvironment env => env.Environment?.Sky?.SkyMaterial as ShaderMaterial,
                    GpuParticles3D particles => particles.ProcessMaterial as ShaderMaterial,
                    _ => null,
                };
                if (material != null)
                    materials.Add((node.Name, material));
            }
            Check(materials.Count >= 5, $"expected grass, cards, terrain, sky and mote materials, found {materials.Count}");

            foreach (var (owner, material) in materials)
            {
                foreach (Variant entry in material.Shader.GetShaderUniformList())
                {
                    var info = entry.AsGodotDictionary();
                    string name = info["name"].AsString();
                    if ((Variant.Type)info["type"].AsInt64() != Variant.Type.Object || OptionalSamplers.Contains(name))
                        continue;
                    Check(material.GetShaderParameter(name).Obj is Texture,
                        $"{owner}: sampler '{name}' has no texture in main.tscn");
                }
            }
        }
        finally
        {
            main.Free();
        }
    }

    // --- Floating origin -----------------------------------------------------

    private static void FloatingOriginShiftFor()
    {
        Check(FloatingOrigin.ShiftFor(new Vector2(1000f, -1023f), 1024f, 256) == Vector2I.Zero, "no shift within the rebase distance");
        Check(FloatingOrigin.ShiftFor(new Vector2(1030f, 10f), 1024f, 256) == new Vector2I(1024, 0), "x past the distance");
        Check(FloatingOrigin.ShiftFor(new Vector2(-5000.5f, 3000f), 1024f, 256) == new Vector2I(-5120, 3072), "both axes, negative");
        foreach (Vector2 p in new[] { new Vector2(1500f, 0f), new Vector2(-77777f, 12345f), new Vector2(0.5f, -2049f) })
        {
            Vector2I shift = FloatingOrigin.ShiftFor(p, 1024f, 256);
            Check(shift.X % 256 == 0 && shift.Y % 256 == 0, $"{p}: shift {shift} is not whole quanta");
            Check(Mathf.Abs(p.X - shift.X) <= 128f && Mathf.Abs(p.Y - shift.Y) <= 128f, $"{p}: shift {shift} leaves the target far out");
        }
    }

    private static void WorldOriginConversions()
    {
        try
        {
            var scene = new Vector3(12.25f, 3f, -7.5f);
            Vector2 before = WorldOrigin.ToWorld(scene);
            WorldOrigin.Shift(new Vector2I(4096, -256));
            Vector3 moved = scene - new Vector3(4096f, 0f, -256f);
            Check(WorldOrigin.ToWorld(moved) == before, $"world position changed: {before} -> {WorldOrigin.ToWorld(moved)}");
            var (x, z) = WorldOrigin.ToWorldPrecise(moved);
            Check(WorldOrigin.ToScene(x, 3f, z) == moved, "ToScene must invert ToWorldPrecise");
        }
        finally
        {
            WorldOrigin.Reset();
        }
    }

    private async Task OriginShiftKeepsPlayer()
    {
        var ground = new FlatGround { Elevation = 2f };
        var player = new PlayerController { Ground = ground, Position = new Vector3(1500.25f, 0f, -20.5f) };
        AddChild(ground);
        AddChild(player);
        try
        {
            await NextFrame();
            var before = WorldOrigin.ToWorldPrecise(player.GlobalPosition);
            WorldOrigin.Shift(new Vector2I(1536, 0));
            var after = WorldOrigin.ToWorldPrecise(player.GlobalPosition);
            Check(before == after, $"player moved in the world: {before} -> {after}");
            Check(Mathf.Abs(player.GlobalPosition.X) < 100f, $"player not near the scene origin: {player.GlobalPosition}");
        }
        finally
        {
            player.QueueFree();
            ground.QueueFree();
            WorldOrigin.Reset();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    private async Task OriginShiftKeepsGrassChunks()
    {
        var target = new Node3D { Position = new Vector3(900f, 0f, -300f) };
        var field = new GrassField { Target = target, GrassMaterial = new ShaderMaterial(), BladesPerSquareMeter = 0.5f, MaxDistance = 40f };
        AddChild(target);
        AddChild(field);
        try
        {
            await NextFrame();
            await NextFrame();
            var before = new Dictionary<Vector2I, (double, double)>();
            foreach (Vector2I cell in field.ActiveCells)
                before[cell] = WorldOrigin.ToWorldPrecise(field.ChunkInstance(cell)!.GlobalPosition);
            Check(before.Count > 0 && before.Count <= field.MaxChunkCount, $"unexpected chunk count {before.Count}");

            // Shift as FloatingOrigin would, moving the target along with the scene.
            WorldOrigin.Shift(new Vector2I(768, -256));
            target.Position -= new Vector3(768f, 0f, -256f);
            await NextFrame();
            await NextFrame();

            Check(field.ActiveChunkCount == before.Count, $"chunk count changed: {before.Count} -> {field.ActiveChunkCount}");
            foreach (Vector2I cell in field.ActiveCells)
            {
                Check(before.TryGetValue(cell, out var world), $"new chunk {cell} after a shift without movement");
                var now = WorldOrigin.ToWorldPrecise(field.ChunkInstance(cell)!.GlobalPosition);
                Check(Math.Abs(now.X - world.Item1) < 1e-3 && Math.Abs(now.Z - world.Item2) < 1e-3, $"chunk {cell} moved: {world} -> {now}");
                Check(field.ChunkInstance(cell)!.GetInstanceShaderParameter("chunk_cell").AsVector2I() == cell, $"chunk {cell} has the wrong chunk_cell");
            }
        }
        finally
        {
            field.QueueFree();
            target.QueueFree();
            WorldOrigin.Reset();
        }
    }

    private async Task OriginShiftKeepsTerrain()
    {
        var target = new Node3D { Position = new Vector3(1010.4f, 0f, -77.7f) };
        var terrain = new Terrain { Target = target, Size = 60f, Subdivisions = 20 };
        AddChild(target);
        AddChild(terrain);
        try
        {
            await NextFrame();
            var probe = new Vector3(1003.3f, 0f, -71.9f);
            terrain.TryGetHeight(probe, out float heightBefore);
            var gridBefore = WorldOrigin.ToWorldPrecise(terrain.GlobalPosition);

            WorldOrigin.Shift(new Vector2I(1024, 0));
            target.Position -= new Vector3(1024f, 0f, 0f);
            Vector3 shiftedProbe = probe - new Vector3(1024f, 0f, 0f);
            Check(WorldOrigin.ToWorldPrecise(terrain.GlobalPosition) == gridBefore, "terrain moved in the world during the shift");
            await NextFrame();

            var grid = WorldOrigin.ToWorldPrecise(terrain.GlobalPosition);
            Check(grid == gridBefore, $"terrain grid moved: {gridBefore} -> {grid}");
            Check(Math.Abs(grid.X / 3.0 - Math.Round(grid.X / 3.0)) < 1e-6, $"terrain off its 3 m world grid: {grid}");
            terrain.TryGetHeight(shiftedProbe, out float heightAfter);
            Check(Mathf.Abs(heightAfter - heightBefore) < 1e-3f, $"ground height changed: {heightBefore} -> {heightAfter}");
        }
        finally
        {
            terrain.QueueFree();
            target.QueueFree();
            WorldOrigin.Reset();
        }
    }

    // --- Grass cards ---------------------------------------------------------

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

    private static void GrassStripsLoad()
    {
        var strips = GrassCardMesh.LoadStrips("res://assets/tansy_cards/tansy_strips.json");
        Check(strips.Count == 3, $"expected 3 strips, got {strips.Count}; run tools/build_plant_cards.py");
        foreach (GrassStrip s in strips)
            Check(s.Aspect > 0.2f && s.Aspect < 0.4f && s.Rect.Z <= 1f && s.Rect.W <= 1f, $"implausible strip {s}");
        Check(GD.Load<Texture2D>("res://assets/tansy_cards/tansy_strips.png") != null, "strip atlas texture must import");
    }
}
