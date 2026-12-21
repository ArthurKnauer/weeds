using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the SunshineClouds3 settings and the clouds' sky light; marked [Test], run by TestRunner.
public partial class TestRunner
{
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

    [Test("Cloud sky light averages the sky gradient")]
    private static void CloudSkyLightAverages()
    {
        Check(Mathf.IsEqualApprox(CloudSkyLight.AboveZenithWeight(0.45f), 2f / 2.45f), "up: 2 / (falloff + 2)");
        var grey = new Vector3(0.3f, 0.3f, 0.3f);
        var light = CloudSkyLight.From(grey, grey, grey, 0.45f, Vector3.Up, Vector3.One, sunlit: false, 1f, new Vector3(0.1f, 0.1f, 0.1f));
        Check(light.Above.IsEqualApprox(grey), "a uniform sky gives its colour");
        Check(light.Ground.IsEqualApprox(new Vector3(0.13f, 0.13f, 0.13f)), "ground: albedo × (sun overhead + sky)");
        var glowing = CloudSkyLight.From(grey, grey, grey, 0.45f, Vector3.Up, Vector3.One, sunlit: true, 1f, Vector3.Zero);
        Check(glowing.Above.X > grey.X && glowing.Above.X > glowing.Above.Z, "the sun's glow adds warm light");
    }

    [Test("Cloud sky light mirrors the sky shader and SunshineClouds3's fallback sky light")]
    private static void CloudSkyLightMirrorsShaders()
    {
        // CloudSkyLight and VolumetricClouds3 copy these: a change here must go there too.
        // The sky's maths lives in sky_haze.gdshaderinc (shared by the sky, the scene's haze and the clouds' resolve).
        string common = FileAccess.GetFileAsString("res://shaders/sky_haze.gdshaderinc");
        string sky = FileAccess.GetFileAsString("res://shaders/sky.gdshader");
        string resolve = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Resolve.glsl");
        Check(common.Contains("pow(max(dot(normalize(dir.xz + vec2(1e-4)), normalize(sun_dir.xz + vec2(1e-4))), 0.0), 2.0)")
            && common.Contains(FormattableString.Invariant($"sun_side * {CloudSkyLight.SunsetShare:0.0#}")), "sky_horizon_of() changed: update CloudSkyLight");
        Check(common.Contains("pow(clamp(dir.y, 0.0, 1.0), falloff)"), "sky_gradient_of() changed: update CloudSkyLight");
        Vector3 w = CloudSkyLight.GlowWarm;
        Check(common.Contains(FormattableString.Invariant($"const vec3 sky_glow_warm = vec3({w.X:0.0#}, {w.Y:0.0#}, {w.Z:0.0#})")), "the sun glow's tint changed: update CloudSkyLight.GlowWarm");
        string lobes = string.Join(" + ", CloudSkyLight.GlowLobes.Select(l => FormattableString.Invariant($"{l.Weight:0.0#} * pow(mu, {l.Power:0.0})")));
        Check(common.Contains($"return {lobes};"), $"the sun glow's lobes changed: update CloudSkyLight.GlowLobes ({lobes})");
        Check(sky.Contains("sun_col * sky_glow_warm * sun_glow * sky_glow_lobes(mu)"), "the sky shader must take its glow from sky_haze.gdshaderinc");
        Vector3 f = VolumetricClouds3.FallbackSkyFraction;
        Check(resolve.Contains(FormattableString.Invariant($"vec3({f.X:0.0#}, {f.Y:0.0#}, {f.Z:0.0#})")), "SunshineClouds3's fallback sky light changed: update VolumetricClouds3.FallbackSkyFraction");
    }

    [Test("The clouds' resolve hazes with the scene's haze function and gets Haze.cs's values")]
    private static void CloudHazeSharesSceneHaze()
    {
        // One haze function (sky_haze.gdshaderinc's haze_of()) for the ground, the plants and the clouds.
        string resolve = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Resolve.glsl");
        string common = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Common.glslinc");
        string addon = FileAccess.GetFileAsString("res://addons/SunshineClouds3/SunshineClouds3.gd");
        string scene = FileAccess.GetFileAsString("res://shaders/haze.gdshaderinc");
        Check(resolve.Contains("#include \"../../../shaders/sky_haze.gdshaderinc\"") && resolve.Contains("haze_of("), "the resolve must include and call haze_of()");
        Check(scene.Contains("#include \"res://shaders/sky_common.gdshaderinc\"") && scene.Contains("haze_of("), "haze.gdshaderinc must call haze_of()");
        // Params: six vec4s from 512 (24 floats, VolumetricClouds3.UpdateHaze); the light grid's two vec4s follow
        // at 608, the buffer 640 bytes.
        Check(common.Contains("vec4 haze_params; // 512") && common.Contains("vec4 haze_glow; // 592")
            && common.Contains("vec4 light_cache_origin; // 608") && addon.Contains("const PARAMS_BYTES := 640")
            && addon.Contains("for i in 24:"), "the haze's Params layout changed: update SunshineClouds3.gd and VolumetricClouds3.UpdateHaze");
        foreach (string terrain in new[] { "terrain", "grass", "grass_cards", "boulder" })
            Check(FileAccess.GetFileAsString($"res://shaders/{terrain}.gdshader").Contains("FOG = scene_haze("), $"{terrain}.gdshader must write the shared haze");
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
