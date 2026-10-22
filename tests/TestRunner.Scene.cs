using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the main scene, settings, input and the tuning panel; marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Every shading view's define is handled by debug_view.gdshaderinc")]
    private static void ShadingViewDefinesKnown()
    {
        string include = FileAccess.GetFileAsString("res://shaders/debug_view.gdshaderinc");
        Check(ShadingView.Views[0].Define == null, "the first view is the scene, without a define");
        foreach (var (name, define) in ShadingView.Views.Skip(1))
            Check(define != null && include.Contains($"defined({define})"), $"view '{name}': {define} is not in debug_view.gdshaderinc's #if lists");
        var keys = Enumerable.Range(0, ShadingView.Views.Length).Select(ShadingView.Key).ToArray();
        Check(keys.Distinct().Count() == keys.Length, "view keys must be unique");
    }

    [Test("Tuning layout places every grass and terrain uniform once")]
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

    [Test("Canopy shadow owns the sun: presets set the total, the split follows")]
    private async Task CanopyShadowOwnsSun()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var sun = main.GetNode<DirectionalLight3D>("Sun");
        var canopy = main.GetNode<CanopyShadow>("Sun/CanopySun");
        var settings = main.GetNode<SceneSettings>("SceneSettings");
        float authored = sun.LightEnergy;
        float factor = canopy.Factor;
        AddChild(main);
        try
        {
            await NextFrame();
            float golden = settings.Lightings[0].SunEnergy;
            Check(Mathf.IsEqualApprox(golden, authored), $"golden hour captured {golden}, the authored sun has {authored}");
            // From depth (the default): one whole sun, the shaders take Factor of it.
            Check(canopy.DepthShadow, "the canopy shadow comes from depth by default");
            Check(Mathf.IsEqualApprox(sun.LightEnergy, golden) && !canopy.Visible, "from depth, the sun is whole");
            Check(Mathf.IsEqualApprox((float)ShaderGlobals.Get("canopy_sun_shadow").AsDouble(), factor), "from depth, the shaders get Factor");

            // Every change takes effect at once, without a frame in between.
            canopy.DepthShadow = false;
            Check(Mathf.IsEqualApprox((float)ShaderGlobals.Get("canopy_sun_shadow").AsDouble(), 0f), "with a second sun, the shaders cast no canopy shadow");
            Check(Mathf.IsEqualApprox(sun.LightEnergy + canopy.LightEnergy, golden), "the two lights must add up to the sun");
            Check(Mathf.IsEqualApprox(canopy.LightEnergy, golden * factor), "the canopy light gets Factor of the sun");

            settings.ApplyLighting(1);
            LightingPreset morning = settings.Lightings[1];
            Check(Mathf.IsEqualApprox(sun.LightEnergy + canopy.LightEnergy, morning.SunEnergy), "a preset sets the total");
            Check(canopy.LightColor.IsEqualApprox(morning.SunColor) && sun.LightColor.IsEqualApprox(morning.SunColor), "both lights take the preset's colour");

            canopy.Factor = 0.5f;
            Check(Mathf.IsEqualApprox(canopy.LightEnergy, morning.SunEnergy * 0.5f), "Factor splits the total at once");
            canopy.Enabled = false;
            Check(Mathf.IsEqualApprox(sun.LightEnergy, morning.SunEnergy) && !canopy.Visible, "off, the sun is whole");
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
            main.GetNode<TuningPanel>("Hud/TuningPanel").ResetAll();
            settings.ApplyLighting(0);
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

    [Test("Main scene starts from project globals, not a previous run's")]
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

    [Test("The sky colours' linear copies follow them, and project.godot declares them converted")]
    private static void SkyLinearCopies()
    {
        foreach (var (srgb, linear) in ShaderGlobals.LinearCopies)
        {
            Check(ShaderGlobals.Exists(linear), $"project.godot lacks {linear}");
            Vector3 project = ShaderGlobals.ProjectValue(srgb).AsVector3();
            Vector3 declared = ShaderGlobals.ProjectValue(linear).AsVector3();
            Vector3 error = (declared - ShaderGlobals.Linear(project)).Abs();
            // project.godot stores them to 6 decimals.
            Check(Mathf.Max(error.X, Mathf.Max(error.Y, error.Z)) < 1e-5f,
                $"{linear} in project.godot is {declared}, {srgb} {project} in linear is {ShaderGlobals.Linear(project)}");
            try
            {
                var tuned = new Vector3(0.5f, 0.02f, 1f);
                ShaderGlobals.Set(srgb, tuned);
                Check(ShaderGlobals.Get(linear).AsVector3().IsEqualApprox(new Vector3(0.21404114f, 0.0015479876f, 1f)),
                    $"setting {srgb} to {tuned} left {linear} at {ShaderGlobals.Get(linear)}");
            }
            finally
            {
                ShaderGlobals.Reset(srgb);
            }
            Check(ShaderGlobals.Get(linear).AsVector3().IsEqualApprox(ShaderGlobals.Linear(project)), $"resetting {srgb} left {linear} at {ShaderGlobals.Get(linear)}");
        }
    }

    [Test("Tuned values round-trip through the saved file")]
    private async Task TunedValuesRoundTrip()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        // The scene's materials are shared with every later instance: always reset.
        var panel = main.GetNode<TuningPanel>("Hud/TuningPanel");
        try
        {
            await NextFrame();
            var grass = main.GetNode<GrassField>("Grass");
            ShaderMaterial material = grass.GrassMaterial!;
            float width = MaterialValues.Float(material, "blade_width", 0f);
            string global = TuningLayout.Entries.OfType<GlobalFloatEntry>().First().Name;
            float globalValue = (float)ShaderGlobals.Get(global).AsDouble();
            float density = grass.BladesPerSquareMeter;
            Check(panel.ChangedValues().GetSections().Length == 0, "nothing is saved while every value is at its default");
            var rows = panel.NodeRows.ToList();
            foreach (NodeEntry entry in TuningLayout.Entries.OfType<NodeEntry>())
                Check(rows.Count(r => r == entry.Key) == 1, $"node row '{entry.Key}' needs exactly one setting in TuningPanel.NodeTunables");

            material.SetShaderParameter("blade_width", width * 2f);
            ShaderGlobals.Set(global, globalValue + 0.25f);
            grass.BladesPerSquareMeter = density + 1f;
            RoughnessLimiter.Enabled = !RoughnessLimiter.ProjectEnabled;
            var saved = new ConfigFile();
            Check(saved.Parse(panel.ChangedValues().EncodeToText()) == Error.Ok, "the saved text must parse");
            saved.SetValue("Mat_grass", "no_such_uniform", 1f);
            saved.SetValue("Motes", "amount", "many"); // wrong type: ignored

            panel.ResetAll();
            Check(Mathf.IsEqualApprox(MaterialValues.Float(material, "blade_width", 0f), width), "reset restores the uniform");
            panel.ApplyValues(saved);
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
        var panel = main.GetNode<TuningPanel>("Hud/TuningPanel");
        try
        {
            await NextFrame();
            Check(TuningPresets.All[0].Values.Length == 0, "the first preset is the defaults");
            Check(TuningPresets.All.Select(p => p.Name).Distinct().Count() == TuningPresets.All.Length, "preset names must be unique");
            for (int i = 1; i < TuningPresets.All.Length; i++)
            {
                TuningPreset preset = TuningPresets.All[i];
                foreach (var (section, key, _) in preset.Values)
                    Check(panel.IsTunable(section, key), $"preset '{preset.Name}' sets {section}/{key}, which the panel does not tune");
                panel.ApplyPreset(i);
                foreach (var (section, key, value) in preset.Values.Where(v => v.Section != TuningPanel.GlobalsSection))
                    Check(MaterialValues.EqualApprox(panel.TunableValue(section, key), value), $"preset '{preset.Name}' leaves {section}/{key} at {panel.TunableValue(section, key)}");
                foreach (var (section, key, value) in preset.Values.Where(v => v.Section == TuningPanel.GlobalsSection))
                    Check(Mathf.IsEqualApprox((float)ShaderGlobals.Get(key).AsDouble(), (float)value.AsDouble()), $"preset '{preset.Name}' leaves {key} at {ShaderGlobals.Get(key)}");

                var saved = new ConfigFile();
                Check(saved.Parse(panel.ChangedValues().EncodeToText()) == Error.Ok, "the saved text must parse");

                // A row's reset button goes back to the preset's value, not to the default.
                foreach (var (section, key, value) in preset.Values.Where(v => v.Section == TuningPanel.GlobalsSection))
                {
                    var label = panel.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.TooltipText == key);
                    Check(label != null, $"no tuning row for {key}");
                    if (label == null)
                        continue;
                    Node row = label.GetParent();
                    Button reset = row.GetChildren().OfType<Button>().First(b => b.Text == "↺");
                    HSlider slider = row.GetChildren().OfType<HSlider>().First();
                    Check(reset.Disabled, $"{key} at the preset's value must not offer a reset");
                    slider.Value = slider.Value == slider.MaxValue ? slider.MinValue : slider.MaxValue;
                    Check(!reset.Disabled, $"{key} off the preset's value must offer a reset");
                    reset.EmitSignal(BaseButton.SignalName.Pressed);
                    Check(Mathf.IsEqualApprox((float)ShaderGlobals.Get(key).AsDouble(), (float)value.AsDouble()), $"the reset button leaves {key} at {ShaderGlobals.Get(key)}, preset '{preset.Name}' has {value}");
                }

                // "Reset all" goes back to the preset, not to the defaults.
                foreach (var (section, key, value) in preset.Values.Where(v => v.Section == TuningPanel.GlobalsSection))
                    ShaderGlobals.Set(key, (float)value.AsDouble() + 0.1f);
                panel.ResetToPreset();
                foreach (var (section, key, value) in preset.Values.Where(v => v.Section == TuningPanel.GlobalsSection))
                    Check(Mathf.IsEqualApprox((float)ShaderGlobals.Get(key).AsDouble(), (float)value.AsDouble()), $"reset all leaves {key} at {ShaderGlobals.Get(key)}, preset '{preset.Name}' has {value}");
                Check(panel.ChangedValues().EncodeToText() == saved.EncodeToText(), "reset all must restore exactly the preset");

                panel.ResetAll();
                Check(panel.ChangedValues().GetSections().Length == 0, "reset all leaves nothing to save");
                panel.ApplyValues(saved);
                Check(panel.ChangedValues().GetValue("tuning_panel", "preset", "").AsString() == preset.Name, $"the saved preset '{preset.Name}' comes back");
                panel.ResetAll();
            }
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
        var panel = main.GetNode<TuningPanel>("Hud/TuningPanel");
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
        var saved = new PlayerSettings(Wind: 1.75f, MotionBlur: false, SunShafts: true, Fullscreen: true,
            Msaa: "4×", ScreenAA: "SMAA", RenderScale: 1.5f, Sound: false, Volume: 0.4f, Sensitivity: 1.5f, HeadBob: false);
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

    [Test("Tuning slider range follows the shader hint")]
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

    [Test("Typed tuning numbers parse in any locale")]
    private static void TuningParseNumber()
    {
        Check(TuningRows.ParseNumber(" 1.25 ") == 1.25, "a plain decimal");
        Check(TuningRows.ParseNumber("0,5") == 0.5, "a decimal comma");
        Check(TuningRows.ParseNumber("-3") == -3.0, "a negative whole number");
        Check(TuningRows.ParseNumber(".5") == 0.5, "no leading zero");
        Check(TuningRows.ParseNumber("1e-3") == 0.001, "an exponent");
        foreach (string bad in new[] { "", "  ", "abc", "1.2.3", "NaN", "Infinity", "1,000.5" })
            Check(TuningRows.ParseNumber(bad) == null, $"'{bad}' must be rejected");
    }

    [Test("Material values compare approximately for tuning")]
    private static void MaterialValueComparisons()
    {
        // A slider writes a float back over the scene's double: still equal.
        Variant scene = 0.1, slider = 0.1f;
        Check(MaterialValues.EqualApprox(scene, slider), "a float written back must match its double");
        Check(!MaterialValues.EqualApprox(0.1, 0.11), "approximate comparison must still see a real change");

        Variant color = new Color(0.1f, 0.2f, 0.3f), vector = new Vector3(0.1f, 0.2f, 0.3f);
        Check(MaterialValues.EqualApprox(color, vector), "a vec3 colour must match the same Color");
        Check(MaterialValues.EqualApprox(true, true) && MaterialValues.EqualApprox(3, 3), "the same bool or int is unchanged");
        Check(!MaterialValues.EqualApprox(3, 4), "a different int is a change");
    }

    /// <summary>Samplers that are deliberately left empty (their hint default is wanted).</summary>
    /// <summary>Samplers a material may leave empty: the cloud noise, and the card
    /// material maps (read only with use_material_maps).</summary>
    private static readonly HashSet<string> OptionalSamplers = new() { "cloud_noise", "strips_normal", "strips_material" };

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
