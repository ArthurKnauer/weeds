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

    /// <summary>A wind state with the scene's defaults (WindController), at strength 1.</summary>
    private static WindState TestWindState(float strength = 1f, float scale = 0.011f, Vector4 offsets = default, float phase = 0f) =>
        new(strength, new Vector2(0.8192f, 0.5736f), scale, offsets,
            new Vector4(phase, 0.4f, 0.31f, 0.77f), new Vector4(2f, 0.6f, 1f / 60f, 60f));

    [Test("Wind offsets and wave phase wrap without changing the field")]
    private static void WindOffsetWrap()
    {
        var field = WindField.FromImage(TestWindImage());
        WindState state = TestWindState(offsets: new Vector4(0.2f, 0.7f, 0.45f, 0.05f), phase: 0.3f);
        WindState shifted = state with
        {
            GustOffsets = state.GustOffsets + new Vector4(1f, -2f, 3f, -1f),
            Waves = state.Waves + new Vector4(1f, 0f, -1f, 2f),
        };
        for (int i = 0; i < 50; i++)
        {
            var xz = new Vector2(i * 13.7f - 300f, i * -7.3f + 40f);
            float before = field.Amount(xz, state), after = field.Amount(xz, shifted);
            Check(Mathf.Abs(before - after) < 2e-3f, $"wrapping by whole tiles changed the field at {xz}: {before} vs {after}");
        }
    }

    [Test("Wind waves fade with distance and ride on the gusts")]
    private static void WindWaveDetail()
    {
        var field = WindField.FromImage(TestWindImage());
        WindState state = TestWindState();
        Check(WindField.WaveDetail(0f, state) == 1f && WindField.WaveDetail(60f, state) == 0f, "waves: full near, gone at the fade end");
        float withWaves = 0f, without = 0f;
        for (int i = 0; i < 400; i++)
        {
            var xz = new Vector2(i * 1.37f, i * -0.71f);
            withWaves += field.Amount(xz, state, 1f, out _);
            without += field.Amount(xz, state, 0f, out _);
            field.Amount(xz, state, 1f, out float gust);
            Check(Mathf.IsEqualApprox(gust * gust * WindField.GustGain, field.Amount(xz, state, 1f, out _)), "gust is the equivalent gust of the amount");
        }
        Check(withWaves > without * 1.05f, $"waves must add bend: {withWaves} vs {without}");
    }

    [Test("GPU wind_amount matches WindField.Amount")]
    private async Task WindParity()
    {
        Image image = TestWindImage();
        var field = WindField.FromImage(image);
        var texture = ImageTexture.CreateFromImage(image);
        // Samples cover several texture tiles.
        var cases = new[]
        {
            TestWindState(),
            TestWindState(2.2f, 0.011f, new Vector4(0.41f, 0.88f, 0.13f, 0.5f), 0.62f),
            TestWindState(0.7f, 0.03f, new Vector4(0.9f, 0.1f, 0.7f, 0.3f), 0.95f) with { Shape = new Vector4(1f, 1.2f, 0.05f, 60f) },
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
                    c.Apply();
                })),
                (index, values) =>
                {
                    WindState c = cases[index];
                    float maxError = 0f;
                    for (int y = 0; y < Grid; y++)
                    {
                        for (int x = 0; x < Grid; x++)
                        {
                            var xz = origin + new Vector2(x, y) * spacing;
                            float gpu = values[y * Grid + x];
                            float cpu = field.Amount(xz, c);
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
            foreach (string name in WindState.GlobalNames)
                ShaderGlobals.Reset(name);
        }
    }

    [Test("Canopy simulation follows the wind with a damped spring's overshoot")]
    private async Task CanopySimStepResponse()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var wind = main.GetNode<WindController>("Wind");
            var sim = main.GetNode<CanopySim>("CanopySim");
            var player = main.GetNode<Node3D>("Player");
            // A still field: gusts frozen, no waves, a steady direction and strength.
            wind.Speed = 0f;
            wind.Breathing = 0f;
            wind.DirectionWanderDegrees = 0f;
            wind.WaveStrength = 0f;
            sim.CouplingSpeed = 0f;
            sim.Enabled = true; // restart: every cell at its target
            for (int i = 0; i < 5 || wind.Field == null; i++)
                await NextFrame();

            // The windiest cell within 10 m of the player.
            Vector2 world = WorldOrigin.ToWorld(player.GlobalPosition);
            var home = new Vector2I(Mathf.FloorToInt(world.X / CanopySim.CellSize), Mathf.FloorToInt(world.Y / CanopySim.CellSize));
            Vector2I cell = home;
            for (int z = -40; z <= 40; z += 2)
                for (int x = -40; x <= 40; x += 2)
                {
                    var c = home + new Vector2I(x, z);
                    if (wind.Amount(((Vector2)c + new Vector2(0.5f, 0.5f)) * CanopySim.CellSize)
                        > wind.Amount(((Vector2)cell + new Vector2(0.5f, 0.5f)) * CanopySim.CellSize))
                        cell = c;
                }
            var texel = new Vector2I(Mathf.PosMod(cell.X, CanopySim.GridSize), Mathf.PosMod(cell.Y, CanopySim.GridSize));
            Vector2 centre = ((Vector2)cell + new Vector2(0.5f, 0.5f)) * CanopySim.CellSize;
            Vector2 Bend()
            {
                Color c = sim.LatestState!.GetTexture().GetImage().GetPixelv(texel);
                return new Vector2(c.R, c.G);
            }
            Vector2 Target() => wind.Direction * wind.Amount(centre);

            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Vector2 before = Target();
            Check(before.Length() > 0.05f, $"the test needs some wind at the player: {before}");
            Check((Bend() - before).Length() < 0.02f * wind.Strength, $"at rest the canopy holds its target: {Bend()} vs {before}");

            wind.Strength *= 2f;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); // the wind has applied it
            Vector2 after = Target();
            float along(Vector2 b) => (b - before).Dot(after - before) / (after - before).LengthSquared();
            float peak = 0f, simulated = 0f;
            while (simulated < 8f)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                simulated += Mathf.Min((float)GetProcessDeltaTime(), CanopySim.MaxStep);
                peak = Mathf.Max(peak, along(Bend()));
            }
            Vector2 settled = Bend();
            // A damped spring at ratio 0.5 overshoots by exp(-pi z / sqrt(1 - z^2)) = 16 %.
            float expected = Mathf.Exp(-Mathf.Pi * sim.DampingRatio / Mathf.Sqrt(1f - sim.DampingRatio * sim.DampingRatio));
            Check(Mathf.Abs(peak - 1f - expected) < 0.05f, $"overshoot {peak - 1f:0.000}, a damped spring gives {expected:0.000}");
            // GPU and CPU wind agree within the parity test's 0.02 x strength.
            Check((settled - after).Length() < 0.02f * wind.Strength, $"after 8 s the canopy settles at the new target: {settled} vs {after}");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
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

    [Test("Blade sway texture imports as signed floats")]
    private static void BladeSwayTexture()
    {
        // A VRAM-compressed or 8-bit import would clamp the signed N(0, 1) motion.
        var texture = GD.Load<Texture2D>("res://assets/wind/blade_sway.exr");
        Image image = texture.GetImage();
        Check(image.GetFormat() is Image.Format.Rgh or Image.Format.Rgf or Image.Format.Rgbah or Image.Format.Rgbaf,
            $"format {image.GetFormat()}, expected float");
        double sum = 0, sumSq = 0, min = 0, max = 0;
        for (int y = 0; y < image.GetHeight(); y++)
        {
            for (int x = 0; x < image.GetWidth(); x++)
            {
                float v = image.GetPixel(x, y).R;
                sum += v;
                sumSq += v * v;
                min = Math.Min(min, v);
                max = Math.Max(max, v);
            }
        }
        int n = image.GetWidth() * image.GetHeight();
        double mean = sum / n, std = Math.Sqrt(sumSq / n - mean * mean);
        Check(Math.Abs(mean) < 0.01 && Math.Abs(std - 1.0) < 0.01, $"mean {mean:0.000}, std {std:0.000}, expected N(0, 1)");
        Check(min < -2.5 && max > 2.5, $"range {min:0.00}..{max:0.00}: clamped?");
    }
}
