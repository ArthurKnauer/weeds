using System;
using System.Linq;
using Godot;

namespace Meadow.Tests;

// Tests of the ghosts' song (scripts/GhostSynth.cs): the melody fills the loop in the key, its downbeats
// sing the chords, the rendered loop is bounded and seamless, and the Doppler factor bends a fly-by.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Ghost song: the melody fills the loop in C major, its downbeats on the chords")]
    private static void GhostSongMelody()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var melody = GhostSynth.Melody(seed);
            Check(melody.Sum(n => n.Beats) == GhostSynth.LoopBeats, $"seed {seed}: the notes do not fill the loop");
            for (int i = 1; i < melody.Count; i++)
                Check(melody[i].Beat == melody[i - 1].Beat + melody[i - 1].Beats, $"seed {seed}: note {i} does not follow on");
            foreach (var note in melody)
            {
                Check(note.Midi >= GhostSynth.Lowest && note.Midi <= GhostSynth.Highest, $"seed {seed}: {note.Midi} out of range");
                Check(GhostSynth.Scale.Contains(note.Midi % 12), $"seed {seed}: {note.Midi} is out of the key");
                if (note.Beat % GhostSynth.BeatsPerBar == 0f)
                {
                    int[] chord = GhostSynth.Chords[(int)(note.Beat / GhostSynth.BeatsPerBar)];
                    Check(chord.Contains(note.Midi % 12), $"seed {seed}: downbeat {note.Midi} at beat {note.Beat} is not a chord tone");
                }
            }
        }
        Check(!GhostSynth.Melody(1).SequenceEqual(GhostSynth.Melody(2)), "different seeds must sing different melodies");
    }

    [Test("Ghost song: deterministic, bounded and a seamless loop")]
    private static void GhostSongLoop()
    {
        const int rate = 22050;
        float[] a = GhostSynth.Render(rate, 1);
        Check(a.SequenceEqual(GhostSynth.Render(rate, 1)), "same seed must give the same song");
        Check(a.Length == (int)(GhostSynth.Seconds * rate), $"length {a.Length}");
        float peak = a.Max(v => Mathf.Abs(v));
        Check(a.All(float.IsFinite) && peak <= 1f && peak > 0.8f, $"peak {peak}");
        float step = 0f;
        for (int i = 1; i < a.Length; i++)
            step = Mathf.Max(step, Mathf.Abs(a[i] - a[i - 1]));
        float seam = Mathf.Abs(a[0] - a[^1]);
        Check(seam <= step, $"the loop clicks: {seam} across the seam, {step} at most within");
        // Never silent: every 50 ms window keeps some level.
        int window = rate / 20;
        for (int w = 0; w + window <= a.Length; w += window)
        {
            float rms = Mathf.Sqrt(a[w..(w + window)].Average(v => v * v));
            Check(rms > 0.03f, $"silent at {w / (float)rate:0.00} s (rms {rms})");
        }
    }

    [Test("Ghost song: every held note sounds at its equal-tempered pitch (A4 = 440 Hz)")]
    private static void GhostSongInTune()
    {
        const int rate = 22050;
        for (int seed = 0; seed < 4; seed++)
        {
            float[] song = GhostSynth.Render(rate, seed);
            foreach (var note in GhostSynth.Melody(seed))
            {
                if (note.Beats < 1f)
                    continue;
                // 0.2 s in: the glide has settled and the vibrato not yet begun. Away from the loop's seam.
                float at = note.Beat * 60f / GhostSynth.Bpm + 0.2f;
                int start = (int)(at * rate), length = rate / 20;
                if (start < GhostSynth.CrossfadeSeconds * rate)
                    continue;
                float expected = 440f * Mathf.Pow(2f, (note.Midi - 69) / 12f);
                float period = rate / expected;
                int bestLag = 0;
                double best = double.NegativeInfinity;
                for (int lag = (int)(0.7f * period); lag <= (int)(1.4f * period); lag++)
                {
                    double sum = 0;
                    for (int i = start; i < start + length; i++)
                        sum += song[i] * song[i + lag];
                    if (sum > best)
                    {
                        best = sum;
                        bestLag = lag;
                    }
                }
                float cents = 1200f * Mathf.Log(period / bestLag) / Mathf.Log(2f);
                // A whole-sample lag resolves to within half a sample: up to ~20 cents at C5.
                float tolerance = 1200f * Mathf.Log((period + 0.6f) / period) / Mathf.Log(2f);
                Check(Mathf.Abs(cents) <= tolerance, $"seed {seed}: MIDI {note.Midi} at {at:0.00} s is {cents:0} cents off");
            }
        }
    }

    [Test("Ghost song: Doppler sings high approaching, low receding, and clamps jumps")]
    private static void GhostSongDoppler()
    {
        float c = GhostVoice.SpeedOfSound;
        Check(GhostSynth.DopplerPitch(0f, c) == 1f, "no motion must not bend the pitch");
        float coming = GhostSynth.DopplerPitch(-22f, c), going = GhostSynth.DopplerPitch(22f, c);
        Check(coming > 1f && going < 1f, $"{coming}, {going}");
        float semitones = 12f * Mathf.Log(coming / going) / Mathf.Log(2f);
        Check(semitones > 2f && semitones < 2.5f, $"a 22 m/s fly-by bends {semitones} semitones");
        Check(GhostSynth.DopplerPitch(-1e6f, c) == 2f, "a jump must clamp to an octave up");
    }
}
