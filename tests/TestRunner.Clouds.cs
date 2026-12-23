using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the SunshineClouds3 settings and the clouds' sky light; marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Cloud seed: 0 is no offset, others deterministic, distinct and in range; seed and coverage clamp")]
    private static void CloudSeedOffset()
    {
        Check(VolumetricClouds3.SeedOffset(0) == Vector2.Zero, "seed 0 must keep the addon's pattern");
        Check(VolumetricClouds3.SeedOffset(7) == VolumetricClouds3.SeedOffset(7), "the same seed must give the same offset");
        // Pinned: the mapping must not drift, or saved seeds would show other skies.
        Vector2 one = VolumetricClouds3.SeedOffset(1);
        Check(one == new Vector2(50767f, 91033f), $"seed 1 must map to (50767, 91033), got {one}");
        var seen = new HashSet<Vector2>();
        for (int seed = 1; seed <= 1000; seed++)
        {
            Vector2 o = VolumetricClouds3.SeedOffset(seed);
            Check(o.X >= 0f && o.X < VolumetricClouds3.SeedRange && o.Y >= 0f && o.Y < VolumetricClouds3.SeedRange,
                $"seed {seed}: offset {o} out of range");
            Check(o.X == MathF.Floor(o.X) && o.Y == MathF.Floor(o.Y), $"seed {seed}: offset {o} not whole metres");
            seen.Add(o);
        }
        Check(seen.Count == 1000, $"seeds 1-1000 must give distinct offsets, got {seen.Count}");
        Check(one.DistanceTo(VolumetricClouds3.SeedOffset(2)) > 1000f, "neighbouring seeds must land far apart");
        Check(VolumetricClouds3.ClampSeed(-5) == 0 && VolumetricClouds3.ClampSeed(VolumetricClouds3.MaxSeed + 1) == VolumetricClouds3.MaxSeed
            && VolumetricClouds3.ClampSeed(12) == 12, "seeds clamp to 0..MaxSeed");
        Check(VolumetricClouds3.ClampCoverage(-1f) == 0f && VolumetricClouds3.ClampCoverage(2f) == 1f
            && VolumetricClouds3.ClampCoverage(float.NaN) == 0f && VolumetricClouds3.ClampCoverage(0.4f) == 0.4f, "coverage clamps to 0..1");
        var clouds = new VolumetricClouds3();
        clouds.Set("meadow.seed", 12);
        Check(clouds.Seed == 12 && clouds.Get("meadow.seed").AsInt32() == 12, "meadow.seed sets and reads the seed");
        clouds.Seed = 99999;
        Check(clouds.Seed == VolumetricClouds3.MaxSeed, "the property clamps");
    }

    [Test("Cloud interlace drops while turning fast, back only after slow for the hold time")]
    private static void TurnInterlaceHysteresis()
    {
        var turn = new TurnInterlace { EnterDegPerSecond = 10f, ExitDegPerSecond = 5f, HoldSeconds = 0.25f };
        const float dt = 1f / 60f;
        Check(!turn.Step(8f, dt), "below the enter speed: not turning");
        Check(turn.Step(20f, dt), "above it: turning");
        Check(turn.Step(0f, dt), "one still mouse frame keeps it");
        Check(turn.Step(7f, dt), "between exit and enter keeps it");
        for (int i = 0; i < 14; i++)
            turn.Step(0f, dt);
        Check(turn.Turning, "slow for under the hold time: still turning");
        Check(turn.Step(30f, dt) && turn.Step(0f, dt), "a new turn restarts the hold");
        for (int i = 0; i < 16; i++)
            turn.Step(0f, dt);
        Check(!turn.Turning, "slow for the hold time: back");
        Check(TurnInterlace.Effective(8, 4, true) == 4 && TurnInterlace.Effective(8, 4, false) == 8, "4 while turning, 8 else");
        Check(TurnInterlace.Effective(2, 4, true) == 2 && TurnInterlace.Effective(8, 0, true) == 8, "never above the base; 0 = off");
    }

    [Test("SunshineClouds3 settings we change name properties of the vendored addon")]
    private static void Volumetric3DefaultsNameAddonSettings()
    {
        // Guards updates of addons/SunshineClouds3: a renamed setting would silently do nothing
        // (its own atmosphere back on over our sky, say).
        var names = new Dictionary<string, HashSet<string>>();
        foreach (string key in VolumetricClouds3.OurDefaults.Keys)
        {
            var (script, property) = VolumetricClouds3.Target(key);
            if (!names.TryGetValue(script, out var declared))
            {
                declared = new HashSet<string>();
                foreach (Godot.Collections.Dictionary p in GD.Load<Script>(script).GetScriptPropertyList())
                    declared.Add(p["name"].AsString());
                names[script] = declared;
            }
            Check(declared.Contains(property), $"'{key}': {script} has no property '{property}'");
        }
    }

    [Test("SunshineClouds3 rows name settings of the vendored addon, defaults as the clouds start")]
    private static void Clouds3RowsNameAddonSettings()
    {
        // A renamed setting would silently do nothing; a default that differs from the start
        // value would show a fresh row as changed.
        string prefix = GameTuningPanel.Clouds3Scheme + ":";
        var rows = GameTuningSpec().PlacedPaths.Where(p => p.StartsWith(prefix)).ToList();
        Check(rows.Count > 0, "no SunshineClouds3 rows");
        var clouds = new VolumetricClouds3();
        foreach (string row in rows)
        {
            string key = row[prefix.Length..];
            Variant @default = VolumetricClouds3.Default(key);
            Check(@default.VariantType != Variant.Type.Nil, $"'{key}' names no SunshineClouds3 setting");
            if (!key.StartsWith("meadow."))
            {
                var (script, property) = VolumetricClouds3.Target(key);
                bool declared = false;
                foreach (Godot.Collections.Dictionary p in GD.Load<Script>(script).GetScriptPropertyList())
                    declared |= p["name"].AsString() == property;
                Check(declared, $"'{key}': {script} has no property '{property}'");
            }
            Check(clouds.Get(key).Equals(@default), $"'{key}': starts at {clouds.Get(key)}, default {@default}");
        }
    }

    [Test("The clouds' base height comes from their settings; without clouds it is the addon's default")]
    private static void CloudBaseHeight()
    {
        var layer = GD.Load<GDScript>("res://addons/SunshineClouds3/Resources/CloudLayer.gd").New().AsGodotObject();
        Check(layer.Get("cloud_floor").AsSingle() == AtmosphereLutKernels.CloudHeightKm * 1000f, "CloudLayer.gd's cloud_floor changed: update AtmosphereLutKernels.CloudHeightKm");
        var clouds = new VolumetricClouds3();
        Check(clouds.BaseKm == AtmosphereLutKernels.CloudHeightKm, $"the default base is the same, got {clouds.BaseKm}");
        clouds.Set("layer.cloud_floor", 3000f);
        clouds.Set("cloud_scale", 0.5f);
        Check(Mathf.IsEqualApprox(clouds.BaseKm, 1.5f), $"3000 m at scale 0.5 is 1.5 km, got {clouds.BaseKm}");
    }

    [Test("Cloud sky light mirrors sky_haze.gdshaderinc and SunshineClouds3's fallback sky light")]
    private static void CloudSkyLightMirrorsShaders()
    {
        // CloudSkyLight, AtmosphereSkyLight and VolumetricClouds3 copy these: a change here must go there too.
        string common = FileAccess.GetFileAsString("res://shaders/sky_haze.gdshaderinc");
        string resolve = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Resolve.glsl");
        Check(common.Contains("pow(max(dot(normalize(dir.xz + vec2(1e-4)), normalize(sun_dir.xz + vec2(1e-4))), 0.0), 2.0)")
            && common.Contains(FormattableString.Invariant($"sun_side * {CloudSkyLight.SunsetShare:0.0#}")), "sky_horizon_of() changed: update CloudSkyLight.SunsetShare");
        Vector3 f = VolumetricClouds3.FallbackSkyFraction;
        Check(resolve.Contains(FormattableString.Invariant($"vec3({f.X:0.0#}, {f.Y:0.0#}, {f.Z:0.0#})")), "SunshineClouds3's fallback sky light changed: update VolumetricClouds3.FallbackSkyFraction");
    }

    [Test("The clouds' uniform blocks: std140 offsets match the noted ones and SunshineClouds3.gd's sizes")]
    private static void CloudBlockLayouts()
    {
        // SunshineClouds3.gd writes these blocks byte by byte at the offsets the comments note.
        string glsl = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Common.glslinc");
        string addon = FileAccess.GetFileAsString("res://addons/SunshineClouds3/SunshineClouds3.gd");
        int Constant(string name)
        {
            Match m = Regex.Match(addon, $@"^const {name} := (\d+)", RegexOptions.Multiline);
            Check(m.Success, $"SunshineClouds3.gd has no {name}");
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }
        foreach (string name in new[] { "MAX_LAYERS", "MAX_DIRECTIONAL_LIGHTS" })
            Check(glsl.Contains($"#define {name} {Constant(name)}\n"), $"{name} differs between the shader and SunshineClouds3.gd");
        foreach (var (block, constant, fewest) in new[] { ("uniform Params", "PARAMS_BYTES", 50), ("struct CloudLayer", "LAYER_BYTES", 20), ("uniform Shadow", "SHADOW_BYTES", 10) })
        {
            var (fields, bytes) = BlockFields(glsl, block, Constant);
            Check(fields.Count >= fewest, $"{block}: only {fields.Count} fields found");
            foreach (var (field, offset, noted) in fields)
                Check(offset == noted, $"{block}: {field} is at {offset}, noted {noted}");
            Check(bytes == Constant(constant), $"{block} is {bytes} bytes, {constant} says {Constant(constant)}");
        }
        // The light grid's and the bounced light's push constants (std430, the same as std140 for their fields).
        const string compute = "res://addons/SunshineClouds3/Compute/SunshineClouds3";
        foreach (var (file, block, constant, fewest) in new[] { ("Raymarch.glsl", "uniform BakeConstants", "LIGHT_CACHE_BYTES", 6), ("BouncedLight.glsl", "uniform GatherConstants", "BOUNCED_LIGHT_BYTES", 2) })
        {
            var (fields, bytes) = BlockFields(FileAccess.GetFileAsString(compute + file), block, Constant);
            Check(fields.Count == fewest && fields.All(f => f.Offset == f.Noted), $"{block}: an offset differs from the one noted, or a field is missing");
            Check(bytes == Constant(constant), $"{block} is {bytes} bytes, {constant} says {Constant(constant)}");
        }
        Check(glsl.Contains("vec4 bounced_light; // 592") && addon.Contains("params_bytes.encode_float(592, bounced_light)"), "the bounced light's strength is written elsewhere than the shader reads it");
    }

    /// <summary>The fields of a GLSL block with their std140 offset (<see cref="Std140"/>) and the one its comment notes
    /// (`// 60, ...`; -1 without), and its size.</summary>
    private static (List<(string Name, int Offset, int Noted)> Fields, int Bytes) BlockFields(string glsl, string block, Func<string, int> constant)
    {
        var types = new List<string>();
        var fields = new List<(string Name, int First, int Noted)>(); // First: its index in types
        string body = Regex.Match(glsl, Regex.Escape(block) + @" \{\n(.*?)\n\}", RegexOptions.Singleline).Groups[1].Value;
        foreach (string line in body.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("//")))
        {
            Match m = Regex.Match(line, @"^(\w+) (\w+)(?:\[([^\]]+)\])?;(?: // (\d+))?");
            string type = m.Groups[1].Value;
            int count = !m.Groups[3].Success ? 1
                : m.Groups[3].Value.Split('*').Aggregate(1, (n, factor) => n * (int.TryParse(factor, out int f) ? f : constant(factor.Trim())));
            // An array of vec4 and a matrix lie like as many vec4; other arrays (padded elements) are not used here.
            Check(m.Success && (count == 1 || type == "vec4"), $"{block}: cannot read '{line}'");
            fields.Add((m.Groups[2].Value, types.Count, m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : -1));
            if (type == "mat4")
                (type, count) = ("vec4", 4);
            types.AddRange(Enumerable.Repeat(type, count));
        }
        var (offsets, size) = Std140.Layout(types.ToArray());
        return (fields.ConvertAll(f => (f.Name, offsets[f.First], f.Noted)), size);
    }

    [Test("The clouds' resolve and the scene shaders haze through the one aerial lookup")]
    private static void CloudHazeSharesSceneHaze()
    {
        // The numbers: TestRunner.Haze.cs, which runs host_haze() and SCENE_HAZE_OUTPUT. Here only that they are what is used.
        const string compute = "res://addons/SunshineClouds3/Compute/SunshineClouds3";
        string resolve = FileAccess.GetFileAsString(compute + "Resolve.glsl");
        string common = FileAccess.GetFileAsString(compute + "Common.glslinc");
        string addon = FileAccess.GetFileAsString("res://addons/SunshineClouds3/SunshineClouds3.gd");
        Check(resolve.Contains("#include \"../../../shaders/aerial_lookup.gdshaderinc\"") && resolve.Contains("cloud_color = host_haze("), "the resolve must haze the clouds with host_haze()");
        foreach (string file in new[] { compute + "HostHaze.glslinc", "res://shaders/aerial.gdshaderinc" })
            Check(FileAccess.GetFileAsString(file).Contains("aerial_lookup("), $"{file} must call aerial_lookup()");
        Check(FileAccess.GetFileAsString("res://shaders/haze.gdshaderinc").Contains("aerial_perspective_rgb("), "haze.gdshaderinc must write the aerial perspective");
        // Params: the sky's two vec4s at 512, the light grid's two at 608, the froxels' matrix and two vec4s at 640, the buffer 736 bytes.
        Check(common.Contains("vec4 aerial_sun; // 512") && common.Contains("vec4 aerial_moon; // 528") && common.Contains("vec4 low_sun; // 544") && common.Contains("vec4 droplet; // 560")
            && common.Contains("vec4 light_cache_origin; // 608") && common.Contains("mat4 aerial_view_proj; // 640")
            && common.Contains("vec4 aerial_extinction; // 720") && addon.Contains("const PARAMS_BYTES := 736"),
            "the haze's Params layout changed: update SunshineClouds3.gd and VolumetricClouds3.SetAerial");
        foreach (string shader in new[] { "terrain", "grass", "grass_cards", "boulder", "fade_ball" })
            Check(FileAccess.GetFileAsString($"res://shaders/{shader}.gdshader").Contains("SCENE_HAZE_OUTPUT;"), $"{shader}.gdshader must write the shared haze");
    }

    [Test("The clouds' plain raymarch carries no light grid code")]
    private static void LightGridBehindDefine()
    {
        // As a runtime branch the grid cost the march 0.018 ms while off: it belongs behind LIGHT_GRID.
        string raymarch = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Raymarch.glsl");
        string plain = System.Text.RegularExpressions.Regex.Replace(raymarch, @"#(ifdef (LIGHT_(GRID|CACHE_BAKE)|BOUNCED_LIGHT)|if defined\(LIGHT_GRID\) \|\| defined\(BOUNCED_LIGHT\))\n.*?#endif\n", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        Check(raymarch.Contains("light_cache_texture") && raymarch.Contains("raymarch_msaa_light_grid = "), "the light grid's raymarch versions are gone");
        Check(!plain.Contains("light_cache_") && !plain.Contains("params.light_cache"), "light grid code outside LIGHT_GRID slows the default clouds");
        Check(raymarch.Contains("bounced_light_texture") && raymarch.Contains("raymarch_msaa_bounced = ") && !plain.Contains("bounced_light_texture") && !plain.Contains("params.bounced_light"), "the bounced light belongs behind BOUNCED_LIGHT");
        Check(VolumetricClouds3.Default(VolumetricClouds3.BouncedLightKey).AsSingle() == 0f, "the bounced light is off by default: the plain raymarch");
    }

    [Test("The light grid's sun path grows as the sun sinks, its corner stays on the world's voxels, and jumps rebake it")]
    private static void LightGridPlan()
    {
        var effect = GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3.gd");
        float Path(float degrees) => effect.Call("light_grid_path", 2000f, 16000f, Mathf.Sin(Mathf.DegToRad(degrees))).AsSingle();
        Check(Mathf.IsEqualApprox(Path(90f), 2000f), $"an overhead sun keeps the march's 2 km, got {Path(90f)}");
        Check(Mathf.IsEqualApprox(Path(2f), 16000f) && Mathf.IsEqualApprox(Path(-5f), 16000f), "a low or set sun takes the longest path");
        for (float d = 89f; d >= -5f; d -= 1f)
            Check(Path(d) >= Path(d + 1f), $"the path must not shrink as the sun sinks ({d} degrees)");
        Check(effect.Call("light_grid_path", 2000f, 1000f, 0.05f).AsSingle() == 2000f, "never shorter than the march");

        const float voxel = 320f, span = 81920f;
        Vector3 Corner(Vector3 camera, Vector3 lattice) => effect.Call("light_grid_corner", camera, voxel, span, lattice, 1700f).AsVector3();
        var camera = new Vector3(1030f, 60f, -470f);
        Vector3 corner = Corner(camera, Vector3.Zero);
        Vector3 centre = corner + new Vector3(span / 2f, 0f, span / 2f);
        Check(Mathf.Abs(centre.X - camera.X) <= voxel / 2f && Mathf.Abs(centre.Z - camera.Z) <= voxel / 2f && corner.Y == 1700f, $"the camera must be in the middle, centre {centre}");
        Check(Corner(camera + new Vector3(20f, 5f, 20f), Vector3.Zero) == corner, "a small step must not move the grid");
        // An origin shift of 256 m quanta is no whole number of voxels: the lattice takes up the rest.
        var shift = new Vector3(1024f, 0f, -256f);
        Vector3 lattice = new(Mathf.PosMod(-shift.X, voxel), 0f, Mathf.PosMod(-shift.Z, voxel));
        Check(Corner(camera - shift, lattice).IsEqualApprox(corner - shift), "an origin shift must leave the voxels where they were in the world");

        bool Stale(Vector3 moved, float degrees) => effect.Call("light_grid_stale", corner, corner + moved, voxel, Vector3.Right, Vector3.Right.Rotated(Vector3.Up, Mathf.DegToRad(degrees))).AsBool();
        Check(!Stale(new Vector3(voxel, 0f, 0f), 1f), "a walk and a running day rebake over several frames");
        Check(Stale(Vector3.Zero, 5f) && Stale(new Vector3(0f, 0f, 20f * voxel), 0f), "a sun jump or a teleport rebakes at once");
    }

    [Test("An origin shift is no wind to the clouds' reprojection: the driver's noise offsets give the wind's step alone")]
    private static void OriginShiftIsNoWind()
    {
        var effect = GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3.gd");
        // The effect frees GPU resources as it goes, so every reference is disposed here, not on the finalizer's thread.
        using Variant made = effect.New();
        using var clouds = (Resource)made.AsGodotObject();
        var driver = (Node)GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3Driver.gd").New().AsGodotObject();
        try
        {
            var layer = (Resource)clouds.Get("layers").AsGodotArray()[0];
            layer.Set("evolution_wind_speed", 1f);
            driver.Set("clouds_resource", made);
            float scale = clouds.Get("cloud_scale").AsSingle(), tile = layer.Get("noise_scale").AsSingle() * scale;
            var direction = new Vector3(0.6f, 0f, -0.8f);
            foreach (float seconds in new[] { 0f, 1f / 60f })
            {
                Vector3 wind = direction * seconds * scale * layer.Get("base_wind_speed").AsSingle();
                Vector3 origin = new(300f, 0f, -700f); // a seed's offset
                foreach (Vector3 shift in new Vector3[] { new(0f, 0f, 0f), new(1024f, 0f, 0f), new(-1024f, 0f, 0f), new(0f, 0f, 1024f), new(0f, 0f, -1024f), new(256f, 0f, -100096f) })
                {
                    driver.Set("origin_offset", origin);
                    driver.Call("_move_layers", direction, 0f);
                    Vector3 before = layer.Get("noise_offset").AsVector3();
                    origin -= shift;
                    driver.Set("origin_offset", origin);
                    driver.Call("_move_layers", direction, seconds);
                    Vector3 delta = effect.Call("noise_wind_delta", layer.Get("noise_offset"), before, shift, tile).AsVector3();
                    Check(delta.DistanceTo(wind) < 0.05f, $"shift {shift}, {seconds:0.000} s: the noise moved {wind} with the wind, the reprojection got {delta}");
                }
            }
        }
        finally
        {
            driver.Free();
        }
    }

    [Test("The cloud shapes' frame drifts with the base noise and never jumps where the noise wraps to its tile")]
    private static void CloudShapeFrameNeverWraps()
    {
        using Variant made = GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3.gd").New(); // disposed here, as above
        using var clouds = (Resource)made.AsGodotObject();
        var driver = (Node)GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3Driver.gd").New().AsGodotObject();
        try
        {
            var layer = (Resource)clouds.Get("layers").AsGodotArray()[0];
            driver.Set("clouds_resource", made);
            Vector3 Shape() => layer.Get("shape_offset").AsVector3();
            Vector3 Noise() => layer.Get("noise_offset").AsVector3();
            Vector2 seed = VolumetricClouds3.SeedOffset(542);
            var origin = new Vector3(seed.X, 0f, seed.Y);
            driver.Set("origin_offset", origin);
            driver.Call("_move_layers", Vector3.Right, 0f);
            Check(Shape() == Noise(), "before the first wrap it is the base noise's offset, so the evolution's cells stay where they were");
            // Minutes at a time over three tiles, one axis against the wind, with a floating-origin shift now and then.
            var direction = new Vector3(0.8f, 0f, -0.6f);
            const float seconds = 0.5f; // of the driver's wind time: 500 m
            Vector3 step = direction * seconds * layer.Get("base_wind_speed").AsSingle() * clouds.Get("cloud_scale").AsSingle();
            bool wrapped = false;
            for (int i = 0; i < 120; i++)
            {
                Vector3 before = Shape(), noiseBefore = Noise();
                Vector3 shift = i % 7 == 3 ? new Vector3(1024f, 0f, -256f) : Vector3.Zero;
                origin -= shift;
                driver.Set("origin_offset", origin);
                driver.Call("_move_layers", direction, seconds);
                Check((Shape() - before + shift).DistanceTo(step) < 0.1f, $"step {i}: moved {Shape() - before + shift}, the wind {step}");
                wrapped |= (Noise() - noiseBefore + shift).DistanceTo(step) > 1000f;
            }
            Check(wrapped, "the test must run past a wrap of the base noise");
        }
        finally
        {
            driver.Free();
        }
    }

    [Test("Cloud speeds: drift 20 to 100 m/s and morphing 4 to 20 from no wind to the strongest, even in between; an old saved drift is left alone")]
    private static void CloudSpeedsInWind()
    {
        var clouds = new VolumetricClouds3();
        foreach (var (wind, drift, morph) in new[] { (0f, 20f, 4f), (1.5f, 60f, 12f), (3f, 100f, 20f), (9f, 100f, 20f) })
        {
            clouds.WindStrength = wind;
            Check(Mathf.IsEqualApprox(clouds.DriftSpeed, drift) && Mathf.IsEqualApprox(clouds.MorphSpeed, morph), $"wind {wind}: {clouds.DriftSpeed} m/s, x{clouds.MorphSpeed}");
        }
        clouds.Set("meadow.drift_wind_factor", 1f);
        Check(clouds.DriftSpeed == 20f, "factor 1: the wind doesn't matter");
        clouds.Set("meadow.drift_base", -1f);
        Check(clouds.DriftSpeed < 0f, "negative: the addon's own wind");
        // F7 has no row for the old key, so a file with it loads and the value goes.
        Check(VolumetricClouds3.Default("meadow.drift_speed").VariantType == Variant.Type.Nil, "the old key names nothing");
    }

    [Test("Cloud morphing: its speed changes the shapes alone, not where the clouds are, without a jump at a change, a wrap or an origin shift")]
    private static void CloudMorphSpeed()
    {
        using Variant made = GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3.gd").New(); // disposed here, as above
        using var clouds = (Resource)made.AsGodotObject();
        var driver = (Node)GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3Driver.gd").New().AsGodotObject();
        try
        {
            var layer = (Resource)clouds.Get("layers").AsGodotArray()[0];
            foreach (string key in new[] { "coverage_wind_speed", "evolution_wind_speed", "evolution_angle" })
                layer.Set(key, VolumetricClouds3.Default("layer." + key));
            driver.Set("clouds_resource", made);
            float evolutionTile = layer.Get("coverage_noise_scale").AsSingle() * 0.83f, detailTile = layer.Get("detail_noise_scale").AsSingle();
            var direction = new Vector3(0.6f, 0f, -0.8f);
            var origin = new Vector3(300f, 0f, -700f);
            static float Wrapped(float d, float tile) => d - Mathf.Round(d / tile) * tile;
            Vector2 Frame(Vector3 p) => driver.Call("_evolution_frame", p).AsVector2();
            // What one step moves: the base noise, the second read, the detail (less the origin's shift and the wraps), the clock.
            (Vector3 Base, Vector2 Second, Vector3 Detail, float Clock) Step(float drift, float morph, float seconds, Vector3 shift)
            {
                Vector3 noise = layer.Get("shape_offset").AsVector3(), detail = layer.Get("detail_noise_offset").AsVector3();
                Vector2 second = layer.Get("evolution_offset").AsVector2();
                float clock = layer.Get("evolution_drift").AsSingle();
                origin -= shift;
                driver.Set("origin_offset", origin);
                var (shapes, details) = VolumetricClouds3.EvolutionSpeeds(drift, morph);
                driver.Set("evolution_speed", shapes);
                driver.Set("detail_evolution_speed", details);
                driver.Call("_move_layers", direction, drift / 1000f * seconds, Vector3.Zero, seconds);
                Vector3 d = layer.Get("detail_noise_offset").AsVector3() - detail + shift;
                Vector2 e = layer.Get("evolution_offset").AsVector2() - second + Frame(shift);
                return (layer.Get("shape_offset").AsVector3() - noise + shift, new Vector2(Wrapped(e.X, evolutionTile), Wrapped(e.Y, evolutionTile)),
                    new Vector3(Wrapped(d.X, detailTile), Wrapped(d.Y, detailTile), Wrapped(d.Z, detailTile)), layer.Get("evolution_drift").AsSingle() - clock);
            }
            driver.Set("origin_offset", origin);
            driver.Call("_move_layers", direction, 0f);

            // At the drift it was tuned at, 1 is what following the wind gave.
            driver.Set("evolution_speed", -1f);
            driver.Set("detail_evolution_speed", -1f);
            Vector2 at = layer.Get("evolution_offset").AsVector2();
            Vector3 detailAt = layer.Get("detail_noise_offset").AsVector3();
            driver.Call("_move_layers", direction, 0.08f, Vector3.Zero, 10f);
            Vector2 followed = layer.Get("evolution_offset").AsVector2() - at;
            Vector3 detailFollowed = layer.Get("detail_noise_offset").AsVector3() - detailAt;
            var own = Step(VolumetricClouds3.MorphUnit, 1f, 10f, Vector3.Zero);
            var off = own.Second - followed;
            Check(new Vector2(Wrapped(off.X, evolutionTile), Wrapped(off.Y, evolutionTile)).Length() < 0.05f, $"1 is the speed as it was: {own.Second} vs {followed}");
            var offDetail = own.Detail - detailFollowed;
            Check(Mathf.Abs(Wrapped(offDetail.X, detailTile)) + Mathf.Abs(Wrapped(offDetail.Y, detailTile)) + Mathf.Abs(Wrapped(offDetail.Z, detailTile)) < 0.05f, "and the detail's");

            var still = Step(15f, 0f, 1f, Vector3.Zero);
            Check(still.Second.DistanceTo(Frame(still.Base)) < 0.05f && still.Detail.DistanceTo(still.Base) < 0.05f && still.Clock == 0f, $"at 0 all of it moves as one: {still}");
            var calm = Step(0f, 4f, 1f, Vector3.Zero);
            Check(calm.Base == Vector3.Zero && Mathf.Abs(calm.Clock - 32f) < 0.05f && calm.Second.Length() > 10f, $"without drift the clouds still change, in place: {calm}");
            Check(Step(15f, 4f, 0f, Vector3.Zero) is { Clock: 0f } frozen && frozen.Second.Length() < 0.02f && frozen.Detail.Length() < 0.02f, "frozen time changes nothing");

            // Hours of it, the speed dragged about, with origin shifts and wraps: every step as long as its speeds say.
            float shapeShare = (new Vector2(0.6f * Mathf.Cos(Mathf.DegToRad(40f)) - 1f, 0.6f * Mathf.Sin(Mathf.DegToRad(40f)))).Length();
            for (int i = 0; i < 400; i++)
            {
                float morph = i % 21, seconds = 20f;
                var step = Step(15f, morph, seconds, i % 7 == 3 ? new Vector3(1024f, 0f, -256f) : Vector3.Zero);
                Check(step.Base.DistanceTo(direction * 15f * seconds) < 0.1f, $"step {i}: the field moves with the drift alone, got {step.Base}");
                Check(Mathf.Abs((step.Second - Frame(step.Base)).Length() - shapeShare * 8f * morph * seconds) < 0.5f, $"step {i} at {morph}: the second read moved {step.Second}");
            }
        }
        finally
        {
            driver.Free();
        }
    }

    [Test("Cloud repeat: the upright noise repeats after a tile, the tilted one not within 60 km, with the same mean and fixed to the clouds")]
    private static void CloudRepeatBreak()
    {
        var effect = GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3.gd");
        const float tile = 16592f;
        Vector4[] Rows(float amount, Vector3 offset) => effect.Call("tilted_noise_rows", amount, offset, tile).AsGodotArray<Vector4>().ToArray();
        static Vector3 Uv(Vector4[] rows, Vector3 p) => new(rows[0].Dot(new Vector4(p.X, p.Y, p.Z, 1f)), rows[1].Dot(new Vector4(p.X, p.Y, p.Z, 1f)), rows[2].Dot(new Vector4(p.X, p.Y, p.Z, 1f)));
        // Metres from the same place in the endlessly repeated noise.
        static float Off(Vector3 uv) => (uv - uv.Round()).Length() * tile;

        // The shortest level shift that brings the noise back to within 1 km: around every whole number of tiles, turned back to the world.
        float Repeat(float amount)
        {
            Vector4[] rows = Rows(amount, Vector3.Zero);
            var turn = new Basis(new Vector3(rows[0].X, rows[1].X, rows[2].X), new Vector3(rows[0].Y, rows[1].Y, rows[2].Y), new Vector3(rows[0].Z, rows[1].Z, rows[2].Z));
            Basis back = turn.Inverse();
            float nearest = float.MaxValue;
            for (int x = -7; x <= 7; x++)
                for (int y = -7; y <= 7; y++)
                    for (int z = -7; z <= 7; z++)
                    {
                        Vector3 shift = back * new Vector3(x, y, z);
                        if ((x, y, z) != (0, 0, 0) && Mathf.Abs(shift.Y) < 1000f)
                            nearest = Mathf.Min(nearest, new Vector2(shift.X, shift.Z).Length());
                    }
            return nearest;
        }
        Check(Mathf.Abs(Repeat(0f) - tile) < 1f, $"upright it repeats after a tile, got {Repeat(0f)}");
        Check(Repeat(1f) > 60000f, $"tilted it must not come back within 60 km, got {Repeat(1f)}");

        // It stays put relative to the clouds: a point that moves with the offset (drift, seed, origin shift) reads the same noise.
        var p = new Vector3(5200f, 3100f, -20100f);
        Vector3 at = Uv(Rows(1f, Vector3.Zero), p);
        foreach (Vector3 move in new Vector3[] { new(1024f, 0f, -256f), new(50767f, 0f, 91033f), new(-tile, 0f, 0f), new(400000f, 0f, 300000f) })
            Check(Off(Uv(Rows(1f, move), p + move) - at) < 1f, $"moved by {move}: {Off(Uv(Rows(1f, move), p + move) - at)} m off");

        // As much cloud: the bias makes up for the mean of the slab an upright layer cuts out of the noise (weighted to its
        // thick lower part, 2 to 5.5 km).
        var noise = GD.Load<ImageTexture3D>("res://addons/SunshineClouds3/Compute/NoiseTextures/NoiseComposite.res");
        using var slices = new System.Collections.Generic.List<Image>(noise.GetData()).GetEnumerator();
        double all = 0, slab = 0;
        int rowsInSlab = 0, count = 0, size = noise.GetHeight();
        while (slices.MoveNext())
        {
            byte[] bytes = slices.Current.GetData();
            count++;
            for (int y = 0; y < size; y++)
            {
                double row = 0;
                for (int x = 0; x < size; x++)
                    row += bytes[y * size + x] / 255.0;
                all += row;
                float height = (y + 0.5f) / size * tile;
                if (height > 2000f && height < 5500f)
                {
                    slab += row;
                    rowsInSlab++;
                }
            }
        }
        double gap = slab / (rowsInSlab * size) - all / ((double)count * size * size);
        double bias = effect.GetScriptConstantMap()["REPEAT_BREAK_BIAS"].AsDouble();
        Check(Math.Abs(gap - bias) < 0.003, $"the slab is {gap:0.0000} above the noise's mean, the bias {bias:0.0000}: measure it again");
    }

    [Test("The cloud detail's third octave turns by whole tiles, so the detail's drift wraps without a jump")]
    private static void OctaveWarpKeepsTiles()
    {
        string raymarch = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Raymarch.glsl");
        var match = System.Text.RegularExpressions.Regex.Match(raymarch, @"OCTAVE_WARP_TURN = mat3\(([^)]*)\)");
        Check(match.Success, "OCTAVE_WARP_TURN is gone");
        float[] m = match.Groups[1].Value.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Check(m.Length == 9 && m.All(v => v == MathF.Round(v)), "its entries must be whole numbers, or a wrap of the detail's offset would jump");
        Vector3 x = new(m[0], m[1], m[2]), y = new(m[3], m[4], m[5]), z = new(m[6], m[7], m[8]);
        Check(x.Dot(y) == 0f && y.Dot(z) == 0f && z.Dot(x) == 0f && x.Length() == 3f && y.Length() == 3f && z.Length() == 3f,
            "it must be a rotation times 3, or the octave is squashed");
    }

    [Test("An origin shift takes the cloud shadow map's light space along: the ground keeps its shadows until the next render")]
    private static void OriginShiftKeepsCloudShadows()
    {
        using Variant made = GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3.gd").New(); // disposed here, as above
        using var clouds = (Resource)made.AsGodotObject();
        const float extent = 40000f;
        clouds.Set("meadow_shadow_extent", extent);
        clouds.Set("meadow_shadow_world_to_light", new Transform3D(Basis.LookingAt(new Vector3(-0.5f, -0.4f, 0.3f), Vector3.Up), Vector3.Zero).AffineInverse());
        var p = new Vector3(37f, 12f, -210f);
        Vector2 Uv(Vector3 at) => CloudShadows.AddonUv(clouds.Get("meadow_shadow_world_to_light").AsTransform3D(), extent, at);
        Vector2 before = Uv(p);
        var moved = Vector3.Zero;
        foreach (Vector3 shift in new Vector3[] { new(1024f, 0f, 0f), new(0f, 0f, -1024f), new(-256f, 0f, 2048f) })
        {
            clouds.Call("add_origin_shift", shift);
            moved += shift;
            Check(Uv(p - moved).DistanceTo(before) < 1e-5f, $"shifted by {moved}: the same ground reads {Uv(p - moved)}, was {before}");
        }
    }

    [Test("The cloud shadow map's next key lies where the last did: over an origin shift, and under the camera as the sun moves")]
    private static void OriginShiftKeepsShadowKeys()
    {
        using Variant made = GD.Load<GDScript>("res://addons/SunshineClouds3/SunshineClouds3.gd").New(); // disposed here, as above
        using var clouds = (Resource)made.AsGodotObject();
        const float extent = 40000f;
        static Transform3D Fresh(Vector3 toSun) => new Transform3D(Basis.LookingAt(-toSun, Vector3.Up), Vector3.Zero).AffineInverse();
        Transform3D Next(Transform3D fresh, Transform3D last, Vector3 camera) => clouds.Call("carried_light_space", fresh, last, camera, extent).AsTransform3D();
        static float Texels(Vector2 a, Vector2 b)
        {
            Vector2 d = a - b; // the map repeats
            return new Vector2(d.X - Mathf.Round(d.X), d.Y - Mathf.Round(d.Y)).Length() * 512f;
        }
        var toSun = new Vector3(0.5f, 0.4f, -0.3f).Normalized();
        Transform3D space = Fresh(toSun);
        Check(Next(space, space, new Vector3(300f, 2f, 40f)) == space, "a still sun and no shift: the same space");
        var ground = new Vector3(5300f, 12f, -2100f);
        Vector2 at = CloudShadows.AddonUv(space, extent, ground);
        // A long walk: 60 shifts one way, a key after each.
        for (int i = 0; i < 60; i++)
        {
            var shift = new Vector3(1024f, 0f, -512f);
            ground -= shift;
            space = Next(Fresh(toSun), space.TranslatedLocal(shift), Vector3.Zero);
            float off = Texels(CloudShadows.AddonUv(space, extent, ground), at);
            Check(off < 0.02f, $"shift {i}: the same ground lies {off} texels off");
        }
        Check(Mathf.Abs(space.Origin.X) <= extent / 2f && Mathf.Abs(space.Origin.Y) <= extent / 2f, "the offset must stay within the map");
        // The sun moves on by 0.3 degrees: the camera's place stays, wherever the shifts have led.
        var camera = new Vector3(700f, 2f, -400f);
        Transform3D turned = Next(Fresh(toSun.Rotated(Vector3.Up, 0.005f)), space, camera);
        float moved = Texels(CloudShadows.AddonUv(turned, extent, camera), CloudShadows.AddonUv(space, extent, camera));
        Check(moved < 0.02f, $"the sun moved: the map slid by {moved} texels under the camera");
    }

    [Test("The clouds' history starts anew when the moon is set to new or full, not as a day runs")]
    private static void CloudHistoryLightJump()
    {
        // Energies of a December night at 23 h: the moon's light and the sky's.
        Check(VolumetricClouds3.LightJumped(0.075f, 0f, 0.055f) && VolumetricClouds3.LightJumped(0f, 0.075f, 0.075f), "the moon's light goes or comes");
        Check(VolumetricClouds3.LightJumped(0.055f, 0.116f, 0f), "the sky's light as the eyes adapt");
        Check(!VolumetricClouds3.LightJumped(0.0125f, 0.0041f, 0.28f), "sunset on a one-minute day: the disk's last light under a bright sky");
        Vector3 At(double hours) => SolarPosition.Direction((float)hours, 6f, 52f);
        double shortest = DayClock.Advance(20.3, 1.0 / 30.0, DayClock.MinDayMinutes);
        Check(VolumetricClouds3.FastDayWeight(360f / 3600f) == 0f && VolumetricClouds3.FastDayWeight(360f / 360f) is > 0.4f and < 0.6f,
            "the history shortens in a day of seconds, not in one of a minute (60 fps)");
        Check(VolumetricClouds3.SunRanOn(At(20.3), At(shortest)), "a frame of the shortest day at 30 fps is no jump");
        Check(!VolumetricClouds3.SunRanOn(At(20.3), At(20.3)) && !VolumetricClouds3.SunRanOn(At(13.0), At(20.3)), "a still sun (a new moon's age) or another hour is");
        Check(!VolumetricClouds3.LightJumped(1f, 0.6f, 0f) && !VolumetricClouds3.LightJumped(0.002f, 0f, 0f), "small steps and next to no light");
    }

    [Test("SunshineClouds3's ambient is our sky's light in scene units")]
    private static void Volumetric3AmbientFromSky()
    {
        var light = new CloudSkyLight(new Vector3(0.1f, 0.2f, 0.4f), new Vector3(0.05f, 0.06f, 0.02f));
        var solar = new Vector3(1.474f, 1.8504f, 1.91198f);
        var (ambient, ground, energy) = VolumetricClouds3.AddonAmbient(light, solar, 2f);
        // The resolve: ambient_color × energy × solar × radiance_scale (1) × FallbackSkyFraction.
        Vector3 basis = solar * VolumetricClouds3.FallbackSkyFraction * energy;
        Vector3 sky = new Vector3(ambient.R, ambient.G, ambient.B) * basis;
        Vector3 below = new Vector3(ground.R, ground.G, ground.B) * basis;
        Check(sky.IsEqualApprox(light.Above * 2f) && below.IsEqualApprox(light.Ground * 2f), $"the resolve must get the scaled light, got {sky} and {below}");
        Check(Mathf.IsEqualApprox(Mathf.Max(ambient.R, Mathf.Max(ambient.G, ambient.B)), 1f), "the sky colour is normalised into the energy");
        Check(VolumetricClouds3.AddonAmbient(new CloudSkyLight(), solar, 1f).Energy == 0f, "no sky light, no ambient");
        Vector3 white = solar * VolumetricClouds3.WhiteBalance(solar);
        Check(Mathf.IsEqualApprox(white.X, white.Y) && Mathf.IsEqualApprox(white.Y, white.Z), "the white balance makes its spectrum grey");
    }

    [Test("The clouds' shadow map in the haze shades the light it was made for: the sun's until the light turns to the moon")]
    private static void CloudShadowsOfMoon()
    {
        for (float hours = 0f; hours < 24f; hours += 0.25f)
        {
            Vector3 sun = SolarPosition.Direction(hours, 6f, 52f), moon = SkyEphemeris.MoonDirection(hours, 6f, 52f, 11f);
            foreach (bool ofMoon in new[] { false, true })
            {
                Vector3 light = ofMoon ? moon : sun;
                Transform3D space = new Transform3D(Basis.LookingAt(-light, Vector3.Up), new Vector3(300f, 0f, -90f)).AffineInverse();
                (Vector4 x, Vector4 y) = CloudShadows.UvRows(space, 40000f);
                Check(CloudShadows.OfMoon(x, y, sun, moon) == ofMoon, $"{hours} h: the {(ofMoon ? "moon" : "sun")}'s map taken for the other's");
            }
        }
    }

    [Test("Cloud shadows on the meadow look up SunshineClouds3's shadow map where its resolve does")]
    private static void CloudShadowUvMatchesAddon()
    {
        // CloudShadows.AddonUv copies the resolve's lookup; the shaders get UvRows.
        string resolve = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Resolve.glsl");
        Check(resolve.Contains("fract((shadow.world_to_light * vec4(world, 1.0)).xy / shadow.extent + 0.5)")
            && resolve.Contains("vec2(wrapped.x, 1.0 - wrapped.y)"), "the addon's shadow-map lookup changed: update CloudShadows");
        var random = new RandomNumberGenerator { Seed = 7 };
        for (int i = 0; i < 64; i++)
        {
            Vector3 toSun = new Vector3(random.RandfRange(-1f, 1f), random.RandfRange(0.05f, 1f), random.RandfRange(-1f, 1f)).Normalized();
            // As the addon builds the light space (shadow_caster_direction → light_to_world).
            var lightToWorld = new Transform3D(Basis.LookingAt(-toSun, Mathf.Abs(toSun.Y) > 0.99f ? Vector3.Forward : Vector3.Up),
                new Vector3(random.RandfRange(-500f, 500f), 0f, random.RandfRange(-500f, 500f)));
            Transform3D worldToLight = lightToWorld.AffineInverse();
            float extent = random.RandfRange(1000f, 80000f);
            (Vector4 x, Vector4 y) = CloudShadows.UvRows(worldToLight, extent);
            var p = new Vector3(random.RandfRange(-30000f, 30000f), random.RandfRange(-200f, 800f), random.RandfRange(-30000f, 30000f));
            var h = new Vector4(p.X, p.Y, p.Z, 1f);
            Vector2 ours = new(x.Dot(h), y.Dot(h));
            ours -= ours.Floor(); // the sampler repeats
            Vector2 addon = CloudShadows.AddonUv(worldToLight, extent, p);
            Vector2 d = (ours - addon).Abs();
            d = new Vector2(Mathf.Min(d.X, 1f - d.X), Mathf.Min(d.Y, 1f - d.Y)); // 0 and 1 are the same texel
            Check(d.X < 1e-4f && d.Y < 1e-4f, $"uv {ours} vs the addon's {addon} at {p}");
        }
    }

    [Test("SunshineClouds3 command-line values parse as numbers, flags and colours")]
    private static void Volumetric3ParsesValues()
    {
        Check(VolumetricClouds3.ParseValue("0.5") is Variant n && n.VariantType == Variant.Type.Float && Mathf.IsEqualApprox(n.AsSingle(), 0.5f), "0.5 must be a number");
        Check(VolumetricClouds3.ParseValue("false") is Variant b && b.VariantType == Variant.Type.Bool && !b.AsBool(), "false must be a flag");
        Check(VolumetricClouds3.ParseValue("#ff8000") is Variant c && c.VariantType == Variant.Type.Color && c.AsColor().IsEqualApprox(new Color(1f, 128f / 255f, 0f)), "#ff8000 must be a colour");
        Check(VolumetricClouds3.ParseValue("soft") == null, "a word must not parse");
    }
}
