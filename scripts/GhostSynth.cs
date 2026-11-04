using System;
using System.Collections.Generic;

namespace Meadow;

/// <summary>
/// Synthesises the ghost's song: a slow soft-rock melody sung as legato "woo"s, a seamless loop of mono
/// samples in [-1, 1].
/// <list type="bullet">
/// <item>The melody (<see cref="Melody"/>): <see cref="Bars"/> bars of 4/4 at <see cref="Bpm"/> over the
/// ballad progression Am–F–C–G (vi–IV–I–V in C major). Each bar takes a ballad rhythm (long notes, the odd
/// dotted pair); its downbeat, and often its third beat, sings a chord tone near the last note, the other
/// notes step along the scale. The progression is the same for every seed and the loop the same length,
/// so ghosts singing in time (<see cref="GhostVoice"/>) harmonise.</item>
/// <item>The voice: exact harmonics of the note (A4 = 440 Hz, equal temperament) gliding between the
/// notes (portamento), with a narrow vibrato that grows on held notes; weighted into an "oo" by two
/// formant bells that open from a "w" at each note's start, plus a quiet, broad breath of noise. Its loudness swells into each note and dips
/// before the next, but never falls silent: the ghost sings constantly.</item>
/// </list>
/// The melody repeats past the loop's end, and that tail is crossfaded into the start (equal power), so
/// the loop has no click or jump in pitch or filter state. Pure, so it is unit tested.
/// </summary>
public static class GhostSynth
{
    public const float Bpm = 70f;
    public const int Bars = 4, BeatsPerBar = 4;
    public const float LoopBeats = Bars * BeatsPerBar;
    public const float Seconds = LoopBeats * 60f / Bpm;
    public const float CrossfadeSeconds = 0.3f;
    /// <summary>The voice's harmonics, at most (fewer where they would pass 0.45 of the sample rate).</summary>
    public const int Harmonics = 8;
    /// <summary>How long the voice glides into each note (s); after that it sings it exactly.</summary>
    public const float GlideSeconds = 0.09f;
    /// <summary>The melody's range (MIDI notes): A3 to C5.</summary>
    public const int Lowest = 57, Highest = 72;

    /// <summary>The scale's pitch classes (C major) and each bar's chord's (Am, F, C, G).</summary>
    public static readonly int[] Scale = [0, 2, 4, 5, 7, 9, 11];
    public static readonly int[][] Chords = [[9, 0, 4], [5, 9, 0], [0, 4, 7], [7, 11, 2]];

    public readonly record struct Note(float Beat, float Beats, int Midi);

    // Ballad rhythms (beats per note), and the ones a loop may end its last bar with: a long final note.
    private static readonly float[][] Rhythms = [[4f], [2f, 2f], [3f, 1f], [1f, 1f, 2f], [2f, 1f, 1f], [1.5f, 0.5f, 2f], [1f, 2f, 1f]];
    private static readonly float[][] Endings = [[4f], [2f, 2f], [1f, 3f]];

    /// <summary>The loop's notes in order, filling <see cref="LoopBeats"/> exactly.</summary>
    public static List<Note> Melody(int seed)
    {
        var rng = new Random(seed);
        var notes = new List<Note>();
        int previous = 64 + rng.Next(-3, 4);
        for (int bar = 0; bar < Bars; bar++)
        {
            float[][] choices = bar == Bars - 1 ? Endings : Rhythms;
            float[] rhythm = choices[rng.Next(choices.Length)];
            float beat = 0f;
            foreach (float beats in rhythm)
            {
                bool strong = beat == 0f || (beat == 2f && rng.NextDouble() < 0.6);
                int midi = strong ? NearChordTone(Chords[bar], previous + rng.Next(-4, 5)) : ScaleStep(rng, previous);
                notes.Add(new Note(bar * BeatsPerBar + beat, beats, midi));
                previous = midi;
                beat += beats;
            }
        }
        return notes;
    }

    // The chord tone within the range closest to target.
    private static int NearChordTone(int[] chord, int target)
    {
        int best = int.MinValue / 2;
        for (int midi = Lowest; midi <= Highest; midi++)
            if (Array.IndexOf(chord, midi % 12) >= 0 && Math.Abs(midi - target) < Math.Abs(best - target))
                best = midi;
        return best;
    }

    // One or two scale degrees up or down, turned back at the range's ends.
    private static int ScaleStep(Random rng, int from)
    {
        int degrees = rng.NextDouble() < 0.7 ? 1 : 2;
        int direction = rng.Next(2) == 0 ? -1 : 1;
        int midi = from;
        for (int pass = 0; pass < 2; pass++)
        {
            midi = from;
            for (int d = 0; d < degrees; d++)
            {
                do
                    midi += direction;
                while (Array.IndexOf(Scale, ((midi % 12) + 12) % 12) < 0);
            }
            if (midi >= Lowest && midi <= Highest)
                return midi;
            direction = -direction;
        }
        return Math.Clamp(midi, Lowest, Highest);
    }

    public static float[] Render(int rate, int seed)
    {
        var rng = new Random(seed);
        List<Note> melody = Melody(seed);
        int n = (int)(Seconds * rate);
        int fade = (int)(CrossfadeSeconds * rate);
        var raw = new float[n + fade];
        float secondsPerBeat = 60f / Bpm;
        float vibratoHz = 4.8f + 0.8f * (float)rng.NextDouble();

        var breathBand = new BandPass(); // broad and quiet, so it hisses rather than whistles a pitch
        breathBand.Tune(rate, 600f, 0.7f);
        double phase = 0.0;
        int index = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            float t = (float)i / rate;
            float beat = (t / secondsPerBeat) % LoopBeats;
            if (index > 0 && beat < melody[index].Beat)
                index = 0; // wrapped into the next loop
            while (index + 1 < melody.Count && beat >= melody[index + 1].Beat)
                index++;
            Note note = melody[index];
            float into = (beat - note.Beat) * secondsPerBeat;
            float left = (note.Beat + note.Beats - beat) * secondsPerBeat;

            // Portamento from the previous note (the loop's last for its first), then exactly on pitch.
            int from = melody[(index + melody.Count - 1) % melody.Count].Midi;
            float semis = from + (note.Midi - from) * SmoothStep(0f, GlideSeconds, into);
            float vibrato = 0.12f * SmoothStep(0.3f, 0.9f, into) * MathF.Sin(MathF.Tau * vibratoHz * t);
            float hz = 440f * MathF.Pow(2f, (semis + vibrato - 69f) / 12f);
            phase += hz / rate;
            phase -= Math.Floor(phase);

            // Exact harmonics of the note, weighted by the vowel's formants: in tune, with no filter
            // ringing at pitches of its own. Each note opens from a rounded "w" into the "oo".
            float open = 1f - MathF.Exp(-into / 0.15f);
            float formant1 = 280f + 170f * open, formant2 = 650f + 250f * open;
            float voice = 0f;
            for (int k = 1; k <= Harmonics && k * hz < 0.45f * rate; k++)
            {
                float h = k * hz;
                float weight = Bump(h, formant1, 180f) + 0.3f * Bump(h, formant2, 250f) + 0.25f / (k * k);
                voice += weight * MathF.Sin(MathF.Tau * (float)(k * phase % 1.0));
            }
            float breath = breathBand.Process((float)rng.NextDouble() * 2f - 1f);

            float swell = 0.6f + 0.4f * (1f - MathF.Exp(-into / 0.12f));
            float dip = 1f - 0.35f * MathF.Exp(-left / 0.1f);
            float sag = 1f - 0.15f * MathF.Min(1f, into / 2f);
            raw[i] = (voice + breath * 0.12f) * swell * dip * sag;
        }

        // Fold the tail (the melody's next loop) onto the start: equal power, as the noise and vibrato
        // phase differ across the seam.
        var output = new float[n];
        Array.Copy(raw, output, n);
        for (int i = 0; i < fade; i++)
        {
            float x = (i + 0.5f) / fade;
            output[i] = raw[i] * MathF.Sin(0.5f * MathF.PI * x) + raw[n + i] * MathF.Cos(0.5f * MathF.PI * x);
        }

        float peak = 1e-6f;
        foreach (float v in output)
            peak = MathF.Max(peak, MathF.Abs(v));
        for (int i = 0; i < n; i++)
            output[i] = output[i] / peak * 0.9f;
        return output;
    }

    /// <summary>
    /// The Doppler pitch factor for a sound whose distance to the listener changes at
    /// <paramref name="closingRate"/> (m/s, negative while it approaches), with sound at
    /// <paramref name="speedOfSound"/>: above 1 approaching, below receding. The rate is clamped to
    /// half the speed of sound, so a jump cannot shriek.
    /// </summary>
    public static float DopplerPitch(float closingRate, float speedOfSound)
    {
        float rate = Math.Clamp(closingRate, -0.5f * speedOfSound, 0.5f * speedOfSound);
        return speedOfSound / (speedOfSound + rate);
    }

    // A formant's gain at frequency h: a bell around its centre.
    private static float Bump(float h, float centre, float width)
    {
        float x = (h - centre) / width;
        return MathF.Exp(-x * x);
    }

    private static float SmoothStep(float from, float to, float x)
    {
        float u = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return u * u * (3f - 2f * u);
    }
}
