using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the wind field, wind sound levels and the wind synth; marked [Test], run by TestRunner.
public partial class TestRunner
{
    /// <summary>Deterministic 16x16 noise in [0, 1], the worst case for bilinear agreement.</summary>
    private static Image TestWindImage()
    {
        var image = Image.CreateEmpty(16, 16, false, Image.Format.L8);
        uint state = 12345u;
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                state = state * 1664525u + 1013904223u;
                float v = (state >> 24) / 255f;
                image.SetPixel(x, y, new Color(v, v, v));
            }
        }
        return image;
    }

    [Test("Wind field samples like a repeating bilinear texture")]
    private static void WindFieldSampling()
    {
        Image image = TestWindImage();
        var field = WindField.FromImage(image);
        for (int i = 0; i < 16; i++)
        {
            var centre = new Vector2((i + 0.5f) / 16f, ((i * 7) % 16 + 0.5f) / 16f);
            float texel = image.GetPixel(i, (i * 7) % 16).R;
            Check(Mathf.Abs(field.Sample(centre) - texel) < 1e-5f, $"texel centre {centre}: {field.Sample(centre)} vs {texel}");
            Check(Mathf.Abs(field.Sample(centre + new Vector2(1f, -2f)) - texel) < 1e-5f, $"sampling must repeat ({centre})");
        }
        // Halfway between two texel centres is their average.
        float a = image.GetPixel(3, 5).R, b = image.GetPixel(4, 5).R;
        Check(Mathf.Abs(field.Sample(new Vector2(4f / 16f, 5.5f / 16f)) - (a + b) * 0.5f) < 1e-5f, "bilinear midpoint");
    }

    [Test("Wind offset wraps without changing the field")]
    private static void WindOffsetWrap()
    {
        var field = WindField.FromImage(TestWindImage());
        const float scale = 0.011f;
        float period = WindField.WrapUv / scale;
        Vector2 wrapped = WindField.WrapOffset(new Vector2(period * 3.25f, -period * 0.5f), scale);
        Check(wrapped.X >= 0f && wrapped.X < period && wrapped.Y >= 0f && wrapped.Y < period, $"offset not wrapped: {wrapped}");
        for (int i = 0; i < 50; i++)
        {
            var xz = new Vector2(i * 13.7f - 300f, i * -7.3f + 40f);
            var offset = new Vector2(i * 31f, i * 17f);
            float before = field.Amount(xz, offset, scale, 1f);
            float after = field.Amount(xz, offset + new Vector2(period, -period), scale, 1f);
            Check(Mathf.Abs(before - after) < 2e-3f, $"wrapping by one period changed the field at {xz}: {before} vs {after}");
        }
    }

    [Test("GPU wind_amount matches WindField.Amount")]
    private async Task WindParity()
    {
        Image image = TestWindImage();
        var field = WindField.FromImage(image);
        var texture = ImageTexture.CreateFromImage(image);
        // (offset, scale, strength) cases; samples cover several texture tiles.
        var cases = new (Vector2 Offset, float Scale, float Strength)[]
        {
            (Vector2.Zero, 0.011f, 1f),
            (new Vector2(412.3f, 87.9f), 0.011f, 2.2f),
            (new Vector2(5f, -3f), 0.03f, 0.7f),
        };
        const float spacing = 3.7f;
        var origin = new Vector2(-150f, -90f);
        try
        {
            await GpuFloatGrid("res://tests/wind_parity.gdshader",
                cases.Select(c => (Action<ShaderMaterial>)(m =>
                {
                    m.SetShaderParameter("wind_noise", texture);
                    m.SetShaderParameter("sample_origin", origin);
                    m.SetShaderParameter("sample_spacing", spacing);
                    RenderingServer.GlobalShaderParameterSet("wind_offset", c.Offset);
                    RenderingServer.GlobalShaderParameterSet("wind_scale", c.Scale);
                    RenderingServer.GlobalShaderParameterSet("wind_strength", c.Strength);
                })),
                (index, values) =>
                {
                    var c = cases[index];
                    float maxError = 0f;
                    for (int y = 0; y < Grid; y++)
                    {
                        for (int x = 0; x < Grid; x++)
                        {
                            var xz = origin + new Vector2(x, y) * spacing;
                            float gpu = values[y * Grid + x];
                            float cpu = field.Amount(xz, c.Offset, c.Scale, c.Strength);
                            maxError = Mathf.Max(maxError, float.IsFinite(gpu) ? Mathf.Abs(gpu - cpu) : float.PositiveInfinity);
                        }
                    }
                    GD.Print($"       case {index}: max |gpu - cpu| = {maxError:G3}");
                    // GPUs filter with ~8-bit sub-texel weights; on this worst-case noise
                    // that is a few thousandths of the amount's range.
                    Check(maxError <= 0.02f * c.Strength,
                        $"case {index}: wind amount mismatch {maxError}; shaders/wind.gdshaderinc and WindField.cs have drifted apart");
                });
        }
        finally
        {
            RenderingServer.GlobalShaderParameterSet("wind_offset", Vector2.Zero);
            RenderingServer.GlobalShaderParameterSet("wind_scale", 0.011f);
            RenderingServer.GlobalShaderParameterSet("wind_strength", 1f);
        }
    }

    [Test("Wind sound levels rise by the exponent around the reference wind")]
    private static void WindLevelExponents()
    {
        foreach (float exponent in new[] { 0f, 0.5f, 1f, 2f, 3f })
        {
            Check(Mathf.IsEqualApprox(WindAudio.Level(0.25f, 0.25f, 0.04f, exponent), 0.04f), $"exponent {exponent}: the reference wind must give the reference level");
            float rise = Mathf.LinearToDb(WindAudio.Level(0.5f, 0.25f, 0.04f, exponent) / 0.04f);
            Check(Mathf.Abs(rise - 6.02f * exponent) < 0.05f, $"exponent {exponent}: doubling the wind rose {rise:0.0} dB, expected {6.02f * exponent:0.0}");
        }
        Check(WindAudio.Level(0f, 0.25f, 0.04f, 1.5f) == 0f, "no wind, no sound");
    }

    [Test("Rustle weights follow a real field of grass")]
    private static void RustleWeightsArePhysical()
    {
        float[] radii = { 1f, 2f, 4f, 7f, 12f, 20f, 32f, 50f };
        float[] areas = WindAudio.SampleAreas(radii, 16);
        float covered = areas.Sum() * 16f;
        Check(Mathf.Abs(covered - Mathf.Pi * 62.5f * 62.5f) < 1f, $"samples must tile the disc out to 62.5 m (cover {covered:0} m²)");

        // Without ground absorption, inverse-square spreading over an area source gives
        // about equal rustle per doubling of distance: no ring dominates.
        float Ring(int i, float ear, float db) => WindAudio.RustleWeight(radii[i], areas[i], ear, db) * 16f;
        var shares = Enumerable.Range(2, 5).Select(i => Ring(i, 1.65f, 0f) / Mathf.Log(radii[i + 1] / radii[i - 1])).ToList();
        Check(shares.Max() / shares.Min() < 1.6f, $"rings from 4 to 32 m should weigh about the same per doubling: {string.Join(", ", shares.Select(v => v.ToString("0.00")))}");

        Check(Ring(7, 1.65f, 15f) < Ring(7, 1.65f, 0f) * 0.9f, "ground absorption must quieten the far field");
        Check(Ring(0, 1.65f, 15f) / Ring(0, 1.65f, 0f) > 0.89f, "ground absorption barely touches the grass at your feet (under 0.5 dB)");
        for (int i = 0; i < radii.Length; i++)
        {
            Check(Ring(i, 10f, 15f) < Ring(i, 1.65f, 15f), $"ring {radii[i]} m must get quieter as you rise");
            Check(float.IsFinite(Ring(i, 0f, 15f)), $"ring {radii[i]} m must stay finite with the ears in the grass");
        }
        Check(Ring(0, 30f, 15f) / Ring(radii.Length - 1, 30f, 15f) < Ring(0, 1.65f, 15f) / Ring(radii.Length - 1, 1.65f, 15f),
            "high above, near and far grass blend; standing, the grass at your feet stands out");
    }

    private const int SynthRate = 44100;

    /// <summary>Renders two seconds (the first discarded so filters and ramps settle).</summary>
    private static Vector2[] RenderSynth(WindSound sound, float pitchScale = 1f, float highCut = 0f)
    {
        var synth = new WindSynth(SynthRate, seed: 7) { PitchScale = pitchScale, HighCut = highCut };
        var buffer = new Vector2[SynthRate];
        synth.Render(buffer, sound);
        synth.Render(buffer, sound);
        return buffer;
    }

    private static (float Left, float Right) Rms(Vector2[] frames)
    {
        double l = 0, r = 0;
        foreach (Vector2 f in frames)
        {
            l += f.X * f.X;
            r += f.Y * f.Y;
        }
        return ((float)Math.Sqrt(l / frames.Length), (float)Math.Sqrt(r / frames.Length));
    }

    [Test("Wind synth is silent without wind")]
    private static void WindSynthSilent()
    {
        var (l, r) = Rms(RenderSynth(default));
        Check(l < 1e-6f && r < 1e-6f, $"expected silence, got rms {l}, {r}");
    }

    [Test("Wind synth layers grow louder with their gain")]
    private static void WindSynthLoudness()
    {
        var layers = new (string Name, Func<float, WindSound> Make)[]
        {
            ("rumble", g => new WindSound(Rumble: g)),
            ("whoosh", g => new WindSound(Whoosh: g, Pitch: 0.5f)),
            ("rustle", g => new WindSound(RustleLeft: g, RustleRight: g)),
        };
        foreach (var (name, make) in layers)
        {
            float quiet = Rms(RenderSynth(make(0.1f))).Left;
            float loud = Rms(RenderSynth(make(0.4f))).Left;
            Check(quiet > 1e-4f, $"{name} is inaudible at gain 0.1 (rms {quiet})");
            Check(loud > quiet * 2.5f, $"{name}: rms {loud} at gain 0.4 vs {quiet} at 0.1");
        }
    }

    /// <summary>Zero crossings per second, a cheap proxy for the dominant frequency.</summary>
    private static float CrossingRate(Vector2[] frames)
    {
        int crossings = 0;
        for (int i = 1; i < frames.Length; i++)
        {
            if ((frames[i - 1].X < 0f) != (frames[i].X < 0f))
                crossings++;
        }
        return crossings * (float)SynthRate / frames.Length;
    }

    [Test("Wind synth whoosh rises in pitch")]
    private static void WindSynthPitch()
    {
        float low = CrossingRate(RenderSynth(new WindSound(Whoosh: 0.3f, Pitch: 0f)));
        float high = CrossingRate(RenderSynth(new WindSound(Whoosh: 0.3f, Pitch: 1f)));
        Check(high > low * 2f, $"whoosh pitch barely moves: {low} -> {high} crossings/s");
    }

    [Test("Wind synth pitch scale shifts the whole sound down")]
    private static void WindSynthPitchScale()
    {
        // The rustle is broadband (its top is shaped by the high cut, not the
        // pitch), so its crossing rate moves less than the tonal whoosh's.
        var cases = new (WindSound Sound, float MaxRatio)[]
        {
            (new WindSound(Whoosh: 0.3f, Pitch: 0.5f), 0.8f),
            (new WindSound(RustleLeft: 0.4f, RustleRight: 0.4f), 0.92f),
        };
        foreach (var (sound, maxRatio) in cases)
        {
            float normal = CrossingRate(RenderSynth(sound));
            float lower = CrossingRate(RenderSynth(sound, pitchScale: 0.6f));
            Check(lower < normal * maxRatio, $"{sound}: pitch scale 0.6 gives {lower} crossings/s vs {normal}");
        }
    }

    [Test("Wind synth high cut softens the top, not the level")]
    private static void WindSynthHighCut()
    {
        var sound = new WindSound(Rumble: 0.3f, Whoosh: 0.3f, Pitch: 0.5f, RustleLeft: 0.4f, RustleRight: 0.4f);
        Vector2[] open = RenderSynth(sound), soft = RenderSynth(sound, highCut: 2500f);
        Check(CrossingRate(soft) < CrossingRate(open) * 0.7f, $"high cut barely changes the top: {CrossingRate(open)} -> {CrossingRate(soft)} crossings/s");
        float level = Rms(soft).Left / Rms(open).Left;
        Check(level > 0.6f, $"high cut must not make it much quieter (level x{level:0.00})");
    }

    [Test("Wind synth pans the rustle")]
    private static void WindSynthPan()
    {
        var (l, r) = Rms(RenderSynth(new WindSound(RustleLeft: 0.5f, RustleRight: 0.05f)));
        Check(l > r * 4f, $"rustle not panned left: rms {l} vs {r}");
    }

    [Test("Wind synth output stays bounded")]
    private static void WindSynthBounded()
    {
        foreach (Vector2 f in RenderSynth(new WindSound(5f, 5f, 1f, 5f, 5f)))
            Check(Mathf.Abs(f.X) <= 1f && Mathf.Abs(f.Y) <= 1f && float.IsFinite(f.X), $"sample out of range: {f}");
    }
}
