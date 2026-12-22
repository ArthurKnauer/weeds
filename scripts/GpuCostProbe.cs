using System.Linq;
using System;
using System.Collections.Generic;

namespace Meadow;

/// <summary>
/// Estimates the GPU cost of individual scene features by ablation: measure a
/// baseline, then switch each feature off in turn and record how much the GPU
/// frame time drops. Godot only reports GPU time per render pass, not per
/// object, so this is the practical way to get "grass costs N ms".
///
/// Costs overlap (grass also renders into the shadow maps, hiding terrain
/// reveals sky, ...), so they do not sum exactly to the frame time.
///
/// Pure logic with no engine dependency: the owner feeds one GPU sample per
/// frame through <see cref="Tick"/>.
/// </summary>
public sealed class GpuCostProbe
{
    public sealed record Feature(string Name, Action Disable, Action Restore);

    public sealed record Result(string Name, double CostMs);

    /// <summary>Frames to skip after a change: GPU timings lag a few frames.</summary>
    public int WarmupFrames { get; init; } = 15;
    public int SampleFrames { get; init; } = 40;

    private readonly IReadOnlyList<Feature> _features;
    private readonly List<double> _samples = new();
    private readonly List<double> _stepMedians = new();
    private int _step = -1; // -1 idle, 0 baseline, 1..n feature n-1 disabled, n+1 baseline again
    private int _frameInStep;

    public GpuCostProbe(IReadOnlyList<Feature> features) => _features = features;

    public bool Running => _step >= 0;
    public double Progress => Running ? (double)_step / (_features.Count + 2) : 0.0;
    /// <summary>Name of the feature currently switched off, if any.</summary>
    public string? CurrentFeature => _step >= 1 && _step <= _features.Count ? _features[_step - 1].Name : null;

    /// <summary>Median of each finished step: baseline, each feature off, baseline again.</summary>
    public IReadOnlyList<double> StepMedians => _stepMedians;
    /// <summary>The slowest frame of each finished step (hitches a median hides), as <see cref="StepMedians"/>.</summary>
    public IReadOnlyList<double> StepMaxima => _stepMaxima;
    private readonly List<double> _stepMaxima = new();
    /// <summary>The step index (in <see cref="StepMedians"/>) of the feature named <paramref name="name"/>, or -1.</summary>
    public int StepOf(string name) => _features.ToList().FindIndex(f => f.Name == name) is int i and >= 0 ? i + 1 : -1;
    public double BaselineMs { get; private set; }
    public IReadOnlyList<Result> Results { get; private set; } = Array.Empty<Result>();

    public void Start()
    {
        if (Running)
            return;
        _stepMedians.Clear();
        _stepMaxima.Clear();
        _samples.Clear();
        _step = 0;
        _frameInStep = 0;
    }

    /// <summary>Restores any disabled feature and drops the measurement.</summary>
    public void Abort()
    {
        if (CurrentFeature != null)
            _features[_step - 1].Restore();
        _step = -1;
    }

    public void Tick(double gpuMs)
    {
        if (!Running)
            return;

        _frameInStep++;
        if (_frameInStep <= WarmupFrames)
            return;

        _samples.Add(gpuMs);
        if (_samples.Count < SampleFrames)
            return;

        _stepMaxima.Add(_samples.Max());
        _stepMedians.Add(Median(_samples));
        _samples.Clear();
        _frameInStep = 0;

        if (CurrentFeature != null)
            _features[_step - 1].Restore();
        _step++;

        if (_step <= _features.Count)
            _features[_step - 1].Disable();
        else if (_step > _features.Count + 1)
            Finish();
    }

    private void Finish()
    {
        // Baseline measured before and after, to cancel slow drift (clocks, camera).
        BaselineMs = (_stepMedians[0] + _stepMedians[^1]) * 0.5;
        var results = new List<Result>(_features.Count);
        for (int i = 0; i < _features.Count; i++)
            results.Add(new Result(_features[i].Name, BaselineMs - _stepMedians[i + 1]));
        results.Sort((a, b) => b.CostMs.CompareTo(a.CostMs));
        Results = results;
        _step = -1;
    }

    private static double Median(List<double> values)
    {
        values.Sort();
        int mid = values.Count / 2;
        return values.Count % 2 == 1 ? values[mid] : (values[mid - 1] + values[mid]) * 0.5;
    }
}
