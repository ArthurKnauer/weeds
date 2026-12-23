using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;

namespace Meadow;

/// <summary>
/// Debug overlay (F4) breaking the frame down into milliseconds:
/// <list type="bullet">
/// <item>CPU: script sections from <see cref="FrameProfiler"/>, engine process,
/// physics and navigation monitors, render-thread CPU time; managed allocations
/// per frame and the GCs so far.</item>
/// <item>GPU: total viewport time plus per-pass timestamps from the RenderingDevice
/// (only available while a debugger is attached, e.g. running from the editor).</item>
/// <item>Per-feature GPU cost (F5): grass, terrain, sky, shadows, ... measured by
/// switching each one off briefly, see <see cref="GpuCostProbe"/>.</item>
/// </list>
/// Values are averaged over <see cref="WindowSeconds"/>; "pk" is the worst frame.
/// </summary>
public partial class PerfPanel : Control
{
    [Export] public GrassField Grass { get; set; } = null!;
    [Export] public Node3D Flowers { get; set; } = null!;
    [Export] public Node3D Terrain { get; set; } = null!;
    [Export] public GpuParticles3D Motes { get; set; } = null!;
    [Export] public DirectionalLight3D Sun { get; set; } = null!;
    [Export] public WorldEnvironment WorldEnvironment { get; set; } = null!;
    [Export] public Clouds Clouds { get; set; } = null!;
    /// <summary>Optional: the bench measures the canopy shadow too when set.</summary>
    [Export] public CanopyShadow? CanopyShadow { get; set; }
    /// <summary>Optional: the bench and the per-feature costs include the wind simulation when set.</summary>
    [Export] public CanopySim? CanopySim { get; set; }
    /// <summary>Optional: the bench and the per-feature costs include the sun shafts when set.</summary>
    [Export] public SunShafts? SunShafts { get; set; }
    [Export] public Bloom? Bloom { get; set; }
    /// <summary>The panel sits below this label while it is shown (the F3 stats, also top left).
    /// Optional: only placement depends on it; without it the panel sits at the top.</summary>
    [Export] public Control? Above { get; set; }
    [Export] public float WindowSeconds { get; set; } = 0.5f;

    private enum RowKind { Header, Value, Note }

    private readonly record struct Row(RowKind Kind, string Label, double Ms = 0, double PeakMs = -1, int Indent = 0, Color? BarColor = null);

    private static readonly Color CpuColor = new(0.45f, 0.75f, 1f);
    private static readonly Color GpuColor = new(1f, 0.62f, 0.3f);
    private static readonly Color FeatureColor = new(0.55f, 0.9f, 0.45f);

    private const float LabelWidth = 190f;
    private const float ValueWidth = 120f;
    private const float BarWidth = 110f;
    private const int MaxPassRows = 8;
    private const string VisualProfiler = "visual";

    private readonly List<Row> _rows = new();
    private readonly Dictionary<string, double> _passWindowMs = new();
    private readonly List<KeyValuePair<string, double>> _passSorted = new();
    private GpuCostProbe? _probe;
    private GrassBench? _bench;
    private Rid _viewport;

    // Window accumulators.
    private int _frames;
    private double _frameTime, _frameTimePeak;
    private double _process, _processPeak, _physics, _navigation;
    private double _renderCpu, _gpu, _gpuPeak;
    private int _passFrames;
    private long _allocatedAtStart;
    private double _windowAge;
    private bool _dumpRequested;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = UiTheme.Perf;
        if (!NodeRefs.Validate(this))
            return;
        _viewport = GetViewport().GetViewportRid();
        _probe = new GpuCostProbe(BuildFeatures());

        // `-- --perf` starts with the panel open; `--perf-dump` also runs the
        // feature breakdown, prints the panel and quits.
        _dumpRequested = CommandLine.Has("--perf-dump");
        bool startVisible = _dumpRequested || CommandLine.Has("--perf");
        _bench = GrassBench.FromCommandLine(Grass, CanopyShadow, CanopySim, SunShafts, Flowers, (Terrain as Meadow.Terrain)?.TerrainMaterial, Bloom);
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

        // The GPU-driven grass culls in compute before the viewport renders: count it too.
        double grassComputeMs = TimestampSpanMs(GrassGpuField.TimestampName);
        // So do the physical sky's LUTs (AtmosphereLuts), when built this frame.
        double aerialMs = TimestampSpanMs(AtmosphereLuts.AerialTimestamp);
        double atmosphereMs = TimestampSpanMs(AtmosphereLuts.AirTimestamp) + TimestampSpanMs(AtmosphereLuts.SkyViewTimestamp) + aerialMs;
        double gpuMs = RenderingServer.ViewportGetMeasuredRenderTimeGpu(_viewport) + grassComputeMs + atmosphereMs;
        // The real step: while time stands still (Shift+T, the bench) delta is 0.
        double frameMs = GameTime.Unscaled(delta) * 1000.0;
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
        _bench?.Tick(gpuMs, grassComputeMs, TimestampSpanMs(HzbEffect.TimestampName),
            TimestampSpanMs(AtmosphereLuts.AirTimestamp), TimestampSpanMs(AtmosphereLuts.SkyViewTimestamp), aerialMs);

        _windowAge += frameMs / 1000.0;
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

            if (_bench?.Update() is int exitCode)
            {
                _bench = null;
                GetTree().Quit(exitCode);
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
        _allocatedAtStart = GC.GetTotalAllocatedBytes();
        _windowAge = 0;
    }

    /// <summary>
    /// Each RenderingDevice timestamp marks the start of a step; its duration
    /// is the gap to the next timestamp.
    /// </summary>
    /// <summary>GPU time (ms) from the last frame's timestamp of this name to the next one; 0 without it.</summary>
    private static double TimestampSpanMs(string name)
    {
        RenderingDevice? rd = RenderingServer.GetRenderingDevice();
        if (rd == null)
            return 0.0;
        uint count = rd.GetCapturedTimestampsCount();
        for (uint i = 0; i + 1 < count; i++)
            if (rd.GetCapturedTimestampName(i) == name)
                return Math.Max((rd.GetCapturedTimestampGpuTime(i + 1) - (double)rd.GetCapturedTimestampGpuTime(i)) / 1e6, 0.0);
        return 0.0;
    }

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

        features.Add(GpuCostFeatures.Hide("Grass (incl. its shadows)", Grass));
        features.Add(GpuCostFeatures.Hide("Flowers", Flowers));
        features.Add(GpuCostFeatures.Hide("Terrain", Terrain));
        features.Add(GpuCostFeatures.Hide("Motes (particles)", Motes));
        if (CanopySim is { } sim)
            features.Add(GpuCostFeatures.Switch("Wind simulation", () => sim.Enabled, on => sim.Enabled = on));
        if (SunShafts is { } shafts)
            features.Add(GpuCostFeatures.Switch("Sun shafts", () => shafts.Visible, on => shafts.Visible = on));
        // Each feature remembers its state when switched off, so restoring
        // respects settings changed since startup (e.g. detail presets).
        bool shadows = true;
        features.Add(new GpuCostProbe.Feature("Sun shadows",
            () => { shadows = Sun.ShadowEnabled; Sun.ShadowEnabled = false; },
            () => Sun.ShadowEnabled = shadows));

        if (WorldEnvironment.Environment is { } env)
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

            bool clouds = true;
            features.Add(new GpuCostProbe.Feature("Clouds (SunshineClouds3)",
                () => { clouds = Clouds.Shown; Clouds.Shown = false; },
                () => Clouds.Shown = clouds));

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
        // Managed garbage: per-frame allocations end in GC pauses (frame hitches). GC counts
        // (gen 0/1/2) and pause time are totals since startup.
        double kbPerFrame = (GC.GetTotalAllocatedBytes() - _allocatedAtStart) / n / 1024.0;
        _rows.Add(new Row(RowKind.Note,
            $"managed {kbPerFrame:0.0} KB/frame  GC {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}  " +
            $"pause {GC.GetTotalPauseDuration().TotalMilliseconds:0} ms"));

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
        int fontSize = GetThemeDefaultFontSize();
        StyleBox background = GetThemeStylebox("panel", UiTheme.OverlayPanel);
        float lineHeight = fontSize + 5f;
        float width = background.GetMinimumSize().X + LabelWidth + ValueWidth + BarWidth;
        float height = background.GetMinimumSize().Y + lineHeight * _rows.Count;

        // Top left, so the tuning panel (right) can be open beside it.
        float top = Above is { Visible: true } ? Above.GetGlobalRect().End.Y + 8f : 12f;
        var panel = new Rect2(new Vector2(16f, top), width, height);
        DrawStyleBox(background, panel);
        Vector2 origin = panel.Position + background.GetOffset();

        // Bars are scaled so a full bar is one frame at the display refresh rate.
        float refresh = Mathf.Max(DisplayServer.ScreenGetRefreshRate(), 30f);
        double budgetMs = 1000.0 / refresh;

        Color headerColor = GetThemeColor("font_color", UiTheme.Title);
        Color valueColor = GetThemeColor("font_color", "Label");
        Color noteColor = GetThemeColor("font_color", UiTheme.Note);
        float ascent = font.GetAscent(fontSize);
        float y = origin.Y;
        foreach (Row row in _rows)
        {
            Color textColor = row.Kind switch
            {
                RowKind.Header => headerColor,
                RowKind.Note => noteColor,
                _ => valueColor,
            };
            float x = origin.X + row.Indent * 12f;
            DrawString(font, new Vector2(x, y + ascent), row.Label, HorizontalAlignment.Left,
                row.Kind == RowKind.Note ? -1 : LabelWidth - row.Indent * 12f, fontSize, textColor);

            if (row.Kind != RowKind.Note && (row.Ms != 0 || row.PeakMs >= 0))
            {
                string value = row.PeakMs >= 0
                    ? $"{Display(row.Ms),5:0.00}  pk {row.PeakMs:0.0}"
                    : $"{Display(row.Ms),5:0.00} ms";
                DrawString(font, new Vector2(origin.X + LabelWidth, y + ascent), value,
                    HorizontalAlignment.Left, ValueWidth, fontSize, textColor);

                if (row.BarColor is { } barColor)
                {
                    float fill = (float)Math.Clamp(row.Ms / budgetMs, 0.0, 1.0);
                    var bar = new Rect2(origin.X + LabelWidth + ValueWidth, y + 3f, BarWidth - 4f, lineHeight - 8f);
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
