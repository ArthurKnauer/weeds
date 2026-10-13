using System;

namespace Meadow;

/// <summary>
/// Synthesises one footstep in long grass, as mono samples in [-1, 1]:
/// <list type="bullet">
/// <item>a swish of stems brushed aside by the leg (noise through a rising band-pass),</item>
/// <item>a soft, low thud of the heel on soil, then a weaker one from the toe,</item>
/// <item>a crackle of stems snapping underfoot (sparse, short noise grains).</item>
/// </list>
/// Every seed gives a different but similar step. Pure, so it is unit tested;
/// <see cref="FootstepAudio"/> turns a few seeds into sounds.
/// </summary>
public static class FootstepSynth
{
    public const float Seconds = 0.42f;

    public static float[] Render(int rate, int seed)
    {
        var rng = new Random(seed);
        int n = (int)(Seconds * rate);
        var output = new float[n];

        // Swish: band-passed noise whose centre rises as the leg sweeps through.
        float swishLength = R(rng, 0.16f, 0.22f);
        float swishFrom = R(rng, 900f, 1300f), swishTo = R(rng, 2600f, 3600f);
        var swishBand = new BandPass();
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / rate;
            if (t > swishLength)
                break;
            float u = t / swishLength;
            swishBand.Tune(rate, swishFrom + (swishTo - swishFrom) * u, 0.9f);
            float envelope = MathF.Sin(MathF.PI * MathF.Pow(u, 0.6f)) * (1f - u * 0.4f);
            output[i] += swishBand.Process(Noise(rng)) * envelope * 1.2f;
        }

        // Heel, then toe: short decaying low sines with a falling pitch.
        float heel = R(rng, 0.035f, 0.05f);
        float toe = heel + R(rng, 0.07f, 0.1f);
        Thud(output, rate, heel, R(rng, 85f, 105f), 0.45f);
        Thud(output, rate, toe, R(rng, 95f, 120f), 0.25f);

        // Crackle: grains clustered after each impact, decaying in density.
        var crackleBand = new BandPass();
        crackleBand.Tune(rate, R(rng, 3000f, 4200f), 0.7f);
        float[] crackle = new float[n];
        foreach (float impact in new[] { heel, toe })
        {
            int grains = rng.Next(14, 22);
            for (int g = 0; g < grains; g++)
            {
                float start = impact + MathF.Pow((float)rng.NextDouble(), 2f) * 0.14f;
                int first = (int)(start * rate);
                int length = (int)(R(rng, 0.002f, 0.006f) * rate);
                float amplitude = R(rng, 0.2f, 0.6f) * (1f - (start - impact) / 0.16f);
                for (int i = 0; i < length && first + i < n; i++)
                    crackle[first + i] += Noise(rng) * amplitude * MathF.Exp(-6f * i / length);
            }
        }
        for (int i = 0; i < n; i++)
            output[i] += crackleBand.Process(crackle[i]) * 1.1f;

        // Normalise and fade the tail, so every variant peaks alike and ends silent.
        float peak = 1e-6f;
        foreach (float v in output)
            peak = MathF.Max(peak, MathF.Abs(v));
        int fade = rate / 50;
        for (int i = 0; i < n; i++)
        {
            float tail = MathF.Min(1f, (n - 1 - i) / (float)fade);
            output[i] = output[i] / peak * 0.9f * tail;
        }
        return output;
    }

    private static void Thud(float[] output, int rate, float at, float frequency, float amplitude)
    {
        int first = (int)(at * rate);
        double phase = 0.0;
        for (int i = first; i < output.Length; i++)
        {
            float t = (float)(i - first) / rate;
            float envelope = (1f - MathF.Exp(-t / 0.003f)) * MathF.Exp(-t / 0.045f);
            if (t > 0.05f && envelope < 1e-4f)
                break;
            phase += 2.0 * Math.PI * frequency * (1f - 0.3f * MathF.Min(t / 0.08f, 1f)) / rate;
            output[i] += (float)Math.Sin(phase) * envelope * amplitude;
        }
    }

    private static float R(Random rng, float min, float max) => min + (max - min) * (float)rng.NextDouble();

    private static float Noise(Random rng) => (float)rng.NextDouble() * 2f - 1f;

    /// <summary>RBJ cookbook band-pass (constant 0 dB peak gain), retunable per sample.</summary>
    private sealed class BandPass
    {
        private float _b0, _b2, _a1, _a2;
        private float _x1, _x2, _y1, _y2;

        public void Tune(int rate, float centre, float q)
        {
            float w = 2f * MathF.PI * centre / rate;
            float alpha = MathF.Sin(w) / (2f * q);
            float a0 = 1f + alpha;
            _b0 = alpha / a0;
            _b2 = -alpha / a0;
            _a1 = -2f * MathF.Cos(w) / a0;
            _a2 = (1f - alpha) / a0;
        }

        public float Process(float x)
        {
            float y = _b0 * x + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1;
            _x1 = x;
            _y2 = _y1;
            _y1 = y;
            return y;
        }
    }
}
