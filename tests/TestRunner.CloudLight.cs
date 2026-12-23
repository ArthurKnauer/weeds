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

    [Test("F7: the clouds' low-sun tint is on by default, saved when changed, and off leaves the clouds the one colour")]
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
            Check(state.ChangedValues().EncodeToText().Contains(tint), "saved with the tuned values");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
