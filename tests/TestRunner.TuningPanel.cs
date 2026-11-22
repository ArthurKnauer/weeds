using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using TuningKit;

namespace Meadow.Tests;

// Tests of the tuning panel addon (addons/tuning_panel) on its own: values, specs and its
// demo scene, which uses nothing of this game. The game's layout is tested in TestRunner.Scene.
public partial class TestRunner
{
    private const string AddonDir = "res://addons/tuning_panel";
    private const string TestSavePath = "user://tuning_panel_test.cfg";

    [Test("Tuning addon knows nothing of this game")]
    private static void TuningAddonIsAgnostic()
    {
        // In this repo a reference to a game type compiles; in another game it would not.
        var files = new List<string>();
        void Collect(string dir)
        {
            foreach (string sub in DirAccess.GetDirectoriesAt(dir))
                Collect($"{dir}/{sub}");
            files.AddRange(DirAccess.GetFilesAt(dir).Where(f => !f.EndsWith(".uid") && !f.EndsWith(".import")).Select(f => $"{dir}/{f}"));
        }
        Collect(AddonDir);
        Check(files.Count > 5, $"found only {files.Count} files in {AddonDir}");
        foreach (string file in files)
        {
            string text = FileAccess.GetFileAsString(file);
            Check(!text.Contains("Meadow"), $"{file} names this game's namespace");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"res://[\w./-]+"))
                Check(m.Value.StartsWith(AddonDir), $"{file} refers to {m.Value}, outside the addon");
        }
    }

    [Test("Tuning values convert, compare and parse")]
    private static void TuningValueConversions()
    {
        Check(TuningValues.Convert(1.0, Variant.Type.Int).AsInt64() == 1, "a whole double becomes an int");
        Check(TuningValues.Convert(2.6, Variant.Type.Int).AsInt64() == 3, "a double rounds to an int");
        Check(TuningValues.Convert(true, Variant.Type.Float).AsDouble() == 1.0, "true is 1");
        Check(TuningValues.Convert(0, Variant.Type.Bool).AsBool() == false, "0 is false");
        Check(TuningValues.Convert("#ff0000", Variant.Type.Color).AsColor().IsEqualApprox(Colors.Red), "an HTML colour");
        Check(TuningValues.Convert(new Godot.Collections.Array { 1, 0.5, 0 }, Variant.Type.Vector3).AsVector3().IsEqualApprox(new Vector3(1, 0.5f, 0)), "a list as a Vector3");
        Check(TuningValues.Convert(new Color(0.1f, 0.2f, 0.3f), Variant.Type.Vector3).AsVector3().IsEqualApprox(new Vector3(0.1f, 0.2f, 0.3f)), "a Color as a Vector3");
        Check(TuningValues.Convert("many", Variant.Type.Int).VariantType == Variant.Type.Nil, "a word is no int");
        Check(TuningValues.Convert(new Godot.Collections.Array { 1 }, Variant.Type.Color).VariantType == Variant.Type.Nil, "one number is no colour");

        // A slider writes a float back over the scene's double: still equal.
        Variant scene = 0.1, slider = 0.1f;
        Check(TuningValues.EqualApprox(scene, slider), "a float written back must match its double");
        Check(!TuningValues.EqualApprox(0.1, 0.11), "approximate comparison must still see a real change");
        Variant color = new Color(0.1f, 0.2f, 0.3f), vector = new Vector3(0.1f, 0.2f, 0.3f);
        Check(TuningValues.EqualApprox(color, vector), "a vec3 colour must match the same Color");
        Check(TuningValues.EqualApprox(true, true) && TuningValues.EqualApprox(3, 3), "the same bool or int is unchanged");
        Check(!TuningValues.EqualApprox(3, 4), "a different int is a change");

        Check(TuningValues.ParseNumber(" 1.25 ") == 1.25, "a plain decimal");
        Check(TuningValues.ParseNumber("0,5") == 0.5, "a decimal comma");
        Check(TuningValues.ParseNumber("-3") == -3.0, "a negative whole number");
        Check(TuningValues.ParseNumber(".5") == 0.5, "no leading zero");
        Check(TuningValues.ParseNumber("1e-3") == 0.001, "an exponent");
        foreach (string bad in new[] { "", "  ", "abc", "1.2.3", "NaN", "Infinity", "1,000.5" })
            Check(TuningValues.ParseNumber(bad) == null, $"'{bad}' must be rejected");
    }

    [Test("Tuning slider ranges and choices follow the property hint")]
    private static void TuningHints()
    {
        var hinted = TuningValues.SliderRange(PropertyHint.Range, "0.1, 3.0", 0.4);
        Check(Mathf.IsEqualApprox(hinted.Min, 0.1) && hinted.Max == 3 && hinted.Step > 0 && hinted.Step <= 0.01, $"hint_range ignored: {hinted}");
        var stepped = TuningValues.SliderRange(PropertyHint.Range, "0,1,0.05,or_greater", 0.5);
        Check(stepped.Step == 0.05 && stepped.Max == 1, $"explicit step ignored: {stepped}");
        var free = TuningValues.SliderRange(PropertyHint.None, "", 7);
        Check(free.Min == 0 && free.Max >= 14, $"unhinted range must cover twice the value: {free}");
        var small = TuningValues.SliderRange(PropertyHint.None, "", 0);
        Check(small.Max >= 1, $"unhinted zero must still get a usable range: {small}");
        var negative = TuningValues.SliderRange(PropertyHint.None, "", -2);
        Check(negative.Min <= -4 && negative.Max >= 0, $"negative values need a negative range: {negative}");

        Check(TuningValues.EnumChoices(PropertyHint.Enum, "A,B") is { } plain && plain.Values.SequenceEqual(new long[] { 0, 1 }), "plain enum: index = value");
        Check(TuningValues.EnumChoices(PropertyHint.Enum, "Off:0,Low:5,High") is { } valued
            && valued.Labels.SequenceEqual(new[] { "Off", "Low", "High" }) && valued.Values.SequenceEqual(new long[] { 0, 5, 6 }), "enum with values");
        Check(TuningValues.EnumChoices(PropertyHint.Range, "0,1") == null, "a range is no enum");
    }

    [Test("Tuning specs report unknown keys and wrong types")]
    private static void TuningSpecErrors()
    {
        var errors = new List<string>();
        TuningSpec spec = TuningSpec.Parse("""
            { "tabs": [
                { "title": "A", "sections": [ { "title": "S", "rows": [
                    { "path": "a:b", "lable": "x" },
                    { "path": "c:d", "min": "low", "control": "knob" },
                    { "label": "no path" } ] } ] },
                { "title": "A" } ],
              "presets": [ { "name": "P", "values": { "a:b": 1 } } ] }
            """, errors);
        string all = string.Join("\n", errors);
        Check(all.Contains("unknown key 'lable'"), $"a misspelt key must be reported: {all}");
        Check(all.Contains("'min' must be a number"), $"a wrong type must be reported: {all}");
        Check(all.Contains("'control' must be one of"), $"an unknown control must be reported: {all}");
        Check(all.Contains("'path' is required"), $"a row without a path must be reported: {all}");
        Check(all.Contains("tab title 'A' appears more than once"), $"a duplicate tab must be reported: {all}");
        Check(spec.Rows.Count() == 2 && spec.Presets.Length == 1, "what can be read is kept");
        Check(spec.Rows.First().Label == "a:b", "a row without a label shows its path");

        errors.Clear();
        TuningSpec.Parse("{ not json", errors);
        Check(errors.Count == 1, "broken JSON is one error");
    }

    [Test("Tuning addon demo: paths, defaults, controls, presets, resets and saving")]
    private async Task TuningDemoScene()
    {
        Node demo = GD.Load<PackedScene>($"{AddonDir}/demo/tuning_demo.tscn").Instantiate();
        AddChild(demo);
        var panel = demo.GetNode<TuningPanel>("UI/TuningPanel");
        TuningState state = panel.State;
        var sun = demo.GetNode<DirectionalLight3D>("Sun");
        var env = demo.GetNode<WorldEnvironment>("WorldEnvironment").Environment;
        var mesh = (SphereMesh)demo.GetNode<MeshInstance3D>("Ball").Mesh;
        const string material = "Ball:material_override:shader_parameter/";
        const string density = "WorldEnvironment:environment:fog_density", mode = "WorldEnvironment:environment:fog_mode";
        try
        {
            await NextFrame();
            Check(panel.Problems.Count == 0, string.Join("; ", panel.Problems));

            // Every path form resolves, with the type of its value.
            Check(state.Type("Ball:mesh:radius") == Variant.Type.Float, "a resource's property");
            Check(state.Type(".:SpinDegreesPerSecond") == Variant.Type.Float, "a property of the root's script");
            Check(state.Type(material + "pattern") == Variant.Type.Int && state.Type(material + "rim_light") == Variant.Type.Bool, "uniforms of the auto section");
            Check(state.Type("time:scale") == Variant.Type.Float, "a value bound in code");
            Check(state.Paths.Count(p => p == material + "albedo") == 1, "a uniform placed by hand is not listed again");
            Check(TuningValues.EqualApprox(state.Default(material + "roughness"), 0.45), $"an unset uniform defaults to the shader's value, not {state.Default(material + "roughness")}");

            // Controls: built when the panel opens, with ranges from the hints and the JSON.
            panel.SetOpen(true);
            Check(panel.Problems.Count == 0, string.Join("; ", panel.Problems));
            Label RowLabel(string path) => panel.FindChildren("*", "Label", true, false).OfType<Label>().FirstOrDefault(l => l.TooltipText.EndsWith(path))!;
            HSlider radius = RowLabel("Ball:mesh:radius").GetParent().GetChildren().OfType<HSlider>().First();
            Check(radius.MaxValue == 1.5 && radius.Step == 0.01, "the JSON's range");
            HSlider energy = RowLabel("Sun:light_energy").GetParent().GetChildren().OfType<HSlider>().First();
            Check(energy.MaxValue == 4 && energy.MinValue == 0, "the JSON's max with the hint's min");
            OptionButton pattern = RowLabel(material + "pattern").GetParent().GetChildren().OfType<OptionButton>().First();
            Check(pattern.ItemCount == 3 && pattern.Selected == 1, "a hint_enum uniform is a dropdown");
            Check(RowLabel(material + "albedo").GetParent().GetChildren().OfType<ColorPickerButton>().Any(), "a source_color vec3 is a colour picker");
            Check(RowLabel("Sun:shadow_enabled").GetParent().GetChildren().OfType<CheckBox>().Any(), "a bool is a check box");

            // A "when" row shows only while its condition holds, and the panel rebuilds when it changes.
            Check(RowLabel(density) != null && RowLabel("WorldEnvironment:environment:fog_depth_begin") == null, "distance fog rows only");
            float distanceDensity = env.FogDensity;
            state.Set(mode, 1);
            await NextFrame();
            Check(RowLabel(density) == null && RowLabel("WorldEnvironment:environment:fog_depth_begin") != null, "depth fog rows only");
            // Godot resets the density when the mode is set: back in distance fog, it returns.
            state.Set(mode, 0);
            Check(Mathf.IsEqualApprox(env.FogDensity, distanceDensity), $"the distance fog density came back as {env.FogDensity}");

            // Changes, Copy, saving and reset.
            state.Set("Ball:mesh:radius", 0.8);
            state.Set("Sun:light_color", new Color(1, 0, 0));
            state.Set("time:scale", 0.5);
            Check(mesh.Radius == 0.8f && Engine.TimeScale == 0.5, "values reach their objects");
            string copy = state.CopyText();
            Check(copy.Contains("radius = 0.8") && copy.Contains("time_scale = 0.5") && copy.Contains("light_color = Color(1, 0, 0, 1)"), $"Copy lists the changes:\n{copy}");
            ConfigFile saved = state.ChangedValues();
            Check(saved.GetSectionKeys(TuningState.ValuesSection).Length == 3, $"only the changes are saved: {saved.EncodeToText()}");
            panel.ResetAll();
            Check(mesh.Radius == 0.5f && Engine.TimeScale == 1 && sun.LightColor.IsEqualApprox(Colors.White), "reset all restores the defaults");
            state.ApplyValues(saved);
            Check(mesh.Radius == 0.8f && Engine.TimeScale == 0.5 && sun.LightColor.IsEqualApprox(new Color(1, 0, 0)), "the saved values come back");

            // Presets: JSON values converted to each value's type.
            Check(panel.ApplyPreset("dusk"), "a preset by name, any case");
            Check(sun.LightColor.IsEqualApprox(Color.FromHtml("#ffb070")) && Mathf.IsEqualApprox(sun.LightEnergy, 0.3f), "an HTML colour and a number");
            Check(mesh.Radius == 0.5f, "a preset starts from the defaults");
            panel.ApplyPreset("checker");
            Check(state.Value(material + "pattern").AsInt64() == 2 && state.ResetTarget(material + "pattern").AsInt64() == 2, "a row resets to the preset's value");
            panel.ResetAll();

            // A swapped material is followed: the path is resolved on every access.
            var ball = demo.GetNode<MeshInstance3D>("Ball");
            var swapped = (ShaderMaterial)ball.MaterialOverride.Duplicate();
            ball.MaterialOverride = swapped;
            state.Set(material + "roughness", 0.9);
            Check(TuningValues.EqualApprox(swapped.GetShaderParameter("roughness"), 0.9) && TuningValues.EqualApprox(state.Value(material + "roughness"), 0.9),
                "the row tunes the material the ball has now");

            // The saved file: written on closing, read by LoadSaved, removed once nothing differs.
            panel.Persist = true;
            panel.SavePath = TestSavePath;
            state.Set("Ball:mesh:radius", 0.7);
            panel.SetOpen(false);
            Check(FileAccess.FileExists(TestSavePath), "closing the panel saves the changes");
            panel.ResetAll();
            Check(mesh.Radius == 0.5f, "reset before loading");
            panel.LoadSaved();
            Check(Mathf.IsEqualApprox(mesh.Radius, 0.7f) && TuningValues.EqualApprox(swapped.GetShaderParameter("roughness"), 0.9), "the saved values come back from the file");
            panel.ResetAll();
            panel.Save();
            Check(!FileAccess.FileExists(TestSavePath), "with nothing changed the file is removed");
        }
        finally
        {
            panel.Persist = false;
            if (FileAccess.FileExists(TestSavePath))
                DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(TestSavePath));
            panel.ResetAll();
            Engine.TimeScale = 1;
            RemoveChild(demo);
            demo.Free();
        }
    }
}
