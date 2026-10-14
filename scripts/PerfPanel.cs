using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;

namespace Meadow;

/// <summary>
/// Debug overlay (F4) breaking the frame down into milliseconds:
/// <list type="bullet">
/// <item>CPU: script sections from <see cref="FrameProfiler"/>, engine process,
/// physics and navigation monitors, render-thread CPU time.</item>
/// <item>GPU: total viewport time plus per-pass timestamps from the RenderingDevice
/// (only available while a debugger is attached, e.g. running from the editor).</item>
/// <item>Per-feature GPU cost (F5): grass, terrain, sky, shadows, ... measured by
/// switching each one off briefly, see <see cref="GpuCostProbe"/>.</item>
/// </list>
/// Values are averaged over <see cref="WindowSeconds"/>; "pk" is the worst frame.
/// </summary>
public partial class PerfPanel : Control
{
    [Export] public GrassField? Grass { get; set; }
    [Export] public Node3D? Flowers { get; set; }
    [Export] public Node3D? Terrain { get; set; }
    [Export] public GpuParticles3D? Motes { get; set; }
    [Export] public DirectionalLight3D? Sun { get; set; }
    [Export] public WorldEnvironment? WorldEnvironment { get; set; }
    [Export] public CloudField? Clouds { get; set; }
    /// <summary>The panel sits below this label while it is shown (the F3 stats, also top left).</summary>
    [Export] public Control? Above { get; set; }
    [Export] public float WindowSeconds { get; set; } = 0.5f;
    [Export] public int FontSize { get; set; } = 14;

    private enum RowKind { Header, Value, Note }

    private readonly record struct Row(RowKind Kind, string Label, double Ms = 0, double PeakMs = -1, int Indent = 0, Color? BarColor = null);

    private static readonly Color CpuColor = new(0.45f, 0.75f, 1f);
    private static readonly Color GpuColor = new(1f, 0.62f, 0.3f);
    private static readonly Color FeatureColor = new(0.55f, 0.9f, 0.45f);

    private const float Padding = 10f;
    private const float LabelWidth = 190f;
    private const float ValueWidth = 120f;
    private const float BarWidth = 110f;
    private const int MaxPassRows = 8;
    private const string VisualProfiler = "visual";

    private readonly List<Row> _rows = new();
    private readonly Dictionary<string, double> _passWindowMs = new();
    private readonly List<KeyValuePair<string, double>> _passSorted = new();
    private GpuCostProbe? _probe;
    private GpuCostProbe? _bench;
    private Rid _viewport;

    // Window accumulators.
    private int _frames;
    private double _frameTime, _frameTimePeak;
    private double _process, _processPeak, _physics, _navigation;
    private double _renderCpu, _gpu, _gpuPeak;
    private int _passFrames;
    private double _windowAge;
    private bool _dumpRequested;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _viewport = GetViewport().GetViewportRid();
        _probe = new GpuCostProbe(BuildFeatures());

        // `-- --perf` starts with the panel open; `--perf-dump` also runs the
        // feature breakdown, prints the panel and quits.
        string[] args = OS.GetCmdlineUserArgs();
        bool startVisible = Array.Exists(args, a => a is "--perf" or "--perf-dump");
        _dumpRequested = Array.Exists(args, a => a == "--perf-dump");
        _bench = CreateBench(args);
        SetPanelVisible(startVisible || _bench != null);
    }

    public override void _ExitTree() => _probe?.Abort();

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.TogglePerf))
        {
            SetPanelVisible(!Visible);
        }
        else if (@event.IsActionPressed(InputActions.MeasureGpuCosts) && _probe != null)
        {
            if (!Visible)
                SetPanelVisible(true);
            if (_probe.Running)
                _probe.Abort();
            else
                _probe.Start();
        }
    }

    private void SetPanelVisible(bool visible)
    {
        Visible = visible;
        SetProcess(visible);
        RenderingServer.ViewportSetMeasureRenderTime(_viewport, visible);
        // The visual profiler turns on the renderer's per-pass GPU timestamps.
        // It only exists while a debugger is attached (run from the editor, or `-d`).
        if (EngineDebugger.HasProfiler(VisualProfiler))
            EngineDebugger.ProfilerEnable(VisualProfiler, visible);
        if (!visible)
            _probe?.Abort();
        ResetWindow();
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Perf panel");

        double gpuMs = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport);
        double frameMs = delta * 1000.0;
        double processMs = Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;

        _frames++;
        _frameTime += frameMs;
        _frameTimePeak = Math.Max(_frameTimePeak, frameMs);
        _process += processMs;
        _processPeak = Math.Max(_processPeak, processMs);
        _physics += Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0;
        _navigation += Performance.GetMonitor(Performance.Monitor.TimeNavigationProcess) * 1000.0;
        _renderCpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(_viewport) + RenderingServer.GetFrameSetupTimeCpu();
        _gpu += gpuMs;
        _gpuPeak = Math.Max(_gpuPeak, gpuMs);
        AccumulatePasses();

        _probe?.Tick(gpuMs);
        _bench?.Tick(gpuMs);

        _windowAge += delta;
        if (_windowAge >= WindowSeconds)
        {
            FrameProfiler.EndWindow(_frames);
            BuildRows();
            ResetWindow();
            QueueRedraw();

            if (_dumpRequested && _probe != null)
            {
                if (!_probe.Running && _probe.Results.Count == 0 && Engine.GetProcessFrames() > 120)
                    _probe.Start();
                else if (!_probe.Running && _probe.Results.Count > 0)
                {
                    _dumpRequested = false;
                    GD.Print(DumpText());
                    GetTree().Quit();
                }
            }

            if (_bench != null)
            {
                if (!_bench.Running && _bench.Results.Count == 0 && Engine.GetProcessFrames() > 120)
                    _bench.Start();
                else if (!_bench.Running && _bench.Results.Count > 0)
                {
                    var (text, withinBudget) = BenchText(_bench, Grass?.ActiveBladeCount ?? 0);
                    GD.Print(text);
                    _bench = null;
                    GetTree().Quit(withinBudget ? 0 : 1);
                }
            }
        }
    }

    private void ResetWindow()
    {
        _frames = 0;
        _frameTime = _frameTimePeak = 0;
        _process = _processPeak = _physics = _navigation = 0;
        _renderCpu = _gpu = _gpuPeak = 0;
        _passFrames = 0;
        _passWindowMs.Clear();
        _windowAge = 0;
    }

    /// <summary>
    /// Each RenderingDevice timestamp marks the start of a step; its duration
    /// is the gap to the next timestamp.
    /// </summary>
    private void AccumulatePasses()
    {
        RenderingDevice? rd = RenderingServer.GetRenderingDevice();
        if (rd == null)
            return;

        uint count = rd.GetCapturedTimestampsCount();
        if (count < 2)
            return;

        bool any = false;
        for (uint i = 0; i + 1 < count; i++)
        {
            // Skip group markers ("> Render 3D Scene", "< ...") and the
            // viewport's own vp_begin/vp_end pair: only leaf steps sum cleanly.
            string name = rd.GetCapturedTimestampName(i);
            if (name.StartsWith('>') || name.StartsWith('<') || name.StartsWith("vp_", StringComparison.Ordinal))
                continue;

            // GPU timestamps are in nanoseconds.
            double ms = (rd.GetCapturedTimestampGpuTime(i + 1) - (double)rd.GetCapturedTimestampGpuTime(i)) / 1e6;
            _passWindowMs[name] = _passWindowMs.GetValueOrDefault(name) + Math.Max(ms, 0.0);
            any = true;
        }
        if (any)
            _passFrames++;
    }

    private List<GpuCostProbe.Feature> BuildFeatures()
    {
        var features = new List<GpuCostProbe.Feature>();

        if (Grass != null)
        {
            features.Add(Toggle("Grass (incl. its shadows)", Grass));
        }
        if (Flowers != null)
            features.Add(Toggle("Flowers", Flowers));
        if (Terrain != null)
            features.Add(Toggle("Terrain", Terrain));
        if (Motes != null)
            features.Add(Toggle("Motes (particles)", Motes));
        // Each feature remembers its state when switched off, so restoring
        // respects settings changed since startup (e.g. detail presets).
        if (Sun != null)
        {
            bool shadows = true;
            features.Add(new GpuCostProbe.Feature("Sun shadows",
                () => { shadows = Sun.ShadowEnabled; Sun.ShadowEnabled = false; },
                () => Sun.ShadowEnabled = shadows));
        }

        if (WorldEnvironment?.Environment is { } env)
        {
            // Sky drives the background *and* ambient/reflection radiance.
            var background = env.BackgroundMode;
            var ambient = env.AmbientLightSource;
            var reflected = env.ReflectedLightSource;
            features.Add(new GpuCostProbe.Feature("Sky (bg + radiance)",
                () =>
                {
                    background = env.BackgroundMode;
                    ambient = env.AmbientLightSource;
                    reflected = env.ReflectedLightSource;
                    env.BackgroundMode = Godot.Environment.BGMode.Color;
                    env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
                    env.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
                },
                () =>
                {
                    env.BackgroundMode = background;
                    env.AmbientLightSource = ambient;
                    env.ReflectedLightSource = reflected;
                }));

            if (Clouds != null)
            {
                features.Add(new GpuCostProbe.Feature("Photo clouds",
                    () => Clouds.CloudsVisible = false,
                    () => Clouds.CloudsVisible = true));
            }

            bool glow = false, adjustment = false;
            features.Add(new GpuCostProbe.Feature("Post FX (glow, adjust)",
                () => { glow = env.GlowEnabled; adjustment = env.AdjustmentEnabled; env.GlowEnabled = false; env.AdjustmentEnabled = false; },
                () => { env.GlowEnabled = glow; env.AdjustmentEnabled = adjustment; }));

            bool fog = false;
            features.Add(new GpuCostProbe.Feature("Fog",
                () => { fog = env.FogEnabled; env.FogEnabled = false; },
                () => env.FogEnabled = fog));
        }

        return features;
    }

    /// <summary>
    /// `-- --bench=5` measures only the grass: 5 s with it, 5 s without, 5 s
    /// with it but casting no shadows, 5 s with it again, then prints the
    /// medians and quits; with exit code 1 when the grass is over its
    /// <see cref="GrassBudgetMs"/> on this GPU. Pass the engine flag
    /// `--fixed-fps 60` too, so every run renders the same frames (wind, time)
    /// no matter how fast the GPU is; seconds count at that rate.
    /// </summary>
    private GpuCostProbe? CreateBench(string[] args)
    {
        string? arg = Array.Find(args, a => a.StartsWith("--bench=", StringComparison.Ordinal));
        if (arg == null || Grass == null)
            return null;
        if (!double.TryParse(arg["--bench=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) || seconds <= 0)
        {
            GD.PushWarning($"PerfPanel: bad {arg}, expected seconds like --bench=5.");
            return null;
        }
        GrassField grass = Grass;
        var shadows = new GpuCostProbe.Feature("Grass shadows", () => grass.CastsShadows = false, () => grass.CastsShadows = true);
        return new GpuCostProbe(new[] { Toggle("Grass", Grass), shadows })
        {
            WarmupFrames = 30,
            SampleFrames = (int)Math.Round(seconds * FixedFps()),
        };
    }

    /// <summary>The engine's `--fixed-fps N`, or 60 when it is not set.</summary>
    private static double FixedFps()
    {
        string[] args = OS.GetCmdlineArgs();
        int i = Array.IndexOf(args, "--fixed-fps");
        return i >= 0 && i + 1 < args.Length && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double fps) && fps > 0
            ? fps
            : 60.0;
    }

    /// <summary>
    /// Most the grass (default spawn, `--bench`, default detail) may cost per GPU,
    /// by adapter name as Godot reports it (driver included): about 10 % above
    /// the last measurement (docs/perf/2026-10-14-grass-shadow-distance). A change
    /// that breaks it fails the bench; lower it when the grass gets cheaper.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, double> GrassBudgetMs = new Dictionary<string, double>
    {
        ["AMD Radeon RX 6800 (RADV NAVI21)"] = 1.75,
    };

    private static (string Text, bool WithinBudget) BenchText(GpuCostProbe bench, long blades)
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
            bench.SampleFrames, bench.BaselineMs, m[0], m[^1], m[1], cost, shadows, m[2] - m[1], blades);

        string adapter = RenderingServer.GetVideoAdapterName();
        bool customised = OS.GetCmdlineUserArgs().Any(a => a.StartsWith("--detail=", StringComparison.Ordinal));
        if (customised || !GrassBudgetMs.TryGetValue(adapter, out double budget))
            return (text + $"\nbudget: none for {adapter}{(customised ? " at this detail" : "")}", true);
        bool within = cost <= budget;
        return (text + string.Format(inv, "\nbudget: grass <= {0:0.00} ms on {1}: {2}", budget, adapter, within ? "OK" : "OVER BUDGET"), within);
    }

    private static GpuCostProbe.Feature Toggle(string name, Node3D node)
    {
        bool visible = true;
        return new GpuCostProbe.Feature(name, () => { visible = node.Visible; node.Visible = false; }, () => node.Visible = visible);
    }

    private void BuildRows()
    {
        _rows.Clear();
        if (_frames == 0)
            return;
        double n = _frames;

        double frame = _frameTime / n;
        string vsync = DisplayServer.WindowGetVsyncMode() == DisplayServer.VSyncMode.Disabled ? "" : ", vsync";
        _rows.Add(new Row(RowKind.Header, $"Frame  {1000.0 / frame:0} fps{vsync}", frame, _frameTimePeak));

        // CPU (main thread).
        double scripts = 0, scriptsPeak = 0;
        foreach (FrameProfiler.Section s in FrameProfiler.Sections)
        {
            scripts += s.AverageMs;
            scriptsPeak += s.PeakMs;
        }
        _rows.Add(new Row(RowKind.Header, "CPU  scripts", scripts, scriptsPeak, BarColor: CpuColor));
        foreach (FrameProfiler.Section s in FrameProfiler.Sections)
            _rows.Add(new Row(RowKind.Value, s.Name, s.AverageMs, s.PeakMs, 1, CpuColor));
        _rows.Add(new Row(RowKind.Value, "Render submit", _renderCpu / n, BarColor: CpuColor));
        // Engine monitors report the worst value of the last second, and the
        // main loop time includes render submission and waiting for vsync.
        _rows.Add(new Row(RowKind.Value, "Physics (tick, max/s)", _physics / n, BarColor: CpuColor));
        _rows.Add(new Row(RowKind.Value, "Navigation (max/s)", _navigation / n, BarColor: CpuColor));
        _rows.Add(new Row(RowKind.Value, "Main loop (max/s, +wait)", _process / n, _processPeak, BarColor: CpuColor));

        // GPU.
        _rows.Add(new Row(RowKind.Header, "GPU  total", _gpu / n, _gpuPeak, BarColor: GpuColor));
        if (_passFrames > 0)
        {
            _passSorted.Clear();
            _passSorted.AddRange(_passWindowMs);
            _passSorted.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < Math.Min(MaxPassRows, _passSorted.Count); i++)
                _rows.Add(new Row(RowKind.Value, _passSorted[i].Key, _passSorted[i].Value / _passFrames, Indent: 1, BarColor: GpuColor));
        }
        else
        {
            _rows.Add(new Row(RowKind.Note, "per-pass: run from editor (needs debugger)"));
        }

        // Per-feature GPU cost.
        if (_probe is { Running: true })
        {
            _rows.Add(new Row(RowKind.Header, $"GPU by feature  measuring {_probe.Progress * 100:0}%"));
            _rows.Add(new Row(RowKind.Note, $"off: {_probe.CurrentFeature ?? "(baseline)"}  - F5 abort"));
        }
        else if (_probe is { Results.Count: > 0 })
        {
            _rows.Add(new Row(RowKind.Header, "GPU by feature", _probe.BaselineMs, BarColor: FeatureColor));
            foreach (GpuCostProbe.Result r in _probe.Results)
                _rows.Add(new Row(RowKind.Value, r.Name, r.CostMs, Indent: 1, BarColor: FeatureColor));
            _rows.Add(new Row(RowKind.Note, "costs overlap; F5 re-measure"));
        }
        else
        {
            _rows.Add(new Row(RowKind.Header, "GPU by feature"));
            _rows.Add(new Row(RowKind.Note, "F5 to measure (stand still)"));
        }

        _rows.Add(new Row(RowKind.Note,
            $"draws {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)}  " +
            $"objs {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame)}  " +
            $"tris {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame) / 1000}k  " +
            $"vram {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / (1024 * 1024)}MB"));
    }

    public override void _Draw()
    {
        Font font = GetThemeDefaultFont();
        float lineHeight = FontSize + 5f;
        float width = Padding * 2 + LabelWidth + ValueWidth + BarWidth;
        float height = Padding * 2 + lineHeight * _rows.Count;

        // Top left, so the tuning panel (right) can be open beside it.
        float top = Above is { Visible: true } ? Above.GetGlobalRect().End.Y + 8f : 12f;
        Vector2 origin = new(16f, top);
        DrawRect(new Rect2(origin, width, height), new Color(0.05f, 0.06f, 0.08f, 0.78f));

        // Bars are scaled so a full bar is one frame at the display refresh rate.
        float refresh = Mathf.Max(DisplayServer.ScreenGetRefreshRate(), 30f);
        double budgetMs = 1000.0 / refresh;

        float ascent = font.GetAscent(FontSize);
        float y = origin.Y + Padding;
        foreach (Row row in _rows)
        {
            var textColor = row.Kind switch
            {
                RowKind.Header => new Color(1f, 1f, 1f),
                RowKind.Note => new Color(0.7f, 0.72f, 0.76f),
                _ => new Color(0.88f, 0.9f, 0.92f),
            };
            float x = origin.X + Padding + row.Indent * 12f;
            DrawString(font, new Vector2(x, y + ascent), row.Label, HorizontalAlignment.Left,
                row.Kind == RowKind.Note ? -1 : LabelWidth - row.Indent * 12f, FontSize, textColor);

            if (row.Kind != RowKind.Note && (row.Ms != 0 || row.PeakMs >= 0))
            {
                string value = row.PeakMs >= 0
                    ? $"{Display(row.Ms),5:0.00}  pk {row.PeakMs:0.0}"
                    : $"{Display(row.Ms),5:0.00} ms";
                DrawString(font, new Vector2(origin.X + Padding + LabelWidth, y + ascent), value,
                    HorizontalAlignment.Left, ValueWidth, FontSize, textColor);

                if (row.BarColor is { } barColor)
                {
                    float fill = (float)Math.Clamp(row.Ms / budgetMs, 0.0, 1.0);
                    var bar = new Rect2(origin.X + Padding + LabelWidth + ValueWidth, y + 3f, BarWidth - 4f, lineHeight - 8f);
                    DrawRect(bar, new Color(1f, 1f, 1f, 0.08f));
                    DrawRect(bar with { Size = bar.Size with { X = bar.Size.X * fill } }, barColor);
                }
            }
            y += lineHeight;
        }
    }

    /// <summary>Rounds noise around zero so it does not print as "-0.00".</summary>
    private static double Display(double ms) => Math.Abs(ms) < 0.005 ? 0.0 : ms;

    private string DumpText()
    {
        var sb = new StringBuilder("--- perf ---\n");
        foreach (Row row in _rows)
        {
            sb.Append(' ', row.Indent * 2).Append(row.Label);
            if (row.Kind != RowKind.Note)
                sb.Append(": ").Append(Display(row.Ms).ToString("0.00", CultureInfo.InvariantCulture)).Append(" ms");
            sb.Append('\n');
        }
        return sb.ToString();
    }
}
