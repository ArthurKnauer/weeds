using System;
using Godot;

namespace Meadow;

/// <summary>
/// CPU mirror of <c>wind_amount</c> in shaders/wind.gdshaderinc: samples the
/// same noise image with the same bilinear, repeating filter and applies the
/// same formula, so audio (and anything else on the CPU) feels the gusts the
/// grass shows. A GPU parity test guards the two against drift.
/// </summary>
public sealed class WindField
{
    public const float RippleScale = 4.3f;
    public static readonly Vector2 RippleOffset = new(0.37f, 0.71f);

    /// <summary>
    /// UV period after which the field (gust and ripple layer) repeats exactly:
    /// the smallest whole number of noise tiles that is also whole after the
    /// ripple's 4.3x scale. The travelled offset wraps at this many tiles.
    /// </summary>
    public const float WrapUv = 10f;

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

    /// <summary>Field bend amount at xz; see <c>wind_amount</c>.</summary>
    public float Amount(Vector2 xz, Vector2 offset, float scale, float strength, out float gust)
    {
        Vector2 uv = (xz - offset) * scale;
        gust = Sample(uv);
        float ripple = Sample(uv * RippleScale + RippleOffset);
        return strength * (gust * gust * 1.25f + ripple * 0.2f);
    }

    public float Amount(Vector2 xz, Vector2 offset, float scale, float strength) => Amount(xz, offset, scale, strength, out _);

    /// <summary>Wraps a travelled offset into [0, WrapUv / scale) per axis; the field is unchanged.</summary>
    public static Vector2 WrapOffset(Vector2 offset, float scale)
    {
        float period = WrapUv / scale;
        return new Vector2(Mathf.PosMod(offset.X, period), Mathf.PosMod(offset.Y, period));
    }

    private static int Wrap(int i, int n) => ((i % n) + n) % n;
}
