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
/// <see cref="GrassBudgetMs"/>. `--bench-breakdown` adds steps that split
/// the cost further (<see cref="AddBreakdown"/>): half render scale with and
/// without the grass, unshaded blades, blades without one shading term each, all blades opaque without the near fade,
/// no flowers, an unshaded terrain and a lower soft-shadow filter. `--bench-quick` measures only with and
/// without the grass (for sweeps such as <c>--segment-tiers</c>), still against its
/// <see cref="GrassBudgetMs"/> on this GPU. `--bench-steps=unshaded,anisotropy`
/// measures only the named steps (<see cref="StepNames"/>, breakdown steps
/// included) between with and without the grass and with it again, which the
/// budget needs. Pass the engine flag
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
    /// the last measurement, compute
    /// passes included. A change that breaks it fails the bench; lower it when
    /// the grass gets cheaper.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, double> GrassBudgetMs = new Dictionary<string, double>
    {
        ["AMD Radeon RX 6800 (RADV NAVI21)"] = 0.52, // 0.469 after the old sky went (docs/visual/2026-12-22-old-sky-removed)
    };

    private const string CanopyName = "Canopy shadow";
    private const string SimName = "Wind simulation";
    private const string FadeName = "Near fade mode";
    private const string TuftsName = "Tufts";
    private const string OcclusionName = "Occlusion culling";
    private const string ShaftsName = "Sun shafts";
    private const string HalfScaleName = "Half render scale";
    private const string HalfScaleNoGrassName = "Half render scale without grass";

    /// <summary>
    /// The breakdown's shader steps: name, the shader's define (see the
    /// BENCH_ defines in grass.gdshader, grass_shading.gdshaderinc and
    /// terrain.gdshader) and the bench line.
    /// </summary>
    private static readonly (string Name, string Step, string Define, string Line)[] BladeTerms =
    {
        ("Blade shading", "unshaded", "BENCH_UNSHADED", "blade shading (unshaded blades)"),
        ("Blade anisotropy", "anisotropy", "BENCH_NO_ANISOTROPY", "blade anisotropy"),
        ("Blade transmission", "transmission", "BENCH_NO_TRANSMISSION", "blade transmission"),
        ("Blade fuzz and rim", "fuzz", "BENCH_NO_FUZZ", "blade fuzz and rim"),
        ("Blade glints", "glints", "BENCH_NO_GLINTS", "blade glints"),
        ("Blade received shadows", "received", "BENCH_NO_RECEIVED_SHADOWS", "blade received shadows"),
        ("Blade near fade", "nodiscard", "BENCH_NO_DISCARD", "blade near fade (all blades opaque, no discard)"),
    };
    private const string FlowersName = "Flowers";
    private const string RingName = "Terrain far ring";
    private const string TerrainName = "Terrain shading";
    private const string ShadowFilterName = "Soft shadow filter";
    private const string BloomName = "Bloom", GlowName = "Godot's glow", TorchName = "torch", TorchShadowsName = "torch with shadows";
    private const string AtmoLutsName = "Atmosphere LUT rebuild";
    private const string AerialName = "Aerial perspective";
    private const string PurkinjeName = "Purkinje shift";
    private const string MilkyWayName = "Milky Way";
    private const string ApShadowName = "Aerial perspective cloud shadows";
    private const string WeatherName = "Weather changing every frame";
    private const string AdaptationName = "Eye adaptation";
    private const string BouncedName = "Bounced light in the clouds";
    private const string SunSweepName = "Sun moving every frame";
    /// <summary>The directional soft-shadow filter quality the breakdown's step drops to (the project uses 3, soft medium).</summary>
    private const RenderingServer.ShadowQuality LowShadowFilter = RenderingServer.ShadowQuality.SoftVeryLow;

    /// <summary>
    /// The `--bench-steps` names, in the bench's order. `halfscale` runs both
    /// half render scale steps (with and without the grass). `bloom`,
    /// `ring`,
    /// `atmoluts` (the physical sky's air LUTs rebuilt every frame), `aerial` (the physical sky's aerial
    /// perspective off: no haze), `apshadow` (its cloud shadows off) and `weather` (the physical
    /// sky's air changing every frame: sun, air LUTs, sky light) and `sunsweep` (the sun moving every frame: the sky's radiance cubemap redrawn)
    /// and `milkyway` (the night sky without it) and `adaptation` (eye adaptation on: off in benches) run only when named.
    /// </summary>
    public static readonly IReadOnlyList<string> StepNames = new[]
    {
        "shadows", "canopy", "wind", "fade", "tufts", "occlusion", "shafts", "halfscale",
    }.Concat(BladeTerms.Select(t => t.Step)).Concat(new[] { "flowers", "terrain", "shadowfilter", "bloom", "glow", "ring", "atmoluts", "aerial", "apshadow", "weather", "sunsweep", "purkinje", "torch", "torchshadows", "milkyway", "adaptation", "bounced" }).ToArray();

    private readonly GrassField _grass;
    private readonly GpuCostProbe _probe;

    private readonly bool _shaftsOn, _glowOn;

    private GrassBench(GrassField grass, GpuCostProbe probe, bool shaftsOn, bool glowOn)
    {
        _grass = grass;
        _probe = probe;
        _shaftsOn = shaftsOn;
        _glowOn = glowOn;
    }

    /// <summary>The bench `--bench=SECONDS` asks for, or null without (or with a bad) flag.</summary>
    public static GrassBench? FromCommandLine(GrassField grass, CanopyShadow? canopy, CanopySim? sim, SunShafts? shafts,
        Node3D? flowers = null, ShaderMaterial? terrain = null, Node3D? bloom = null)
    {
        if (CommandLine.Float("--bench") is not float seconds || seconds <= 0f)
            return null;
        var features = new List<GpuCostProbe.Feature> { GpuCostFeatures.Hide("Grass", grass) };
        string[]? only = StepFilter();
        if (only == null && CommandLine.Has("--bench-quick"))
            return new GrassBench(grass, Probe(features, seconds), false, false);
        // Every step with its --bench-steps name, filtered below.
        var steps = new List<(string Step, GpuCostProbe.Feature Feature)>
        {
            ("shadows", new GpuCostProbe.Feature("Grass shadows", () => grass.CastsShadows = false, () => grass.CastsShadows = true)),
        };
        if (canopy != null)
            steps.Add(("canopy", GpuCostFeatures.Switch(CanopyName, () => canopy.Enabled, on => canopy.Enabled = on)));
        if (sim != null)
            steps.Add(("wind", GpuCostFeatures.Switch(SimName, () => sim.Enabled, on => sim.Enabled = on)));
        // The other near fade mode: its cost is the frame difference either way round.
        bool coverage = grass.NearFadeCoverage;
        steps.Add(("fade", new GpuCostProbe.Feature(FadeName, () => grass.NearFadeCoverage = !coverage, () => grass.NearFadeCoverage = coverage)));
        steps.Add(("tufts", GpuCostFeatures.Switch(TuftsName, () => grass.Tufts, on => grass.Tufts = on)));
        if (grass.GpuField is { Occlusion: GrassGpuField.OcclusionMode.Cull } field)
            steps.Add(("occlusion", new GpuCostProbe.Feature(OcclusionName,
                () => field.Occlusion = GrassGpuField.OcclusionMode.Off, () => field.Occlusion = GrassGpuField.OcclusionMode.Cull)));
        // Switched the other way, as the near fade mode: they are off by default. They only
        // cost something while the sun is ahead (low, and not far off the screen).
        bool shaftsOn = shafts?.Visible ?? false;
        if (shafts != null)
            steps.Add(("shafts", new GpuCostProbe.Feature(ShaftsName, () => shafts.Visible = !shaftsOn, () => shafts.Visible = shaftsOn)));
        if (only != null || CommandLine.Has("--bench-breakdown"))
            AddBreakdown(steps, grass, flowers, terrain);
        // Not a grass feature: only when named (`--bench-steps=bloom`).
        if (only != null && bloom != null)
            steps.Add(("bloom", GpuCostFeatures.Hide(BloomName, bloom)));
        // Godot's glow beside our bloom, switched the other way (off by default).
        bool glowOn = grass.GetWorld3D()?.Environment?.GlowEnabled ?? false;
        if (only != null && grass.GetWorld3D()?.Environment is { } environment)
            steps.Add(("glow", new GpuCostProbe.Feature(GlowName, () => environment.GlowEnabled = !glowOn, () => environment.GlowEnabled = glowOn)));
        // The terrain's coarse far ring (Terrain.CreateRingMesh), only when named (`--bench-steps=ring`).
        // Found when the step starts: the terrain may add it after the bench is made.
        if (only != null)
        {
            Node3D? Ring() => grass.GetTree().Root.FindChild(Terrain.FarRingName, true, false) as Node3D;
            steps.Add(("ring", new GpuCostProbe.Feature(RingName,
                () => { if (Ring() is { } r) r.Visible = false; else GD.PushWarning("GrassBench: no far ring to hide."); },
                () => { if (Ring() is { } r) r.Visible = true; })));
        }
        // The torch (T), which is out: these steps light it, without and with its shadows, only when named.
        if (only != null && grass.GetTree().Root.FindChild("Torch", true, false) is Torch torch)
        {
            bool lit = torch.Visible, shadows = torch.ShadowEnabled;
            void Light(bool on, bool casting) => (torch.Visible, torch.ShadowEnabled) = (on, casting);
            steps.Add(("torch", new GpuCostProbe.Feature(TorchName, () => Light(true, false), () => Light(lit, shadows))));
            steps.Add(("torchshadows", new GpuCostProbe.Feature(TorchShadowsName, () => Light(true, true), () => Light(lit, shadows))));
        }
        // The night's Purkinje shift (PurkinjeShift; runs only with the sun low: `--sun=23,6,52`), only when named.
        if (only != null)
        {
            Node3D? Purkinje() => grass.GetTree().Root.FindChild("PurkinjeShift", true, false) as Node3D;
            steps.Add(("purkinje", new GpuCostProbe.Feature(PurkinjeName,
                () => { if (Purkinje() is { } p) p.Visible = false; else GD.PushWarning("GrassBench: no PurkinjeShift to hide."); },
                () => { if (Purkinje() is { } p) p.Visible = true; })));
        }
        if (only != null)
            steps.Add(("milkyway", new GpuCostProbe.Feature(MilkyWayName, () => MilkyWay.Visible = false, () => MilkyWay.Visible = true)));
        // The sky (docs/hillaire-sky-plan.md), only when named. Found when the step starts.
        if (only != null)
        {
            SceneSettings? Settings() => grass.GetTree().Root.FindChild("SceneSettings", true, false) as SceneSettings;
            steps.Add(("atmoluts", new GpuCostProbe.Feature(AtmoLutsName,
                () =>
                {
                    if (Settings()?.Luts is not { Enabled: true } l) { GD.PushWarning("GrassBench: atmoluts needs the atmosphere LUTs."); return; }
                    l.RebuildEveryFrame = true;
                },
                () => { if (Settings()?.Luts is { } l) l.RebuildEveryFrame = false; })));
            steps.Add(("aerial", new GpuCostProbe.Feature(AerialName,
                () =>
                {
                    if (Settings()?.Luts is not { Enabled: true } l) { GD.PushWarning("GrassBench: aerial needs the atmosphere LUTs."); return; }
                    l.AerialEnabled = false;
                },
                () => { if (Settings()?.Luts is { } l) l.AerialEnabled = true; })));
            steps.Add(("apshadow", new GpuCostProbe.Feature(ApShadowName,
                () =>
                {
                    if (Settings()?.Luts is not { Enabled: true } l) { GD.PushWarning("GrassBench: apshadow needs the atmosphere LUTs."); return; }
                    l.AerialShadows = false;
                },
                () => { if (Settings()?.Luts is { } l) l.AerialShadows = true; })));
            steps.Add(("weather", new GpuCostProbe.Feature(WeatherName,
                () =>
                {
                    if (Settings() is not { } s) { GD.PushWarning("GrassBench: no SceneSettings for the weather."); return; }
                    s.WeatherSweep = true;
                },
                () => { if (Settings() is { } s) s.WeatherSweep = false; })));
            steps.Add(("sunsweep", new GpuCostProbe.Feature(SunSweepName,
                () =>
                {
                    if (Settings() is not { } s) { GD.PushWarning("GrassBench: no SceneSettings for the sun."); return; }
                    s.SunSweep = true;
                },
                () => { if (Settings() is { } s) s.SunSweep = false; })));
            // Switched on: off in benches (EyeAdaptation). Time stands still, so its gain does too; the metering runs all the same.
            steps.Add(("adaptation", new GpuCostProbe.Feature(AdaptationName,
                () =>
                {
                    if (Settings() is not { } s) { GD.PushWarning("GrassBench: no SceneSettings for the eye adaptation."); return; }
                    s.EyeAdaptation = true;
                },
                () => { if (Settings() is { } s) s.EyeAdaptation = false; })));
        }
        // The clouds' bounced light (F7, off by default): switched on, or off if the run has it on (`--cloud-bounced-light=1`). Needs `--clouds=on`.
        if (only != null && (grass.GetTree().Root.FindChild("Clouds", true, false) as Clouds)?.Volumetric3 is { } clouds)
        {
            float strength = clouds.Get(VolumetricClouds3.BouncedLightKey).AsSingle();
            steps.Add(("bounced", new GpuCostProbe.Feature(BouncedName,
                () => clouds.Set(VolumetricClouds3.BouncedLightKey, strength > 0f ? 0f : 1f), () => clouds.Set(VolumetricClouds3.BouncedLightKey, strength))));
        }
        features.AddRange(steps.Where(s => only == null || only.Contains(s.Step)).Select(s => s.Feature));
        return new GrassBench(grass, Probe(features, seconds), shaftsOn, glowOn);
    }

    /// <summary>The steps `--bench-steps=a,b` names (unknown ones warned about and left out), or null without the flag.</summary>
    private static string[]? StepFilter()
    {
        string? arg = CommandLine.Value("--bench-steps");
        if (arg == null)
            return null;
        string[] names = arg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string name in names.Where(n => !StepNames.Contains(n)))
            GD.PushWarning($"GrassBench: no bench step '{name}'; the steps are {string.Join(", ", StepNames)}.");
        return names;
    }

    /// <summary>
    /// Steps that split the grass cost further, for finding what to optimise. Half render scale with and
    /// without the grass separates the cost that scales with the pixels from
    /// the cost per blade and vertex. Unshaded blades keep the geometry, depth
    /// prepass and raster but drop the lighting (Godot cannot draw only the
    /// prepass). Each shading term is then dropped on its own, through a
    /// shader variant (<see cref="ShaderVariants"/>); the flowers and the
    /// terrain's pixel shader are timed too. The terrain stays drawn
    /// (unshaded): hiding it would change what the occlusion culling hides.
    /// Last, the directional soft-shadow filter at a lower quality: every lit
    /// pixel pays for its taps.
    /// </summary>
    private static void AddBreakdown(List<(string Step, GpuCostProbe.Feature Feature)> features, GrassField grass, Node3D? flowers, ShaderMaterial? terrain)
    {
        Viewport viewport = grass.GetViewport();
        float scale = 1f;
        bool grassVisible = true;
        features.Add(("halfscale", new GpuCostProbe.Feature(HalfScaleName,
            () => { scale = viewport.Scaling3DScale; viewport.Scaling3DScale = scale * 0.5f; },
            () => viewport.Scaling3DScale = scale)));
        features.Add(("halfscale", new GpuCostProbe.Feature(HalfScaleNoGrassName,
            () => { scale = viewport.Scaling3DScale; grassVisible = grass.Visible; viewport.Scaling3DScale = scale * 0.5f; grass.Visible = false; },
            () => { viewport.Scaling3DScale = scale; grass.Visible = grassVisible; })));
        if (grass.GrassMaterial is { } blades)
            foreach (var (name, step, define, _) in BladeTerms)
                features.Add((step, ShaderVariant(name, blades, define)));
        if (flowers != null)
            features.Add(("flowers", GpuCostFeatures.Hide(FlowersName, flowers)));
        if (terrain != null)
            features.Add(("terrain", ShaderVariant(TerrainName, terrain, "BENCH_UNSHADED")));
        var projectFilter = (RenderingServer.ShadowQuality)ProjectSettings
            .GetSetting("rendering/lights_and_shadows/directional_shadow/soft_shadow_filter_quality").AsInt32();
        features.Add(("shadowfilter", new GpuCostProbe.Feature(ShadowFilterName,
            () => RenderingServer.DirectionalSoftShadowFilterSetQuality(LowShadowFilter),
            () => RenderingServer.DirectionalSoftShadowFilterSetQuality(projectFilter))));
    }

    /// <summary>A feature that switches the material to its shader's variant with <paramref name="define"/>, then back.</summary>
    private static GpuCostProbe.Feature ShaderVariant(string name, ShaderMaterial material, string define) =>
        new(name, () => material.Shader = ShaderVariants.With(material.Shader, define),
            () => material.Shader = ShaderVariants.Without(material.Shader, define));

    private static GpuCostProbe Probe(List<GpuCostProbe.Feature> features, double seconds) => new(features)
    {
        WarmupFrames = 30,
        SampleFrames = (int)Math.Round(seconds * CommandLine.FixedFps),
    };

    private readonly List<double> _computeMs = new(), _hzbMs = new(), _airMs = new(), _skyViewMs = new(), _aerialMs = new();

    /// <param name="computeMs">GPU time of the GPU-driven grass's compute passes, included in <paramref name="gpuMs"/>.</param>
    /// <param name="hzbMs">GPU time of the HZB probe's pyramid build (<see cref="HzbEffect"/>), included in <paramref name="gpuMs"/>.</param>
    /// <param name="airMs">GPU time of the physical sky's air LUT rebuild this frame (0 when none), included in <paramref name="gpuMs"/>.</param>
    /// <param name="skyViewMs">GPU time of its sky-view LUT, included in <paramref name="gpuMs"/>.</param>
    public void Tick(double gpuMs, double computeMs, double hzbMs = 0.0, double airMs = 0.0, double skyViewMs = 0.0, double aerialMs = 0.0)
    {
        if (_probe.Running && aerialMs > 0.0)
            _aerialMs.Add(aerialMs);
        if (_probe.Running && airMs > 0.0)
            _airMs.Add(airMs);
        if (_probe.Running && skyViewMs > 0.0)
            _skyViewMs.Add(skyViewMs);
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
            // biases each step against the baseline.
            GameTime.Frozen = true;
            _probe.Start();
        }
        else if (!_probe.Running && _probe.Results.Count > 0)
        {
            GameTime.Frozen = false;
            var (text, withinBudget) = Text(_probe, _grass, _grass.NearFadeCoverage, _shaftsOn, _glowOn, _computeMs, _hzbMs);
            text += SkyText(_probe, _airMs, _skyViewMs, _aerialMs);
            GD.Print(text);
            return withinBudget ? 0 : 1;
        }
        return null;
    }

    private static (string Text, bool WithinBudget) Text(GpuCostProbe bench, GrassField grass, bool coverage, bool shaftsOn, bool glowOn, List<double> computeMs, List<double> hzbMs)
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
        text += BreakdownText(bench, cost);
        if (bench.Results.FirstOrDefault(r => r.Name == BloomName) is { } bloomCost)
            text += string.Format(inv, "\nbloom (not part of the grass cost): {0:0.000} (frame without it {1:0.000})", bloomCost.CostMs, bench.BaselineMs - bloomCost.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == GlowName) is { } glowCost)
            text += string.Format(inv, "\nGodot's glow (not part of the grass cost): {0:0.000} (frame {1} it {2:0.000})",
                glowOn ? glowCost.CostMs : -glowCost.CostMs, glowOn ? "without" : "with", bench.BaselineMs - glowCost.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == BouncedName) is { } bounced)
            text += string.Format(inv, "\nbounced light in the clouds, switched (not part of the grass cost): {0:0.000} (frame {1:0.000}, else {2:0.000})",
                Math.Abs(bounced.CostMs), bench.BaselineMs - bounced.CostMs, bench.BaselineMs);
        foreach (string name in new[] { TorchName, TorchShadowsName })
            if (bench.Results.FirstOrDefault(r => r.Name == name) is { } torch)
                text += string.Format(inv, "\n{0} (not part of the grass cost): {1:0.000} (frame with it {2:0.000})", name, -torch.CostMs, bench.BaselineMs - torch.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == RingName) is { } ringCost)
            text += string.Format(inv, "\nterrain far ring (not part of the grass cost): {0:0.000} (frame without it {1:0.000})", ringCost.CostMs, bench.BaselineMs - ringCost.CostMs);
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
        bool customised = !Antialiasing.IsProjectDefault(grass.GetViewport());
        if (customised || !GrassBudgetMs.TryGetValue(adapter, out double budget))
            return (text + $"\nbudget: none for {adapter}{(customised ? " with this antialiasing" : "")}", true);
        bool within = cost <= budget;
        return (text + string.Format(inv, "\nbudget: grass <= {0:0.00} ms on {1}: {2}", budget, adapter, within ? "OK" : "OVER BUDGET"), within);
    }

    // The sky's lines: not part of the grass cost.
    private static string SkyText(GpuCostProbe bench, List<double> airMs, List<double> skyViewMs, List<double> aerialMs)
    {
        var inv = CultureInfo.InvariantCulture;
        string text = "";
        double Median(List<double> v) { v.Sort(); return v[v.Count / 2]; }
        if (bench.Results.FirstOrDefault(r => r.Name == AtmoLutsName) is { } luts)
            text += string.Format(inv, "\natmosphere LUT rebuild every frame (not part of the grass cost): {0:0.000} (frame with it {1:0.000})",
                -luts.CostMs, bench.BaselineMs - luts.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == WeatherName) is { } weather)
            text += string.Format(inv, "\nweather changing every frame (not part of the grass cost): {0:0.000} (frame with it {1:0.000})",
                -weather.CostMs, bench.BaselineMs - weather.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == SunSweepName) is { } sweep)
        {
            int step = bench.StepOf(SunSweepName);
            text += string.Format(inv, "\nsun moving every frame (not part of the grass cost): {0:0.000} (frame with it {1:0.000}, slowest {2:0.000}; still sun slowest {3:0.000})",
                -sweep.CostMs, bench.BaselineMs - sweep.CostMs, bench.StepMaxima[step], bench.StepMaxima[0]);
        }
        if (bench.Results.FirstOrDefault(r => r.Name == AdaptationName) is { } adaptation)
            text += string.Format(inv, "\neye adaptation (not part of the grass cost): {0:0.000} (frame with it {1:0.000})",
                -adaptation.CostMs, bench.BaselineMs - adaptation.CostMs);
        if (airMs.Count > 0)
            text += string.Format(inv, "\natmosphere air LUTs (compute, per rebuild): {0:0.000} ({1} frames)", Median(airMs), airMs.Count);
        if (skyViewMs.Count > 0)
            text += string.Format(inv, "\natmosphere sky view and sky light (compute, per frame): {0:0.000}", Median(skyViewMs));
        if (bench.Results.FirstOrDefault(r => r.Name == AerialName) is { } aerial)
            text += string.Format(inv, "\naerial perspective over no haze (not part of the grass cost): {0:0.000} (frame without it {1:0.000})",
                aerial.CostMs, bench.BaselineMs - aerial.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == PurkinjeName) is { } purkinje)
            text += string.Format(inv, "\nPurkinje shift (not part of the grass cost): {0:0.000} (frame without it {1:0.000})",
                purkinje.CostMs, bench.BaselineMs - purkinje.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == MilkyWayName) is { } milkyWay)
            text += string.Format(inv, "\nMilky Way (not part of the grass cost): {0:0.000} (frame without it {1:0.000})",
                milkyWay.CostMs, bench.BaselineMs - milkyWay.CostMs);
        if (bench.Results.FirstOrDefault(r => r.Name == ApShadowName) is { } apShadow)
            text += string.Format(inv, "\naerial perspective cloud shadows (not part of the grass cost): {0:0.000} (frame without them {1:0.000})",
                apShadow.CostMs, bench.BaselineMs - apShadow.CostMs);
        if (aerialMs.Count > 0)
            text += string.Format(inv, "\naerial perspective (compute, per frame): {0:0.000}", Median(aerialMs));
        return text;
    }

    private static string BreakdownText(GpuCostProbe bench, double grassMs)
    {
        var inv = CultureInfo.InvariantCulture;
        string text = "";
        double Frame(GpuCostProbe.Result r) => bench.BaselineMs - r.CostMs;
        if (bench.Results.FirstOrDefault(r => r.Name == HalfScaleName) is { } half
            && bench.Results.FirstOrDefault(r => r.Name == HalfScaleNoGrassName) is { } halfNoGrass)
        {
            // A quarter of the pixels: 25 % if all the grass cost went with the pixels, 100 % if none.
            double halfGrass = Frame(half) - Frame(halfNoGrass);
            text += string.Format(inv, "\ngrass at half render scale: {0:0.000}, {1:0} % of the full (25 % if all of it scales with the pixels; frame {2:0.000}, without grass {3:0.000})",
                halfGrass, 100.0 * halfGrass / grassMs, Frame(half), Frame(halfNoGrass));
        }
        foreach (var (name, _, _, line) in BladeTerms)
            if (bench.Results.FirstOrDefault(r => r.Name == name) is { } term)
                text += string.Format(inv, "\n{0}: {1:0.000} (frame without it {2:0.000})", line, term.CostMs, Frame(term));
        if (bench.Results.FirstOrDefault(r => r.Name == FlowersName) is { } flowers)
            text += string.Format(inv, "\nflowers: {0:0.000} (frame without them {1:0.000})", flowers.CostMs, Frame(flowers));
        if (bench.Results.FirstOrDefault(r => r.Name == TerrainName) is { } terrain)
            text += string.Format(inv, "\nterrain shading (unshaded terrain): {0:0.000} (frame without it {1:0.000})", terrain.CostMs, Frame(terrain));
        if (bench.Results.FirstOrDefault(r => r.Name == ShadowFilterName) is { } filter)
            text += string.Format(inv, "\nsoft shadow filter over {0}: {1:0.000} (frame with {0} {2:0.000})", LowShadowFilter, filter.CostMs, Frame(filter));
        return text;
    }
}
