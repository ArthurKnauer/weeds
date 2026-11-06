using System;
using Godot;

namespace Meadow;

/// <summary>Target levels for <see cref="WindSynth"/>, all 0 for silence.</summary>
/// <param name="Rumble">Low turbulence at the ears (brown noise, low-passed).</param>
/// <param name="Whoosh">Band-passed pink noise, the "sound of wind".</param>
/// <param name="Pitch">0..1: whoosh band centre from ~200 Hz up to ~1.6 kHz (times <see cref="WindSynth.PitchScale"/>); rises with gust speed.</param>
/// <param name="RustleLeft">Grass rustle heard on the left (high-passed crackling noise).</param>
/// <param name="RustleRight">Grass rustle heard on the right.</param>
public readonly record struct WindSound(float Rumble = 0f, float Whoosh = 0f, float Pitch = 0f, float RustleLeft = 0f, float RustleRight = 0f);

/// <summary>
/// Procedural wind sound: three noise layers through filters whose levels and
/// pitch follow a <see cref="WindSound"/>. Parameters glide linearly across
/// each rendered block, so callers can update once per frame without zipper
/// noise. Pure C# (no engine audio), deterministic per seed.
///
/// <see cref="PitchScale"/> moves every filter frequency together (a pitch
/// shift of the whole sound) and <see cref="HighCut"/> softens what is left at
/// the top, so the wind can be made gentler without changing its loudness.
/// </summary>
public sealed class WindSynth
{
    private readonly float _rate;
    private uint _noise;
    private WindSound _current;

    // Rumble: brown noise -> low-pass, with a slow random flutter.
    private float _brown;
    private Svf _rumbleFilter;
    private float _flutter, _flutterTarget;
    private int _flutterCountdown;

    // Whoosh and rustle are decorrelated per channel for width.
    private readonly Pink[] _pink = { new(), new() };
    private readonly Svf[] _whooshFilter = new Svf[2];
    private readonly Svf[] _rustleFilter = new Svf[2];
    private readonly float[] _rustleSmooth = new float[2];
    private readonly float[] _crackle = new float[2];
    private readonly Svf[] _softening = new Svf[2];

    private const float RumbleCutoff = 160f;
    private const float WhooshLow = 200f;
    private const float WhooshOctaves = 3f;
    private const float WhooshQ = 1.6f;
    private const float RustleCutoff = 1800f;
    private const float RustleSmoothing = 7000f;

    /// <summary>Multiplies every filter frequency: below 1 shifts the whole sound down.</summary>
    public float PitchScale { get; set; } = 1f;

    /// <summary>Corner (Hz) of a gentle 12 dB/octave low-pass on the output; 0 turns it off.</summary>
    public float HighCut { get; set; }

    public WindSynth(int mixRate, uint seed = 1)
    {
        _rate = mixRate;
        _noise = seed == 0 ? 1u : seed;
    }

    /// <summary>Fills <paramref name="output"/> (stereo frames in [-1, 1]), gliding toward <paramref name="target"/>.</summary>
    public void Render(Span<Vector2> output, WindSound target)
    {
        if (output.Length == 0)
            return;
        // A NaN level would latch into the filters and silence the channel for good.
        target = new WindSound(Finite(target.Rumble), Finite(target.Whoosh), Finite(target.Pitch),
            Finite(target.RustleLeft), Finite(target.RustleRight));
        WindSound from = _current;
        float scale = Mathf.Max(PitchScale, 0.05f);
        float rumbleG = Tan(RumbleCutoff * scale), rustleG = Tan(RustleCutoff * scale);
        float rustleSmoothing = 1f - Mathf.Exp(-Mathf.Tau * Mathf.Min(RustleSmoothing * scale, _rate * 0.45f) / _rate);
        bool soften = HighCut > 0f;
        float softG = Tan(HighCut);
        float crackleSmoothing = 1f - Mathf.Exp(-Mathf.Tau * 40f / _rate);
        float flutterSmoothing = 1f - Mathf.Exp(-Mathf.Tau * 1.5f / _rate);

        for (int i = 0; i < output.Length; i++)
        {
            float t = (i + 1f) / output.Length;
            float rumble = Mathf.Lerp(from.Rumble, target.Rumble, t);
            float whoosh = Mathf.Lerp(from.Whoosh, target.Whoosh, t);
            float pitch = Mathf.Lerp(from.Pitch, target.Pitch, t);
            float rustleL = Mathf.Lerp(from.RustleLeft, target.RustleLeft, t);
            float rustleR = Mathf.Lerp(from.RustleRight, target.RustleRight, t);

            // Rumble (mono): brown noise, low-passed, slowly fluttering.
            _brown = _brown * 0.996f + White() * 0.06f;
            if (--_flutterCountdown <= 0)
            {
                _flutterTarget = 0.55f + 0.45f * Mathf.Abs(White());
                _flutterCountdown = (int)(_rate * 0.12f);
            }
            _flutter += (_flutterTarget - _flutter) * flutterSmoothing;
            float rumbleOut = _rumbleFilter.LowPass(_brown, rumbleG, 1.4f) * rumble * _flutter * 1.6f;

            float whooshG = Tan(WhooshLow * scale * Mathf.Pow(2f, Mathf.Clamp(pitch, 0f, 1f) * WhooshOctaves));
            var frame = Vector2.Zero;
            for (int c = 0; c < 2; c++)
            {
                // Whoosh: pink noise band-passed (unity peak gain).
                float band = _whooshFilter[c].BandPass(_pink[c].Next(White()), whooshG, 1f / WhooshQ) / WhooshQ;
                float whooshOut = band * whoosh * 1.8f;

                // Rustle: high-passed white noise, gently low-passed, amplitude
                // modulated by a fast random envelope so it crackles.
                float high = _rustleFilter[c].HighPass(White(), rustleG, 1.2f);
                _rustleSmooth[c] += (high - _rustleSmooth[c]) * rustleSmoothing;
                _crackle[c] += (Mathf.Abs(White()) - _crackle[c]) * crackleSmoothing;
                float crackle = 0.3f + 2.4f * _crackle[c] * _crackle[c];
                float rustleOut = _rustleSmooth[c] * crackle * (c == 0 ? rustleL : rustleR) * 0.9f;

                float mix = rumbleOut + whooshOut + rustleOut;
                if (soften)
                    mix = _softening[c].LowPass(mix, softG, 1.4142f); // Butterworth Q
                float sample = Mathf.Tanh(mix);
                if (c == 0)
                    frame.X = sample;
                else
                    frame.Y = sample;
            }
            output[i] = frame;
        }
        _current = target;
    }

    private static float Finite(float level) => float.IsFinite(level) ? level : 0f;

    private float Tan(float cutoff) => Mathf.Tan(Mathf.Pi * Mathf.Min(cutoff, _rate * 0.45f) / _rate);

    /// <summary>Uniform white noise in [-1, 1] (xorshift32).</summary>
    private float White()
    {
        _noise ^= _noise << 13;
        _noise ^= _noise >> 17;
        _noise ^= _noise << 5;
        return _noise / (float)uint.MaxValue * 2f - 1f;
    }

    /// <summary>Paul Kellet's economy pink filter (-3 dB/octave), scaled to roughly unit RMS.</summary>
    private sealed class Pink
    {
        private float _b0, _b1, _b2;

        public float Next(float white)
        {
            _b0 = 0.99765f * _b0 + white * 0.0990460f;
            _b1 = 0.96300f * _b1 + white * 0.2965164f;
            _b2 = 0.57000f * _b2 + white * 1.0526913f;
            return (_b0 + _b1 + _b2 + white * 0.1848f) * 0.25f;
        }
    }

    /// <summary>Topology-preserving-transform state-variable filter (Zavalishin); g = tan(pi fc / fs), k = 1 / Q.</summary>
    private struct Svf
    {
        private float _ic1, _ic2;

        private (float Low, float Band, float High) Process(float x, float g, float k)
        {
            float a1 = 1f / (1f + g * (g + k));
            float a2 = g * a1;
            float a3 = g * a2;
            float v3 = x - _ic2;
            float v1 = a1 * _ic1 + a2 * v3;
            float v2 = _ic2 + a2 * _ic1 + a3 * v3;
            _ic1 = 2f * v1 - _ic1;
            _ic2 = 2f * v2 - _ic2;
            return (v2, v1, x - k * v1 - v2);
        }

        public float LowPass(float x, float g, float k) => Process(x, g, k).Low;
        public float BandPass(float x, float g, float k) => Process(x, g, k).Band;
        public float HighPass(float x, float g, float k) => Process(x, g, k).High;
    }
}
