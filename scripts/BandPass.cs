using System;

namespace Meadow;

/// <summary>RBJ cookbook band-pass (constant 0 dB peak gain), retunable per sample; for the synths (<see cref="FootstepSynth"/>, <see cref="GhostSynth"/>).</summary>
public sealed class BandPass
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
