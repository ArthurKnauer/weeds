using System.Collections.Generic;
using System.Linq;

namespace Meadow;

/// <summary>What a tuning row changes: a material's uniforms or a node of the scene.</summary>
public enum TuningTarget { Grass, Terrain, Flowers, Motes }

/// <summary>One row of the tuning panel.</summary>
public abstract record TuningEntry(string Label);

/// <summary>A uniform of a material (slider, colour picker or check box, from the uniform's type and hint).</summary>
public sealed record UniformEntry(TuningTarget Target, string Name, string Label) : TuningEntry(Label);

/// <summary>A float global shader parameter (project.godot) with its slider range.</summary>
public sealed record GlobalFloatEntry(string Name, string Label, float Min, float Max, float Step) : TuningEntry(Label);

/// <summary>A colour global shader parameter, stored as sRGB vec3, or as linear RGB with
/// <paramref name="Linear"/> (the picker still shows sRGB; saves the shader a per-pixel conversion).
/// Its default is the project value, or the current lighting preset's for the sky colours.</summary>
public sealed record GlobalColorEntry(string Name, string Label, bool FromLightingPreset = false, bool Linear = false) : TuningEntry(Label);

/// <summary>
/// A property of the scene's <see cref="Godot.Environment"/>: a slider for floats
/// (Min..Max), a check box for bools and for 0/1 enums, a dropdown for enums
/// with <see cref="Choices"/> (index = value), a colour picker for colours.
/// Its default is the scene's value, or the current lighting preset's
/// for <see cref="LightingPreset.EnvironmentProperties"/>.
/// </summary>
public sealed record EnvironmentEntry(string Property, string Label, float Min = 0f, float Max = 1f, float Step = 0.01f, string[]? Choices = null) : TuningEntry(Label);

/// <summary>A node setting, by key: the panel describes it (range, tooltip, default) in <c>TuningPanel.NodeTunables</c>.</summary>
public sealed record NodeEntry(string Key, string Label) : TuningEntry(Label);

public sealed record TuningSection(string Title, TuningEntry[] Entries, bool Folded = false);

/// <param name="AutoMaterial">After its own sections, the tab lists every other uniform of
/// this material, one folded section per shader uniform group.</param>
/// <param name="Pages">Tabs within this tab, on a second tab bar under the first: for a topic
/// with more rows than one page holds and more pages than the top bar has room for (the
/// mobs: one page for them all, one per kind). The tab's own <paramref name="Sections"/>
/// are then empty; <c>--tune=TITLE</c> opens a page by its title too.</param>
public sealed record TuningTab(string Title, TuningSection[] Sections, TuningTarget? AutoMaterial = null, TuningTab[]? Pages = null)
{
    /// <summary>This tab and its pages.</summary>
    public IEnumerable<TuningTab> WithPages => Pages is TuningTab[] pages ? pages.Prepend(this) : [this];
}

/// <summary>
/// Where every setting of the tuning panel (F7) lives: tabs by topic, so the
/// grass and the ground settings that must match sit side by side. Grass and
/// terrain uniforms missing here still show, on an "Other" tab (and a test
/// fails); the flower and mote materials are listed automatically.
/// </summary>
public static class TuningLayout
{
    // Node entry keys (described in TuningPanel.NodeTunables).
    public const string GrassDensity = "grass_density";
    public const string GrassDistance = "grass_distance";
    public const string GrassShadowDistance = "grass_shadow_distance";
    public const string GrassNearFadeStart = "grass_near_fade_start";
    public const string GrassNearFadeEnd = "grass_near_fade_end";
    public const string FlowerDensity = "flower_density";
    public const string FlowerDistance = "flower_distance";
    public const string FlowerCardHeight = "flower_card_height";
    public const string RockDensity = "rock_density";
    public const string RockMedianSize = "rock_median_size";
    public const string RockAboveMax = "rock_above_max";
    public const string RockMinSize = "rock_min_size";
    public const string RockMaxSize = "rock_max_size";
    public const string MobCount = "mob_count";
    public const string MobSeed = "mob_seed";
    public const string MobSpawnNear = "mob_spawn_near";
    public const string MobTeamMin = "mob_team_min";
    public const string MobTeamMax = "mob_team_max";
    public const string MobTeamSpacing = "mob_team_spacing";
    public const string MobSpawnMin = "mob_spawn_min";
    public const string MobSpawnMax = "mob_spawn_max";
    public const string MobDespawn = "mob_despawn";
    public const string MobNearRadius = "mob_near_radius";
    public const string MobFarInterval = "mob_far_interval";
    public const string MoteCount = "mote_count";
    public const string MoteLifetime = "mote_lifetime";
    public const string CanopyShadowOn = "canopy_shadow";
    public const string CanopyShadowFactor = "canopy_shadow_factor";
    public const string CanopyDepthShadow = "canopy_depth_shadow";
    public const string CanopyShadowEnd = "canopy_shadow_end";
    public const string CanopySingleCascade = "canopy_single_cascade";
    public const string CanopyBias = "canopy_shadow_bias";
    public const string CanopyNormalBias = "canopy_shadow_normal_bias";
    public const string SunHours = "sun_hours";
    public const string SunMonth = "sun_month";
    public const string SunLatitude = "sun_latitude";
    public const string CloudMode = "cloud_mode";
    public const string TowerOn = "tower_on";
    public const string TowerBearing = "tower_bearing";
    public const string TowerDistance = "tower_distance";
    public const string TowerScale = "tower_scale";
    public const string TowerSunlight = "tower_sunlight";
    public const string TowerSkylight = "tower_skylight";
    public const string TowerDirectionalSky = "tower_directional_sky";
    public const string PhotoCards = "photo_cards";
    public const string TowerCount = "tower_count";
    public const string TowerSeed = "tower_seed";
    public const string TowerShadows = "tower_shadows";
    public const string TowerShadowSoftness = "tower_shadow_softness";
    public const string TowerShadowScale = "tower_shadow_scale";
    public const string TowerShadowCulling = "tower_shadow_culling";
    public const string TowerShadowFadeIn = "tower_shadow_fade_in";
    public const string ValleyMist = "valley_mist";
    public const string ValleyMistDensity = "valley_mist_density";
    public const string LimiterEnabled = "roughness_limiter_enabled";
    public const string LimiterAmount = "roughness_limiter_amount";
    public const string LimiterLimit = "roughness_limiter_limit";
    public const string WindStrength = "wind_strength";
    public const string WindSpeed = "wind_speed";
    public const string WindScale = "wind_scale";
    public const string WindBreathing = "wind_breathing";
    public const string WindDirection = "wind_direction";
    public const string WindWander = "wind_wander";
    public const string GustStretch = "wind_gust_stretch";
    public const string GustEvolution = "wind_gust_evolution";
    public const string SheenSaturation = "wind_sheen_saturation";
    public const string WaveLength = "wind_wave_length";
    public const string WaveFrequency = "wind_wave_frequency";
    public const string WaveStrength = "wind_wave_strength";
    public const string WaveGroupSize = "wind_wave_group_size";
    public const string WaveFadeEnd = "wind_wave_fade_end";
    public const string SimOn = "canopy_sim_on";
    public const string SimDamping = "canopy_sim_damping";
    public const string SimCoupling = "canopy_sim_coupling";
    public const string TrampleDepth = "canopy_trample_depth";
    public const string TrampleRadius = "canopy_trample_radius";
    public const string TrampleRecovery = "canopy_trample_recovery";
    public const string NoiseSeed = "wind_noise_seed";
    public const string NoiseFrequency = "wind_noise_frequency";
    public const string NoiseOctaves = "wind_noise_octaves";
    public const string NoiseLacunarity = "wind_noise_lacunarity";
    public const string NoiseGain = "wind_noise_gain";
    public const string ShaftsOn = "sun_shafts_on";
    public const string ShaftsStrength = "sun_shafts_strength";
    public const string ShaftsThreshold = "sun_shafts_threshold";
    public const string ShaftsMaxEmission = "sun_shafts_max_emission";
    public const string ShaftsGlow = "sun_shafts_glow";
    public const string ShaftsReach = "sun_shafts_reach";
    public const string ShaftsDecay = "sun_shafts_decay";
    public const string ShaftsSamples = "sun_shafts_samples";
    public const string ShaftsFullBelow = "sun_shafts_full_below";
    public const string ShaftsGoneAbove = "sun_shafts_gone_above";
    public const string ShaftsOffScreen = "sun_shafts_off_screen";

    /// <summary>
    /// Row key of a mob kind's setting: <paramref name="property"/> is the name of a
    /// <see cref="MobKindSettings"/> or <see cref="MobBrainSettings"/> property (they don't
    /// share names), or <see cref="MobSpawnWeight"/>. <c>TuningPanel.MobKindProperties</c>
    /// describes each one once, for every kind.
    /// </summary>
    public static string MobKindRow(MobKind kind, string property) => $"mob_{MobKinds.Name(kind)}_{property}";
    /// <summary>The key of a kind's weight in the spawn mix (<see cref="Mobs.KindWeight"/>).</summary>
    public const string MobSpawnWeight = "SpawnWeight";
    private static NodeEntry K(MobKind kind, string property, string label) => new(MobKindRow(kind, property), label);

    /// <summary>Row key of a team setting: <paramref name="property"/> names a <see cref="SoccerSettings"/> property (<c>TuningPanel.SoccerProperties</c>).</summary>
    public static string SoccerRow(string property) => "soccer_" + property;
    private static NodeEntry S(string property, string label) => new(SoccerRow(property), label);

    /// <summary>Row key of a volumetric cloud setting (<see cref="Clouds.GetVolumetric"/>).</summary>
    public static string Volumetric(string property) => "volumetric_" + property;
    private static NodeEntry V(string property, string label) => new(Volumetric(property), label);

    private static UniformEntry G(string name, string label) => new(TuningTarget.Grass, name, label);
    private static UniformEntry T(string name, string label) => new(TuningTarget.Terrain, name, label);
    private static UniformEntry F(string name, string label) => new(TuningTarget.Flowers, name, label);
    /// <summary>A canopy global (grass_canopy.gdshaderinc): one value for the blades, flowers and ground.</summary>
    private static GlobalFloatEntry C(string name, string label, float min, float max, float step) => new(name, label, min, max, step);

    private static readonly MobKind[] MobKindValues = System.Enum.GetValues<MobKind>();

    /// <summary>A mob kind's body (collision) and startle hop, plus <paramref name="extra"/> rows.</summary>
    private static TuningSection Body(MobKind kind, params TuningEntry[] extra) => new("Body and startle hop (when the player jumps)",
    [
        K(kind, nameof(MobKindSettings.Radius), "collision radius (m)"),
        K(kind, nameof(MobKindSettings.StartleRadius), "hops at a jump within (m)"),
        K(kind, nameof(MobKindSettings.HopSeconds), "hop time (s)"),
        K(kind, nameof(MobKindSettings.HopHeight), "hop height (m)"),
        .. extra,
    ]);

    /// <summary>A mob kind's wander brain (<see cref="MobBrainSettings"/>), what it does when no behaviour of its own runs; <paramref name="moreWeights"/> join the weights.</summary>
    /// <summary>
    /// The skeleton's page, for <paramref name="kind"/>: the skeleton and its clone, the zombie
    /// (<see cref="MobKinds.IsSkeletal"/>), share every setting, each kind its own values.
    /// </summary>
    private static TuningSection[] Skeletal(MobKind kind) =>
    [
            new("Stun (the player's left click hits it)", new TuningEntry[]
            {
                K(kind, nameof(MobKindSettings.StunSeconds), "stunned for (s)"),
                K(kind, nameof(MobKindSettings.StunKnockMinMeters), "knocked back: from (m)"),
                K(kind, nameof(MobKindSettings.StunKnockMaxMeters), "knocked back: to (m)"),
                K(kind, nameof(MobKindSettings.StunKnockPerSpeed), "knocked back: + per m/s towards it (s)"),
                K(kind, nameof(MobKindSettings.StunKnockLift), "knocked back: thrown up (m/s)"),
                K(kind, nameof(MobKindSettings.ShockDegrees), "shock: bones jitter (°)"),
                K(kind, nameof(MobKindSettings.ShockHz), "shock: rate (Hz)"),
                K(kind, nameof(MobKindSettings.ShockSquash), "shock: squash flicker (of height)"),
                K(kind, nameof(MobKindSettings.ShockArmDegrees), "shock: arms jerk out (°)"),
                K(kind, nameof(MobKindSettings.ShockRollDegrees), "shock: body shakes (°)"),
            }),
            new("Goalie", new TuningEntry[]
            {
                K(kind, nameof(MobKindSettings.KickRunSpeed), "guard and clearance speed (m/s)"),
            }),
            new("Animation (procedural rig)", new TuningEntry[]
            {
                K(kind, nameof(MobKindSettings.StrideLength), "step length (m)"),
                K(kind, nameof(MobKindSettings.SwayDegrees), "sway left and right (°)"),
                K(kind, nameof(MobKindSettings.BobHeight), "bob (m)"),
                K(kind, nameof(MobKindSettings.LegSwingDegrees), "leg swing (°)"),
                K(kind, nameof(MobKindSettings.ArmSwingDegrees), "arm swing (°)"),
                K(kind, nameof(MobKindSettings.LeanDegreesPerSpeed), "lean (° per m/s)"),
                K(kind, nameof(MobKindSettings.HeadSpringHz), "head lag rate (Hz)"),
                K(kind, nameof(MobKindSettings.HeadDamping), "head damping (1: no wobble)"),
                K(kind, nameof(MobKindSettings.SquashStretch), "squash and stretch (×)"),
            }),
            new("Body (it never hops)", new TuningEntry[] { K(kind, nameof(MobKindSettings.Radius), "collision radius (m)") }),
            .. Wandering(kind),
    ];

    private static TuningSection[] Wandering(MobKind kind, params TuningEntry[] moreWeights) =>
    [
        new("Wandering (when nothing else is going on)", new TuningEntry[]
        {
            K(kind, nameof(MobBrainSettings.WalkSpeed), "walk speed (m/s)"), K(kind, nameof(MobBrainSettings.TurnRateDegrees), "turn rate (°/s)"),
        }),
        new("What next (weighted, drawn when an action ends)",
        [
            K(kind, nameof(MobBrainSettings.WalkWeight), "walk weight"), K(kind, nameof(MobBrainSettings.TurnWeight), "turn weight"),
            K(kind, nameof(MobBrainSettings.WaitWeight), "wait weight"), .. moreWeights,
        ]),
        new("Action lengths", new TuningEntry[]
        {
            K(kind, nameof(MobBrainSettings.WalkMin), "walk at least (m)"), K(kind, nameof(MobBrainSettings.WalkMax), "walk at most (m)"),
            K(kind, nameof(MobBrainSettings.WaitMin), "wait at least (s)"), K(kind, nameof(MobBrainSettings.WaitMax), "wait at most (s)"),
        }),
        new("Turn angle (180° × Beta(a, b); 2, 6: mostly ~30°, rarely 0° or 180°)", new TuningEntry[]
        {
            K(kind, nameof(MobBrainSettings.TurnBetaA), "Beta a"), K(kind, nameof(MobBrainSettings.TurnBetaB), "Beta b"),
        }),
    ];

    public static readonly TuningTab[] Tabs =
    {
        new("Blades", new TuningSection[]
        {
            new("Field", new TuningEntry[]
            {
                new NodeEntry(GrassDensity, "blades per m²"), new NodeEntry(GrassDistance, "drawn to (m)"),
                new NodeEntry(GrassNearFadeStart, "near boost fades at (m)"), new NodeEntry(GrassNearFadeEnd, "near boost gone at (m)"),
            }),
            new("Shape", new TuningEntry[]
            {
                C("blade_height", "height (m)", 0.1f, 2f, 0.005f), G("blade_height_variation", "height variation"),
                G("blade_width", "width (m)"), G("width_follows_height", "width follows height"),
                G("blade_taper", "taper"), G("blade_lean", "lean"), G("lean_spread", "lean spread (upright / flopped)"),
            }),
            new("Height patches (global: grass, flowers, ground)", new TuningEntry[]
            {
                C("height_noise_size", "patch size (m)", 0.05f, 20f, 0.05f), C("height_spread", "spread", 0f, 0.5f, 0.01f),
                C("dry_growth", "taller when dry (not flowers)", 0f, 0.5f, 0.01f),
            }),
            new("Distance thinning", new TuningEntry[]
            {
                G("max_widen", "max widening"), G("scatter_jitter_max", "scatter (m)"), G("near_fade_dither", "near boost dithers out"),
            }),
            new("Tufts", new TuningEntry[]
            {
                G("tufts", "on (key 9)"),
                G("clump_size", "size (m)"), G("clump_height", "height variation"), G("clump_facing", "face outward"),
                G("clump_splay", "lean outward"), G("clump_color", "own colour"),
                G("clump_stiffness", "stiffness spread"),
            }),
            new("Anti-aliasing", new TuningEntry[]
            {
                G("view_thicken", "edge-on blades turn"),
                G("width_strips", "far blades as strips"),
                G("quad_width_px", "strip below (px)"), G("quad_width_span", "strip blend (px)"),
            }),
        }),
        new("Colour", new TuningSection[]
        {
            new("Palette (global, sRGB)", new TuningEntry[]
            {
                new GlobalColorEntry("meadow_palette_root", "root"),
                new GlobalColorEntry("meadow_palette_lush", "lush tip"),
                new GlobalColorEntry("meadow_palette_lush_alt", "lush tip, alternate"),
                new GlobalColorEntry("meadow_palette_dry", "dry"),
            }),
            new("Dry blades", new TuningEntry[]
            {
                G("dry_tips", "dry tips"), G("dry_tip_share", "blades with dry tips"),
                G("dry_tip_start", "tip starts at (of height)"), G("dry_tip_blend", "tip blend"),
                G("tall_dry", "tallest blades dry"), G("tall_dry_from", "tallest from (x canopy)"),
            }),
            new("Root fade with distance", new TuningEntry[]
            {
                G("far_root_lift", "amount"), G("root_lift_start", "start (m)"), G("root_lift_end", "full (m)"),
            }),
            new("Variation (global)", new TuningEntry[]
            {
                new GlobalFloatEntry("meadow_hue_cool", "hue, cool (°)", 0f, 360f, 1f),
                new GlobalFloatEntry("meadow_hue_warm", "hue, warm (°)", 0f, 360f, 1f),
                new GlobalFloatEntry("meadow_hue_amount", "hue amount", 0f, 1.5f, 0.01f),
                new GlobalFloatEntry("meadow_saturation_amount", "saturation amount", 0f, 1f, 0.01f),
                new GlobalFloatEntry("meadow_lightness_amount", "lightness amount", 0f, 1f, 0.01f),
                new GlobalFloatEntry("meadow_dryness", "dry patches", 0f, 2f, 0.01f),
            }),
            new("Variation octaves (global)", new TuningEntry[]
            {
                new GlobalFloatEntry("meadow_octave_10cm", "10 cm", 0f, 2f, 0.05f),
                new GlobalFloatEntry("meadow_octave_1m", "1 m", 0f, 2f, 0.05f),
                new GlobalFloatEntry("meadow_octave_10m", "10 m", 0f, 2f, 0.05f),
                new GlobalFloatEntry("meadow_octave_100m", "100 m", 0f, 2f, 0.05f),
            }, Folded: true),
        }),
        new("Light", new TuningSection[]
        {
            new("Blade surface", new TuningEntry[]
            {
                G("blade_roughness", "roughness"), G("blade_anisotropy", "anisotropy"),
                G("normal_rounding", "normal rounding"), G("ground_normal_blend", "field normal blend"),
                G("translucency", "translucency"),
                C("forward_scatter", "glow toward the sun (global)", 0f, 4f, 0.05f),
                C("forward_scatter_power", "glow narrowness (global)", 1f, 32f, 0.5f),
            }),
            new("Specular", new TuningEntry[]
            {
                G("blade_specular", "strength"), G("specular_fade_start", "fade start (m)"), G("specular_fade_end", "gone (m)"),
            }),
            new("Glints (global: far blades from the specular fade, far ground)", new TuningEntry[]
            {
                C("glint_strength", "strength", 0f, 1f, 0.01f), C("glint_density", "glints per m² (fewer: brighter)", 0.1f, 20f, 0.1f),
                C("glint_roughness", "spread around the mirror direction", 0.02f, 1f, 0.01f), C("glint_twinkle", "twinkle (redraws/s)", 0f, 8f, 0.05f),
            }),
            new("Fuzz (global: grass, flowers, far ground)", new TuningEntry[]
            {
                new GlobalColorEntry("fuzz_color", "colour", Linear: true), C("fuzz_strength", "strength", 0f, 1f, 0.01f),
                C("fuzz_power", "edge power", 0.5f, 8f, 0.05f), C("fuzz_sun", "sun rim", 0f, 1f, 0.01f),
            }),
            new("Occlusion (global: grass, flowers, far ground)", new TuningEntry[]
            {
                C("root_occlusion", "sky hidden at depth", 0f, 1f, 0.01f), C("occlusion_depth", "light depth (m)", 0.02f, 2f, 0.01f),
                C("occlusion_top", "flower top (fraction)", 0.05f, 1f, 0.01f),
            }),
            new("Ambient occlusion", new TuningEntry[] { G("root_ao", "ambient at the root"), G("ao_light_affect", "darkens sun light") }),
            new("Sun shadows of the grass", new TuningEntry[]
            {
                new NodeEntry(GrassShadowDistance, "blades cast within (m)"),
                new NodeEntry(CanopyShadowOn, "canopy shadow"), new NodeEntry(CanopyShadowFactor, "canopy shadow strength"),
                new NodeEntry(CanopyDepthShadow, "canopy shadow from depth"),
                T("canopy_lift", "canopy height share"), T("canopy_shadow_start", "canopy full up to (m)"),
                new NodeEntry(CanopyShadowEnd, "canopy gone at (m)"), new NodeEntry(CanopySingleCascade, "canopy one cascade"),
                new NodeEntry(CanopyBias, "canopy shadow bias"), new NodeEntry(CanopyNormalBias, "canopy normal bias"),
            }),
            new("Roughness limiter (project, every material)", new TuningEntry[]
            {
                new NodeEntry(LimiterEnabled, "enabled"), new NodeEntry(LimiterAmount, "amount"), new NodeEntry(LimiterLimit, "limit"),
            }),
            new("Far shading filter (global: grass, flowers, far ground)", new TuningEntry[]
            {
                C("filter_start", "start (m)", 0f, 100f, 0.5f), C("filter_end", "full (m)", 0f, 200f, 0.5f),
                C("far_normal_blend", "normal blend", 0f, 1f, 0.01f), C("far_roughness", "roughness", 0f, 1f, 0.01f),
            }),
        }),
        new("Ground", new TuningSection[]
        {
            new("Near: soil between the blades", new TuningEntry[]
            {
                T("soil_color", "soil"), T("thatch_color", "thatch"), T("moss_cover", "moss cover"),
                T("ground_occlusion", "occlusion"), T("detail_normal_strength", "relief"),
            }),
            new("Near: texture", new TuningEntry[] { T("detail_tile", "tile size (m)"), T("detail_second_scale", "second sample scale") }, Folded: true),
            new("Soil to grass colour", new TuningEntry[] { T("blend_start", "start (m)"), T("blend_end", "full (m)") }),
            new("Far: grass colour", new TuningEntry[]
            {
                T("far_brightness", "brightness"), T("far_saturation", "saturation"),
                T("ground_fuzz", "fuzz (x grass fuzz)"), T("far_translucency", "translucency"), T("wind_sheen", "gust sheen"),
            }),
            new("Far: canopy relief", new TuningEntry[]
            {
                T("far_clump_size", "clump size (m)"), T("far_clump_depth", "clump depth (m)"),
                T("far_cavity", "dark hollows"), T("far_relief_normal", "slope on the normal"),
                T("far_relief_shadow", "sun shadow"), T("far_shadow_reach", "shadow reach (m)"),
            }),
        }),
        new("Wind", new TuningSection[]
        {
            new("Gusts (2 shows the wind field on the ground)", new TuningEntry[]
            {
                new NodeEntry(WindStrength, "strength"), new NodeEntry(WindSpeed, "travel speed at strength 1 (m/s)"), new NodeEntry(WindScale, "noise per metre"),
                new NodeEntry(WindDirection, "direction (°)"), new NodeEntry(WindWander, "direction wander (°)"),
                new NodeEntry(WindBreathing, "strength breathing"),
                new NodeEntry(GustStretch, "length along the wind"), new NodeEntry(GustEvolution, "evolve (1: frozen)"),
            }),
            new("Honami waves (crests across the wind)", new TuningEntry[]
            {
                new NodeEntry(WaveLength, "wavelength (m)"), new NodeEntry(WaveFrequency, "frequency (Hz)"),
                new NodeEntry(WaveStrength, "strength"), new NodeEntry(WaveGroupSize, "group noise tile (m)"),
                new NodeEntry(WaveFadeEnd, "gone at (m)"),
            }),
            new("Simulation near the player (3)", new TuningEntry[]
            {
                new NodeEntry(SimOn, "on"), new NodeEntry(SimDamping, "damping (1: no overshoot)"),
                new NodeEntry(SimCoupling, "spread speed (m/s)"),
                new NodeEntry(TrampleDepth, "trampled bend (0: no trail)"), new NodeEntry(TrampleRadius, "trampled radius (m)"),
                new NodeEntry(TrampleRecovery, "trail recovery (s)"),
            }),
            new("Gust noise (texture generated from FastNoiseLite)", new TuningEntry[]
            {
                new NodeEntry(NoiseSeed, "seed"), new NodeEntry(NoiseFrequency, "frequency (per texel)"),
                new NodeEntry(NoiseOctaves, "octaves"), new NodeEntry(NoiseLacunarity, "octave scale"),
                new NodeEntry(NoiseGain, "octave strength"),
            }),
            new("Blades", new TuningEntry[] { G("wind_bend", "bend"), G("flutter", "flutter"), G("sway_height_stiffness", "sway stiffness by height"), G("bend_knee", "soft bend limit from (1.25 = hard)"), G("wind_upright", "less sway when bent flat"), G("wind_sheen", "gust sheen"), new NodeEntry(SheenSaturation, "sheen saturates at bend"),
                G("wind_turn", "turn into the wind (key 4)"), G("wind_twist", "turn in a full gust") }),
            new("Walking through", new TuningEntry[] { G("push_radius", "push radius (m)"), G("push_strength", "push strength"), G("push_min_height", "unpushed below (m)") }),
        }),
        new("Flowers", new TuningSection[]
        {
            new("Field", new TuningEntry[] { new NodeEntry(FlowerDensity, "plants per m²"), new NodeEntry(FlowerDistance, "drawn to (m)"), new NodeEntry(FlowerCardHeight, "card height (m)") }),
            new("Wind (stiffer than the grass)", new TuningEntry[] { F("wind_bend", "bend"), F("flutter", "flutter"), F("sway_height_stiffness", "sway stiffness by height"), F("bend_knee", "soft bend limit from (1.25 = hard)") }),
        }, AutoMaterial: TuningTarget.Flowers),
        new("Rocks", new TuningSection[]
        {
            new("Boulders", new TuningEntry[] { new NodeEntry(RockDensity, "count per hectare") }),
            new("Boulder size (log-normal: many small, a few large)", new TuningEntry[]
            {
                new NodeEntry(RockMedianSize, "median size (m, half are smaller)"),
                new NodeEntry(RockMaxSize, "max size (m, a few go beyond)"), new NodeEntry(RockAboveMax, "larger than max (%)"),
                new NodeEntry(RockMinSize, "min size (m, none smaller)"),
            }),
        }),
        new("Mobs", [], Pages: new TuningTab[]
        {
            new("All kinds", new TuningSection[]
            {
                new("Population (a change here respawns them)", new TuningEntry[] { new NodeEntry(MobCount, "count"), new NodeEntry(MobSeed, "seed") }),
                new("Teams (a change respawns them)", new TuningEntry[]
                {
                    new NodeEntry(MobTeamMin, "size from"), new NodeEntry(MobTeamMax, "size to"), new NodeEntry(MobTeamSpacing, "spacing (m)"),
                }),
                new("Spawn mix (weights; a change respawns them)", MobKindValues.Select(k => K(k, MobSpawnWeight, MobKinds.Name(k))).ToArray<TuningEntry>()),
                new("Spawning (m from the player)", new TuningEntry[]
                {
                    new NodeEntry(MobSpawnNear, "start: disc from"), new NodeEntry(MobSpawnMin, "respawn: ring from"),
                    new NodeEntry(MobSpawnMax, "spawn: out to"), new NodeEntry(MobDespawn, "despawn: beyond"),
                }),
                new("Cost (CPU)", new TuningEntry[]
                {
                    new NodeEntry(MobNearRadius, "collide within (m)"), new NodeEntry(MobFarInterval, "farther: height every (frames)"),
                }),
            }),
            new("Skeleton", Skeletal(MobKind.Skeleton)),
            new("Zombie", Skeletal(MobKind.Zombie)),
            new("Mummy",
            [
                new("Nap (on its back; the nap weight is under What next)", new TuningEntry[]
                {
                    K(MobKind.Mummy, nameof(MobKindSettings.NapMinSeconds), "naps at least (s)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.NapMaxSeconds), "naps at most (s)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.NapTipSeconds), "lying down takes (s)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.NapPitchDegrees), "lies at (°, −90 on its back)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.WakeRadius), "the player wakes it within (m)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.WakeSeconds), "wake-up jump (s)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.WakeTurnRateDegrees), "turns away at (°/s)"),
                }),
                new("Bonk and dizzy (a boulder or a wall round the pitch stops its walk)", new TuningEntry[]
                {
                    K(MobKind.Mummy, nameof(MobKindSettings.BonkSeconds), "bonk (s)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.BonkPitchDegrees), "bonk: tilts back (°)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.DizzyMinSeconds), "dizzy at least (s)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.DizzyMaxSeconds), "dizzy at most (s)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.DizzySpinDegrees), "spin (°/s)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.WobbleDegrees), "wobble (°)"),
                    K(MobKind.Mummy, nameof(MobKindSettings.WobbleHz), "wobble rate (Hz)"),
                }),
                Body(MobKind.Mummy, K(MobKind.Mummy, nameof(MobKindSettings.BackDepth), "back depth (m, lifts it lying)")),
                .. Wandering(MobKind.Mummy, K(MobKind.Mummy, nameof(MobKindSettings.NapWeight), "nap weight")),
            ]),
        }),
        new("Soccer", new TuningSection[]
        {
            new("Home spots: the formation follows the ball", new TuningEntry[]
            {
                S(nameof(SoccerSettings.BallShiftAlong), "share of the ball's shift along"),
                S(nameof(SoccerSettings.BallShiftAcross), "share of the ball's shift across"),
                S(nameof(SoccerSettings.WideShiftAcross), "wide players: share across"),
                S(nameof(SoccerSettings.PushUpMeters), "with the ball: push up (m)"),
                S(nameof(SoccerSettings.DropBackMeters), "without it: drop back (m)"),
                S(nameof(SoccerSettings.FieldMarginMeters), "inside the lines by (m)"),
            }),
            new("Role bands (0 own goal line, 1 the goal attacked)", new TuningEntry[]
            {
                S(nameof(SoccerSettings.DefenceFrom), "defence from"), S(nameof(SoccerSettings.DefenceTo), "defence to"),
                S(nameof(SoccerSettings.MidfieldFrom), "midfield from"), S(nameof(SoccerSettings.MidfieldTo), "midfield to"),
                S(nameof(SoccerSettings.AttackFrom), "attack from"), S(nameof(SoccerSettings.AttackTo), "attack to"),
            }),
            new("Support spots: offering a pass with the ball", new TuningEntry[]
            {
                S(nameof(SoccerSettings.SupportSpots), "midfielders and forwards offer passes"),
                S(nameof(SoccerSettings.SupportMinMeters), "from the ball at least (m)"),
                S(nameof(SoccerSettings.SupportMaxMeters), "from the ball at most (m)"),
                S(nameof(SoccerSettings.SupportReachMeters), "from the home spot at most (m)"),
                S(nameof(SoccerSettings.SupportMarginSeconds), "the pass beats every opponent by (s)"),
                S(nameof(SoccerSettings.SupportSpacingMeters), "apart from team-mates' spots (m)"),
                S(nameof(SoccerSettings.SupportAheadWeight), "weight of being ahead of the ball"),
                S(nameof(SoccerSettings.SupportBehindMeters), "forwards: past the last defender (m)"),
            }),
            new("Running to the spot", new TuningEntry[]
            {
                S(nameof(SoccerSettings.JogSpeed), "jog (m/s)"), S(nameof(SoccerSettings.RunSpeed), "run (m/s)"),
                S(nameof(SoccerSettings.PlayerSpeedFactor), "your speed (× the run)"),
                S(nameof(SoccerSettings.FarMeters), "runs, facing ahead, beyond (m)"),
                S(nameof(SoccerSettings.SlowMeters), "slows within (m)"),
                S(nameof(SoccerSettings.StopMeters), "stops within (m)"), S(nameof(SoccerSettings.StartMeters), "starts again beyond (m)"),
                S(nameof(SoccerSettings.TurnRateDegrees), "turn rate (°/s)"),
                S(nameof(SoccerSettings.SeparationMeters), "keeps team-mates apart within (m)"),
                S(nameof(SoccerSettings.SeparationSpeed), "pushes off them at (m/s)"),
            }),
            new("The chaser and the pressure", new TuningEntry[]
            {
                S(nameof(SoccerSettings.ChaserShare), "a new chaser: sooner by a share of"),
                S(nameof(SoccerSettings.ChaserMeters), "and sooner by (m)"),
                S(nameof(SoccerSettings.Pressure), "defending, a second one presses"),
                S(nameof(SoccerSettings.PressureReach), "presses within (m)"),
                S(nameof(SoccerSettings.PressureGap), "presses from (m off the ball)"),
                S(nameof(SoccerSettings.ShootRange), "shoots within (m of the goal)"),
                S(nameof(SoccerSettings.LateAim), "shots aim late, past the goalie"),
            }),
            new("Dribbling", new TuningEntry[]
            {
                S(nameof(SoccerSettings.DribbleSpeed), "dribble speed (m/s)"),
                S(nameof(SoccerSettings.DribbleTurnDegrees), "dribbler's turn (°/s)"),
                S(nameof(SoccerSettings.ControlReach), "control reach (m)"),
            S(nameof(SoccerSettings.ControlSpeed), "control: ball at most (m/s against you)"),
            S(nameof(SoccerSettings.DribbleHeight), "control: ball height at most (m)"),
            S(nameof(SoccerSettings.SettleShare), "control: done bouncing (× √(g·height))"),
                S(nameof(SoccerSettings.LoseMeters), "loses control beyond (m)"),
                S(nameof(SoccerSettings.DribbleAhead), "ball ahead of the feet (m)"),
            S(nameof(SoccerSettings.AssistStiffness), "spring stiffness (1/s²)"),
            S(nameof(SoccerSettings.AssistDamping), "spring damping (1/s)"),
                S(nameof(SoccerSettings.AssistShare), "spring's pull cap (share of gravity)"),
                S(nameof(SoccerSettings.AssistReach), "spring reach (m)"),
                S(nameof(SoccerSettings.AirDribbleAhead), "in a jump: ball ahead of the feet (m)"),
                S(nameof(SoccerSettings.AirAssistStiffness), "in a jump: spring stiffness (1/s²)"),
            }),
            new("Kicks and decisions", new TuningEntry[]
            {
                S(nameof(SoccerSettings.ChargeSeconds), "full charge time (s)"),
                S(nameof(SoccerSettings.TapPassSeconds), "your tap passes when shorter than (s)"),
                S(nameof(SoccerSettings.TapPassConeDegrees), "your tap's pass cone (± degrees)"),
                S(nameof(SoccerSettings.KickReach), "the foot meets the ball within (m)"),
                S(nameof(SoccerSettings.ConeDegrees), "kick cone half angle (degrees)"),
                S(nameof(SoccerSettings.MinKickSpeed), "weakest kick (m/s)"),
                S(nameof(SoccerSettings.QuickKickSpeed), "your quickest charged kick (m/s)"),
                S(nameof(SoccerSettings.MaxKickSpeed), "strongest kick (m/s)"),
            S(nameof(SoccerSettings.LoftAboveViewDegrees), "your loft above the view (°)"),
                S(nameof(SoccerSettings.HumanShotErrorDegrees), "your shot error (± degrees)"),
                S(nameof(SoccerSettings.SwingSeconds), "leg swing (s)"),
                S(nameof(SoccerSettings.ReactionSeconds), "reaction delay (s)"),
                S(nameof(SoccerSettings.ShootOpenShare), "goal mouth share open to shoot"),
                S(nameof(SoccerSettings.RegainSeconds), "delay after losing the ball (s)"),
            }),
            new("Player differences", new TuningEntry[]
            {
                S(nameof(SoccerSettings.AimErrorDegrees), "aim error (degrees sigma)"),
                S(nameof(SoccerSettings.StrengthError), "strength error (share)"),
                S(nameof(SoccerSettings.ScoreJitter), "decision jitter"),
                S(nameof(SoccerSettings.PaceSpread), "pace spread"),
                S(nameof(SoccerSettings.AccuracySpread), "accuracy spread"),
                S(nameof(SoccerSettings.VisionSpread), "vision spread"),
                S(nameof(SoccerSettings.AggressionSpread), "aggression spread"),
            }),
            new("Slide tackles", new TuningEntry[]
            {
                S(nameof(SoccerSettings.SlideSpeed), "slide burst speed (m/s)"),
                S(nameof(SoccerSettings.PlayerSlideSpeed), "your slide burst speed (m/s)"),
                S(nameof(SoccerSettings.SlideSeconds), "slide slowdown time (s)"),
                S(nameof(SoccerSettings.SlideGetUpSeconds), "getting up (s)"),
                S(nameof(SoccerSettings.SlideCooldownSeconds), "tackle cooldown from start (s)"),
                S(nameof(SoccerSettings.PlayerSlideCooldownSeconds), "your slide cooldown from start (s)"),
                S(nameof(SoccerSettings.SlideImmunitySeconds), "immunity after stun (s)"),
                S(nameof(SoccerSettings.SlideBallSpeed), "tackled ball speed (m/s)"),
                S(nameof(SoccerSettings.SlideSpreadDegrees), "ball deflection spread (degrees)"),
                S(nameof(SoccerSettings.SlideMinMeters), "NPC dribbler distance min (m)"),
                S(nameof(SoccerSettings.SlideMaxMeters), "NPC dribbler distance max (m)"),
                S(nameof(SoccerSettings.SlideConeDegrees), "NPC facing half angle (degrees)"),
                S(nameof(SoccerSettings.SlideChance), "NPC chance per decision"),
            }),
            new("Goalies", new TuningEntry[]
            {
                S(nameof(SoccerSettings.KeeperCatchSure), "catches every ball slower than (m/s)"),
                S(nameof(SoccerSettings.KeeperCatchMax), "catches none from (m/s)"),
                S(nameof(SoccerSettings.KeeperHoldSeconds), "holds the ball before punting (s)"),
                S(nameof(SoccerSettings.ClearanceMeters), "punts and clears upfield (m)"),
            }),
            new("Room for you", new TuningEntry[]
            {
                S(nameof(SoccerSettings.HumanRoomMates), "team-mates keep from you (m)"),
                S(nameof(SoccerSettings.HumanRoomOpponents), "opponents but your attacker keep (m)"),
                S(nameof(SoccerSettings.HumanLaneMeters), "team-mates clear your run ahead (m)"),
                S(nameof(SoccerSettings.HumanLaneHalfWidth), "… to each side of it (m)"),
            }),
            new("Jumps and headers", new TuningEntry[]
            {
                S(nameof(SoccerSettings.JumpHeight), "jump height (m)"),
                S(nameof(SoccerSettings.PlayerJumpHeight), "your jump height (m)"),
                S(nameof(SoccerSettings.JumpCooldownSeconds), "wait after landing (s)"),
                S(nameof(SoccerSettings.HeaderReach), "head meets the ball within (m)"),
                S(nameof(SoccerSettings.HeaderShotMeters), "heads at the goal within (m)"),
                S(nameof(SoccerSettings.HeaderPassMin), "heads to a team-mate from (m)"),
                S(nameof(SoccerSettings.HeaderPassMax), "heads to a team-mate up to (m)"),
                S(nameof(SoccerSettings.HeaderSpreadDegrees), "header spread (± degrees)"),
                S(nameof(SoccerSettings.ReceiveShare), "receive instead of heading (share)"),
            }),
            new("Possession, kick-off and restarts", new TuningEntry[]
            {
                S(nameof(SoccerSettings.PossessionGrace), "a touch takes the ball after (s)"),
                S(nameof(SoccerSettings.LooseSeconds), "untouched, nobody's after (s)"),
                S(nameof(SoccerSettings.KickOffArrive), "kick-off: everyone within (m)"),
                S(nameof(SoccerSettings.KickOffTimeout), "kick-off: or after (s)"),
                S(nameof(SoccerSettings.RestartDistance), "restart: opponents keep (m)"),
                S(nameof(SoccerSettings.RestartTeleportSeconds), "restart: ball and taker appear after (s)"),
                S(nameof(SoccerSettings.RestartWalkSeconds), "restart: taker walks if there within (s)"),
                S(nameof(SoccerSettings.ThinkSeconds), "team brain: thinks every (s)"),
            }),
        }),
        new("Motes", new TuningSection[]
        {
            new("Particles", new TuningEntry[] { new NodeEntry(MoteCount, "count"), new NodeEntry(MoteLifetime, "lifetime (s)") }),
        }, AutoMaterial: TuningTarget.Motes),
        new("Sky", new TuningSection[]
        {
            new("Sun position", new TuningEntry[]
            {
                new NodeEntry(SunHours, "time of day (h, solar)"),
                new NodeEntry(SunMonth, "month (0: Jan 1, 12: Dec 24)"), new NodeEntry(SunLatitude, "latitude (°, N +, S −)"),
            }),
            new("Sky colours (global, from the lighting preset)", new TuningEntry[]
            {
                new GlobalColorEntry("sky_zenith_color", "zenith", FromLightingPreset: true),
                new GlobalColorEntry("sky_horizon_color", "horizon", FromLightingPreset: true),
                new GlobalColorEntry("sky_sunset_color", "sunset", FromLightingPreset: true),
            }),
            new("Clouds", new TuningEntry[] { new NodeEntry(CloudMode, "clouds"), new NodeEntry(PhotoCards, "photo cards") }),
            new("Relit tower (six-way card, with the photo clouds)", new TuningEntry[]
            {
                new NodeEntry(TowerOn, "on"),
                new NodeEntry(TowerBearing, "bearing (°, 0 north, 90 east)"), new NodeEntry(TowerDistance, "distance (m)"),
                new NodeEntry(TowerScale, "size (× the baked cloud)"),
                new NodeEntry(TowerSunlight, "sunlight"), new NodeEntry(TowerSkylight, "skylight"),
                new NodeEntry(TowerDirectionalSky, "skylight from the sky bake"),
            }),
            new("More towers (scattered around the first, shading each other)", new TuningEntry[]
            {
                new NodeEntry(TowerCount, "towers (1: only the first)"), new NodeEntry(TowerSeed, "seed"),
                new NodeEntry(TowerShadows, "shadows on each other"), new NodeEntry(TowerShadowSoftness, "shadow softness (m)"),
                new NodeEntry(TowerShadowScale, "shadow size (× the tower)"),
                new NodeEntry(TowerShadowFadeIn, "shadow fade-in (m)"),
                new NodeEntry(TowerShadowCulling, "only listed towers cast shadows (optimisation)"),
            }),
            new("Volumetric clouds: shape (SunshineClouds2)", new TuningEntry[]
            {
                V("clouds_coverage", "coverage"), V("clouds_density", "density"),
                V("cloud_floor", "base (m)"), V("cloud_ceiling", "tops (m)"),
                V("clouds_sharpness", "edge sharpness"), V("clouds_detail_power", "edge detail"),
                V("curl_noise_strength", "billowing (curl)"),
                V("wind_swept_range", "wind-swept height share"), V("wind_swept_strength", "wind-swept lean (m)"),
            }),
            new("Volumetric clouds: sizes", new TuningEntry[]
            {
                V("extra_large_noise_scale", "weather pattern (m)"), V("large_noise_scale", "clouds (m)"),
                V("medium_noise_scale", "lobes (m)"), V("small_noise_scale", "edge detail (m)"),
            }, Folded: true),
            new("Volumetric clouds: cauliflower detail (alligator noise)", new TuningEntry[]
            {
                V("alligator_detail", "on"), V("alligator_cell", "puff size (m)"),
                V("alligator_octaves", "octaves"), V("alligator_gain", "octave gain"),
                V("alligator_roundness", "roundness"), V("alligator_relief", "relief (m)"),
                V("alligator_inward", "inward share"), V("alligator_gradient_step", "gradient step (m)"),
                V("alligator_surface", "surface level"), V("alligator_edge", "edge softness (m)"),
                V("alligator_fill", "fill"),
            }),
            new("Volumetric clouds: light", new TuningEntry[]
            {
                V("lighting_density", "light absorption"), V("lighting_sharpness", "lit / shadow contrast"),
                V("clouds_anisotropy", "forward scattering"), V("clouds_powder", "powder (dark sunward edges)"),
                V("cloud_ambient_color", "ambient"), V("cloud_ambient_tint", "ambient tint"),
                V("ambient_occlusion_color", "occlusion colour"),
            }),
            new("Volumetric clouds: cost", new TuningEntry[]
            {
                V("resolution_scale", "resolution"), V("max_step_count", "steps per ray"),
                V("max_lighting_steps", "light samples per ray"), V(Meadow.Clouds.LightSteps, "steps toward the sun"),
                V("min_step_distance", "near step (m)"), V("max_step_distance", "far step (m)"),
                V("lighting_travel_distance", "light reach (m)"), V("lod_bias", "detail LOD bias"),
                V("accumulation_decay", "temporal smoothing"), V("blur_power", "upscale blur"),
                V("blur_quality", "upscale blur samples"), V("dither_speed", "dither speed"),
            }),
            new("Volumetric clouds: drift", new TuningEntry[]
            {
                V("extra_large_structures_wind_speed", "weather pattern (m/s)"), V("large_structures_wind_speed", "clouds (m/s)"),
                V("medium_structures_wind_speed", "lobes (m/s)"), V("small_structures_wind_speed", "edge detail (m/s)"),
            }, Folded: true),
            new("Volumetric clouds: their own haze (off: our sky is the atmosphere)", new TuningEntry[]
            {
                V("atmospheric_density", "haze density"), V("fog_effect_ground", "on the ground"),
                V("use_environment_fog", "fog colour share"), V("atmosphere_color", "haze colour"),
            }, Folded: true),
        }),
        new("Fog", new TuningSection[]
        {
            new("Distance fog (colour and density from the lighting preset)", new TuningEntry[]
            {
                new EnvironmentEntry("fog_enabled", "on"),
                new EnvironmentEntry("fog_light_color", "colour"),
                new EnvironmentEntry("fog_density", "density", 0f, 0.01f, 0.0001f),
                new EnvironmentEntry("fog_sun_scatter", "sun scatter"),
                new EnvironmentEntry("fog_aerial_perspective", "sky colour in fog"),
            }),
            new("Valley mist (height fog, from the lighting preset)", new TuningEntry[]
            {
                new NodeEntry(ValleyMist, "on"),
                new EnvironmentEntry("fog_height", "below height (m)", -40f, 20f, 0.5f),
                new NodeEntry(ValleyMistDensity, "thickening per metre"),
            }),
            new("Clear near field (depth fog instead of distance fog)", new TuningEntry[]
            {
                new EnvironmentEntry("fog_mode", "on"),
                new EnvironmentEntry("fog_depth_begin", "fog begins (m)", 0f, 500f, 1f),
                new EnvironmentEntry("fog_depth_end", "fog full (m, 0: camera far)", 0f, 4000f, 10f),
            }, Folded: true),
        }),
        new("Image", new TuningSection[]
        {
            new("Tonemap (AgX) and adjustment, whole image", new TuningEntry[]
            {
                new EnvironmentEntry("tonemap_exposure", "exposure", 0.25f, 4f, 0.01f),
                new EnvironmentEntry("tonemap_agx_contrast", "AgX contrast", 0.5f, 3f, 0.01f),
                new EnvironmentEntry("tonemap_agx_white", "AgX white", 1f, 40f, 0.1f),
                new EnvironmentEntry("adjustment_contrast", "contrast (after tonemap)", 0.5f, 2f, 0.01f),
                new EnvironmentEntry("adjustment_saturation", "saturation (after tonemap)", 0f, 2f, 0.01f),
            }),
            new("Glow (bloom around bright highlights, such as glints)", new TuningEntry[]
            {
                new EnvironmentEntry("glow_enabled", "on"),
                new EnvironmentEntry("glow_intensity", "intensity", 0f, 4f, 0.01f),
                new EnvironmentEntry("glow_strength", "strength (spread)", 0f, 2f, 0.01f),
                new EnvironmentEntry("glow_hdr_threshold", "glows above (HDR)", 0f, 4f, 0.01f),
                new EnvironmentEntry("glow_hdr_scale", "scale above the threshold", 0f, 4f, 0.01f),
                new EnvironmentEntry("glow_hdr_luminance_cap", "brightness cap", 0f, 64f, 0.5f),
                new EnvironmentEntry("glow_bloom", "bloom (any brightness)", 0f, 1f, 0.01f),
                new EnvironmentEntry("glow_blend_mode", "blend", Choices: new[] { "additive", "screen", "soft light", "replace", "mix" }),
                new EnvironmentEntry("glow_mix", "mix amount (blend: mix)", 0f, 1f, 0.01f),
            }),
            new("Glow size (levels: 1 smallest and sharpest, 7 widest)", new TuningEntry[]
            {
                new EnvironmentEntry("glow_levels/1", "level 1", 0f, 1f, 0.01f),
                new EnvironmentEntry("glow_levels/2", "level 2", 0f, 1f, 0.01f),
                new EnvironmentEntry("glow_levels/3", "level 3", 0f, 1f, 0.01f),
                new EnvironmentEntry("glow_levels/4", "level 4", 0f, 1f, 0.01f),
                new EnvironmentEntry("glow_levels/5", "level 5", 0f, 1f, 0.01f),
                new EnvironmentEntry("glow_levels/6", "level 6", 0f, 1f, 0.01f),
                new EnvironmentEntry("glow_levels/7", "level 7", 0f, 1f, 0.01f),
            }, Folded: true),
            new("Sun shafts (rays from a low sun past clouds and crests)", new TuningEntry[]
            {
                new NodeEntry(ShaftsOn, "on"), new NodeEntry(ShaftsStrength, "strength"),
                new NodeEntry(ShaftsThreshold, "sky emits above (HDR)"), new NodeEntry(ShaftsMaxEmission, "emission cap"),
                new NodeEntry(ShaftsGlow, "half emission at (° from the sun)"),
                new NodeEntry(ShaftsReach, "length (share of the way to the sun)"), new NodeEntry(ShaftsDecay, "decay per sample"),
                new NodeEntry(ShaftsSamples, "samples"),
                new NodeEntry(ShaftsFullBelow, "full below sun height (°)"), new NodeEntry(ShaftsGoneAbove, "gone above sun height (°)"),
                new NodeEntry(ShaftsOffScreen, "fade with the sun off screen (widths)"),
            }),
        }),
    };

    public static IEnumerable<TuningEntry> Entries => Tabs.SelectMany(t => t.WithPages).SelectMany(t => t.Sections).SelectMany(s => s.Entries);

    /// <summary>Names of the uniforms of <paramref name="target"/> the layout places.</summary>
    public static IEnumerable<string> PlacedUniforms(TuningTarget target) =>
        Entries.OfType<UniformEntry>().Where(e => e.Target == target).Select(e => e.Name);

    /// <summary>Terrain uniforms a node sets: <see cref="CanopyShadow.FadeEnd"/> (a node row), the wind and trample views (keys 2 and 0, <see cref="AppCommands"/>) and the pitch's markings (<see cref="PitchMarkings"/>).</summary>
    private static readonly string[] TerrainDriven = ["canopy_shadow_end", "wind_view", "wind_view_pattern", "trample_view", .. PitchMarkings.DrivenShaderParameters];

    /// <summary>Uniforms that are not tuned as uniforms in the panel: driven by code.</summary>
    public static IReadOnlyCollection<string> Untunable(TuningTarget target) => target switch
    {
        TuningTarget.Grass or TuningTarget.Flowers => [.. GrassField.DrivenShaderParameters, .. BladeSway.DrivenShaderParameters, .. ShadingView.DrivenShaderParameters,
            .. PitchMarkings.DrivenShaderParameters],
        TuningTarget.Terrain => TerrainDriven,
        _ => System.Array.Empty<string>(),
    };
}
