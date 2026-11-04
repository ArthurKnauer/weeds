using System;

namespace Meadow;

/// <summary>
/// Synthesises the ghosts' songs, sung as legato "woo"s, each a seamless loop of mono samples in [-1, 1]:
/// <list type="bullet">
/// <item>The tunes (<see cref="Tune"/>): <see cref="CloseEncounters"/>, the five notes from
/// <i>Close Encounters of the Third Kind</i>, for a ghost that appears alone, and <see cref="Jaws"/>,
/// the shark's two notes, closing in faster and faster, for one that appears while another flies
/// (<see cref="Ghosts"/>). Rests between the phrases leave the voice silent.</item>
/// <item>The voice: exact harmonics of the note (A4 = 440 Hz, equal temperament) gliding from the note
/// before (portamento; not out of a rest), with a narrow vibrato that grows on held notes; weighted into
/// an "oo" by two formant bells that open from a "w" at each note's start, plus a quiet, broad breath of
/// noise. Its loudness swells into each note and dips before the next; it fades in out of a rest and
/// out into one.</item>
/// </list>
/// The tune repeats past the loop's end, and that tail is crossfaded into the start (equal power), so
/// the loop has no click or jump in pitch or filter state. Pure, so it is unit tested.
/// </summary>
public static class GhostSynth
{
    public const float CrossfadeSeconds = 0.3f;
    /// <summary>The voice's harmonics, at most (fewer where they would pass 0.45 of the sample rate).</summary>
    public const int Harmonics = 8;
    /// <summary>How long the voice glides into each note (s); after that it sings it exactly.</summary>
    public const float GlideSeconds = 0.09f;
    /// <summary>A note's <see cref="Note.Midi"/> for a rest: the voice is silent.</summary>
    public const int Rest = -1;

    /// <summary>A note: from <see cref="Beat"/>, <see cref="Beats"/> long, MIDI note number <see cref="Midi"/> (<see cref="Rest"/>: silent).</summary>
    public readonly record struct Note(float Beat, float Beats, int Midi);

    /// <summary>A tune: its notes at <see cref="Bpm"/>, back to back, the loop as long as they are together.</summary>
    public sealed record Tune(float Bpm, Note[] Notes)
    {
        public float LoopBeats => Notes[^1].Beat + Notes[^1].Beats;
        public float Seconds => LoopBeats * 60f / Bpm;

        /// <summary>A tune of (beats, MIDI) pairs played back to back.</summary>
        public static Tune Of(float bpm, params (float Beats, int Midi)[] notes)
        {
            var placed = new Note[notes.Length];
            float beat = 0f;
            for (int n = 0; n < notes.Length; n++)
            {
                placed[n] = new Note(beat, notes[n].Beats, notes[n].Midi);
                beat += notes[n].Beats;
            }
            return new Tune(bpm, placed);
        }
    }

    /// <summary>D4 E4 C4, C3 an octave down, G3 held; then a rest.</summary>
    public static readonly Tune CloseEncounters = Tune.Of(60f, (1f, 62), (1f, 64), (1f, 60), (1f, 48), (2.5f, 55), (2.5f, Rest));

    /// <summary>E3 F3, far apart, then closer, then racing; then a rest.</summary>
    public static readonly Tune Jaws = Tune.Of(90f,
        (0.75f, 52), (0.25f, 53), (2f, Rest),
        (0.75f, 52), (0.25f, 53), (2f, Rest),
        (0.5f, 52), (0.5f, 53), (1f, Rest),
        (0.5f, 52), (0.5f, 53), (1f, Rest),
        (0.5f, 52), (0.5f, 53), (0.5f, 52), (0.5f, 53), (0.5f, 52), (0.5f, 53), (0.5f, 52), (0.5f, 53),
        (2f, Rest));

    /// <summary><paramref name="tune"/> sung at <paramref name="rate"/> Hz; <paramref name="seed"/> draws the vibrato's rate and the breath.</summary>
    public static float[] Render(int rate, Tune tune, int seed)
    {
        var rng = new Random(seed);
        Note[] melody = tune.Notes;
        float loopBeats = tune.LoopBeats;
        int n = (int)(tune.Seconds * rate);
        int fade = (int)(CrossfadeSeconds * rate);
        var raw = new float[n + fade];
        float secondsPerBeat = 60f / tune.Bpm;
        float vibratoHz = 4.8f + 0.8f * (float)rng.NextDouble();

        var breathBand = new BandPass(); // broad and quiet, so it hisses rather than whistles a pitch
        breathBand.Tune(rate, 600f, 0.7f);
        double phase = 0.0;
        int index = 0;
        for (int i = 0; i < raw.Length; i++)
        {
            float t = (float)i / rate;
            float beat = (t / secondsPerBeat) % loopBeats;
            if (index > 0 && beat < melody[index].Beat)
                index = 0; // wrapped into the next loop
            while (index + 1 < melody.Length && beat >= melody[index + 1].Beat)
                index++;
            Note note = melody[index];
            float into = (beat - note.Beat) * secondsPerBeat;
            float left = (note.Beat + note.Beats - beat) * secondsPerBeat;
            float noise = (float)rng.NextDouble() * 2f - 1f; // drawn every sample, so the breath runs on through rests
            if (note.Midi == Rest)
            {
                raw[i] = 0f;
                breathBand.Process(0f);
                continue;
            }
            bool fromRest = melody[(index + melody.Length - 1) % melody.Length].Midi == Rest;
            bool toRest = melody[(index + 1) % melody.Length].Midi == Rest;

            // Portamento from the previous note (the loop's last for its first; none out of a rest), then exactly on pitch.
            int from = fromRest ? note.Midi : melody[(index + melody.Length - 1) % melody.Length].Midi;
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
            float breath = breathBand.Process(noise);

            // Out of a rest it fades in (40 ms), into one it fades out (the last 120 ms); between notes it swells and dips.
            float swell = fromRest ? 1f - MathF.Exp(-into / 0.04f) : 0.6f + 0.4f * (1f - MathF.Exp(-into / 0.12f));
            float dip = toRest ? MathF.Min(1f, left / 0.12f) : 1f - 0.35f * MathF.Exp(-left / 0.1f);
            float sag = 1f - 0.15f * MathF.Min(1f, into / 2f);
            raw[i] = (voice + breath * 0.12f) * swell * dip * sag;
        }

        // Fold the tail (the tune's next loop) onto the start: equal power, as the noise and vibrato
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
