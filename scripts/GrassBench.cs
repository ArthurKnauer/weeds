using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// `-- --bench=5` measures only the grass: 5 s with it, 5 s without, 5 s
/// with it but casting no shadows, 5 s without the canopy shadow, 5 s
/// without the wind simulation and 5 s with the sine flutter instead of the
/// blade sway (when the scene has them), 5 s with the other near fade mode
/// (<see cref="GrassField.NearFadeCoverage"/>), 5 s without tufts
/// (<see cref="GrassField.Tufts"/>), 5 s drawn per chunk instead of
/// GPU-driven (<see cref="GrassField.GpuDriven"/>), 5 s with it all again, then prints the
/// medians and quits; with exit code 1 when the grass is over its
/// <see cref="GrassBudgetMs"/> on this GPU. Pass the engine flag
/// `--fixed-fps 60` too, so every run renders the same frames (wind, time)
/// no matter how fast the GPU is; seconds count at that rate.
///
/// <see cref="PerfPanel"/> owns it and feeds it the GPU time of each frame.
/// </summary>
public sealed class GrassBench
{
    /// <summary>
    /// Most the grass (default spawn, `--bench`, default detail) may cost per GPU,
    /// by adapter name as Godot reports it (driver included): about 10 % above
    /// the last measurement (docs/perf/2026-10-16-gpu-driven-blades), compute
    /// passes included. A change that breaks it fails the bench; lower it when
    /// the grass gets cheaper.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, double> GrassBudgetMs = new Dictionary<string, double>
    {
        ["AMD Radeon RX 6800 (RADV NAVI21)"] = 0.70,
    };

    private const string CanopyName = "Canopy shadow";
    private const string SimName = "Wind simulation";
    private const string SwayName = "Blade sway";
    private const string FadeName = "Near fade mode";
    private const string TuftsName = "Tufts";
    private const string GpuName = "GPU-driven blades";

    private readonly GrassField _grass;
    private readonly GpuCostProbe _probe;

    private GrassBench(GrassField grass, GpuCostProbe probe)
    {
        _grass = grass;
        _probe = probe;
    }

    /// <summary>The bench `--bench=SECONDS` asks for, or null without (or with a bad) flag.</summary>
    public static GrassBench? FromCommandLine(GrassField grass, CanopyShadow? canopy, CanopySim? sim, BladeSway? sway)
    {
        string? arg = CommandLine.Value("--bench");
        if (arg == null)
            return null;
        if (!double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || seconds <= 0)
        {
            GD.PushWarning($"GrassBench: bad --bench={arg}, expected seconds like --bench=5.");
            return null;
        }
        var shadows = new GpuCostProbe.Feature("Grass shadows", () => grass.CastsShadows = false, () => grass.CastsShadows = true);
        var features = new List<GpuCostProbe.Feature> { GpuCostFeatures.Hide("Grass", grass), shadows };
        if (canopy != null)
            features.Add(GpuCostFeatures.Switch(CanopyName, () => canopy.Enabled, on => canopy.Enabled = on));
        if (sim != null)
            features.Add(GpuCostFeatures.Switch(SimName, () => sim.Enabled, on => sim.Enabled = on));
        if (sway != null)
            features.Add(GpuCostFeatures.Switch(SwayName, () => sway.Enabled, on => sway.Enabled = on));
        // The other near fade mode: its cost is the frame difference either way round.
        bool coverage = grass.NearFadeCoverage;
        features.Add(new GpuCostProbe.Feature(FadeName, () => grass.NearFadeCoverage = !coverage, () => grass.NearFadeCoverage = coverage));
        features.Add(GpuCostFeatures.Switch(TuftsName, () => grass.Tufts, on => grass.Tufts = on));
        if (grass.UsesGpu)
            features.Add(GpuCostFeatures.Switch(GpuName, () => grass.GpuDriven, on => grass.GpuDriven = on));
        var probe = new GpuCostProbe(features)
        {
            WarmupFrames = 30,
            SampleFrames = (int)Math.Round(seconds * CommandLine.FixedFps),
        };
        return new GrassBench(grass, probe);
    }

    private readonly List<double> _computeMs = new();

    /// <param name="computeMs">GPU time of the GPU-driven grass's compute passes, included in <paramref name="gpuMs"/>.</param>
    public void Tick(double gpuMs, double computeMs)
    {
        if (_probe.Running && computeMs > 0.0)
            _computeMs.Add(computeMs);
        _probe.Tick(gpuMs);
    }

    /// <summary>
    /// Called once per panel window: starts the bench once the scene has
    /// settled, and when it is done prints the result and returns the exit
    /// code (0 within budget, 1 over); null while it is still running.
    /// </summary>
    public int? Update()
    {
        if (!_probe.Running && _probe.Results.Count == 0 && Engine.GetProcessFrames() > 120)
            _probe.Start();
        else if (!_probe.Running && _probe.Results.Count > 0)
        {
            var (text, withinBudget) = Text(_probe, _grass, _grass.NearFadeCoverage, _computeMs);
            GD.Print(text);
            return withinBudget ? 0 : 1;
        }
        return null;
    }

    private static (string Text, bool WithinBudget) Text(GpuCostProbe bench, GrassField grass, bool coverage, List<double> computeMs)
    {
        var inv = CultureInfo.InvariantCulture;
        IReadOnlyList<double> m = bench.StepMedians;
        double cost = bench.Results.First(r => r.Name == "Grass").CostMs;
        double shadows = bench.Results.First(r => r.Name == "Grass shadows").CostMs;
        string text = string.Format(inv,
            "--- bench ({0} frames per step, GPU median ms) ---\n" +
            "with grass:    {1:0.000} (before {2:0.000}, after {3:0.000})\n" +
            "without grass: {4:0.000}\n" +
            "grass:         {5:0.000}\n" +
            "grass shadows: {6:0.000} (grass without shadows {7:0.000})\n" +
            "blades submitted: {8}",
            bench.SampleFrames, bench.BaselineMs, m[0], m[^1], m[1], cost, shadows, m[2] - m[1], grass.ActiveBladeCount);
        // A feature's cost is the baseline minus the frame without it (GpuCostProbe).
        if (bench.Results.FirstOrDefault(r => r.Name == CanopyName) is { } canopy)
            text += string.Format(inv, "\ncanopy shadow: {0:0.000} (frame without it {1:0.000})", canopy.CostMs, bench.BaselineMs - canopy.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == SimName) is { } sim)
            text += string.Format(inv, "\nwind simulation: {0:0.000} (frame without it {1:0.000})", sim.CostMs, bench.BaselineMs - sim.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == SwayName) is { } sway)
            text += string.Format(inv, "\nblade sway: {0:0.000} over the sine flutter (frame with the flutter {1:0.000})", sway.CostMs, bench.BaselineMs - sway.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == FadeName) is { } fade)
        {
            // CostMs = baseline (the mode in use) minus the frame with the other mode.
            double coverageExtra = coverage ? fade.CostMs : -fade.CostMs;
            text += string.Format(inv, "\nnear fade as MSAA coverage: {0:0.000} over the pixel dither (frame with the {1} {2:0.000})",
                coverageExtra, coverage ? "dither" : "coverage", bench.BaselineMs - fade.CostMs);
        }
        if (bench.Results.FirstOrDefault(r => r.Name == TuftsName) is { } tufts)
            text += string.Format(inv, "\ntufts: {0:0.000} (frame without them {1:0.000})", tufts.CostMs, bench.BaselineMs - tufts.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == GpuName) is { } gpu)
            text += string.Format(inv, "\nGPU-driven blades: {0:0.000} over drawing per chunk (frame drawn per chunk {1:0.000})", gpu.CostMs, bench.BaselineMs - gpu.CostMs);
        if (computeMs.Count > 0)
        {
            computeMs.Sort();
            text += string.Format(inv, "\ngrass compute (part of the grass cost): {0:0.000}", computeMs[computeMs.Count / 2]);
        }
        if (grass.GpuField is { } field)
        {
            text += string.Format(inv, "\nblades drawn: {0} (classes {1}, capacity {2})", field.DrawnBlades,
                string.Join(" / ", Enumerable.Range(0, GrassGpuField.Classes).Select(field.DrawnInClass)), string.Join(" / ", field.Capacity));
        }

        string adapter = RenderingServer.GetVideoAdapterName();
        bool customised = !Antialiasing.IsProjectDefault(grass.GetViewport());
        if (customised || !GrassBudgetMs.TryGetValue(adapter, out double budget))
            return (text + $"\nbudget: none for {adapter}{(customised ? " with this antialiasing" : "")}", true);
        bool within = cost <= budget;
        return (text + string.Format(inv, "\nbudget: grass <= {0:0.00} ms on {1}: {2}", budget, adapter, within ? "OK" : "OVER BUDGET"), within);
    }
}
