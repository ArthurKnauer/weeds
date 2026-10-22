using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Meadow;

/// <summary>
/// `-- --bench=5` measures only the grass: 5 s with it, 5 s without, 5 s
/// with it but casting no shadows, 5 s without the canopy shadow and 5 s
/// without the wind simulation (when the scene has them), 5 s with the other
/// near fade mode (<see cref="GrassField.NearFadeCoverage"/>), 5 s without
/// tufts (<see cref="GrassField.Tufts"/>), 5 s without occlusion culling
/// (<see cref="GrassGpuField.Occlusion"/>, when on), 5 s with the sun shafts
/// switched the other way (<see cref="SunShafts"/>), 5 s with it all again, then prints the
/// medians and quits (time stands still meanwhile, so every step renders the
/// same frame); with exit code 1 when the grass is over its
/// <see cref="GrassBudgetMs"/>. `--bench-quick` measures only with and
/// without the grass (for sweeps such as <c>--segment-tiers</c>), still against its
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
        // Checked by tools/metal_bench.sh (Instruments): Godot's Metal driver
        // has no GPU timestamps (docs/perf/2026-10-22-metal-gpu-timing).
        ["Apple M5 (Apple9)"] = 5.7,
    };

    private const string CanopyName = "Canopy shadow";
    private const string SimName = "Wind simulation";
    private const string FadeName = "Near fade mode";
    private const string TuftsName = "Tufts";
    private const string OcclusionName = "Occlusion culling";
    private const string ShaftsName = "Sun shafts";

    private readonly GrassField _grass;
    private readonly GpuCostProbe _probe;

    private readonly bool _shaftsOn;

    private GrassBench(GrassField grass, GpuCostProbe probe, bool shaftsOn)
    {
        _grass = grass;
        _probe = probe;
        _shaftsOn = shaftsOn;
    }

    /// <summary>The bench `--bench=SECONDS` asks for, or null without (or with a bad) flag.</summary>
    public static GrassBench? FromCommandLine(GrassField grass, CanopyShadow? canopy, CanopySim? sim, SunShafts? shafts)
    {
        string? arg = CommandLine.Value("--bench");
        if (arg == null)
            return null;
        if (!double.TryParse(arg, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || seconds <= 0)
        {
            GD.PushWarning($"GrassBench: bad --bench={arg}, expected seconds like --bench=5.");
            return null;
        }
        var features = new List<GpuCostProbe.Feature> { GpuCostFeatures.Hide("Grass", grass) };
        if (CommandLine.Has("--bench-quick"))
            return new GrassBench(grass, Probe(features, seconds), false);
        features.Add(new GpuCostProbe.Feature("Grass shadows", () => grass.CastsShadows = false, () => grass.CastsShadows = true));
        if (canopy != null)
            features.Add(GpuCostFeatures.Switch(CanopyName, () => canopy.Enabled, on => canopy.Enabled = on));
        if (sim != null)
            features.Add(GpuCostFeatures.Switch(SimName, () => sim.Enabled, on => sim.Enabled = on));
        // The other near fade mode: its cost is the frame difference either way round.
        bool coverage = grass.NearFadeCoverage;
        features.Add(new GpuCostProbe.Feature(FadeName, () => grass.NearFadeCoverage = !coverage, () => grass.NearFadeCoverage = coverage));
        features.Add(GpuCostFeatures.Switch(TuftsName, () => grass.Tufts, on => grass.Tufts = on));
        if (grass.GpuField is { Occlusion: GrassGpuField.OcclusionMode.Cull } field)
            features.Add(new GpuCostProbe.Feature(OcclusionName,
                () => field.Occlusion = GrassGpuField.OcclusionMode.Off, () => field.Occlusion = GrassGpuField.OcclusionMode.Cull));
        // Switched the other way, as the near fade mode: they are off by default. They only
        // cost something while the sun is ahead (low, and not far off the screen).
        bool shaftsOn = shafts?.Visible ?? false;
        if (shafts != null)
            features.Add(new GpuCostProbe.Feature(ShaftsName, () => shafts.Visible = !shaftsOn, () => shafts.Visible = shaftsOn));
        return new GrassBench(grass, Probe(features, seconds), shaftsOn);
    }

    private static GpuCostProbe Probe(List<GpuCostProbe.Feature> features, double seconds) => new(features)
    {
        WarmupFrames = 30,
        SampleFrames = (int)Math.Round(seconds * CommandLine.FixedFps),
    };

    private readonly List<double> _computeMs = new(), _hzbMs = new();

    /// <param name="computeMs">GPU time of the GPU-driven grass's compute passes, included in <paramref name="gpuMs"/>.</param>
    /// <param name="hzbMs">GPU time of the HZB probe's pyramid build (<see cref="HzbEffect"/>), included in <paramref name="gpuMs"/>.</param>
    public void Tick(double gpuMs, double computeMs, double hzbMs = 0.0)
    {
        if (_probe.Running && computeMs > 0.0)
            _computeMs.Add(computeMs);
        if (_probe.Running && hzbMs > 0.0)
            _hzbMs.Add(hzbMs);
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
        {
            // Every step renders the same frame: with time running, the wind,
            // clouds and sun change the frame's cost during the bench, which
            // biases each step against the baseline (docs/perf/2026-10-22-metal-gpu-timing).
            GameTime.Frozen = true;
            _probe.Start();
        }
        else if (!_probe.Running && _probe.Results.Count > 0)
        {
            GameTime.Frozen = false;
            var (text, withinBudget) = Text(_probe, _grass, _grass.NearFadeCoverage, _shaftsOn, _computeMs, _hzbMs);
            GD.Print(text);
            return withinBudget ? 0 : 1;
        }
        return null;
    }

    private static (string Text, bool WithinBudget) Text(GpuCostProbe bench, GrassField grass, bool coverage, bool shaftsOn, List<double> computeMs, List<double> hzbMs)
    {
        var inv = CultureInfo.InvariantCulture;
        IReadOnlyList<double> m = bench.StepMedians;
        double cost = bench.Results.First(r => r.Name == "Grass").CostMs;
        string text = string.Format(inv,
            "--- bench ({0} frames per step, GPU median ms) ---\n" +
            "with grass:    {1:0.000} (before {2:0.000}, after {3:0.000})\n" +
            "without grass: {4:0.000}\n" +
            "grass:         {5:0.000}",
            bench.SampleFrames, bench.BaselineMs, m[0], m[^1], m[1], cost);
        if (bench.Results.FirstOrDefault(r => r.Name == "Grass shadows") is { } shadows)
            text += string.Format(inv, "\ngrass shadows: {0:0.000} (grass without shadows {1:0.000})", shadows.CostMs, m[2] - m[1]);
        text += string.Format(inv, "\nblades submitted: {0}", grass.ActiveBladeCount);
        if (grass.UsesGpu)
            text += string.Format(inv, "\nsegment tiers: {0} (tallest blade {1:0.00} m)", grass.Tiers, grass.MaxPlantHeight());
        // A feature's cost is the baseline minus the frame without it (GpuCostProbe).
        if (bench.Results.FirstOrDefault(r => r.Name == CanopyName) is { } canopy)
            text += string.Format(inv, "\ncanopy shadow: {0:0.000} (frame without it {1:0.000})", canopy.CostMs, bench.BaselineMs - canopy.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == SimName) is { } sim)
            text += string.Format(inv, "\nwind simulation: {0:0.000} (frame without it {1:0.000})", sim.CostMs, bench.BaselineMs - sim.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == FadeName) is { } fade)
        {
            // CostMs = baseline (the mode in use) minus the frame with the other mode.
            double coverageExtra = coverage ? fade.CostMs : -fade.CostMs;
            text += string.Format(inv, "\nnear fade as MSAA coverage: {0:0.000} over the pixel dither (frame with the {1} {2:0.000})",
                coverageExtra, coverage ? "dither" : "coverage", bench.BaselineMs - fade.CostMs);
        }
        if (bench.Results.FirstOrDefault(r => r.Name == TuftsName) is { } tufts)
            text += string.Format(inv, "\ntufts: {0:0.000} (frame without them {1:0.000})", tufts.CostMs, bench.BaselineMs - tufts.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == OcclusionName) is { } occlusion)
            text += string.Format(inv, "\nocclusion culling: {0:0.000} (frame without it {1:0.000})", occlusion.CostMs, bench.BaselineMs - occlusion.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == ShaftsName) is { } shafts)
            text += string.Format(inv, "\nsun shafts: {0:0.000} (frame {1} them {2:0.000})",
                shaftsOn ? shafts.CostMs : -shafts.CostMs, shaftsOn ? "without" : "with", bench.BaselineMs - shafts.CostMs);
        if (computeMs.Count > 0)
        {
            computeMs.Sort();
            text += string.Format(inv, "\ngrass compute (part of the grass cost): {0:0.000}", computeMs[computeMs.Count / 2]);
        }
        if (grass.GpuField is { } field)
        {
            text += string.Format(inv, "\nblades drawn: {0} (classes {1}, capacity {2})", field.DrawnBlades,
                string.Join(" / ", Enumerable.Range(0, field.Classes).Select(field.DrawnInClass)), string.Join(" / ", field.Capacity));
            // GrassBladeMesh: 2 × segments + 1 vertices.
            SegmentTiers tiers = grass.Tiers;
            long vertices = Enumerable.Range(0, field.Classes).Sum(c => (long)field.DrawnInClass(c) * (2 * tiers.Segments[GrassGpuField.ClassTier(c)] + 1));
            text += string.Format(inv, "\nblade vertices drawn: {0} ({1})", vertices,
                string.Join(" / ", Enumerable.Range(0, tiers.Count).Select(t => field.DrawnInClass(2 * t) + field.DrawnInClass(2 * t + 1))) + " blades per tier");
            if (field.OcclusionProbe)
                text += string.Format(inv, "\nblades behind the terrain (occlusion probe, slows the compute): {0}", field.BehindTerrain);
            if (field.Occlusion != GrassGpuField.OcclusionMode.Off)
                text += string.Format(inv, "\nblades behind last frame's depth ({0}): {1}",
                    field.Occlusion == GrassGpuField.OcclusionMode.Cull ? "occlusion culling" : "hzb probe, counted", field.BehindHzb);
        }
        if (hzbMs.Count > 0)
        {
            hzbMs.Sort();
            text += string.Format(inv, "\nhzb pyramid build (part of the grass cost): {0:0.000}", hzbMs[hzbMs.Count / 2]);
        }

        string adapter = RenderingServer.GetVideoAdapterName();
        // Godot's Metal driver has no GPU timestamps: every time reads 0.
        if (bench.BaselineMs <= 0.0)
            return (text + $"\nbudget: no GPU times on {adapter}; measure with tools/metal_bench.sh", true);
        bool customised = !Antialiasing.IsProjectDefault(grass.GetViewport());
        if (customised || !GrassBudgetMs.TryGetValue(adapter, out double budget))
            return (text + $"\nbudget: none for {adapter}{(customised ? " with this antialiasing" : "")}", true);
        bool within = cost <= budget;
        return (text + string.Format(inv, "\nbudget: grass <= {0:0.00} ms on {1}: {2}", budget, adapter, within ? "OK" : "OVER BUDGET"), within);
    }
}
