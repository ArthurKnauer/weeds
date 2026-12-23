using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using TuningKit;

namespace Meadow.Tests;

// Tests of the main scene, settings, input and the tuning panel; marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Every shading view's define is handled by debug_view.gdshaderinc")]
    private static void ShadingViewDefinesKnown()
    {
        string include = FileAccess.GetFileAsString("res://shaders/debug_view.gdshaderinc");
        Check(ShadingView.Views[0].Define == null, "the first view is the scene, without a define");
        foreach (var (name, define) in ShadingView.Views.Skip(1).Where(v => !ShaftDebug.IsOverlay(v.Define)))
            Check(define != null && include.Contains($"defined({define})"), $"view '{name}': {define} is not in debug_view.gdshaderinc's #if lists");
        var keys = Enumerable.Range(0, ShadingView.Views.Length).Select(ShadingView.Key).ToArray();
        Check(ShaftDebug.Defines.All(d => ShadingView.Views.Any(v => v.Define == d)), "every shaft overlay must be a shading view");
        Check(keys.Distinct().Count() == keys.Length, "view keys must be unique");
    }

    /// <summary>The game's tuning layout (scenes/main_tuning.json), parsed; its errors fail the calling test.</summary>
    private static TuningSpec GameTuningSpec()
    {
        var errors = new List<string>();
        TuningSpec spec = TuningSpec.Load("res://scenes/main_tuning.json", errors);
        Check(errors.Count == 0, $"main_tuning.json: {string.Join("; ", errors)}");
        return spec;
    }

    [Test("Tuning layout places every grass and terrain uniform once")]
    private static void TuningLayoutComplete()
    {
        TuningSpec spec = GameTuningSpec();
        foreach (var (material, path, skip) in new[]
        {
            (GameTuningPanel.GrassMaterial, "res://shaders/grass.gdshader", GameTuningPanel.PlantDriven),
            (GameTuningPanel.TerrainMaterial, "res://shaders/terrain.gdshader", GameTuningPanel.TerrainDriven),
        })
        {
            var uniforms = TuningResolvers.Uniforms(GD.Load<Shader>(path)).Select(u => u.Name).ToHashSet();
            Check(uniforms.Count > 0, $"{path}: no uniforms found");
            string prefix = material + ":shader_parameter/";
            var placed = spec.PlacedPaths.Where(p => p.StartsWith(prefix)).Select(p => p[prefix.Length..]).ToList();
            string[] twice = placed.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            string[] missing = uniforms.Where(n => !placed.Contains(n) && !skip.Contains(n)).ToArray();
            string[] unknown = placed.Where(n => !uniforms.Contains(n)).ToArray();
            string[] untunable = placed.Where(skip.Contains).ToArray();
            Check(twice.Length == 0, $"{material}: placed twice: {string.Join(", ", twice)}");
            Check(missing.Length == 0, $"{material}: not in main_tuning.json (shown on the Other tab): {string.Join(", ", missing)}");
            Check(unknown.Length == 0, $"{material}: main_tuning.json names uniforms {path} lacks: {string.Join(", ", unknown)}");
            Check(untunable.Length == 0, $"{material}: main_tuning.json places driven or copied uniforms: {string.Join(", ", untunable)}");
        }
        foreach (string name in spec.PlacedPaths.Where(p => p.StartsWith("global:")).Select(p => p["global:".Length..]))
            Check(ProjectSettings.HasSetting($"shader_globals/{name}"), $"main_tuning.json names global '{name}', which project.godot lacks");
    }

    [Test("Canopy shadow owns the sun: the sun sets the total, the split follows")]
    private async Task CanopyShadowOwnsSun()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var sun = main.GetNode<DirectionalLight3D>("Sun");
        var canopy = main.GetNode<CanopyShadow>("Sun/CanopySun");
        var settings = main.GetNode<SceneSettings>("SceneSettings");
        float factor = canopy.Factor;
        AddChild(main);
        try
        {
            await NextFrame();
            float golden = canopy.TotalEnergy;
            // From depth (the default): one whole sun, the shaders take Factor of it.
            Check(canopy.DepthShadow, "the canopy shadow comes from depth by default");
            Check(Mathf.IsEqualApprox(sun.LightEnergy, golden) && !canopy.Visible, "from depth, the sun is whole");
            Check(Mathf.IsEqualApprox((float)ShaderGlobals.Get("canopy_sun_shadow").AsDouble(), factor), "from depth, the shaders get Factor");

            // Every change takes effect at once, without a frame in between.
            canopy.DepthShadow = false;
            Check(Mathf.IsEqualApprox((float)ShaderGlobals.Get("canopy_sun_shadow").AsDouble(), 0f), "with a second sun, the shaders cast no canopy shadow");
            Check(Mathf.IsEqualApprox(sun.LightEnergy + canopy.LightEnergy, golden), "the two lights must add up to the sun");
            Check(Mathf.IsEqualApprox(canopy.LightEnergy, golden * factor), "the canopy light gets Factor of the sun");

            settings.SunHours = 13f;
            float total = canopy.TotalEnergy;
            Check(!Mathf.IsEqualApprox(total, golden), $"a new sun sets a new total ({total})");
            Check(Mathf.IsEqualApprox(sun.LightEnergy + canopy.LightEnergy, total), "the two lights add up to the new total");
            Check(canopy.LightColor.IsEqualApprox(canopy.SunColor) && sun.LightColor.IsEqualApprox(canopy.SunColor), "both lights take the sun's colour");

            canopy.Factor = 0.5f;
            Check(Mathf.IsEqualApprox(canopy.LightEnergy, total * 0.5f), "Factor splits the total at once");
            canopy.Enabled = false;
            Check(Mathf.IsEqualApprox(sun.LightEnergy, total) && !canopy.Visible, "off, the sun is whole");
            canopy.Enabled = true;

            canopy.FadeEnd = 50f;
            Check(Mathf.IsEqualApprox(canopy.DirectionalShadowMaxDistance, 55f), "the canopy light's shadows follow FadeEnd");
            var terrain = main.GetNode<Terrain>("Terrain");
            Check(Mathf.IsEqualApprox(MaterialValues.Float(terrain.TerrainMaterial, "canopy_shadow_end", 0f), 50f), "FadeEnd reaches the terrain");
            var caster = terrain.GetNode<MeshInstance3D>("CanopyCaster");
            var size = ((PlaneMesh)caster.Mesh).Size;
            Check(size.X * 0.5f >= 50f + terrain.GridStep, $"the caster ({size.X} m across) reaches FadeEnd wherever the snapped grid sits");
            Check(canopy.DirectionalShadowMode == DirectionalLight3D.ShadowMode.Orthogonal, "one cascade by default");
            canopy.SingleCascade = false;
            Check(canopy.DirectionalShadowMode == DirectionalLight3D.ShadowMode.Parallel2Splits, "SingleCascade off: two cascades");
        }
        finally
        {
            main.GetNode<GameTuningPanel>("Hud/TuningPanel").ResetAll();
            settings.ApplyLighting(0);
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Main scene starts from project globals, not a previous run's")]
    private async Task MainSceneResetsGlobals()
    {
        // A previous run (or test) left a tuned global and limiter behind.
        const string tuned = "cloud_shadow_strength";
        float project = ShaderGlobals.ProjectValue(tuned).AsSingle();
        ShaderGlobals.Set(tuned, project + 0.25f);
        RoughnessLimiter.Enabled = !RoughnessLimiter.ProjectEnabled;

        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            await NextFrame();
            Check(Mathf.IsEqualApprox(ShaderGlobals.Get(tuned).AsSingle(), project), $"the scene started from the leftover {tuned} {ShaderGlobals.Get(tuned)}");
            Check(RoughnessLimiter.Enabled == RoughnessLimiter.ProjectEnabled, "the roughness limiter kept a previous run's setting");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        Check(Mathf.IsEqualApprox(ShaderGlobals.Get(tuned).AsSingle(), project),
            "leaving the main scene must not leave its globals behind");
    }

    [Test("Every tuning path and preset value resolves in the main scene")]
    private async Task TuningPathsResolve()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            await NextFrame();
            var panel = main.GetNode<GameTuningPanel>("Hud/TuningPanel");
            Check(panel.Problems.Count == 0, string.Join("; ", panel.Problems));
            Check(!panel.Unplaced.Any(), $"uniforms on the Other tab: {string.Join(", ", panel.Unplaced)}");
            panel.SetOpen(true); // builds every row: a value without a control is a problem too
            Check(panel.Problems.Count == 0, string.Join("; ", panel.Problems));
            panel.SetOpen(false);
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Tuned values round-trip through the saved file")]
    private async Task TunedValuesRoundTrip()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        // The scene's materials are shared with every later instance: always reset.
        var panel = main.GetNode<GameTuningPanel>("Hud/TuningPanel");
        TuningState state = panel.State;
        try
        {
            await NextFrame();
            var grass = main.GetNode<GrassField>("Grass");
            ShaderMaterial material = grass.GrassMaterial!;
            float width = MaterialValues.Float(material, "blade_width", 0f);
            string global = GameTuningSpec().PlacedPaths.First(p => p.StartsWith("global:") && state.Type(p) == Variant.Type.Float)["global:".Length..];
            float globalValue = (float)ShaderGlobals.Get(global).AsDouble();
            float density = grass.BladesPerSquareMeter;
            Check(state.ChangedValues().GetSections().Length == 0, "nothing is saved while every value is at its default");

            material.SetShaderParameter("blade_width", width * 2f);
            ShaderGlobals.Set(global, globalValue + 0.25f);
            grass.BladesPerSquareMeter = density + 1f;
            RoughnessLimiter.Enabled = !RoughnessLimiter.ProjectEnabled;
            var saved = new ConfigFile();
            Check(saved.Parse(state.ChangedValues().EncodeToText()) == Error.Ok, "the saved text must parse");
            saved.SetValue(TuningState.ValuesSection, GameTuningPanel.GrassMaterial + ":shader_parameter/no_such_uniform", 1f);
            saved.SetValue(TuningState.ValuesSection, "Player/Motes:amount", "many"); // wrong type: ignored

            panel.ResetAll();
            Check(Mathf.IsEqualApprox(MaterialValues.Float(material, "blade_width", 0f), width), "reset restores the uniform");
            state.ApplyValues(saved);
            Check(Mathf.IsEqualApprox(MaterialValues.Float(material, "blade_width", 0f), width * 2f), "the uniform comes back");
            Check(Mathf.IsEqualApprox((float)ShaderGlobals.Get(global).AsDouble(), globalValue + 0.25f), $"{global} comes back");
            Check(grass.BladesPerSquareMeter == density + 1f, "the grass density comes back");
            Check(RoughnessLimiter.Enabled != RoughnessLimiter.ProjectEnabled, "the roughness limiter comes back");
            Check(main.GetNode<GpuParticles3D>("Player/Motes").Amount > 1, "a broken value is ignored");
        }
        finally
        {
            panel.ResetAll();
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Tuning presets set their values, save their name, and the resets return to them")]
    private async Task TuningPresetsApply()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        var panel = main.GetNode<GameTuningPanel>("Hud/TuningPanel");
        TuningState state = panel.State;
        try
        {
            await NextFrame();
            Check(state.PresetValues(0).Count == 0, "the first preset is the defaults");
            Check(state.PresetNames.Count > 1, "main_tuning.json has presets");
            panel.SetOpen(true); // the rows exist while it is open
            for (int i = 1; i < state.PresetNames.Count; i++)
            {
                string name = state.PresetNames[i];
                var values = state.PresetValues(i);
                panel.ApplyPreset(i);
                foreach (var (path, value) in values)
                    Check(TuningValues.EqualApprox(state.Value(path), value), $"preset '{name}' leaves {path} at {state.Value(path)}");

                var saved = new ConfigFile();
                Check(saved.Parse(state.ChangedValues().EncodeToText()) == Error.Ok, "the saved text must parse");

                // A row's reset button goes back to the preset's value, not to the default.
                var sliders = values.Where(v => state.Type(v.Key) == Variant.Type.Float).ToList();
                foreach (var (path, value) in sliders)
                {
                    var label = panel.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.TooltipText.EndsWith(path));
                    Check(label != null, $"no tuning row for {path}");
                    if (label == null)
                        continue;
                    Node row = label.GetParent();
                    Button reset = row.GetChildren().OfType<Button>().First(b => b.Text == "↺");
                    HSlider slider = row.GetChildren().OfType<HSlider>().First();
                    Check(reset.Disabled, $"{path} at the preset's value must not offer a reset (value {state.Value(path)}, preset {value}, reset target {state.ResetTarget(path)}, slider {slider.Value} of {slider.MinValue}..{slider.MaxValue})");
                    slider.Value = slider.Value == slider.MaxValue ? slider.MinValue : slider.MaxValue;
                    Check(!reset.Disabled, $"{path} off the preset's value must offer a reset");
                    reset.EmitSignal(BaseButton.SignalName.Pressed);
                    Check(TuningValues.EqualApprox(state.Value(path), value), $"the reset button leaves {path} at {state.Value(path)}, preset '{name}' has {value}");
                }

                // "Reset all" goes back to the preset, not to the defaults.
                foreach (var (path, value) in sliders)
                    state.Set(path, value.AsDouble() + 0.1);
                panel.ResetToPreset();
                foreach (var (path, value) in sliders)
                    Check(TuningValues.EqualApprox(state.Value(path), value), $"reset all leaves {path} at {state.Value(path)}, preset '{name}' has {value}");
                Check(state.ChangedValues().EncodeToText() == saved.EncodeToText(), "reset all must restore exactly the preset");

                panel.ResetAll();
                Check(state.ChangedValues().GetSections().Length == 0, "reset all leaves nothing to save");
                state.ApplyValues(saved);
                Check(state.ChangedValues().GetValue(TuningState.PanelSection, TuningState.PresetKey, "").AsString() == name, $"the saved preset '{name}' comes back");
                panel.ResetAll();
            }
            panel.SetOpen(false);
        }
        finally
        {
            panel.ResetAll();
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Reset all restores the fog to the lighting preset")]
    private async Task ResetAllRestoresFog()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        var panel = main.GetNode<GameTuningPanel>("Hud/TuningPanel");
        try
        {
            await NextFrame();
            var settings = main.GetNode<SceneSettings>("SceneSettings");
            Godot.Environment env = settings.WorldEnvironment.Environment!;
            LightingPreset preset = settings.Lightings[settings.Lighting];
            float aerial = env.FogAerialPerspective;
            env.FogDensity = 0.007f;
            env.FogAerialPerspective = 0.2f;
            panel.ResetAll();
            Check(Mathf.IsEqualApprox(env.FogDensity, preset.FogDensity), $"fog density reset to {env.FogDensity}, the preset has {preset.FogDensity}");
            Check(Mathf.IsEqualApprox(env.FogAerialPerspective, aerial), $"aerial perspective reset to {env.FogAerialPerspective}, the scene has {aerial}");

            // Godot resets the density when the fog mode is set: depth fog left on must not leak it.
            env.FogMode = Godot.Environment.FogModeEnum.Depth;
            panel.ResetAll();
            Check(env.FogMode == Godot.Environment.FogModeEnum.Exponential, "reset leaves depth fog on");
            Check(Mathf.IsEqualApprox(env.FogDensity, preset.FogDensity), $"after depth fog, fog density reset to {env.FogDensity}");
        }
        finally
        {
            panel.ResetAll();
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Input autoload binds every action")]
    private static void InputActionsBound()
    {
        var actions = typeof(InputActions).GetFields()
            .Where(f => f.IsStatic && f.FieldType == typeof(StringName))
            .Select(f => (StringName)f.GetValue(null)!)
            .ToList();
        Check(actions.Count > 10, $"expected the action names, found {actions.Count}");
        foreach (StringName action in actions)
            Check(InputMap.HasAction(action) && InputMap.ActionGetEvents(action).Count > 0, $"{action} has no binding");
    }

    [Test("Player settings round-trip through a config file")]
    private static void PlayerSettingsRoundTrip()
    {
        var saved = new PlayerSettings(Wind: 1.75f, MotionBlur: false, SunShafts: true, EyeAdaptation: false, Fullscreen: true,
            Msaa: "4×", ScreenAA: "SMAA", RenderScale: 1.5f, Sound: false, Volume: 0.4f, Sensitivity: 1.5f, HeadBob: false,
            CloudCoverage: 0.35f, CloudSeed: 42);
        var config = new ConfigFile();
        saved.WriteTo(config);
        var parsed = new ConfigFile();
        Check(parsed.Parse(config.EncodeToText()) == Error.Ok, "the written settings must parse");
        PlayerSettings loaded = PlayerSettings.ReadFrom(parsed);
        Check(loaded == saved, $"round trip changed the settings: {loaded}");
    }

    [Test("Player settings leave missing or broken values unset")]
    private static void PlayerSettingsTolerateGaps()
    {
        var config = new ConfigFile();
        Check(config.Parse("[world]\nwind=1.2\nmotion_blur=\"yes\"\n") == Error.Ok, "test config must parse");
        PlayerSettings loaded = PlayerSettings.ReadFrom(config);
        Check(loaded.Wind == 1.2f, $"wind must load, got {loaded.Wind}");
        Check(loaded.MotionBlur == null, "a value of the wrong type must stay unset");
        Check(loaded.Msaa == null && loaded.Volume == null && loaded.Sensitivity == null, "missing values must stay unset");
        Check(config.Parse("[world]\ncloud_seed=2.5\ncloud_coverage=1\n") == Error.Ok, "test config must parse");
        loaded = PlayerSettings.ReadFrom(config);
        Check(loaded.CloudSeed == null, "a fractional seed must stay unset");
        Check(loaded.CloudCoverage == 1f, $"a whole-number coverage must load, got {loaded.CloudCoverage}");
    }

    [Test("The player's files are only read and written by the normal game")]
    private async Task PersistOnlyInTheGame()
    {
        const string game = "res://scenes/main.tscn";
        Check(PlayerSettings.PersistIn(game, automated: false, background: false), "the normal game keeps its settings");
        Check(!PlayerSettings.PersistIn(game, automated: true, background: false), "not a screenshot or bench");
        Check(!PlayerSettings.PersistIn(game, automated: false, background: true), "not a background run");
        foreach (string? other in new[] { null, "", "res://tests/run_tests.tscn", "res://tests/probe.tscn" })
            Check(!PlayerSettings.PersistIn(other, automated: false, background: false), $"not from the scene '{other}'");

        // A scene that only holds the game, as every test and probe does. No flag may be needed for it.
        Check(!PlayerSettings.PersistIn(GetTree().CurrentScene.SceneFilePath, automated: false, background: false), "not in this test scene");
        Node main = GD.Load<PackedScene>(game).Instantiate();
        AddChild(main);
        try
        {
            await NextFrame();
            Check(!main.GetNode<GameTuningPanel>("Hud/TuningPanel").Persist, "the tuning panel does not save there");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
        }
    }

    [Test("Command line: the list of flags is the flags the code reads, mistakes are reported")]
    private static void CommandLineFlags()
    {
        // Every quoted "--flag" in the game and the smoke test's --only; the engine's own flags aside.
        var read = new HashSet<string>();
        foreach (string dir in new[] { "res://scripts/", "res://tests/" })
            foreach (string file in DirAccess.GetFilesAt(dir).Where(f => f.EndsWith(".cs") && f != "TestRunner.Scene.cs"))
            {
                string source = FileAccess.GetFileAsString(dir + file);
                if (file == "CommandLine.cs") // without the table itself
                    source = source[source.IndexOf("WarnAboutUnknown()", StringComparison.Ordinal)..];
                foreach (Match match in Regex.Matches(source, "\"(--[a-z][a-z0-9-]*)\""))
                    read.Add(match.Groups[1].Value);
            }
        read.ExceptWith(new[] { "--fixed-fps", "--write-movie" });
        string[] listed = CommandLine.Flags.Select(f => f.Name).ToArray();
        Check(listed.Distinct().Count() == listed.Length, "no flag is listed twice");
        Check(!read.Except(listed).Any(), $"read but not listed in CommandLine.Flags: {string.Join(" ", read.Except(listed))}");
        Check(!listed.Except(read).Any(), $"listed but read nowhere: {string.Join(" ", listed.Except(read))}");
        Check(CommandLine.Flags.All(f => f.Help.Length > 0), "each says what it does");

        string[] good = { "--bench=5", "--menu", "--menu=Debug", "--windowed", "--volumetric3=a=1,b=2", "--banner=a = b" };
        Check(!CommandLine.Problems(good).Any(), $"good arguments pass: {string.Join("; ", CommandLine.Problems(good))}");
        foreach (string bad in new[] { "--night-brightnes=1", "--sun", "--windowed=1", "stray" })
            Check(CommandLine.Problems(new[] { bad }).Count() == 1, $"'{bad}' is reported");
        Check(CommandLine.ParseNumbers("13,6.5,-48", 3, 3) is [13.0, 6.5, -48.0], "a list of numbers");
        foreach (string bad in new[] { "13,6", "a,b,c", "1,2,3,4", "", "1,2,NaN" })
            Check(CommandLine.ParseNumbers(bad, 3, 3) == null, $"'{bad}' is no list of three numbers");
    }

    [Test("Command line reads flags, values and the fixed fps")]
    private static void CommandLineParsing()
    {
        string[] args = { "--menu", "--bench=5", "--pos=1,-2", "--lighting=Low", "--lighting=Morning", "--screenshotx" };
        Check(CommandLine.Has(args, "--menu") && !CommandLine.Has(args, "--tune"), "bare flags");
        Check(!CommandLine.Has(args, "--bench"), "a flag with a value is not a bare flag");
        Check(CommandLine.Value(args, "--bench") == "5" && CommandLine.Value(args, "--pos") == "1,-2", "values after =");
        Check(CommandLine.Value(args, "--lighting") == "Morning", "a repeated flag gives the last value");
        Check(CommandLine.Value(args, "--screenshot") == null && CommandLine.Value(args, "--menu") == null, "missing values are null");

        string[] none = Array.Empty<string>();
        Check(!CommandLine.IsAutomated(new[] { "--menu", "--perf", "--pos=1,2" }, none), "debug flags are not an automated run");
        foreach (string arg in new[] { "--screenshot=a.png", "--bench=5", "--wind-wav=a.wav", "--perf-dump" })
            Check(CommandLine.IsAutomated(new[] { arg }, none), $"{arg} is an automated run");
        Check(CommandLine.IsAutomated(none, new[] { "--write-movie", "a.avi" }), "Movie Maker is an automated run");

        Check(CommandLine.FixedFpsOf(new[] { "--path", ".", "--fixed-fps", "30" }) == 30.0, "--fixed-fps N");
        Check(CommandLine.FixedFpsOf(none) == 60.0, "60 without --fixed-fps");
        Check(CommandLine.FixedFpsOf(new[] { "--fixed-fps" }) == 60.0 && CommandLine.FixedFpsOf(new[] { "--fixed-fps", "0" }) == 60.0,
            "60 for a missing or bad --fixed-fps");
    }

    /// <summary>Samplers that are deliberately left empty (their hint default is wanted).</summary>
    /// <summary>Samplers a material may leave empty: the card
    /// material maps (read only with use_material_maps).</summary>
    private static readonly HashSet<string> OptionalSamplers = new() { "strips_normal", "strips_material" };

    /// <summary>
    /// The editor drops shader parameters it cannot match, e.g. when it saves the
    /// scene while a shader fails to compile; an unassigned sampler then silently
    /// falls back to plain white or black (opaque cards, no gusts, box clouds).
    /// </summary>
    /// <summary>Non-nullable exports are required, nullable ones optional (see NodeRefs).</summary>
    [Test("Node references: non-nullable exports are required")]
    private static void NodeRefsFindUnsetRequiredExports()
    {
        var hud = new Hud();
        var settings = new SceneSettings();
        var player = new PlayerController();
        try
        {
            string hudMissing = string.Join(",", NodeRefs.Missing(hud).Order());
            Check(hudMissing == "Grass,Hint,Stats,Wind", $"a bare Hud misses {hudMissing}");
            Check(!NodeRefs.Missing(settings).Contains(nameof(SceneSettings.CanopyShadow)), "SceneSettings.CanopyShadow is optional");
            string playerMissing = string.Join(",", NodeRefs.Missing(player));
            Check(playerMissing == nameof(PlayerController.Ground), $"a bare player must miss only its Ground (Head and Camera are optional), misses {playerMissing}");
            hud.Hint = new Label();
            Check(!NodeRefs.Missing(hud).Contains(nameof(Hud.Hint)), "a set export is not missing");
            hud.Hint.Free();
        }
        finally
        {
            hud.Free();
            settings.Free();
            player.Free();
        }
    }

    [Test("Main scene wires every required node reference")]
    private static void MainSceneWiresRequiredRefs()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        try
        {
            var missing = new List<string>();
            var pending = new Stack<Node>();
            pending.Push(main);
            while (pending.Count > 0)
            {
                Node node = pending.Pop();
                foreach (Node child in node.GetChildren())
                    pending.Push(child);
                missing.AddRange(NodeRefs.Missing(node).Select(name => $"{node.Name}.{name}"));
            }
            Check(missing.Count == 0, $"main.tscn leaves required exports unset: {string.Join(", ", missing)}");
        }
        finally
        {
            main.Free();
        }
    }

    [Test("Main scene materials have every texture assigned")]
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
}
