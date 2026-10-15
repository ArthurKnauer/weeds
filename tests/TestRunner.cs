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
/// Exits with code 0 when every test passes, 1 otherwise. The tests live in
/// TestRunner.&lt;Area&gt;.cs beside this file; register new ones in <see cref="_Ready"/>.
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
        Run("Grass fade start matches GrassLod.FadeStartFraction", FadeStartMatches);
        Run("Canopy uniforms are project globals with a tuning row", CanopyUniformsAreGlobals);
        Run("Grass fields read the canopy globals, flowers their own dry growth", GrassFieldsReadCanopyGlobals);
        Run("Player settings round-trip through a config file", PlayerSettingsRoundTrip);
        Run("Player settings leave missing or broken values unset", PlayerSettingsTolerateGaps);
        Run("Input autoload binds every action", InputActionsBound);
        Run("Command line reads flags, values and the fixed fps", CommandLineParsing);
        await RunAsync("Tuned values round-trip through the saved file", TunedValuesRoundTrip);
        await RunAsync("Reset all restores the fog to the lighting preset", ResetAllRestoresFog);
        await RunAsync("Zero grass density streams no chunks", ZeroDensityStreamsNothing);
        await RunAsync("Player stands on any IGround", PlayerStandsOnInjectedGround);
        await RunAsync("Main scene starts from project globals, not a previous run's", MainSceneResetsGlobals);
        await RunAsync("Canopy shadow owns the sun: presets set the total, the split follows", CanopyShadowOwnsSun);
        await RunAsync("GPU world_height matches WorldNoise.Height", HeightParity);
        await RunAsync("GPU world_height_d slope matches finite differences", GradientParity);
        Run("CPU slope matches finite differences of the CPU height", CpuSlopeMatchesHeight);
        await RunAsync("GPU slope, dryness and clump match WorldNoise", WorldNoiseParity);
        Run("Terrain mesh splits its cells as WorldData assumes", TerrainMeshDiagonal);
        await RunAsync("GPU world_sample reads the baked world data", WorldDataParity);
        Run("World data reaches past the farthest grass", WorldDataReachesFarthestGrass);
        Run("World data rebakes into reused arrays like a fresh bake", WorldDataReusesArrays);
        await RunAsync("GPU world_tile_uv stays exact far from the start", TileUvExactFarAway);
        Run("Near density boost doubles only the near field", NearDensityBoost);
        await RunAsync("GPU density_fraction matches GrassLod.DensityFraction", DensityParity);
        Run("Grass star cards cross at the centre, 60 degrees apart", GrassStarCardGeometry);
        Run("Grass card stretch keeps width", GrassCardStretch);
        Run("Grass card UVs map roots to the strip bottom", GrassCardUvs);
        Run("Grass blade ends in one tip vertex", GrassBladeEndsInOneTipVertex);
        Run("Flower strip atlas metadata loads", GrassStripsLoad);
        Run("Tuning slider range follows the shader hint", TuningSliderRange);
        Run("Material values compare approximately for tuning", MaterialValueComparisons);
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
        Run("Node references: non-nullable exports are required", NodeRefsFindUnsetRequiredExports);
        Run("Main scene wires every required node reference", MainSceneWiresRequiredRefs);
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

    private const int Grid = 96;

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
}
