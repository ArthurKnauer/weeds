using System;
using System.Linq;
using Godot;

namespace Meadow.Tests;

// Tests of the ghosts' songs (scripts/GhostSynth.cs): the two tunes' notes, the rendered loops bounded,
// seamless, silent in the rests and every note in tune, and the Doppler factor bending a fly-by.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const int GhostSongRate = 22050;

    [Test("Ghost songs: Close Encounters is D E C, C an octave down, G; Jaws only E and F; the notes follow on")]
    private static void GhostSongTunes()
    {
        int[] sung = GhostSynth.CloseEncounters.Notes.Where(n => n.Midi != GhostSynth.Rest).Select(n => n.Midi).ToArray();
        Check(sung.SequenceEqual(new[] { 62, 64, 60, 48, 55 }), $"Close Encounters sings {string.Join(" ", sung)}");
        Check(GhostSynth.Jaws.Notes.All(n => n.Midi is GhostSynth.Rest or 52 or 53), "Jaws sings more than E and F");
        foreach (GhostSynth.Tune tune in new[] { GhostSynth.CloseEncounters, GhostSynth.Jaws })
            for (int i = 1; i < tune.Notes.Length; i++)
                Check(tune.Notes[i].Beat == tune.Notes[i - 1].Beat + tune.Notes[i - 1].Beats, $"note {i} does not follow on");
    }

    [Test("Ghost songs: deterministic, bounded, a seamless loop, silent in the rests")]
    private static void GhostSongLoops()
    {
        foreach (GhostSynth.Tune tune in new[] { GhostSynth.CloseEncounters, GhostSynth.Jaws })
        {
            float[] a = GhostSynth.Render(GhostSongRate, tune, 1);
            Check(a.SequenceEqual(GhostSynth.Render(GhostSongRate, tune, 1)), "same seed must give the same song");
            Check(a.Length == (int)(tune.Seconds * GhostSongRate), $"length {a.Length}");
            float peak = a.Max(v => Mathf.Abs(v));
            Check(a.All(float.IsFinite) && peak <= 1f && peak > 0.8f, $"peak {peak}");
            float step = 0f;
            for (int i = 1; i < a.Length; i++)
                step = Mathf.Max(step, Mathf.Abs(a[i] - a[i - 1]));
            Check(Mathf.Abs(a[0] - a[^1]) <= step, $"the loop clicks: {Mathf.Abs(a[0] - a[^1])} across the seam, {step} at most within");
            foreach (GhostSynth.Note rest in tune.Notes.Where(n => n.Midi == GhostSynth.Rest))
            {
                // The middle of the rest, away from the crossfaded start.
                int middle = (int)((rest.Beat + 0.5f * rest.Beats) * 60f / tune.Bpm * GhostSongRate);
                if (middle > GhostSynth.CrossfadeSeconds * GhostSongRate)
                    Check(Mathf.Abs(a[middle]) < 1e-6f, $"not silent in the rest at beat {rest.Beat}");
            }
        }
    }

    [Test("Ghost songs: every note sounds at its equal-tempered pitch (A4 = 440 Hz)")]
    private static void GhostSongInTune()
    {
        foreach (GhostSynth.Tune tune in new[] { GhostSynth.CloseEncounters, GhostSynth.Jaws })
        {
            float[] song = GhostSynth.Render(GhostSongRate, tune, 2);
            foreach (GhostSynth.Note note in tune.Notes)
            {
                // 0.2 s in: the glide has settled and the vibrato not yet begun; long enough notes only, away from the seam.
                if (note.Midi == GhostSynth.Rest || note.Beats * 60f / tune.Bpm < 0.3f)
                    continue;
                float at = note.Beat * 60f / tune.Bpm + 0.2f;
                int start = (int)(at * GhostSongRate), length = GhostSongRate / 20;
                if (start < GhostSynth.CrossfadeSeconds * GhostSongRate)
                    continue;
                float expected = 440f * Mathf.Pow(2f, (note.Midi - 69) / 12f);
                float period = GhostSongRate / expected;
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
                // A whole-sample lag resolves to within half a sample.
                float tolerance = 1200f * Mathf.Log((period + 0.6f) / period) / Mathf.Log(2f);
                Check(Mathf.Abs(cents) <= tolerance, $"MIDI {note.Midi} at {at:0.00} s is {cents:0} cents off");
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
