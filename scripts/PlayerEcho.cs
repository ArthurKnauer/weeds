using System;
using Godot;

namespace Meadow;

/// <summary>
/// What the player pressed in one frame on foot, as the skeletons copy it: its inputs, not
/// where it went (a skeleton walks and jumps with its own body). <paramref name="Strafe"/> is
/// the sideways move input (−1 left … 1 right, the move stick's x after the diagonal limit),
/// <paramref name="Jump"/> whether jump was pressed in this frame (taking off or not) and
/// <paramref name="Crouching"/> whether crouch is held. Flying, the player presses nothing.
/// </summary>
public readonly record struct EchoSample(float Strafe, bool Jump, bool Crouching);

/// <summary>
/// The player's recent inputs (<see cref="Span"/> seconds), recorded once per
/// frame by <see cref="Mobs"/> on the mobs' clock and read back late: every
/// copying skeleton plays the player's moves after its own delay
/// (<see cref="MobKindSettings.EchoDelayMinSeconds"/> …
/// <see cref="MobKindSettings.EchoDelayMaxSeconds"/>), so a crowd doesn't move
/// as one. A ring of samples with no allocation after construction; the
/// reads are a binary search (<see cref="At"/>) and a scan of the few
/// samples in a window (<see cref="NextJump"/>).
/// </summary>
public sealed class PlayerEcho
{
    /// <summary>How far back (s) the echo keeps samples: more than the longest delay plus the anticipation.</summary>
    public const double Span = 1.0;

    private readonly double[] _time;
    private readonly EchoSample[] _sample;
    private int _start, _count;

    /// <param name="capacity">Samples kept at most: <see cref="Span"/> at the highest frame rate expected (the oldest go first).</param>
    public PlayerEcho(int capacity = 512)
    {
        if (capacity < 2)
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "an echo needs at least two samples");
        _time = new double[capacity];
        _sample = new EchoSample[capacity];
    }

    /// <summary>Samples held now.</summary>
    public int Count => _count;

    /// <summary>Forgets everything (a teleport: the old moves don't belong here).</summary>
    public void Clear() => _start = _count = 0;

    /// <summary>
    /// Adds what the player did at <paramref name="time"/> (s, later than the last
    /// sample's; an earlier or equal one replaces nothing and is dropped) and forgets
    /// samples older than <see cref="Span"/>, keeping one before that so a read
    /// at the edge still has a sample to stand on.
    /// </summary>
    public void Record(double time, in EchoSample sample)
    {
        if (_count > 0 && time <= TimeAt(_count - 1))
            return;
        if (_count == _time.Length)
            Drop();
        int slot = (_start + _count) % _time.Length;
        _time[slot] = time;
        _sample[slot] = sample;
        _count++;
        while (_count > 2 && TimeAt(1) < time - Span)
            Drop();
    }

    /// <summary>
    /// What the player pressed at <paramref name="time"/>: the strafe interpolated between
    /// the samples around it, jump and crouch from the earlier one. Before the first sample
    /// the first, after the last the last; <c>default</c> (nothing pressed) with no samples.
    /// A jump press lasts one sample: find it with <see cref="NextJump"/>, not here.
    /// </summary>
    public EchoSample At(double time)
    {
        if (_count == 0)
            return default;
        if (time <= TimeAt(0))
            return SampleAt(0);
        if (time >= TimeAt(_count - 1))
            return SampleAt(_count - 1);
        // The last sample at or before time: lo, with lo + 1 after it.
        int lo = 0, hi = _count - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) >> 1;
            if (TimeAt(mid) <= time)
                lo = mid;
            else
                hi = mid;
        }
        double t0 = TimeAt(lo), t1 = TimeAt(lo + 1);
        float f = (float)((time - t0) / (t1 - t0));
        EchoSample a = SampleAt(lo), b = SampleAt(lo + 1);
        return a with { Strafe = Mathf.Lerp(a.Strafe, b.Strafe, f) };
    }

    /// <summary>
    /// The time of the first jump press later than <paramref name="after"/> and no later
    /// than <paramref name="until"/>, or +∞ when the player doesn't press jump in that window.
    /// </summary>
    public double NextJump(double after, double until)
    {
        for (int k = 0; k < _count; k++)
        {
            double t = TimeAt(k);
            if (t <= after)
                continue;
            if (t > until)
                break;
            if (SampleAt(k).Jump)
                return t;
        }
        return double.PositiveInfinity;
    }

    private double TimeAt(int k) => _time[(_start + k) % _time.Length];
    private EchoSample SampleAt(int k) => _sample[(_start + k) % _sample.Length];

    private void Drop()
    {
        _start = (_start + 1) % _time.Length;
        _count--;
    }
}
