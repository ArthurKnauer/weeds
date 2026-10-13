using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;

namespace Meadow;

/// <summary>
/// Lightweight CPU timing for named sections of game code, aggregated per
/// rendered frame. Wrap code in <c>using var _ = FrameProfiler.Measure("Name");</c>;
/// <see cref="PerfPanel"/> reads the averages and peaks.
///
/// Sections that do not run in a frame count as 0 ms for that frame, so the
/// average reflects real per-frame cost of intermittent work (e.g. streaming).
/// </summary>
public static class FrameProfiler
{
    public sealed class Section
    {
        public required string Name { get; init; }
        internal long CurrentTicks;
        internal ulong CurrentFrame = ulong.MaxValue;
        internal long WindowTicks;
        internal long WindowPeakTicks;

        /// <summary>Average ms per frame over the last completed window.</summary>
        public double AverageMs { get; internal set; }
        /// <summary>Worst single frame (ms) in the last completed window.</summary>
        public double PeakMs { get; internal set; }

        internal void Commit()
        {
            WindowTicks += CurrentTicks;
            WindowPeakTicks = Math.Max(WindowPeakTicks, CurrentTicks);
            CurrentTicks = 0;
        }
    }

    public readonly struct Scope : IDisposable
    {
        private readonly Section _section;
        private readonly long _start;

        internal Scope(Section section)
        {
            _section = section;
            _start = Stopwatch.GetTimestamp();
        }

        public void Dispose() => Record(_section, Stopwatch.GetTimestamp() - _start);
    }

    private static readonly Dictionary<string, Section> _byName = new();
    private static readonly List<Section> _sections = new();
    private static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;

    /// <summary>Sections in first-seen order.</summary>
    public static IReadOnlyList<Section> Sections => _sections;

    public static Scope Measure(string name)
    {
        if (!_byName.TryGetValue(name, out Section? section))
        {
            section = new Section { Name = name };
            _byName.Add(name, section);
            _sections.Add(section);
        }
        return new Scope(section);
    }

    private static void Record(Section section, long ticks)
    {
        ulong frame = Engine.GetProcessFrames();
        if (section.CurrentFrame != frame)
        {
            section.Commit();
            section.CurrentFrame = frame;
        }
        section.CurrentTicks += ticks;
    }

    /// <summary>
    /// Closes the averaging window spanning <paramref name="frames"/> frames
    /// and publishes <see cref="Section.AverageMs"/> / <see cref="Section.PeakMs"/>.
    /// </summary>
    public static void EndWindow(int frames)
    {
        ulong frame = Engine.GetProcessFrames();
        foreach (Section s in _sections)
        {
            // Fold in the last frame unless it is still being recorded.
            if (s.CurrentFrame != frame)
                s.Commit();

            s.AverageMs = frames > 0 ? s.WindowTicks * MsPerTick / frames : 0.0;
            s.PeakMs = s.WindowPeakTicks * MsPerTick;
            s.WindowTicks = 0;
            s.WindowPeakTicks = 0;
        }
    }
}
