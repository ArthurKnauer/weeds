using System;
using Godot;

namespace Meadow;

/// <summary>
/// The wind field's parameters for one frame, packed exactly as the shaders
/// get them (the wind globals of shaders/wind.gdshaderinc, which documents
/// each). <see cref="WindController"/> builds one per frame; the shaders get
/// it through <see cref="Apply"/> and the CPU evaluates it with
/// <see cref="WindField.Amount(Vector2, in WindState, float, out float)"/>.
/// </summary>
public readonly record struct WindState(
    float Strength, Vector2 Axis, float Scale, Vector4 GustOffsets, Vector4 Waves, Vector4 Shape)
{
    private static readonly StringName StrengthName = "wind_strength", AxisName = "wind_axis", ScaleName = "wind_scale",
        GustOffsetsName = "wind_gust_offsets", WavesName = "wind_waves", ShapeName = "wind_shape";

    /// <summary>The globals <see cref="Apply"/> sets (not <c>wind_direction</c>: the plants' bend, not the field).</summary>
    public static readonly string[] GlobalNames =
        { StrengthName, AxisName, ScaleName, GustOffsetsName, WavesName, ShapeName };

    public void Apply()
    {
        ShaderGlobals.Publish(StrengthName, Strength);
        ShaderGlobals.Publish(AxisName, Axis);
        ShaderGlobals.Publish(ScaleName, Scale);
        ShaderGlobals.Publish(GustOffsetsName, GustOffsets);
        ShaderGlobals.Publish(WavesName, Waves);
        ShaderGlobals.Publish(ShapeName, Shape);
    }
}

/// <summary>
/// CPU mirror of <c>wind_amount_detail</c> in shaders/wind.gdshaderinc:
/// samples the same noise image with the same bilinear, repeating filter and
/// applies the same formula, so audio (and anything else on the CPU) feels
/// the gusts the grass shows. A GPU parity test guards the two against drift.
/// </summary>
public sealed class WindField
{
    /// <summary>WIND_LAYER_B_SCALE: the second gust sample's scale.</summary>
    public const float LayerBScale = 1.37f;
    /// <summary>WIND_GUST_GAIN: bend amount per squared gust.</summary>
    public const float GustGain = 1.25f;

    private readonly float[] _values;
    private readonly int _width;
    private readonly int _height;

    public WindField(float[] values, int width, int height)
    {
        if (width <= 0 || height <= 0 || values.Length != width * height)
            throw new ArgumentException("values must hold width * height samples");
        _values = values;
        _width = width;
        _height = height;
    }

    /// <summary>Reads the red channel (as the shader's <c>.r</c>) of an uncompressed image.</summary>
    public static WindField FromImage(Image image)
    {
        int w = image.GetWidth(), h = image.GetHeight();
        var values = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                values[y * w + x] = image.GetPixel(x, y).R;
        return new WindField(values, w, h);
    }

    /// <summary>Bilinear, repeating sample at uv, matching GPU texel-centre conventions.</summary>
    public float Sample(Vector2 uv)
    {
        float px = uv.X * _width - 0.5f;
        float py = uv.Y * _height - 0.5f;
        float fx = Mathf.Floor(px), fy = Mathf.Floor(py);
        float tx = px - fx, ty = py - fy;
        int x0 = Wrap((int)fx, _width), y0 = Wrap((int)fy, _height);
        int x1 = Wrap(x0 + 1, _width), y1 = Wrap(y0 + 1, _height);
        float top = Mathf.Lerp(_values[y0 * _width + x0], _values[y0 * _width + x1], tx);
        float bottom = Mathf.Lerp(_values[y1 * _width + x0], _values[y1 * _width + x1], tx);
        return Mathf.Lerp(top, bottom, ty);
    }

    /// <summary>Field bend amount at xz; see <c>wind_amount_detail</c>.</summary>
    public float Amount(Vector2 xz, in WindState s, float detail, out float gust)
    {
        var f = new Vector2(xz.Dot(s.Axis), xz.Dot(new Vector2(-s.Axis.Y, s.Axis.X)));
        Vector2 uvA = new Vector2(f.X / s.Shape.X, f.Y) * s.Scale - new Vector2(s.GustOffsets.X, s.GustOffsets.Y);
        Vector2 uvB = new Vector2(f.Y, -f.X / s.Shape.X) * (s.Scale * LayerBScale) - new Vector2(s.GustOffsets.Z, s.GustOffsets.W);
        Vector2 uvGroup = f * s.Shape.Z - new Vector2(s.Waves.Z, s.Waves.W);
        float envelope = Envelope(Sample(uvA), Sample(uvB));
        float wave = Wave(f, Sample(uvGroup), s) * detail;
        float field = envelope * envelope * GustGain + envelope * wave * s.Shape.Y;
        gust = Mathf.Sqrt(field / GustGain);
        return s.Strength * field;
    }

    public float Amount(Vector2 xz, in WindState s) => Amount(xz, s, 1f, out _);

    /// <summary>Bins of <see cref="GustHistogram"/>: gust² from 0 to this (the field stays below 1.6).</summary>
    public const float HistogramMax = 2f;
    public const int HistogramBins = 128;

    /// <summary>
    /// How much of the field has each gust² (<see cref="HistogramBins"/> bins up to
    /// <see cref="HistogramMax"/>, summing to 1), with waves of waveStrength kept by
    /// detail. Only the noise and the wave strength shape it, not the scales or
    /// offsets, so it is sampled once per change on a 128² grid over 2 km, many
    /// noise tiles. <see cref="MeanSheen"/> averages the sheen over it.
    /// </summary>
    public float[] GustHistogram(float waveStrength, float detail)
    {
        var s = new WindState(1f, Vector2.Right, 0.011f, Vector4.Zero,
            new Vector4(0f, 0.4f, 0f, 0f), new Vector4(2f, waveStrength, 1f / 120f, 60f));
        const int n = 128;
        const float step = 15.63f; // not a divisor of any tile, so the grid doesn't alias with the noise
        var bins = new float[HistogramBins];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Amount(new Vector2(x * step, y * step), s, detail, out float gust);
                int i = Math.Clamp((int)(gust * gust / HistogramMax * HistogramBins), 0, HistogramBins - 1);
                bins[i] += 1f / (n * n);
            }
        return bins;
    }

    /// <summary><c>wind_sheen_lightness</c>: how much of their lighter sides plants bent by
    /// bend (strength x gust²) show, 0 upright to 1 flat.</summary>
    public static float SheenLightness(float bend, float saturation) => 1f - Mathf.Exp(-bend / Mathf.Max(saturation, 1e-3f));

    /// <summary>The field's mean <see cref="SheenLightness"/> at this strength, over a <see cref="GustHistogram"/>.</summary>
    public static float MeanSheen(float[] histogram, float strength, float saturation)
    {
        float mean = 0f;
        for (int i = 0; i < histogram.Length; i++)
            mean += histogram[i] * SheenLightness(strength * (i + 0.5f) * HistogramMax / histogram.Length, saturation);
        return mean;
    }

    /// <summary><c>wind_envelope</c>.</summary>
    public static float Envelope(float a, float b) => Mathf.Clamp(0.5f + (a + b - 1f) * 0.7071f, 0f, 1f);

    /// <summary><c>wind_wave</c>.</summary>
    public static float Wave(Vector2 f, float group, in WindState s)
    {
        float phase = f.X * s.Waves.Y - s.Waves.X + (group - 0.5f) * 0.5f;
        float crest = 0.5f + 0.5f * Mathf.Cos(Mathf.Tau * (phase - Mathf.Floor(phase)));
        return crest * crest * Mathf.SmoothStep(0.3f, 0.7f, group); // wind_wave_group
    }

    /// <summary><c>wind_wave_detail</c>: share of the waves kept at a distance (m) from the viewer.</summary>
    public static float WaveDetail(float distance, in WindState s) =>
        1f - Mathf.SmoothStep(s.Shape.W * 0.5f, s.Shape.W, distance);

    private static int Wrap(int i, int n) => ((i % n) + n) % n;
}
