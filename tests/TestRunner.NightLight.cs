using Godot;

namespace Meadow.Tests;

// Tests of the night's light (sky-todo 2, "Night sky, rest"): the moonlit sky in the sky light, the moon's
// weight beside the sun, the Purkinje shift (scripts/Purkinje.cs); marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Night light: the moon's weight is 0 by day, 1 at night, monotonic and smooth between")]
    private static void NightMoonWeight()
    {
        Check(AtmosphereLuts.MoonLightWeight(1f, 1f / 400000f) == 0f, "a full moon beside the noon sun weighs 0 (the day's image stays)");
        Check(AtmosphereLuts.MoonLightWeight(0f, 1e-7f) == 1f, "the moon alone weighs 1");
        Check(AtmosphereLuts.MoonLightWeight(1f, 0f) == 0f && AtmosphereLuts.MoonLightWeight(0f, 0f) == 0f, "a moon under the horizon weighs 0");
        float last = 0f, worstStep = 0f;
        for (int i = 0; i <= 400; i++)
        {
            float ratio = Mathf.Pow(10f, -4f + i * 3f / 400f); // moon / sun from 1e-4 to 0.1
            float w = AtmosphereLuts.MoonLightWeight(1f, ratio);
            Check(w >= last - 1e-6f, $"weight falls at ratio {ratio}: {w} < {last}");
            worstStep = Mathf.Max(worstStep, w - last);
            last = w;
        }
        Check(last == 1f, "full weight once the moon has 1/100 of the sun");
        Check(worstStep < 0.03f, $"the weight jumps {worstStep} in one 1/400 of three decades");
    }

    [Test("Night light: the moon's direction in the sky view's frame keeps its height and its angle to the sun")]
    private static void NightMoonInSunFrame()
    {
        Vector3 sun = new Vector3(0.3f, -0.2f, -0.9f).Normalized();
        foreach (Vector3 m in new[] { new Vector3(-0.8f, 0.25f, 0.5f), new Vector3(0.1f, 0.9f, 0.2f), new Vector3(0.5f, 0.1f, -0.7f) })
        {
            Vector3 moon = m.Normalized();
            Vector3 f = AtmosphereLutKernels.MoonInSunFrame(sun, moon);
            Check(Mathf.Abs(f.Y - moon.Y) < 1e-5f && Mathf.Abs(f.Length() - 1f) < 1e-5f, $"{moon}: height or length lost: {f}");
            float az = new Vector2(sun.X, sun.Z).Normalized().Dot(new Vector2(moon.X, moon.Z).Normalized());
            float frameAz = new Vector2(f.X, f.Z).Normalized().X;
            Check(Mathf.Abs(az - frameAz) < 1e-4f, $"{moon}: cos azimuth to the sun {az} vs {frameAz} in the frame");
        }
    }

    [Test("Night light: the sky light adds the moonlit sky (GPU vs C# within 5 %)")]
    private static void NightMoonSkyLightParity()
    {
        var air = Atmosphere.ReferenceAir;
        Vector3 sun = SunAt(-14f);
        Vector3 moon = new Vector3(-0.5f, Mathf.Sin(Mathf.DegToRad(14f)), 0.8f).Normalized();
        Vector3 frame = AtmosphereLutKernels.MoonInSunFrame(sun, moon);
        const float share = 0.5f; // the moon at half the sun's light: well above the sky the sun still lights
        float radius = Atmosphere.PlanetRadiusKm + 0.001f;
        Vector3 solar = AtmosphereLuts.SolarIrradiance;
        RenderingDevice rd = RenderingServer.CreateLocalRenderingDevice();
        AtmosphereLutKernels? k = AtmosphereLutKernels.Create(rd, out string error);
        float[] texels, ms;
        try
        {
            Check(k != null, error);
            k!.SetParams(AtmosphereLutKernels.ParamBlock(air, radius, sun.Y, solar, AtmosphereLutKernels.CloudHeightKm, frame, solar * share, 1f));
            k.DispatchAir();
            k.DispatchSkyView();
            k.DispatchSkyViewMoon(AtmosphereLutKernels.ParamBlock(air, radius, frame.Y, solar * share));
            k.DispatchAmbient(true);
            rd.Submit();
            rd.Sync();
            texels = Halves(rd.TextureGetData(k.Ambient, 0));
            ms = Halves(rd.TextureGetData(k.MultiScatter, 0));
        }
        finally
        {
            k?.Dispose();
            rd.Free();
        }
        AtmosphereSkyLight light = AtmosphereSkyLight.FromTexels(texels);
        var msAt = MultiScatterSampler(ms);
        Vector3 expected = ReferenceIrradiance(air, radius, sun, msAt, 16, 48) + share * ReferenceIrradiance(air, radius, frame, msAt, 16, 48);
        Vector3 sunOnly = ReferenceIrradiance(air, radius, sun, msAt, 16, 48);
        float err = RelativeError(light.GroundIrradiance, expected);
        GD.Print($"    moonlit sky irradiance: GPU {light.GroundIrradiance} C# {expected} (sun alone {sunOnly}), {err * 100f:0.0} %");
        Check(err < 0.05f, $"ground irradiance GPU {light.GroundIrradiance} vs C# {expected}");
        Check(Atmosphere.Luminance(light.GroundIrradiance) > 10f * Atmosphere.Luminance(sunOnly), "the moon's sky must dominate here");
        Vector3 zenith = Atmosphere.SkyRadiance(air, radius, Vector3.Up, sun, solar, msAt) + Atmosphere.SkyRadiance(air, radius, Vector3.Up, frame, solar * share, msAt);
        float zErr = RelativeError(light.Zenith, zenith);
        GD.Print($"    moonlit zenith: GPU {light.Zenith} C# {zenith}, {zErr * 100f:0.0} %");
        Check(zErr < 0.04f, $"zenith GPU {light.Zenith} vs C# {zenith}");
    }

    [Test("Purkinje: photopic above ~4 cd/m², scotopic below 0.01, smooth and monotonic between")]
    private static void PurkinjeShare()
    {
        Check(Purkinje.ScotopicShare(5f) == 0f && Purkinje.ScotopicShare(3000f) == 0f, "day light is photopic");
        Check(Purkinje.ScotopicShare(0.01f) > 0.999f && Purkinje.ScotopicShare(1e-4f) == 1f, "starlight is scotopic");
        float last = 1f;
        for (int i = 0; i <= 300; i++)
        {
            float s = Purkinje.ScotopicShare(Mathf.Pow(10f, -3f + i * 4f / 300f));
            Check(s <= last + 1e-6f && last - s < 0.03f, $"share step {last} -> {s}");
            last = s;
        }
        Check(Purkinje.Apply(new Vector3(0.3f, 0.2f, 0.1f), 1e4f) == new Vector3(0.3f, 0.2f, 0.1f), "bright colours stay as they are");
    }

    [Test("Torch: its flame flickers smoothly around its brightness, the same every time; the night's blue leaves its light alone")]
    private static void TorchFlame()
    {
        float sum = 0f, least = float.MaxValue, most = 0f, last = Torch.FlameAt(0f, 1f);
        const int frames = 60 * 120;
        for (int i = 1; i <= frames; i++)
        {
            float f = Torch.FlameAt(i / 60f, 1f);
            Check(Mathf.Abs(f - last) < 0.06f, $"it jumps at {i / 60f:0.00} s: {last} -> {f}");
            (sum, least, most, last) = (sum + f, Mathf.Min(least, f), Mathf.Max(most, f), f);
        }
        GD.Print($"    flame {least:0.00} to {most:0.00}, mean {sum / frames:0.00}");
        Check(sum / frames is > 0.9f and < 1.05f && least > 0.5f && least < 0.8f && most > 1.1f, "a flicker, not a blink");
        Check(Torch.FlameAt(12.3f, 0f) == 1f && Torch.FlameAt(12.3f, 2f) >= 0f, "steady at 0, never negative");
        Check(Torch.DayShare(3.2f) == 1f && Torch.DayShare(1.1f) < 0.13f, "all of it by night, little by day");
        Check(Purkinje.TorchShare(8f, 3f, 25f, 0.1f) == 1f, "grass it lights keeps its colour");
        Check(Purkinje.TorchShare(8f, 30f, 25f, 0.001f) == 0f && Purkinje.TorchShare(8f, 1e5f, 25f, 0.001f) == 0f, "past its reach, and the sky, it does nothing");
        Check(Purkinje.TorchShare(0f, 3f, 25f, 0.1f) == 0f, "out it does nothing");
        Check(FileAccess.GetFileAsString("res://shaders/purkinje.glsl").Contains($"params.torch.w * {Purkinje.TorchAlbedo.ToString(System.Globalization.CultureInfo.InvariantCulture)} * window"), "purkinje.glsl: keep it in step with TorchShare");
    }

    [Test("Torch: 1 m above the eyes with shadows; the blades that cast for it alone stay out of the sun's shadows")]
    private static void TorchShadows()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var torch = main.GetNode<Torch>("Player/Torch");
        Check(torch.ShadowEnabled && torch.Height == 1f && !torch.Visible, "out, 1 m above the eyes, with shadows");
        Check((torch.ShadowCasterMask & GrassGpuField.TorchCasterLayer) != 0, "the torch must see its casters");
        foreach (string sun in new[] { "Sun", "Sun/CanopySun" })
            Check(main.GetNode<Light3D>(sun).ShadowCasterMask == (uint.MaxValue & ~GrassGpuField.TorchCasterLayer), $"{sun} must leave out the torch's casters alone");
        Check(GrassGpuField.TorchCasterLayer != ShadingView.SceneryLayer, "the shading views must keep the blades");
        main.Free();
    }

    [Test("Bloom: ours alone, round, with the tight ring; Godot's glow off")]
    private static void BloomDefaults()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        var bloom = main.GetNode<Bloom>("Player/Head/Camera3D/Bloom");
        Check(bloom.Visible && bloom.Spread == 1f && bloom.Tight > 1f, $"on, round, small sizes weighed up: {bloom.Spread}, {bloom.Tight}");
        Check(!main.GetNode<WorldEnvironment>("WorldEnvironment").Environment.GlowEnabled, "Godot's glow must be off");
        main.Free();
    }

    [Test("Purkinje: dim colours turn the rods' blue; white keeps its luminance; gold moonlight is no longer gold")]
    private static void PurkinjeColour()
    {
        Check(Mathf.Abs(Atmosphere.Luminance(Purkinje.NightBlue) - 1f) < 0.01f, $"night blue has luminance 1: {Purkinje.NightBlue}");
        Check(Purkinje.NightBlue.Z > Purkinje.NightBlue.Y && Purkinje.NightBlue.Y > Purkinje.NightBlue.X, "night blue is blue");
        Check(Mathf.Abs(Purkinje.WhiteScotopicRatio - 2.57f) < 0.05f, $"V/Y of white {Purkinje.WhiteScotopicRatio}");
        float cd = Purkinje.CdPerUnit(1f);
        Vector3 white = Vector3.One * (1e-4f / cd); // 1e-4 cd/m²: fully scotopic
        Vector3 w = Purkinje.Apply(white, cd);
        Check(Mathf.Abs(Atmosphere.Luminance(w) / Atmosphere.Luminance(white) - 1f) < 0.01f, $"white keeps its luminance: {w}");
        Vector3 gold = new Vector3(1f, 0.8f, 0.3f) * (1e-3f / cd);
        Vector3 g = Purkinje.Apply(gold, cd);
        Check(g.Z > g.X, $"dim gold turns blue: {g}");
        Check(Atmosphere.Luminance(g) < Atmosphere.Luminance(gold), "reddish light looks darker to the rods");
        Check(Purkinje.Apply(gold, cd, 0f) == gold, "strength 0 leaves the colours");
        Check((Purkinje.Apply(gold, cd, 0.5f) * 2f - gold - g).Length() < 1e-4f * gold.Length(), "half the strength is halfway");
        // shaders/purkinje.glsl mirrors Apply: the same constants.
        string glsl = FileAccess.GetFileAsString("res://shaders/purkinje.glsl");
        foreach (string c in new[] { "1.33", "1.68", "0.4124, 0.3576, 0.1805", "0.0193, 0.1192, 0.9505", "0.2126, 0.7152, 0.0722" })
            Check(glsl.Contains(c), $"purkinje.glsl lost {c}: keep it in step with Purkinje.cs");
    }

    [Test("Night light: the moonlit haze is the sun's haze from the moon's direction at the moon's share (within 1 %)")]
    private static void NightMoonlitHaze()
    {
        var air = Atmosphere.ReferenceAir;
        const float share = 0.5f;
        var (sunLit, _, _) = BuildAerial(air, 20f, Vector2.Zero, false);
        // The sun far below (its haze ~0), the moon where the sun was.
        var (moonLit, _, _) = BuildAerial(air, -30f, Vector2.Zero, false, null, SunAt(20f), share);
        float worst = 0f;
        foreach (int slice in new[] { 4, 12, 24 })
        {
            Vector4 a = Froxel(sunLit, AerialColumnX, AerialColumnY, slice), b = Froxel(moonLit, AerialColumnX, AerialColumnY, slice);
            float e = RelativeError(new Vector3(b.X, b.Y, b.Z), share * new Vector3(a.X, a.Y, a.Z));
            worst = Mathf.Max(worst, e);
            Check(e < 0.01f && Mathf.Abs(a.W - b.W) < 1e-3f, $"slice {slice}: moonlit {b} vs {share} × sunlit {a}");
        }
        GD.Print($"    moonlit haze vs the sun's at its share: worst {worst * 100f:0.00} %");
    }
}
