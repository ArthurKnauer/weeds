using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

/// <summary>The direct light on the clouds (<see cref="CloudLight"/>, shaders/cloud_light.gdshaderinc).</summary>
public partial class TestRunner
{
    private static float Sin(float degrees) => Mathf.Sin(Mathf.DegToRad(degrees));

    [Test("The clouds' sunlight by height: the shader and C# agree, from noon to the planet's shadow")]
    private async Task CloudSunlightParity()
    {
        float[] sines = Enumerable.Range(0, Grid).Select(i => i < 80 ? Sin(-4f + i * 0.125f) : Sin(6f + (i - 79) * 5f)).ToArray();
        float[] heights = Enumerable.Range(0, Grid / 3).Select(i => i * 0.3f).ToArray();
        foreach (AtmosphereParams air in new[] { Atmosphere.ReferenceAir, AtmosphereParams.FromLook(AtmosphereLook.Default with { Turbidity = 6f }) })
        {
            var (lut, _, _, _) = BuildAtmosphereLuts(air, 30f);
            var bytes = new byte[lut.Length * 4];
            Buffer.BlockCopy(lut, 0, bytes, 0, bytes.Length);
            var texture = ImageTexture.CreateFromImage(Image.CreateFromData(AtmosphereLutKernels.TransmittanceWidth,
                AtmosphereLutKernels.TransmittanceHeight, false, Image.Format.Rgbaf, bytes));
            float worst = 0f;
            await GpuFloatGrid("res://tests/cloud_light_parity.gdshader", new Action<ShaderMaterial>[] { m =>
            {
                m.SetShaderParameter("transmittance", texture);
                m.SetShaderParameter("sines", sines);
                m.SetShaderParameter("heights", heights);
            } }, (_, values) =>
            {
                for (int h = 0; h < heights.Length; h++)
                    for (int x = 0; x < Grid; x++)
                    {
                        Vector3 expected = CloudLight.Sunlight(air, sines[x], heights[h]);
                        var gpu = new Vector3(values[h * 3 * Grid + x], values[(h * 3 + 1) * Grid + x], values[(h * 3 + 2) * Grid + x]);
                        float error = MaxAbs(gpu - expected);
                        Check(float.IsFinite(error) && error < 0.01f, $"{heights[h]} km, sin {sines[x]}: shader {gpu}, C# {expected}");
                        worst = Mathf.Max(worst, error);
                    }
            });
            GD.Print($"    cloud sunlight parity, turbidity {(air == Atmosphere.ReferenceAir ? 2 : 6)}: worst {worst:0.0000} of the light above the air");
        }
    }

    [Test("A low sun is redder and dimmer at a cloud's base than at its top, noon's is the same, and the planet's shadow climbs")]
    private static void CloudSunlightByHeight()
    {
        AtmosphereParams air = Atmosphere.ReferenceAir;
        Vector3 At(float degrees, float km) => CloudLight.Sunlight(air, Sin(degrees), km);
        Vector3 low = At(0.5f, 2f), high = At(0.5f, 7f);
        Check(Atmosphere.Luminance(low) < 0.8f * Atmosphere.Luminance(high) && low.Z / low.X < 0.6f * high.Z / high.X, $"sun at 0.5 degrees: base {low}, top {high}");
        Check(Atmosphere.Luminance(At(60f, 2f)) > 0.85f * Atmosphere.Luminance(At(60f, 7f)), "noon: hardly a difference");
        // The horizon seen from h km up is acos(R / (R + h)) below level: 1.44 degrees at 2 km, 2.69 at 7.
        Check(At(-1.9f, 2f) == Vector3.Zero && At(-1.9f, 7f).X > 0.01f, "at -1.9 degrees the base is in the planet's shadow, the top is not");
        Check(At(-3.1f, 7f) == Vector3.Zero, "at -3.1 degrees the whole cloud is");
        Check(At(-1.9f, 2f).X < CloudLight.Sunlight(air, Sin(-1.9f), 2f, 100f).X, "100 km toward the sun it stands higher");
        for (float d = 5f; d > -4f; d -= 0.05f)
            for (float h = 2f; h < 7f; h += 1f)
            {
                Check(Atmosphere.Luminance(At(d, h)) <= Atmosphere.Luminance(At(d, h + 1f)) + 1e-4f, $"{d} degrees: darker at {h + 1} km than at {h}");
                Check(MaxAbs(At(d, h) - At(d - 0.05f, h)) < 0.05f, $"{h} km: a step at {d} degrees");
            }
    }

    [Test("The clouds' light goes from sun to moon where neither shows, after the ground's, and it is the scene's by day and by night")]
    private static void CloudLightSwitch()
    {
        AtmosphereParams air = Atmosphere.ReferenceAir;
        foreach (float age in new[] { SkyEphemeris.FullMoonAge, SkyEphemeris.FullMoonAge * 0.5f, 0f })
        {
            Vector3 overSun = SkyEphemeris.MoonTint * SkyEphemeris.MoonOverSun(SkyEphemeris.PhaseAngleDeg(age));
            bool? was = null;
            for (float hour = 18f; hour < 24f; hour += 0.01f)
            {
                Vector3 sun = SolarPosition.Direction(hour, 6f, 52f), moon = SkyEphemeris.MoonDirection(hour, 6f, 52f, age);
                var (direction, light) = CloudLight.Choose(air, sun, moon, overSun, 7f);
                bool bySun = direction == sun;
                Check(bySun || direction == moon, "neither the sun nor the moon");
                Check(was != false || !bySun, $"back to the sun at {hour}");
                if (was == true && !bySun)
                {
                    float elevation = DayExposure.Elevation(sun);
                    // What the sun still gives the farthest tops, over its light at noon.
                    float left = Atmosphere.Luminance(CloudLight.Sunlight(air, sun.Y, 7f, CloudLight.ReachKm));
                    Check(elevation is < -3f and > -5f && left < 1e-4f, $"moon {age}: switched at {elevation} degrees with {left} of the sun left");
                }
                was = bySun;
            }
            Check(was == false, $"moon {age}: still the sun's at midnight");
        }
    }

    [Test("The droplets' phase function: 1 over the sphere, forward, sharper for larger droplets, the paper's fit, and the shader agrees")]
    private async Task DropletPhase()
    {
        // The paper's equations 4 to 7 worked out apart from the code (Python, double precision) at 20 µm.
        Vector4 at20 = CloudLight.DropletFit(20f), paper = new(0.9946100f, 0.5937906f, 27.1136937f, 0.4981595f);
        Check((at20 - paper).Abs() is var e && e.X < 1e-5f && e.Y < 1e-5f && e.Z < 1e-3f && e.W < 1e-5f, $"20 µm: {at20}, the paper's {paper}");
        Check(CloudLight.DropletFit(1f) == CloudLight.DropletFit(5f) && CloudLight.DropletFit(90f) == CloudLight.DropletFit(50f), "held in the fit's range");
        float[] diameters = Enumerable.Range(0, Grid).Select(i => 5f + i * 45f / (Grid - 1)).ToArray();
        double lastForward = 0;
        foreach (float d in diameters)
        {
            Vector4 fit = CloudLight.DropletFit(d);
            // Over the angle in steps dense at the peak (theta = pi t^3), midpoint rule.
            const int steps = 20000;
            double sum = 0, cosine = 0;
            for (int i = 0; i < steps; i++)
            {
                double t = (i + 0.5) / steps, theta = Math.PI * t * t * t;
                double weight = CloudLight.DropletPhase(Math.Cos(theta), fit) * 2 * Math.PI * Math.Sin(theta) * 3 * Math.PI * t * t / steps;
                sum += weight;
                cosine += weight * Math.Cos(theta);
            }
            Check(Math.Abs(sum - 1) < 1e-3, $"{d} µm: integrates to {sum}");
            Check(cosine is > 0.7 and < 0.95, $"{d} µm: mean cosine {cosine}");
            double forward = CloudLight.DropletPhase(1, fit);
            Check(forward > lastForward, $"{d} µm: the forward peak must grow with the droplets");
            lastForward = forward;
        }
        float[] cosines = Enumerable.Range(0, Grid).Select(i => Mathf.Cos(Mathf.Pi * Mathf.Pow(i / (Grid - 1f), 3f))).ToArray();
        Vector4[] fits = diameters.Select(CloudLight.DropletFit).ToArray();
        await GpuFloatGrid("res://tests/cloud_light_parity.gdshader", new Action<ShaderMaterial>[] { m =>
        {
            m.SetShaderParameter("phase", true);
            m.SetShaderParameter("sines", cosines);
            m.SetShaderParameter("droplets", fits);
        } }, (_, values) =>
        {
            for (int y = 0; y < Grid; y++)
                for (int x = 0; x < Grid; x++)
                {
                    double expected = CloudLight.DropletPhase(cosines[x], fits[y]);
                    Check(Math.Abs(values[y * Grid + x] / expected - 1) < 2e-3, $"{diameters[y]} µm, cos {cosines[x]}: shader {values[y * Grid + x]}, C# {expected}");
                }
        });
    }

    [Test("The glow of a backlit cloud: a thin one keeps its peak toward the light, a thick one shows no spot, and the shader agrees")]
    private async Task BacklitGlow()
    {
        // As scattering_phases() has them toward the light, and 90 degrees off it.
        const double weight = 0.06, even = weight / (4 * Math.PI);
        static double Hg(double cos, double g) => (1 - g * g) / (4 * Math.PI * Math.Pow(1 + g * g - 2 * g * cos, 1.5));
        static double At(double cos, double tau) => CloudLight.BacklitGlow(weight * Hg(cos, 0.85), 0.5 * Hg(cos, 0.9), even, tau);
        Check(Math.Abs(At(1, 0) / (2 * weight * Hg(1, 0.85) + 0.5 * Hg(1, 0.9)) - 1) < 1e-9, "all of it at the cloud's edge");
        Check(At(1, 1) > 0.65 * At(1, 0), $"thin cloud must keep its glow: {At(1, 1)} of {At(1, 0)}");
        Check(At(1, 4) > 20 * At(0, 4), "at an optical depth of 4 there is still a bright patch in front of the sun");
        // The round spot over a dark cloud (docs/visual/2026-12-23-glow-through-clouds): it was 17 times what lies 90 degrees off.
        Check(At(1, 20) < even, $"an opaque cloud must not glow in front of the light: {At(1, 20)}, evenly spread {even}");
        for (double tau = 0; tau < 40; tau += 0.1)
            Check(At(1, tau + 0.1) < At(1, tau) && At(1, tau) >= At(0.5, tau), $"must fall with the depth and away from the light, at {tau}");

        float[] depths = Enumerable.Range(0, Grid).Select(i => i * 0.4f).ToArray();
        float[] lobes = Enumerable.Range(0, Grid / 3).Select(i => 0.001f + i * 0.0125f).ToArray();
        await GpuFloatGrid("res://tests/cloud_light_parity.gdshader", new Action<ShaderMaterial>[] { m =>
        {
            m.SetShaderParameter("glow", true);
            m.SetShaderParameter("sines", depths);
            m.SetShaderParameter("heights", lobes);
        } }, (_, values) =>
        {
            for (int y = 0; y < Grid; y++)
                for (int x = 0; x < Grid; x++)
                {
                    double expected = CloudLight.BacklitGlow(lobes[y / 3], 19 * lobes[y / 3], 0.005, depths[x]);
                    Check(Math.Abs(values[y * Grid + x] - expected) < 1e-4 * expected + 1e-7, $"lobe {lobes[y / 3]}, depth {depths[x]}: shader {values[y * Grid + x]}, C# {expected}");
                }
        });
    }

    [Test("F7: the clouds' low-sun tint is on and the droplet phase off by default, both reach the clouds and are saved")]
    private async Task CloudLightRows()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        TuningKit.TuningState state = main.GetNode<GameTuningPanel>("Hud/TuningPanel").State;
        try
        {
            for (int i = 0; i < 5; i++)
                await NextFrame();
            var effect = main.GetNode<Clouds>("Clouds").Camera.Compositor.CompositorEffects.First(e => e.Get("meadow_low_sun").VariantType == Variant.Type.PackedFloat32Array);
            const string tint = "clouds3:meadow.low_sun_tint";
            Check(GameTuningSpec().PlacedPaths.Contains(tint), "the panel has a row for it");
            Check(state.Value(tint).AsSingle() == 1f && VolumetricClouds3.Default("meadow.low_sun_tint").AsSingle() == 1f, "on by default");
            Check(effect.Get("meadow_low_sun").AsFloat32Array() is { Length: 8 } on && on[6] == 1f, "the clouds have it");
            state.Set(tint, 0.0);
            await NextFrame();
            Check(effect.Get("meadow_low_sun").AsFloat32Array().Length == 0, "0 switches it off");
            const string droplet = "clouds3:meadow.droplet_diameter";
            Check(GameTuningSpec().PlacedPaths.Contains(droplet) && state.Value(droplet).AsSingle() == 0f && effect.Get("meadow_droplet").AsVector4() == Vector4.Zero, "a row for the droplets, off");
            state.Set(droplet, 20.0);
            Check(effect.Get("meadow_droplet").AsVector4() == CloudLight.DropletFit(20f), "the clouds take the droplets");
            string saved = state.ChangedValues().EncodeToText();
            Check(saved.Contains(tint) && saved.Contains(droplet), "saved with the tuned values");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
