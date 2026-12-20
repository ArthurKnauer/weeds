using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the cloud placement, scatter and metadata; marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Cloud elevation includes Earth curvature")]
    private static void CloudElevationIncludesCurvature()
    {
        // 1.5 km cloud base 100 km away: atan(1.5/100) = 0.86 deg, minus a ~785 m curvature drop.
        float degrees = Mathf.RadToDeg(CloudLayout.Elevation(100_000f, 1_500f, 0f));
        Check(Mathf.Abs(degrees - 0.41f) < 0.01f, $"expected ~0.41 deg, got {degrees}");
        Check(CloudLayout.Elevation(500_000f, 1_500f, 0f) < 0f, "very distant clouds must sink below the horizon");
    }

    [Test("Horizon dip matches the tangent ray")]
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

    [Test("Far cloud bands sink below the horizon")]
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

    [Test("Cloud card base rests on the base altitude")]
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

    [Test("Cloud offsets wrap around the viewer")]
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

    [Test("Cloud scatter is deterministic and varied")]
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

    [Test("Cloud band fade dissolves at both ends")]
    private static void CloudBandFade()
    {
        var cloud = new CloudInstance(0, Vector2.Zero, 0f, 1f, false, 1_000f, 9_000f, 18_000f);
        Check(CloudLayout.BandFade(cloud, 1_000f, 500f) == 0f, "must vanish at the near edge");
        Check(CloudLayout.BandFade(cloud, 9_000f, 500f) == 0f, "must vanish at the far edge");
        Check(CloudLayout.BandFade(cloud, 5_000f, 500f) == 1f, "must be solid inside the band");
    }

    [Test("Cloud metadata matches the shader contract")]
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
        int photoSlots = CloudField.MaxClouds - CloudField.TowerSlots;
        Check(total <= photoSlots, $"bands place {total} clouds, shader holds {photoSlots} besides the tower");
    }

    [Test("Volumetric cloud rows name settings of the vendored addon")]
    private static void VolumetricRowsNameAddonSettings()
    {
        // Guards updates of addons/SunshineClouds2: a renamed setting would silently do nothing.
        var names = new HashSet<string>();
        foreach (string path in new[] { Clouds.EffectScript, Clouds.DriverScript })
            foreach (Godot.Collections.Dictionary property in GD.Load<Script>(path).GetScriptPropertyList())
                names.Add(property["name"].AsString());
        string prefix = GameTuningPanel.VolumetricScheme + ":";
        var rows = GameTuningSpec().PlacedPaths.Where(p => p.StartsWith(prefix)).ToList();
        Check(rows.Count > 0, "no volumetric cloud rows");
        foreach (string row in rows)
        {
            string property = row[prefix.Length..];
            Check(property == Clouds.LightSteps || names.Contains(property), $"'{property}' is not a setting of SunshineClouds2's effect or driver");
        }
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
        string common = FileAccess.GetFileAsString("res://shaders/sky_common.gdshaderinc");
        string sky = FileAccess.GetFileAsString("res://shaders/sky.gdshader");
        string resolve = FileAccess.GetFileAsString("res://addons/SunshineClouds3/Compute/SunshineClouds3Resolve.glsl");
        Check(common.Contains("pow(max(dot(normalize(dir.xz + vec2(1e-4)), normalize(sun_dir.xz + vec2(1e-4))), 0.0), 2.0)")
            && common.Contains(FormattableString.Invariant($"sun_side * {CloudSkyLight.SunsetShare:0.0#}")), "sky_horizon() changed: update CloudSkyLight");
        Check(common.Contains("pow(clamp(dir.y, 0.0, 1.0), sky_horizon_falloff)"), "sky_gradient() changed: update CloudSkyLight");
        Vector3 w = CloudSkyLight.GlowWarm;
        Check(sky.Contains(FormattableString.Invariant($"vec3 warm = vec3({w.X:0.0#}, {w.Y:0.0#}, {w.Z:0.0#})")), "the sun glow's tint changed: update CloudSkyLight.GlowWarm");
        string lobes = string.Join(" + ", CloudSkyLight.GlowLobes.Select(l => FormattableString.Invariant($"{l.Weight:0.0#} * pow(mu, {l.Power:0.0})")));
        Check(sky.Contains($"sun_glow * ({lobes})"), $"the sun glow's lobes changed: update CloudSkyLight.GlowLobes ({lobes})");
        Vector3 f = VolumetricClouds3.FallbackSkyFraction;
        Check(resolve.Contains(FormattableString.Invariant($"vec3({f.X:0.0#}, {f.Y:0.0#}, {f.Z:0.0#})")), "SunshineClouds3's fallback sky light changed: update VolumetricClouds3.FallbackSkyFraction");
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

    [Test("SunshineClouds3 command-line values parse as numbers, flags and colours")]
    private static void Volumetric3ParsesValues()
    {
        Check(VolumetricClouds3.ParseValue("0.5") is Variant n && n.VariantType == Variant.Type.Float && Mathf.IsEqualApprox(n.AsSingle(), 0.5f), "0.5 must be a number");
        Check(VolumetricClouds3.ParseValue("false") is Variant b && b.VariantType == Variant.Type.Bool && !b.AsBool(), "false must be a flag");
        Check(VolumetricClouds3.ParseValue("#ff8000") is Variant c && c.VariantType == Variant.Type.Color && c.AsColor().IsEqualApprox(new Color(1f, 128f / 255f, 0f)), "#ff8000 must be a colour");
        Check(VolumetricClouds3.ParseValue("soft") == null, "a word must not parse");
    }

    [Test("Volumetric cloud settings default to the addon's, bar ours")]
    private static void VolumetricSettingsDefaults()
    {
        var clouds = new Clouds();
        try
        {
            Variant addon = GD.Load<Script>(Clouds.EffectScript).GetPropertyDefaultValue("clouds_coverage");
            Check(addon.VariantType == Variant.Type.Float, "the addon script must give its default coverage");
            Check(TuningKit.TuningValues.EqualApprox(clouds.GetVolumetric("clouds_coverage"), addon), "coverage must default to the addon's");
            Check(TuningKit.TuningValues.EqualApprox(clouds.GetVolumetric("atmospheric_density"), 0f), "its own atmosphere must default to off");
            Check(TuningKit.TuningValues.EqualApprox(clouds.GetVolumetric("fog_effect_ground"), 0f), "its ground haze must default to off");
            Check(clouds.GetVolumetric(Clouds.LightSteps).AsDouble() >= 1.0, "light steps need a default");
            clouds.SetVolumetric("clouds_coverage", 0.5);
            Check(TuningKit.TuningValues.EqualApprox(clouds.GetVolumetric("clouds_coverage"), 0.5f), "a set value must be kept before the clouds exist");
            Check(TuningKit.TuningValues.EqualApprox(clouds.VolumetricDefault("clouds_coverage"), addon), "setting must not move the default");
        }
        finally
        {
            clouds.Free();
        }
    }

    [Test("Six-way sun lands in the card's frame")]
    private static void SixWaySunInCardFrame()
    {
        // Distinct maps: pos = right, top, back; neg = left, bottom, front.
        var pos = new Vector4(0.1f, 0.2f, 0.3f, 1f);
        var neg = new Vector4(0.4f, 0.5f, 0.6f, 1f);
        var north = new Vector3(0f, 0.05f, -1f).Normalized(); // a card due north, a little above the horizon
        var cases = new (Vector3 Card, Vector3 Sun, float Want, string What)[]
        {
            (north, Vector3.Right, pos.X, "card north, sun east: lit from its right"),
            (north, Vector3.Left, neg.X, "card north, sun west: lit from its left"),
            (north, Vector3.Up, pos.Y, "sun overhead: lit from the top"),
            (north, Vector3.Down, neg.Y, "sun below: lit from the bottom"),
            (north, new Vector3(0f, 0f, 1f), neg.Z, "sun behind the viewer: front-lit"),
            (north, new Vector3(0f, 0f, -1f), pos.Z, "sun behind the card: back-lit"),
            (Vector3.Right, new Vector3(0f, 0f, 1f), pos.X, "card east, sun south: lit from its right"),
        };
        foreach (var (card, sun, want, what) in cases)
        {
            float got = SixWayCard.Light(pos, neg, SixWayCard.SunInCard(card, sun));
            Check(Mathf.Abs(got - want) < 1e-5f, $"{what}: {got}, expected {want}");
        }
        // The weights sum to one: equal maps relight to themselves from any side.
        var rng = new Random(5);
        for (int i = 0; i < 50; i++)
        {
            var sun = new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f).Normalized();
            float got = SixWayCard.Light(new Vector4(0.7f, 0.7f, 0.7f, 1f), new Vector4(0.7f, 0.7f, 0.7f, 1f), SixWayCard.SunInCard(north, sun));
            Check(Mathf.Abs(got - 0.7f) < 1e-5f, $"sun {sun}: equal maps gave {got}");
        }
    }

    [Test("Six-way card matches the shader's layout")]
    private static void SixWayCardLayout()
    {
        var field = new CloudField();
        string path = field.TowerPath;
        field.Free();
        SixWayCard card = SixWayCard.Load(path);
        Check(card.Scale > 0f && card.Extent.X > 0f && card.Extent.Y > 0f, $"{path}: scale {card.Scale}, extent {card.Extent}");
        foreach (string texture in new[] { SixWayCard.PositivePath(path), SixWayCard.NegativePath(path) })
        {
            var image = GD.Load<Texture2D>(texture);
            Check(image != null && image.GetSize() == (Vector2)card.SizePx, $"{texture}: missing or not {card.SizePx} px");
            // The pack's own mipmaps (averaged in linear light), not regenerated by an importer.
            Check(image?.GetImage().HasMipmaps() == true, $"{texture}: no mipmaps");
        }
        Check(card.SkyScale > 0f, $"{path}: sky scale {card.SkyScale}");
        string swapped = FileAccess.GetFileAsString(path).Replace("\"back\"", "\"tmp\"").Replace("\"front\"", "\"back\"").Replace("\"tmp\"", "\"front\"");
        bool rejected = false;
        try { SixWayCard.Parse(swapped, "swapped"); }
        catch (FormatException) { rejected = true; }
        Check(rejected, "a card with back and front swapped must be rejected");
    }

    [Test("GPU six-way relight matches SixWayCard")]
    private async Task SixWayParity()
    {
        var pos = new Vector4(0.11f, 0.23f, 0.37f, 1f);
        var neg = new Vector4(0.41f, 0.53f, 0.67f, 1f);
        var cards = new[] { new Vector3(0f, 0.05f, -1f).Normalized(), new Vector3(0.6f, 0.3f, 0.2f).Normalized(), new Vector3(-0.2f, 0.01f, 0.9f).Normalized() };
        // The sun grid for each card.
        await GpuFloatGrid("res://tests/six_way_parity.gdshader",
            cards.Select(card => (Action<ShaderMaterial>)(m =>
            {
                m.SetShaderParameter("to_card", card);
                m.SetShaderParameter("lights_pos", pos);
                m.SetShaderParameter("lights_neg", neg);
            })),
            (index, values) =>
            {
                float worst = 0f;
                for (int y = 0; y < Grid; y++)
                {
                    for (int x = 0; x < Grid; x++)
                    {
                        float azimuth = (x + 0.5f) / Grid * Mathf.Tau, elevation = ((y + 0.5f) / Grid - 0.5f) * Mathf.Pi;
                        var sun = new Vector3(Mathf.Cos(elevation) * Mathf.Sin(azimuth), Mathf.Sin(elevation), -Mathf.Cos(elevation) * Mathf.Cos(azimuth));
                        float want = SixWayCard.Light(pos, neg, SixWayCard.SunInCard(cards[index], sun));
                        float gpu = values[y * Grid + x];
                        worst = Mathf.Max(worst, float.IsFinite(gpu) ? Mathf.Abs(gpu - want) : float.PositiveInfinity);
                    }
                }
                Check(worst < 1e-4f, $"card {cards[index]}: GPU off by {worst:G3}");
            });
    }

    /// <summary>A card due north of the eye, <paramref name="range"/> metres to its centre, at the horizon.</summary>
    private static ShadowCard NorthCard(float range, float halfWidth = 0.2f, float halfHeight = 0.2f) =>
        new(new Vector3(0f, 0f, -1f), new Vector2(halfWidth, halfHeight), range);

    private static Vector3 SunNorth(float elevationDeg)
    {
        float e = Mathf.DegToRad(elevationDeg);
        return new Vector3(0f, Mathf.Sin(e), -Mathf.Cos(e));
    }

    [Test("Cloud shadow falls away from the sun")]
    private static void CardShadowFallsAwayFromSun()
    {
        ShadowCard front = NorthCard(25_000f), back = NorthCard(35_000f);
        Vector3 centre = CardShadow.PointOn(front, Vector2.Zero);
        // Sun behind the cards, 20 deg up. The back card casts its shadow as a billboard
        // turned towards the sun: the ray from the front card's centre passes it
        // 10 km * sin 20 = 3.42 km above its centre (the card is 7 km tall, half of it
        // 0.2 * 35 km), so the back card's shadow lands lower on the front one.
        Vector2 hit = CardShadow.Hit(centre, SunNorth(20f), back);
        float want = 10_000f * Mathf.Sin(Mathf.DegToRad(20f)) / (0.2f * 35_000f);
        Check(Mathf.Abs(hit.X) < 1e-4f && Mathf.Abs(hit.Y - want) < 1e-3f, $"sun above: hit {hit}, expected (0, {want})");
        Vector2 below = CardShadow.Hit(centre, SunNorth(-20f), back);
        Check(Mathf.Abs(below.Y + want) < 1e-3f, $"sun below: hit {below}, expected (0, {-want})");
        // Sun behind the viewer: the ray from the front card never reaches the back one,
        // but the ray from the back card meets the front one.
        Vector3 behindViewer = -SunNorth(-20f);
        Check(!CardShadow.Inside(CardShadow.Hit(centre, behindViewer, back)), "front-lit: the back card must not shade the front one");
        Vector2 onFront = CardShadow.Hit(CardShadow.PointOn(back, Vector2.Zero), behindViewer, front);
        Check(CardShadow.Inside(onFront) && onFront.Y > 0f, $"front-lit: the front card must shade the back one, hit {onFront}");
        // A mirrored occluder (negative width) is seen flipped: so is its shadow.
        Vector3 east = (SunNorth(20f) + new Vector3(0.1f, 0f, 0f)).Normalized();
        float x = CardShadow.Hit(centre, east, back).X;
        ShadowCard mirrored = back with { HalfSize = new Vector2(-0.2f, 0.2f) };
        Check(x > 0f && Mathf.Abs(CardShadow.Hit(centre, east, mirrored).X + x) < 1e-5f, "a mirrored occluder flips the hit");
    }

    [Test("Cloud shadow occluder lists miss no hit")]
    private static void CardShadowOccludersAreConservative()
    {
        var rng = new Random(7);
        float R() => (float)rng.NextDouble();
        int hits = 0;
        for (int n = 0; n < 300; n++)
        {
            var cards = new List<ShadowCard>();
            for (int i = 0; i < 12; i++)
            {
                float bearing = (R() - 0.5f) * 0.8f;
                var dir = new Vector3(Mathf.Sin(bearing), 0.05f + 0.2f * R(), -Mathf.Cos(bearing)).Normalized();
                cards.Add(new ShadowCard(dir, new Vector2((R() < 0.5f ? -1f : 1f) * (0.05f + 0.2f * R()), 0.05f + 0.2f * R()),
                    15_000f + 70_000f * R()));
            }
            var sun = new Vector3(R() - 0.5f, R() - 0.3f, R() - 0.5f).Normalized();
            // Shadows of the cards' own size, or scaled from a quarter of it to four times.
            float scale = n % 3 == 0 ? 1f : 0.25f + 3.75f * R();
            var spans = new Vector2[cards.Count];
            var indices = new float[CardShadow.MaxOccluderIndices];
            Check(CardShadow.Occluders(cards, sun, spans, indices, scale) == 0, "no occluder may be dropped");
            bool Listed(int receiver, int occluder) =>
                indices.AsSpan((int)spans[receiver].X, (int)spans[receiver].Y).Contains(occluder);
            for (int i = 0; i < cards.Count; i++)
            {
                for (int k = 0; k < 20; k++)
                {
                    Vector3 p = CardShadow.PointOn(cards[i], new Vector2(R() * 2f - 1f, R() * 2f - 1f));
                    for (int j = 0; j < cards.Count; j++)
                    {
                        if (j == i || !CardShadow.Inside(CardShadow.Hit(p, sun, CardShadow.Occluder(cards[j], scale))))
                            continue;
                        hits++;
                        Check(Listed(i, j), $"case {n}: card {j} shades card {i} (shadow scale {scale}) but is not in its list");
                    }
                }
                Check(!Listed(i, i), "a card must not list itself");
            }
        }
        Check(hits > 100, $"too few shadow hits to test ({hits})");
        // An occluder far off to the side shades nothing.
        ShadowCard receiver = NorthCard(25_000f), aside = NorthCard(35_000f) with { Direction = new Vector3(1f, 0f, -1f).Normalized() };
        Check(!CardShadow.MayShadow(receiver, aside, SunNorth(20f)), "an occluder 45 deg aside must not be listed");
        // More occluders than the index array holds: the overflow is counted, the spans stay valid.
        var many = Enumerable.Range(0, 40).Select(i => NorthCard(20_000f + 1_000f * i)).ToList();
        var manySpans = new Vector2[many.Count];
        int dropped = CardShadow.Occluders(many, SunNorth(5f), manySpans, new float[100]);
        Check(dropped > 0 && manySpans.All(s => s.X + s.Y <= 100), $"overflow: dropped {dropped}, spans within the array");
    }

    [Test("Tower field scatter is seeded and in range")]
    private static void TowerFieldScatter()
    {
        var a = TowerField.Scatter(50, 3);
        Check(a.Count == 50 && a.SequenceEqual(TowerField.Scatter(50, 3)), "the same seed must give the same towers");
        Check(!a.SequenceEqual(TowerField.Scatter(50, 4)), "another seed must give other towers");
        Check(a.All(t => Mathf.Abs(t.BearingOffset) <= TowerField.Spread && t.Distance >= TowerField.MinDistance
            && t.Distance <= TowerField.MaxDistance && t.Scale >= TowerField.MinScale && t.Scale <= TowerField.MaxScale),
            "every tower within the ranges");
        Check(a.Any(t => t.Mirrored) && a.Any(t => !t.Mirrored), "some towers mirrored, some not");
    }

    [Test("GPU cloud shadow hit matches CardShadow")]
    private async Task CardShadowParity()
    {
        // Receiver and occluder as in a back-lit pair; the grid spans the receiver card.
        var receiver = new ShadowCard(new Vector3(-0.1f, 0.1f, -1f).Normalized(), new Vector2(0.3f, 0.25f), 25_000f);
        var occluder = new ShadowCard(new Vector3(0.1f, 0.15f, -1f).Normalized(), new Vector2(-0.35f, 0.3f), 35_000f);
        Vector3 sun = new Vector3(0.2f, 0.3f, -1f).Normalized();
        await GpuFloatGrid("res://tests/card_shadow_parity.gdshader",
            Enumerable.Range(0, 2).Select(component => (Action<ShaderMaterial>)(m =>
            {
                m.SetShaderParameter("receiver_dir", receiver.Direction);
                m.SetShaderParameter("receiver_size", new Vector3(receiver.HalfSize.X, receiver.HalfSize.Y, receiver.Range));
                m.SetShaderParameter("occluder_dir", occluder.Direction);
                m.SetShaderParameter("occluder_size", new Vector3(occluder.HalfSize.X, occluder.HalfSize.Y, occluder.Range));
                m.SetShaderParameter("sun", sun);
                m.SetShaderParameter("component", component);
            })),
            (component, values) =>
            {
                float worst = 0f;
                for (int y = 0; y < Grid; y++)
                {
                    for (int x = 0; x < Grid; x++)
                    {
                        var local = new Vector2((x + 0.5f) / Grid * 2f - 1f, (y + 0.5f) / Grid * 2f - 1f);
                        Vector2 hit = CardShadow.Hit(CardShadow.PointOn(receiver, local), sun, occluder);
                        float want = component == 0 ? hit.X : hit.Y, gpu = values[y * Grid + x];
                        worst = Mathf.Max(worst, float.IsFinite(gpu) ? Mathf.Abs(gpu - want) : float.PositiveInfinity);
                    }
                }
                Check(worst < 1e-3f, $"component {component}: GPU off by {worst:G3}");
            });
    }
}
