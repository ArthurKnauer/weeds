using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The node and project settings the tuning panel tunes besides the shader
/// uniforms: one <see cref="Tunable"/> each, with its row in
/// <see cref="TuningLayout"/>, its tooltip and slider range.
/// </summary>
public partial class TuningPanel
{
    /// <summary>
    /// One tunable value with its default: <see cref="Section"/>/<see cref="Key"/> in
    /// the saved file, <see cref="Heading"/> and <see cref="CopyKey"/> where Copy puts it.
    /// A node setting also describes its own row: <see cref="Row"/> is its
    /// <see cref="NodeEntry"/> key in the layout (null: no row), a slider over
    /// <see cref="Slider"/>, a dropdown over <see cref="Choices"/> (an enum: index = value),
    /// a colour picker for a colour or, without any of these, a check box. Saving, Copy and Reset all
    /// go through the same description, so a setting cannot miss one of them.
    /// <see cref="Saved"/> false: another owner saves it (a player setting); the
    /// panel still shows, copies and resets it.
    /// </summary>
    private sealed record Tunable(string Section, string Key, string Heading, string CopyKey,
        Func<Variant> Get, Func<Variant> Default, Action<Variant> Set,
        string? Row = null, string Tooltip = "", (double Min, double Max, double Step)? Slider = null, bool Saved = true,
        string[]? Choices = null)
    {
        public bool Changed => !MaterialValues.EqualApprox(Get(), Default());
    }

    /// <summary>
    /// The settings of the scene's nodes and the roughness limiter. Their default is
    /// the value as loaded (captured as this is enumerated), the lighting preset's for
    /// the valley mist density and project.godot's for the limiter.
    /// </summary>
    private IEnumerable<Tunable> NodeTunables()
    {
        var fields = new (GrassField Field, double MaxDensity, string DensityRow, string DistanceRow, string? CardHeightRow, string? ShadowRow)[]
        {
            (Grass, 200, TuningLayout.GrassDensity, TuningLayout.GrassDistance, null, TuningLayout.GrassShadowDistance),
            (Flowers, 5, TuningLayout.FlowerDensity, TuningLayout.FlowerDistance, TuningLayout.FlowerCardHeight, null),
        };
        foreach (var (field, maxDensity, densityRow, distanceRow, cardHeightRow, shadowRow) in fields)
        {
            string heading = $"; {field.Name} node (main.tscn)";
            yield return new Tunable(field.Name, "BladesPerSquareMeter", heading, "BladesPerSquareMeter = ",
                () => field.BladesPerSquareMeter, Loaded(field.BladesPerSquareMeter),
                Rebuilding(field, () => field.BladesPerSquareMeter, v => field.BladesPerSquareMeter = v),
                densityRow, $"{field.Name}.BladesPerSquareMeter", (0, maxDensity, maxDensity / 1000));
            // Up to about WorldData's reach (268 m): past it the roots leave the terrain by a few centimetres.
            yield return new Tunable(field.Name, "MaxDistance", heading, "MaxDistance = ",
                () => field.MaxDistance, Loaded(field.MaxDistance),
                Rebuilding(field, () => field.MaxDistance, v => field.MaxDistance = v),
                distanceRow, $"{field.Name}.MaxDistance: plants fade out towards it and are not drawn beyond", (10, 260, 5));
            yield return new Tunable(field.Name, "CardHeight", heading, "CardHeight = ",
                () => field.CardHeight, Loaded(field.CardHeight),
                Rebuilding(field, () => field.CardHeight, v => field.CardHeight = v),
                cardHeightRow, $"{field.Name}.CardHeight", (0.1, 2, 0.025));
            // Measured against each chunk's nearest point, so it acts in chunk steps (ChunkSize).
            yield return new Tunable(field.Name, "ShadowCastingDistance", heading, "ShadowCastingDistance = ",
                () => field.ShadowCastingDistance, Loaded(field.ShadowCastingDistance),
                v => { field.ShadowCastingDistance = (float)v.AsDouble(); field.ForceUpdate(); },
                shadowRow, $"{field.Name}.ShadowCastingDistance", (0, 60, 1));
        }
        const string grassHeading = "; Grass node (main.tscn)";
        yield return new Tunable(Grass.Name, "NearDensityFadeStart", grassHeading, "NearDensityFadeStart = ",
            () => Grass.NearDensityFadeStart, Loaded(Grass.NearDensityFadeStart),
            Rebuilding(Grass, () => Grass.NearDensityFadeStart, v => Grass.NearDensityFadeStart = v),
            TuningLayout.GrassNearFadeStart, "Grass.NearDensityFadeStart: the near density boost starts to blend out here", (0, 32, 0.5));
        yield return new Tunable(Grass.Name, "NearDensityFadeEnd", grassHeading, "NearDensityFadeEnd = ",
            () => Grass.NearDensityFadeEnd, Loaded(Grass.NearDensityFadeEnd),
            Rebuilding(Grass, () => Grass.NearDensityFadeEnd, v => Grass.NearDensityFadeEnd = v),
            TuningLayout.GrassNearFadeEnd, "Grass.NearDensityFadeEnd: back to the base density from here", (0, 32, 0.5));
        const string bouldersHeading = "; Boulders node (main.tscn)";
        yield return new Tunable("Boulders", "PerHectare", bouldersHeading, "PerHectare = ",
            () => Boulders.PerHectare, Loaded(Boulders.PerHectare), v => Boulders.PerHectare = (float)v.AsDouble(),
            TuningLayout.RockDensity, "Boulders.PerHectare: mean boulders per 10 000 m²", (0, 300, 1));
        yield return new Tunable("Boulders", "MedianSize", bouldersHeading, "MedianSize = ",
            () => Boulders.MedianSize, Loaded(Boulders.MedianSize), v => Boulders.MedianSize = (float)v.AsDouble(),
            TuningLayout.RockMedianSize, "Boulders.MedianSize: half the boulders are smaller, metres across", (0.05, 5, 0.05));
        yield return new Tunable("Boulders", "MaxSize", bouldersHeading, "MaxSize = ",
            () => Boulders.MaxSize, Loaded(Boulders.MaxSize), v => Boulders.MaxSize = (float)v.AsDouble(),
            TuningLayout.RockMaxSize, "Boulders.MaxSize: all but the share below are smaller; with the median it sets the spread of ln(size), s = ln(max / median) / z", (0.05, 20, 0.05));
        yield return new Tunable("Boulders", "PercentAboveMax", bouldersHeading, "PercentAboveMax = ",
            () => Boulders.PercentAboveMax, Loaded(Boulders.PercentAboveMax), v => Boulders.PercentAboveMax = (float)v.AsDouble(),
            TuningLayout.RockAboveMax, "Boulders.PercentAboveMax: this share of the boulders is larger than max (1 %: z = 2.33, 5 %: z = 1.64)", (0.1, 20, 0.1));
        yield return new Tunable("Boulders", "MinSize", bouldersHeading, "MinSize = ",
            () => Boulders.MinSize, Loaded(Boulders.MinSize), v => Boulders.MinSize = (float)v.AsDouble(),
            TuningLayout.RockMinSize, "Boulders.MinSize: no boulder is smaller (sizes below are drawn again)", (0.05, 5, 0.05));
        // Count, seed and the spawn mix refill the disc next frame (Mobs.Count, Mobs.Seed, Mobs.SetKindWeight); the others act on the next step.
        const string mobsHeading = "; Mobs node (main.tscn)";
        Tunable MobInt(string property, Func<int> get, Action<int> set, string row, string tooltip, (double, double, double) slider)
        {
            int loaded = get();
            return new Tunable("Mobs", property, mobsHeading, $"{property} = ", () => get(), () => loaded,
                v => set(Mathf.RoundToInt(v.AsDouble())), row, $"Mobs.{property}: {tooltip}", slider);
        }
        Tunable MobFloat(string property, Func<float> get, Action<float> set, string row, string tooltip, (double, double, double) slider)
        {
            float loaded = get();
            return new Tunable("Mobs", property, mobsHeading, $"{property} = ", () => get(), () => loaded,
                v => set((float)v.AsDouble()), row, $"Mobs.{property}: {tooltip}", slider);
        }
        yield return MobInt("Count", () => Mobs.Count, v => Mobs.Count = v,
            TuningLayout.MobCount, "how many mobs wander around the player; a change spawns them all anew (--mob-count)", (0, 5000, 10));
        yield return MobInt("Seed", () => Mobs.Seed, v => Mobs.Seed = v,
            TuningLayout.MobSeed, "seeds where they spawn and what they do; a change spawns them all anew", (0, 9999, 1));
        yield return MobInt("TeamSizeMin", () => Mobs.TeamSizeMin, v => Mobs.TeamSizeMin = v,
            TuningLayout.MobTeamMin, "mobs spawn in teams of one kind, each size from here to the largest as likely; a change spawns them all anew", (1, 30, 1));
        yield return MobInt("TeamSizeMax", () => Mobs.TeamSizeMax, v => Mobs.TeamSizeMax = v,
            TuningLayout.MobTeamMax, "the largest team; respawns wait until the next team fits, so up to one team may be missing from the count; "
            + "1 and 1 spread single mobs", (1, 30, 1));
        yield return MobFloat("TeamSpacing", () => Mobs.TeamSpacing, v => Mobs.TeamSpacing = v,
            TuningLayout.MobTeamSpacing, "a team spreads over a disc of this · √size m round its centre", (0, 10, 0.1));
        yield return MobFloat("SpawnNearRadius", () => Mobs.SpawnNearRadius, v => Mobs.SpawnNearRadius = v,
            TuningLayout.MobSpawnNear, "the first fill (and a refill) spreads the mobs over the disc from here out to the spawn radius", (0, 200, 1));
        yield return MobFloat("SpawnMinRadius", () => Mobs.SpawnMinRadius, v => Mobs.SpawnMinRadius = v,
            TuningLayout.MobSpawnMin, "a mob that left respawns in the ring from here out to the spawn radius, out of sight", (0, 500, 1));
        yield return MobFloat("SpawnMaxRadius", () => Mobs.SpawnMaxRadius, v => Mobs.SpawnMaxRadius = v,
            TuningLayout.MobSpawnMax, "outer edge of the first fill and of the respawn ring", (0, 500, 1));
        yield return MobFloat("DespawnRadius", () => Mobs.DespawnRadius, v => Mobs.DespawnRadius = v,
            TuningLayout.MobDespawn, "a mob farther away despawns (and respawns in the ring); keep it a little above the spawn radius, "
            + "so a mob just spawned at the rim doesn't go at once", (0, 600, 1));
        yield return MobFloat("NearRadius", () => Mobs.NearRadius, v => Mobs.NearRadius = v,
            TuningLayout.MobNearRadius, "closer mobs slide along boulders, keep apart from each other and the player (the kinds that collide: skeletons) "
            + "and look up their height every frame; farther ones walk through boulders and each other and stand on the terrain", (0, 200, 1));
        yield return MobInt("FarUpdateInterval", () => Mobs.FarUpdateInterval, v => Mobs.FarUpdateInterval = v,
            TuningLayout.MobFarInterval, "mobs beyond the near radius look up the terrain height every this many frames, in staggered groups", (1, 30, 1));
        foreach (Tunable tunable in MobKindTunables())
            yield return tunable;
        foreach (Tunable tunable in SoccerTunables())
            yield return tunable;
        const string motesHeading = "; Motes node (main.tscn)";
        yield return new Tunable("Motes", "amount", motesHeading, "amount = ",
            () => Motes.Amount, Loaded(Motes.Amount), v => Motes.Amount = Mathf.Max(1, (int)v.AsInt64()),
            TuningLayout.MoteCount, "Motes.amount", (0, 20000, 100));
        yield return new Tunable("Motes", "lifetime", motesHeading, "lifetime = ",
            () => Motes.Lifetime, Loaded(Motes.Lifetime), v => Motes.Lifetime = v.AsDouble(),
            TuningLayout.MoteLifetime, "Motes.lifetime", (1, 40, 0.5));
        const string canopyHeading = "; CanopySun node (main.tscn)";
        yield return new Tunable("CanopyShadow", "Enabled", canopyHeading, "Enabled = ",
            () => CanopyShadow.Enabled, Loaded(CanopyShadow.Enabled), v => CanopyShadow.Enabled = v.AsBool(),
            TuningLayout.CanopyShadowOn, "CanopyShadow.Enabled: the canopy shadows the sun");
        yield return new Tunable("CanopyShadow", "DepthShadow", canopyHeading, "DepthShadow = ",
            () => CanopyShadow.DepthShadow, Loaded(CanopyShadow.DepthShadow), v => CanopyShadow.DepthShadow = v.AsBool(),
            TuningLayout.CanopyDepthShadow, "CanopyShadow.DepthShadow: shadow from the depth in the canopy (light()); off: a second sun with a shadow map");
        yield return new Tunable("CanopyShadow", "Factor", canopyHeading, "Factor = ",
            () => CanopyShadow.Factor, Loaded(CanopyShadow.Factor), v => CanopyShadow.Factor = (float)v.AsDouble(),
            TuningLayout.CanopyShadowFactor, "CanopyShadow.Factor: share of the sun the canopy's shadow takes", (0, 1, 0.01));
        yield return new Tunable("CanopyShadow", "FadeEnd", canopyHeading, "FadeEnd = ",
            () => CanopyShadow.FadeEnd, Loaded(CanopyShadow.FadeEnd), v => CanopyShadow.FadeEnd = (float)v.AsDouble(),
            TuningLayout.CanopyShadowEnd, "CanopyShadow.FadeEnd: the canopy caster is gone at this distance (terrain canopy_shadow_end)", (0, 100, 0.5));
        yield return new Tunable("CanopyShadow", "SingleCascade", canopyHeading, "SingleCascade = ",
            () => CanopyShadow.SingleCascade, Loaded(CanopyShadow.SingleCascade), v => CanopyShadow.SingleCascade = v.AsBool(),
            TuningLayout.CanopySingleCascade, "CanopyShadow.SingleCascade: one shadow cascade (two end the shadow at a tenth of the range)");
        // Godot's defaults (0.1, 1.0) swallow the ~0.5 m gap between the canopy and the ground.
        yield return new Tunable("CanopyShadow", "shadow_bias", canopyHeading, "shadow_bias = ",
            () => CanopyShadow.ShadowBias, Loaded(CanopyShadow.ShadowBias), v => CanopyShadow.ShadowBias = (float)v.AsDouble(),
            TuningLayout.CanopyBias, "CanopySun.shadow_bias", (0, 0.2, 0.005));
        yield return new Tunable("CanopyShadow", "shadow_normal_bias", canopyHeading, "shadow_normal_bias = ",
            () => CanopyShadow.ShadowNormalBias, Loaded(CanopyShadow.ShadowNormalBias), v => CanopyShadow.ShadowNormalBias = (float)v.AsDouble(),
            TuningLayout.CanopyNormalBias, "CanopySun.shadow_normal_bias", (0, 2, 0.05));
        const string sunHeading = "; SceneSettings node (main.tscn)";
        yield return new Tunable("SceneSettings", "SunHours", sunHeading, "SunHours = ",
            () => Settings.SunHours, Loaded(Settings.SunHours), v => Settings.SunHours = (float)v.AsDouble(),
            TuningLayout.SunHours, "SceneSettings.SunHours: local solar time (12: the sun due south, or north in the south)", (0, 24, 0.05));
        yield return new Tunable("SceneSettings", "SunMonth", sunHeading, "SunMonth = ",
            () => Settings.SunMonth, Loaded(Settings.SunMonth), v => Settings.SunMonth = (float)v.AsDouble(),
            TuningLayout.SunMonth, "SceneSettings.SunMonth: 0 is January 1st, 12 December 24th, linear in between", (0, 12, 0.05));
        yield return new Tunable("SceneSettings", "SunLatitude", sunHeading, "SunLatitude = ",
            () => Settings.SunLatitude, Loaded(Settings.SunLatitude), v => Settings.SunLatitude = (float)v.AsDouble(),
            TuningLayout.SunLatitude, "SceneSettings.SunLatitude: degrees, 52 is 52 N, -52 is 52 S", (-90, 90, 0.5));
        yield return new Tunable("Clouds", "Mode", "; Clouds node (main.tscn)", "Mode = ",
            () => (int)Clouds.Mode, Loaded((int)Clouds.Mode), v => Clouds.Mode = (CloudMode)v.AsInt32(),
            TuningLayout.CloudMode, "Clouds.Mode: which clouds the sky shows; the others cost nothing (--clouds=)",
            Choices: Clouds.ModeNames);
        CloudField photo = Clouds.Photo;
        const string towerHeading = "; Clouds/Photo node (main.tscn)";
        yield return new Tunable("CloudField", "TowerVisible", towerHeading, "TowerVisible = ",
            () => photo.TowerVisible, Loaded(photo.TowerVisible), v => photo.TowerVisible = v.AsBool(),
            TuningLayout.TowerOn, "CloudField.TowerVisible: a cumulonimbus baked from six sun directions, relit by the sun");
        Tunable TowerFloat(string property, Func<float> get, Action<float> set, string row, string tooltip, (double, double, double) slider)
        {
            float loaded = get();
            return new Tunable("CloudField", property, towerHeading, $"{property} = ", () => get(), () => loaded,
                v => set((float)v.AsDouble()), row, $"CloudField.{property}: {tooltip}", slider);
        }
        yield return TowerFloat("TowerBearing", () => photo.TowerBearing, v => photo.TowerBearing = v,
            TuningLayout.TowerBearing, "compass bearing from the viewer; the sun's bearing puts it against the sun (silver lining)", (0, 360, 1));
        yield return TowerFloat("TowerDistance", () => photo.TowerDistance, v => photo.TowerDistance = v,
            TuningLayout.TowerDistance, "horizontal distance from the viewer", (10_000, 120_000, 500));
        yield return TowerFloat("TowerScale", () => photo.TowerScale, v => photo.TowerScale = v,
            TuningLayout.TowerScale, "the card's size; 1: as baked, 10.9 km wide, 9.6 km tall", (0.25, 5, 0.05));
        yield return TowerFloat("TowerSunlight", () => photo.TowerSunlight, v => photo.TowerSunlight = v,
            TuningLayout.TowerSunlight, "multiplies the baked sunlight (1: as baked)", (0, 3, 0.01));
        yield return TowerFloat("TowerSkylight", () => photo.TowerSkylight, v => photo.TowerSkylight = v,
            TuningLayout.TowerSkylight, "multiplies the skylight on the tower (1: as a Cycles sky-only render)", (0, 2, 0.01));
        yield return new Tunable("CloudField", "TowerDirectionalSky", towerHeading, "TowerDirectionalSky = ",
            () => photo.TowerDirectionalSky, Loaded(photo.TowerDirectionalSky), v => photo.TowerDirectionalSky = v.AsBool(),
            TuningLayout.TowerDirectionalSky, "CloudField.TowerDirectionalSky: skylight from the baked sky-only render (lobes, bright top, "
            + "darker base); off: a flat skylight times the opacity");
        yield return new Tunable("CloudField", "PhotoCardsVisible", towerHeading, "PhotoCardsVisible = ",
            () => photo.PhotoCardsVisible, Loaded(photo.PhotoCardsVisible), v => photo.PhotoCardsVisible = v.AsBool(),
            TuningLayout.PhotoCards, "CloudField.PhotoCardsVisible: the photo clouds; off: only the relit towers");
        yield return TowerFloat("TowerCount", () => photo.TowerCount, v => photo.TowerCount = Mathf.RoundToInt(v),
            TuningLayout.TowerCount, "the first tower and copies scattered around it at random bearings, distances, sizes, "
            + "half of them mirrored", (1, CloudField.TowerSlots, 1));
        yield return TowerFloat("TowerSeed", () => photo.TowerSeed, v => photo.TowerSeed = Mathf.RoundToInt(v),
            TuningLayout.TowerSeed, "seed of the scattered towers", (0, 100, 1));
        yield return new Tunable("CloudField", "TowerShadows", towerHeading, "TowerShadows = ",
            () => photo.TowerShadows, Loaded(photo.TowerShadows), v => photo.TowerShadows = v.AsBool(),
            TuningLayout.TowerShadows, "CloudField.TowerShadows: a tower's sunlight is dimmed where another stands between it "
            + "and the sun: no silver lining in another cloud's shadow");
        yield return TowerFloat("TowerShadowFadeIn", () => photo.TowerShadowFadeIn, v => photo.TowerShadowFadeIn = v,
            TuningLayout.TowerShadowFadeIn, "metres towards the sun from a tower's flat plane over which its shadow builds up, "
            + "so the plane cutting another tower leaves no straight line; clouds are nearly opaque within a few hundred metres",
            (0, 10000, 50));
        yield return new Tunable("CloudField", "TowerShadowCulling", towerHeading, "TowerShadowCulling = ",
            () => photo.TowerShadowCulling, Loaded(photo.TowerShadowCulling), v => photo.TowerShadowCulling = v.AsBool(),
            TuningLayout.TowerShadowCulling, "CloudField.TowerShadowCulling: each tower tests only the towers listed as able to "
            + "shade it (CardShadow.Occluders); off: every other tower, for comparison (should look the same)");
        yield return TowerFloat("TowerShadowSoftness", () => photo.TowerShadowSoftness, v => photo.TowerShadowSoftness = v,
            TuningLayout.TowerShadowSoftness, "blur of the shadows, for the clouds' depth (the cards are flat)", (0, 3000, 50));
        yield return TowerFloat("TowerShadowScale", () => photo.TowerShadowScale, v => photo.TowerShadowScale = v,
            TuningLayout.TowerShadowScale, "size of the shadows: each tower's outline scaled about its centre as it casts "
            + "its shadow; 1: the tower's own size", (0.25, 4, 0.05));
        foreach (Tunable tunable in VolumetricTunables())
            yield return tunable;
        yield return new Tunable("SceneSettings", "ValleyMist", "; SceneSettings node (main.tscn)", "ValleyMist = ",
            () => Settings.ValleyMist, Loaded(Settings.ValleyMist), v => Settings.ValleyMist = v.AsBool(),
            TuningLayout.ValleyMist, "SceneSettings.ValleyMist");
        yield return new Tunable("SceneSettings", "ValleyMistDensity", "; the lighting preset (golden hour: Env_main fog_height_density)",
            "fog_height_density = ", () => Settings.ValleyMistDensity, () => ValleyMistDensityDefault,
            v => Settings.ValleyMistDensity = (float)v.AsDouble(),
            TuningLayout.ValleyMistDensity, "fog_height_density while the mist is on (lighting preset)", (0, 0.1, 0.001));
        const string windHeading = "; Wind node (main.tscn)";
        // A player setting: the pause menu saves it.
        yield return new Tunable("Wind", "Strength", windHeading, "Strength = ",
            () => Wind.Strength, Loaded(Wind.Strength), v => Wind.Strength = (float)v.AsDouble(),
            TuningLayout.WindStrength, "Wind.Strength: how hard the wind blows (the pause menu's Wind, saved with the player settings)",
            (0, WindController.MaxStrength, 0.05), Saved: false);
        yield return new Tunable("Wind", "Speed", windHeading, "Speed = ",
            () => Wind.Speed, Loaded(Wind.Speed), v => Wind.Speed = (float)v.AsDouble(),
            TuningLayout.WindSpeed, "Wind.Speed: how fast the gusts travel across the field at strength 1 (x sqrt of the strength)", (0, 30, 0.1));
        yield return new Tunable("Wind", "Scale", windHeading, "Scale = ",
            () => Wind.Scale, Loaded(Wind.Scale), v => Wind.Scale = (float)v.AsDouble(),
            TuningLayout.WindScale, "Wind.Scale: noise texture repeats per metre across the wind (smaller: larger gusts; 0.011 is one tile per 91 m)", (0.001, 0.05, 0.0005));
        yield return new Tunable("Wind", "DirectionDegrees", windHeading, "DirectionDegrees = ",
            () => Wind.DirectionDegrees, Loaded(Wind.DirectionDegrees), v => Wind.DirectionDegrees = (float)v.AsDouble(),
            TuningLayout.WindDirection, "Wind.DirectionDegrees: mean direction the wind blows towards", (-180, 180, 1));
        yield return new Tunable("Wind", "DirectionWanderDegrees", windHeading, "DirectionWanderDegrees = ",
            () => Wind.DirectionWanderDegrees, Loaded(Wind.DirectionWanderDegrees), v => Wind.DirectionWanderDegrees = (float)v.AsDouble(),
            TuningLayout.WindWander, "Wind.DirectionWanderDegrees: how far the direction slowly swings either side", (0, 90, 1));
        yield return new Tunable("Wind", "Breathing", windHeading, "Breathing = ",
            () => Wind.Breathing, Loaded(Wind.Breathing), v => Wind.Breathing = (float)v.AsDouble(),
            TuningLayout.WindBreathing, "Wind.Breathing: how much the strength swells and fades over time", (0, 1, 0.05));
        Tunable WindFloat(string property, Func<float> get, Action<float> set, string row, string tooltip, (double, double, double) slider)
        {
            float loaded = get();
            return new Tunable("Wind", property, windHeading, $"{property} = ", () => get(), () => loaded,
                v => set((float)v.AsDouble()), row, $"Wind.{property}: {tooltip}", slider);
        }
        yield return WindFloat("GustStretch", () => Wind.GustStretch, v => Wind.GustStretch = v,
            TuningLayout.GustStretch, "gust length along the wind over their width across it", (0.5, 4, 0.05));
        yield return WindFloat("GustEvolution", () => Wind.GustEvolution, v => Wind.GustEvolution = v,
            TuningLayout.GustEvolution, "speed of the second gust sample relative to the first; lower: gusts change faster as they travel", (0, 1, 0.01));
        yield return WindFloat("SheenSaturation", () => Wind.SheenSaturation, v => Wind.SheenSaturation = v,
            TuningLayout.SheenSaturation, "bend (strength x gust²) where the gust sheen saturates; the patches contrast most around strength = this / 0.3", (0.05, 2, 0.01));
        yield return WindFloat("WaveLength", () => Wind.WaveLength, v => Wind.WaveLength = v,
            TuningLayout.WaveLength, "distance between honami crests", (0.5, 10, 0.05));
        yield return WindFloat("WaveFrequency", () => Wind.WaveFrequency, v => Wind.WaveFrequency = v,
            TuningLayout.WaveFrequency, "crests per second: the plants' sway frequency, independent of the wind strength", (0.1, 3, 0.01));
        yield return WindFloat("WaveStrength", () => Wind.WaveStrength, v => Wind.WaveStrength = v,
            TuningLayout.WaveStrength, "wave bend relative to the gusts'", (0, 2, 0.01));
        yield return WindFloat("WaveGroupSize", () => Wind.WaveGroupSize, v => Wind.WaveGroupSize = v,
            TuningLayout.WaveGroupSize, "tile size of the noise that breaks the crests into groups", (5, 300, 1));
        yield return WindFloat("WaveFadeEnd", () => Wind.WaveFadeEnd, v => Wind.WaveFadeEnd = v,
            TuningLayout.WaveFadeEnd, "the waves fade out from half this distance to it (they alias on sparse far blades)", (5, 200, 1));
        const string simHeading = "; CanopySim node (main.tscn)";
        yield return new Tunable("CanopySim", "Enabled", simHeading, "Enabled = ",
            () => CanopySim.Enabled, Loaded(CanopySim.Enabled), v => CanopySim.Enabled = v.AsBool(),
            TuningLayout.SimOn, "CanopySim.Enabled: grass near the player swings with inertia and passes waves on (key 3); off: it follows the wind field directly");
        yield return new Tunable("CanopySim", "DampingRatio", simHeading, "DampingRatio = ",
            () => CanopySim.DampingRatio, Loaded(CanopySim.DampingRatio), v => CanopySim.DampingRatio = (float)v.AsDouble(),
            TuningLayout.SimDamping, "CanopySim.DampingRatio: 1 follows the wind without overshoot, lower swings back further (natural frequency: the honami frequency)", (0.05, 1.5, 0.01));
        yield return new Tunable("CanopySim", "CouplingSpeed", simHeading, "CouplingSpeed = ",
            () => CanopySim.CouplingSpeed, Loaded(CanopySim.CouplingSpeed), v => CanopySim.CouplingSpeed = (float)v.AsDouble(),
            TuningLayout.SimCoupling, "CanopySim.CouplingSpeed: speed of waves passing from plant to plant; 0: every patch on its own", (0, 4, 0.05));
        yield return new Tunable("CanopySim", "TrampleDepth", simHeading, "TrampleDepth = ",
            () => CanopySim.TrampleDepth, Loaded(CanopySim.TrampleDepth), v => CanopySim.TrampleDepth = (float)v.AsDouble(),
            TuningLayout.TrampleDepth, "CanopySim.TrampleDepth: bend (in plant heights) of plants where you walk, pushed to either side of your path; 0: no trail", (0, 1.25, 0.01));
        yield return new Tunable("CanopySim", "TrampleRadius", simHeading, "TrampleRadius = ",
            () => CanopySim.TrampleRadius, Loaded(CanopySim.TrampleRadius), v => CanopySim.TrampleRadius = (float)v.AsDouble(),
            TuningLayout.TrampleRadius, "CanopySim.TrampleRadius: plants within it are pressed down, deepest at your position, none at the rim", (0.1, 2, 0.05));
        yield return new Tunable("CanopySim", "TrampleRecovery", simHeading, "TrampleRecovery = ",
            () => CanopySim.TrampleRecovery, Loaded(CanopySim.TrampleRecovery), v => CanopySim.TrampleRecovery = (float)v.AsDouble(),
            TuningLayout.TrampleRecovery, "CanopySim.TrampleRecovery: seconds until trampled plants have risen to a third of their bend", (0.5, 60, 0.5));
        // A change regenerates the texture (a moment later); WindController then refreshes its CPU copy.
        if (Wind.NoiseGenerator is FastNoiseLite noise)
        {
            const string noiseHeading = "; Noise_wind (main.tscn sub_resource)";
            yield return new Tunable("Noise_wind", "seed", noiseHeading, "seed = ",
                () => noise.Seed, Loaded(noise.Seed), v => noise.Seed = (int)Math.Round(v.AsDouble()),
                TuningLayout.NoiseSeed, "Noise_wind.seed: a different gust pattern of the same character", (0, 100, 1));
            yield return new Tunable("Noise_wind", "frequency", noiseHeading, "frequency = ",
                () => noise.Frequency, Loaded(noise.Frequency), v => noise.Frequency = (float)v.AsDouble(),
                TuningLayout.NoiseFrequency, "Noise_wind.frequency: noise cells per texel of the 512 px texture (higher: more, smaller gusts per tile)", (0.002, 0.05, 0.0005));
            yield return new Tunable("Noise_wind", "fractal_octaves", noiseHeading, "fractal_octaves = ",
                () => noise.FractalOctaves, Loaded(noise.FractalOctaves), v => noise.FractalOctaves = (int)Math.Round(v.AsDouble()),
                TuningLayout.NoiseOctaves, "Noise_wind.fractal_octaves: layers of finer detail on the gusts", (1, 8, 1));
            yield return new Tunable("Noise_wind", "fractal_lacunarity", noiseHeading, "fractal_lacunarity = ",
                () => noise.FractalLacunarity, Loaded(noise.FractalLacunarity), v => noise.FractalLacunarity = (float)v.AsDouble(),
                TuningLayout.NoiseLacunarity, "Noise_wind.fractal_lacunarity: how much finer each octave is", (1, 4, 0.05));
            yield return new Tunable("Noise_wind", "fractal_gain", noiseHeading, "fractal_gain = ",
                () => noise.FractalGain, Loaded(noise.FractalGain), v => noise.FractalGain = (float)v.AsDouble(),
                TuningLayout.NoiseGain, "Noise_wind.fractal_gain: how strong each finer octave is (higher: choppier gusts)", (0, 1, 0.01));
        }
        const string shaftsHeading = "; SunShafts node (main.tscn)";
        // A player setting: the pause menu saves it.
        yield return new Tunable("SunShafts", "visible", shaftsHeading, "visible = ",
            () => SunShafts.Visible, Loaded(SunShafts.Visible), v => SunShafts.Visible = v.AsBool(),
            TuningLayout.ShaftsOn, "SunShafts.visible: rays toward a low sun (the pause menu's Sun shafts, saved with the player settings)", Saved: false);
        Tunable Shafts(string property, Func<float> get, Action<float> set, string row, string tooltip, (double, double, double) slider)
        {
            float loaded = get();
            return new Tunable("SunShafts", property, shaftsHeading, $"{property} = ", () => get(), () => loaded,
                v => set((float)v.AsDouble()), row, $"SunShafts.{property}: {tooltip}", slider);
        }
        yield return Shafts("Strength", () => SunShafts.Strength, v => SunShafts.Strength = v,
            TuningLayout.ShaftsStrength, "ray brightness: the mean bright sky along the line toward the sun, times this", (0, 4, 0.01));
        yield return Shafts("Threshold", () => SunShafts.Threshold, v => SunShafts.Threshold = v,
            TuningLayout.ShaftsThreshold, "sky luminance (linear HDR) that emits nothing; only the excess casts rays", (0, 10, 0.05));
        yield return Shafts("MaxEmission", () => SunShafts.MaxEmission, v => SunShafts.MaxEmission = v,
            TuningLayout.ShaftsMaxEmission, "most luminance one sky pixel adds, so the sun disc doesn't drown its glow and the clouds", (0.1, 50, 0.1));
        yield return Shafts("GlowDegrees", () => SunShafts.GlowDegrees, v => SunShafts.GlowDegrees = v,
            TuningLayout.ShaftsGlow, "the sky emits by its angle to the sun, half as much this far from it; wider: more haze, fewer distinct rays", (0.5, 90, 0.5));
        yield return Shafts("Reach", () => SunShafts.Reach, v => SunShafts.Reach = v,
            TuningLayout.ShaftsReach, "share of the way to the sun each pixel's samples cover: the rays' length", (0.05, 1, 0.01));
        yield return Shafts("Decay", () => SunShafts.Decay, v => SunShafts.Decay = v,
            TuningLayout.ShaftsDecay, "weight kept per sample toward the sun; lower keeps the rays nearer the sun", (0.8, 1, 0.001));
        yield return new Tunable("SunShafts", "Samples", shaftsHeading, "Samples = ",
            () => SunShafts.Samples, Loaded(SunShafts.Samples), v => SunShafts.Samples = Mathf.Clamp((int)Math.Round(v.AsDouble()), 4, 128),
            TuningLayout.ShaftsSamples, "SunShafts.Samples: per half-resolution pixel; fewer: cheaper, grainier rays", (4, 128, 1));
        yield return Shafts("FullBelowDegrees", () => SunShafts.FullBelowDegrees, v => SunShafts.FullBelowDegrees = v,
            TuningLayout.ShaftsFullBelow, "full rays from a sun at most this high", (0, 90, 0.5));
        yield return Shafts("GoneAboveDegrees", () => SunShafts.GoneAboveDegrees, v => SunShafts.GoneAboveDegrees = v,
            TuningLayout.ShaftsGoneAbove, "no rays from a sun this high or higher (golden hour: about 13°, morning: 37°)", (0, 90, 0.5));
        yield return Shafts("OffScreenFade", () => SunShafts.OffScreenFade, v => SunShafts.OffScreenFade = v,
            TuningLayout.ShaftsOffScreen, "the rays fade out as the sun leaves the screen, gone this far outside (screen widths)", (0, 2, 0.05));
        const string rendering = "; project.godot [rendering]";
        yield return new Tunable("roughness_limiter", "enabled", rendering, RoughnessLimiter.Setting + "enabled=",
            () => RoughnessLimiter.Enabled, () => RoughnessLimiter.ProjectEnabled, v => RoughnessLimiter.Enabled = v.AsBool(),
            TuningLayout.LimiterEnabled, RoughnessLimiter.Setting + "enabled");
        yield return new Tunable("roughness_limiter", "amount", rendering, RoughnessLimiter.Setting + "amount=",
            () => RoughnessLimiter.Amount, () => RoughnessLimiter.ProjectAmount, v => RoughnessLimiter.Amount = (float)v.AsDouble(),
            TuningLayout.LimiterAmount, RoughnessLimiter.Setting + "amount", (0, 1, 0.01));
        yield return new Tunable("roughness_limiter", "limit", rendering, RoughnessLimiter.Setting + "limit=",
            () => RoughnessLimiter.Limit, () => RoughnessLimiter.ProjectLimit, v => RoughnessLimiter.Limit = (float)v.AsDouble(),
            TuningLayout.LimiterLimit, RoughnessLimiter.Setting + "limit", (0, 1, 0.01));
    }

    /// <summary>A default fixed at the value passed: the setting as loaded.</summary>
    private static Func<Variant> Loaded(Variant value) => () => value;

    /// <summary>The saved file's section for one mob kind's settings and spawn weight: <c>[Mobs.skeleton]</c>, ….</summary>
    internal static string MobKindSection(MobKind kind) => $"Mobs.{MobKinds.Name(kind)}";

    /// <summary>
    /// One setting of a mob kind, described once for every kind (spooky-mobs task 9):
    /// <see cref="Key"/> is the property's name, of <see cref="MobKindSettings"/> or, with
    /// <see cref="InBrain"/>, of its <see cref="MobKindSettings.Brain"/>. The layout picks
    /// which kinds show a row for it (<see cref="TuningLayout.MobKindRow"/>); every kind gets
    /// the tunable, so a value without a row is never saved (it can't change).
    /// </summary>
    private sealed record MobKindProperty(string Key, bool InBrain, Func<MobKindSettings, Variant> Get,
        Action<MobKindSettings, Variant> Set, (double Min, double Max, double Step) Slider, string Tooltip);

    private static MobKindProperty KindFloat(string key, Func<MobKindSettings, float> get, Action<MobKindSettings, float> set,
        (double, double, double) slider, string tooltip) =>
        new(key, false, s => get(s), (s, v) => set(s, (float)v.AsDouble()), slider, tooltip);

    private static MobKindProperty BrainFloat(string key, Func<MobBrainSettings, float> get, Action<MobBrainSettings, float> set,
        (double, double, double) slider, string tooltip) =>
        new(key, true, s => get(s.Brain), (s, v) => set(s.Brain, (float)v.AsDouble()), slider, tooltip);

    private static MobKindProperty BrainInt(string key, Func<MobBrainSettings, int> get, Action<MobBrainSettings, int> set,
        (double, double, double) slider, string tooltip) =>
        new(key, true, s => get(s.Brain), (s, v) => set(s.Brain, Mathf.RoundToInt(v.AsDouble())), slider, tooltip);

    /// <summary>
    /// Every per-kind mob setting the panel can tune, with its slider range (inside what
    /// <see cref="MobKindSettings.Validate"/> accepts) and tooltip. <see cref="MobKindSettings.Height"/>
    /// is the model's and has no row.
    /// </summary>
    private static readonly MobKindProperty[] MobKindProperties =
    {
        // The wander brain.
        BrainFloat(nameof(MobBrainSettings.WalkSpeed), b => b.WalkSpeed, (b, v) => b.WalkSpeed = v, (0, 5, 0.05), "walking speed while wandering"),
        BrainFloat(nameof(MobBrainSettings.TurnRateDegrees), b => b.TurnRateDegrees, (b, v) => b.TurnRateDegrees = v, (1, 720, 5),
            "how fast a wandering mob turns to its new heading (and the mummy after its dizzy spell)"),
        BrainFloat(nameof(MobBrainSettings.WalkWeight), b => b.WalkWeight, (b, v) => b.WalkWeight = v, (0, 2, 0.01), "odds of walking next, relative to the other weights"),
        BrainFloat(nameof(MobBrainSettings.TurnWeight), b => b.TurnWeight, (b, v) => b.TurnWeight = v, (0, 2, 0.01), "odds of turning next, relative to the other weights"),
        BrainFloat(nameof(MobBrainSettings.WaitWeight), b => b.WaitWeight, (b, v) => b.WaitWeight = v, (0, 2, 0.01), "odds of waiting next, relative to the other weights"),
        BrainFloat(nameof(MobBrainSettings.WalkMin), b => b.WalkMin, (b, v) => b.WalkMin = v, (0, 100, 0.5), "a walk covers a uniform distance between min and max (a boulder can end it early)"),
        BrainFloat(nameof(MobBrainSettings.WalkMax), b => b.WalkMax, (b, v) => b.WalkMax = v, (0, 100, 0.5), "a walk covers a uniform distance between min and max (a boulder can end it early)"),
        BrainFloat(nameof(MobBrainSettings.WaitMin), b => b.WaitMin, (b, v) => b.WaitMin = v, (0, 60, 0.5), "a wait lasts a uniform time between min and max"),
        BrainFloat(nameof(MobBrainSettings.WaitMax), b => b.WaitMax, (b, v) => b.WaitMax = v, (0, 60, 0.5), "a wait lasts a uniform time between min and max"),
        BrainInt(nameof(MobBrainSettings.TurnBetaA), b => b.TurnBetaA, (b, v) => b.TurnBetaA = v, (1, 20, 1),
            "a turn is 180° · Beta(a, b), left or right; the most common angle is 180° (a − 1) / (a + b − 2), the mean 180° a / (a + b); (2, 6): 30°, 45°"),
        BrainInt(nameof(MobBrainSettings.TurnBetaB), b => b.TurnBetaB, (b, v) => b.TurnBetaB = v, (1, 20, 1),
            "a turn is 180° · Beta(a, b), left or right; a larger b makes sharp turns rarer"),
        // Body and startle.
        KindFloat(nameof(MobKindSettings.Radius), k => k.Radius, (k, v) => k.Radius = v, (0.05, 2, 0.05),
            "collision radius against the boulders (and, for the skeletons and zombies, each other and the player): the body, not the arms"),
        KindFloat(nameof(MobKindSettings.StartleRadius), k => k.StartleRadius, (k, v) => k.StartleRadius = v, (0, 30, 0.5),
            "a player jump closer than this makes the mummy hop once; 0 never"),
        KindFloat(nameof(MobKindSettings.HopSeconds), k => k.HopSeconds, (k, v) => k.HopSeconds = v, (0.05, 2, 0.05), "how long the startle hop lasts"),
        KindFloat(nameof(MobKindSettings.HopHeight), k => k.HopHeight, (k, v) => k.HopHeight = v, (0, 2, 0.05), "how high the hop lifts the feet, at its middle (the mummy's wake-up jump too)"),
        // Skeleton and zombie.
        KindFloat(nameof(MobKindSettings.StrideLength), k => k.StrideLength, (k, v) => k.StrideLength = v, (0.1, 2, 0.05), "walk cycle: one step per this distance"),
        KindFloat(nameof(MobKindSettings.SwayDegrees), k => k.SwayDegrees, (k, v) => k.SwayDegrees = v, (0, 30, 0.5), "walk cycle: the roll left and right over the feet"),
        KindFloat(nameof(MobKindSettings.BobHeight), k => k.BobHeight, (k, v) => k.BobHeight = v, (0, 0.3, 0.01), "walk cycle: the bob up, once per step"),
        KindFloat(nameof(MobKindSettings.LegSwingDegrees), k => k.LegSwingDegrees, (k, v) => k.LegSwingDegrees = v, (0, 70, 1), "walk cycle: the legs' swing to each side"),
        KindFloat(nameof(MobKindSettings.ArmSwingDegrees), k => k.ArmSwingDegrees, (k, v) => k.ArmSwingDegrees = v, (0, 90, 1), "walk cycle: the arms' swing against the legs"),
        KindFloat(nameof(MobKindSettings.LeanDegreesPerSpeed), k => k.LeanDegreesPerSpeed, (k, v) => k.LeanDegreesPerSpeed = v, (0, 20, 0.5),
            "the torso leans into its motion by this per m/s, and overshoots when it stops"),
        KindFloat(nameof(MobKindSettings.HeadSpringHz), k => k.HeadSpringHz, (k, v) => k.HeadSpringHz = v, (0.3, 8, 0.1), "the head's lag: lower trails further behind the body"),
        KindFloat(nameof(MobKindSettings.HeadDamping), k => k.HeadDamping, (k, v) => k.HeadDamping = v, (0.05, 1.5, 0.05), "the head's wobble: 1 settles without overshoot, lower wobbles longer"),
        KindFloat(nameof(MobKindSettings.SquashStretch), k => k.SquashStretch, (k, v) => k.SquashStretch = v, (0, 3, 0.1),
            "squash and stretch: the crouch before a jump, the stretch in the air, the squash on landing (1 as designed)"),
        KindFloat(nameof(MobKindSettings.StunSeconds), k => k.StunSeconds, (k, v) => k.StunSeconds = v, (0, 10, 0.1),
            "the player's attack (left click) or a fast ball stuns it this long: it stands, shaking, playing nothing; a new hit starts it again"),
        KindFloat(nameof(MobKindSettings.StunKnockMinMeters), k => k.StunKnockMinMeters, (k, v) => k.StunKnockMinMeters = v, (0, 15, 0.1),
            "a hit knocks it back from the player: it lands a distance drawn between this and the next, plus the player's speed towards it times the share below"),
        KindFloat(nameof(MobKindSettings.StunKnockMaxMeters), k => k.StunKnockMaxMeters, (k, v) => k.StunKnockMaxMeters = v, (0, 15, 0.1),
            "the farthest it is knocked back with the player standing"),
        KindFloat(nameof(MobKindSettings.StunKnockPerSpeed), k => k.StunKnockPerSpeed, (k, v) => k.StunKnockPerSpeed = v, (0, 3, 0.05),
            "metres farther per m/s the player moves towards it (moving away: nearer, never behind where it stood)"),
        KindFloat(nameof(MobKindSettings.StunKnockLift), k => k.StunKnockLift, (k, v) => k.StunKnockLift = v, (0, 15, 0.1),
            "knocked back, it is thrown up at this speed and falls until it lands"),
        KindFloat(nameof(MobKindSettings.ShockDegrees), k => k.ShockDegrees, (k, v) => k.ShockDegrees = v, (0, 30, 0.5),
            "the shock: each bone jitters by up to this, out of phase, strongest at the hit and easing out over the stun"),
        KindFloat(nameof(MobKindSettings.ShockHz), k => k.ShockHz, (k, v) => k.ShockHz = v, (0, 40, 0.5),
            "the shock's rate: the bones', the squash's and the body's shake (each bone a little off it)"),
        KindFloat(nameof(MobKindSettings.ShockSquash), k => k.ShockSquash, (k, v) => k.ShockSquash = v, (0, 0.5, 0.01),
            "the shock: the body flickers between squashes and stretches of this share of its height"),
        KindFloat(nameof(MobKindSettings.ShockArmDegrees), k => k.ShockArmDegrees, (k, v) => k.ShockArmDegrees = v, (0, 90, 1),
            "the shock: the arms jerk out from the sides by up to this"),
        KindFloat(nameof(MobKindSettings.ShockRollDegrees), k => k.ShockRollDegrees, (k, v) => k.ShockRollDegrees = v, (0, 30, 0.5),
            "the shock: the whole body shakes on its feet, a roll of this"),
        KindFloat(nameof(MobKindSettings.KickRunSpeed), k => k.KickRunSpeed, (k, v) => k.KickRunSpeed = v, (0, 30, 0.5),
            "the goalie runs at this speed while guarding and clearing"),
        KindFloat(nameof(MobKindSettings.WobbleDegrees), k => k.WobbleDegrees, (k, v) => k.WobbleDegrees = v, (0, 45, 1), "the dizzy mummy's wobble: a roll of this amplitude"),
        KindFloat(nameof(MobKindSettings.WobbleHz), k => k.WobbleHz, (k, v) => k.WobbleHz = v, (0, 10, 0.1), "the wobble's rate"),
        // Mummy.
        KindFloat(nameof(MobKindSettings.NapWeight), k => k.NapWeight, (k, v) => k.NapWeight = v, (0, 2, 0.01), "odds of a nap next, relative to the other weights"),
        KindFloat(nameof(MobKindSettings.NapMinSeconds), k => k.NapMinSeconds, (k, v) => k.NapMinSeconds = v, (0, 60, 0.5), "a nap lasts a uniform time between min and max, unless the player wakes it"),
        KindFloat(nameof(MobKindSettings.NapMaxSeconds), k => k.NapMaxSeconds, (k, v) => k.NapMaxSeconds = v, (0, 60, 0.5), "a nap lasts a uniform time between min and max, unless the player wakes it"),
        KindFloat(nameof(MobKindSettings.NapTipSeconds), k => k.NapTipSeconds, (k, v) => k.NapTipSeconds = v, (0, 3, 0.05), "how long lying down takes, and getting up at the end"),
        KindFloat(nameof(MobKindSettings.NapPitchDegrees), k => k.NapPitchDegrees, (k, v) => k.NapPitchDegrees = v, (-90, 90, 5), "the napping pitch: −90 lies it flat on its back, face up; 90 on its front"),
        KindFloat(nameof(MobKindSettings.BackDepth), k => k.BackDepth, (k, v) => k.BackDepth = v, (0, 1, 0.01),
            "depth of the body behind the feet: a figure tilted back is lifted by this · |sin tilt| to lie on the ground, not in it"),
        KindFloat(nameof(MobKindSettings.WakeRadius), k => k.WakeRadius, (k, v) => k.WakeRadius = v, (0, 20, 0.5), "the player coming closer than this wakes a napping mummy"),
        KindFloat(nameof(MobKindSettings.WakeSeconds), k => k.WakeSeconds, (k, v) => k.WakeSeconds = v, (0.05, 3, 0.05), "how long the wake-up jump takes: it stands up, hops and turns away"),
        KindFloat(nameof(MobKindSettings.WakeTurnRateDegrees), k => k.WakeTurnRateDegrees, (k, v) => k.WakeTurnRateDegrees = v, (0, 1440, 10), "how fast the woken mummy turns away from the player"),
        KindFloat(nameof(MobKindSettings.BonkSeconds), k => k.BonkSeconds, (k, v) => k.BonkSeconds = v, (0, 2, 0.05), "a boulder or a wall round the pitch that stops its walk tilts it back and up again over this time"),
        KindFloat(nameof(MobKindSettings.BonkPitchDegrees), k => k.BonkPitchDegrees, (k, v) => k.BonkPitchDegrees = v, (0, 60, 1), "how far the bonk tilts it back"),
        KindFloat(nameof(MobKindSettings.DizzyMinSeconds), k => k.DizzyMinSeconds, (k, v) => k.DizzyMinSeconds = v, (0, 10, 0.1), "after the bonk it spins dizzily a uniform time between min and max"),
        KindFloat(nameof(MobKindSettings.DizzyMaxSeconds), k => k.DizzyMaxSeconds, (k, v) => k.DizzyMaxSeconds = v, (0, 10, 0.1), "after the bonk it spins dizzily a uniform time between min and max"),
        KindFloat(nameof(MobKindSettings.DizzySpinDegrees), k => k.DizzySpinDegrees, (k, v) => k.DizzySpinDegrees = v, (0, 720, 10), "the dizzy spin, a real turn of its heading"),
    };

    /// <summary>
    /// The spawn mix (one weight per kind) and every kind's settings, saved per kind in
    /// <see cref="MobKindSection"/>. Copy writes them as the lines of
    /// <see cref="MobKindSettings.Defaults"/> and <see cref="MobSpawnSettings.KindWeights"/>.
    /// </summary>
    /// <summary>The section of the teams' settings (<see cref="Mobs.Soccer"/>) in the saved file.</summary>
    internal const string SoccerSection = "Mobs.soccer";

    /// <summary>A team setting: its <see cref="SoccerSettings"/> property, how to read and set it, its slider (none: a check box) and tooltip.</summary>
    private sealed record SoccerProperty(string Key, Func<SoccerSettings, Variant> Get, Action<SoccerSettings, Variant> Set,
        (double, double, double)? Slider, string Tooltip);

    private static SoccerProperty SoccerFloat(string key, Func<SoccerSettings, float> get, Action<SoccerSettings, float> set,
        (double, double, double) slider, string tooltip) =>
        new(key, s => get(s), (s, v) => set(s, (float)v.AsDouble()), slider, tooltip);

    private static readonly SoccerProperty[] SoccerProperties =
    {
        SoccerFloat(nameof(SoccerSettings.DribbleSpeed), s => s.DribbleSpeed, (s, v) => s.DribbleSpeed = v, (0, 12, 0.1), "dribble speed (m/s)"),
        SoccerFloat(nameof(SoccerSettings.DribbleTurnDegrees), s => s.DribbleTurnDegrees, (s, v) => s.DribbleTurnDegrees = v, (0, 720, 5), "dribbler's turn (°/s)"),
        SoccerFloat(nameof(SoccerSettings.ControlReach), s => s.ControlReach, (s, v) => s.ControlReach = v, (0, 5, 0.1), "control reach (m)"),
        SoccerFloat(nameof(SoccerSettings.ControlSpeed), s => s.ControlSpeed, (s, v) => s.ControlSpeed = v, (0, 30, 0.5),
            "a ball moving faster than this against the player isn't taken into the dribble (nor caught on the chest)"),
        SoccerFloat(nameof(SoccerSettings.DribbleHeight), s => s.DribbleHeight, (s, v) => s.DribbleHeight = v, (0, 2, 0.05),
            "a ball whose bottom is higher is in the air: not taken, the spring lets go and a dribble ends"),
        SoccerFloat(nameof(SoccerSettings.SettleShare), s => s.SettleShare, (s, v) => s.SettleShare = v, (0, 5, 0.05),
            "the ball is taken only once moving up or down slower than this × √(g · ball height), about 2 m/s at 1; "
            + "1 keeps its next bounce below half that height"),
        SoccerFloat(nameof(SoccerSettings.LoseMeters), s => s.LoseMeters, (s, v) => s.LoseMeters = v, (0, 10, 0.1), "loses control beyond (m)"),
        SoccerFloat(nameof(SoccerSettings.DribbleAhead), s => s.DribbleAhead, (s, v) => s.DribbleAhead = v, (0, 4, 0.05), "ball ahead of the feet (m)"),
        SoccerFloat(nameof(SoccerSettings.AssistStiffness), s => s.AssistStiffness, (s, v) => s.AssistStiffness = v, (0, 400, 1),
            "spring stiffness toward the spot ahead of the feet (1/s²): higher holds the ball tighter"),
        SoccerFloat(nameof(SoccerSettings.AssistDamping), s => s.AssistDamping, (s, v) => s.AssistDamping = v, (0, 60, 0.1),
            "spring damping toward the dribbler's velocity (1/s): 2√stiffness is critically damped, less lets the ball swing about the spot"),
        SoccerFloat(nameof(SoccerSettings.AssistShare), s => s.AssistShare, (s, v) => s.AssistShare = v, (0, 20, 0.5), "spring's pull cap (share of gravity)"),
        SoccerFloat(nameof(SoccerSettings.AssistReach), s => s.AssistReach, (s, v) => s.AssistReach = v, (0, 6, 0.1), "spring reach (m)"),
        SoccerFloat(nameof(SoccerSettings.AirDribbleAhead), s => s.AirDribbleAhead, (s, v) => s.AirDribbleAhead = v, (0, 4, 0.05),
            "in a jump the ball is pulled this near the feet (m): an opponent's feet must get nearer to take it, and a slide passes "
            + "under a ball pulled in; below about 1.05 m the ball meets the dribbler's own body"),
        SoccerFloat(nameof(SoccerSettings.AirAssistStiffness), s => s.AirAssistStiffness, (s, v) => s.AirAssistStiffness = v, (0, 400, 1),
            "spring stiffness in a jump (1/s²), the damping scaled with it: higher pulls the ball in faster"),
        SoccerFloat(nameof(SoccerSettings.ChargeSeconds), s => s.ChargeSeconds, (s, v) => s.ChargeSeconds = v, (0, 3, 0.05), "full charge time (s)"),
        SoccerFloat(nameof(SoccerSettings.TapPassSeconds), s => s.TapPassSeconds, (s, v) => s.TapPassSeconds = v, (0, 1, 0.01), "your tap passes when shorter than (s)"),
        SoccerFloat(nameof(SoccerSettings.TapPassConeDegrees), s => s.TapPassConeDegrees, (s, v) => s.TapPassConeDegrees = v, (0, 90, 1), "your tap's pass cone (± degrees)"),
        SoccerFloat(nameof(SoccerSettings.ConeDegrees), s => s.ConeDegrees, (s, v) => s.ConeDegrees = v, (0, 90, 1), "kick cone half angle (degrees)"),
        SoccerFloat(nameof(SoccerSettings.MinKickSpeed), s => s.MinKickSpeed, (s, v) => s.MinKickSpeed = v, (0, 30, 0.5), "weakest kick (m/s)"),
        SoccerFloat(nameof(SoccerSettings.QuickKickSpeed), s => s.QuickKickSpeed, (s, v) => s.QuickKickSpeed = v, (0, 50, 0.5), "your quickest charged kick (m/s)"),
        SoccerFloat(nameof(SoccerSettings.LoftAboveViewDegrees), s => s.LoftAboveViewDegrees, (s, v) => s.LoftAboveViewDegrees = v, (-30, 50, 1),
            "your kick leaves this many degrees above where you look (the loft kept within 0 … 50°)"),
        SoccerFloat(nameof(SoccerSettings.HumanShotErrorDegrees), s => s.HumanShotErrorDegrees, (s, v) => s.HumanShotErrorDegrees = v, (0, 10, 0.05),
            "assisted shot error (± degrees horizontally and vertically), sampled once on release; default 2.5° gives about ±2.29 m from halfway"),
        SoccerFloat(nameof(SoccerSettings.MaxKickSpeed), s => s.MaxKickSpeed, (s, v) => s.MaxKickSpeed = v, (0, 50, 0.5), "strongest kick (m/s)"),
        SoccerFloat(nameof(SoccerSettings.KickReach), s => s.KickReach, (s, v) => s.KickReach = v, (0, 5, 0.05), "the foot meets the ball within (m)"),
        SoccerFloat(nameof(SoccerSettings.SwingSeconds), s => s.SwingSeconds, (s, v) => s.SwingSeconds = v, (0, 2, 0.05), "leg swing (s)"),
        SoccerFloat(nameof(SoccerSettings.ReactionSeconds), s => s.ReactionSeconds, (s, v) => s.ReactionSeconds = v, (0, 2, 0.05), "reaction delay (s)"),
        SoccerFloat(nameof(SoccerSettings.ShootOpenShare), s => s.ShootOpenShare, (s, v) => s.ShootOpenShare = v, (0, 1, 0.05), "goal mouth share open to shoot"),
        SoccerFloat(nameof(SoccerSettings.RegainSeconds), s => s.RegainSeconds, (s, v) => s.RegainSeconds = v, (0, 3, 0.05), "delay after losing the ball (s)"),
        SoccerFloat(nameof(SoccerSettings.AimErrorDegrees), s => s.AimErrorDegrees, (s, v) => s.AimErrorDegrees = v, (0, 20, 0.5), "aim error (degrees sigma)"),
        SoccerFloat(nameof(SoccerSettings.StrengthError), s => s.StrengthError, (s, v) => s.StrengthError = v, (0, 0.5, 0.01), "strength error (share)"),
        SoccerFloat(nameof(SoccerSettings.ScoreJitter), s => s.ScoreJitter, (s, v) => s.ScoreJitter = v, (0, 1, 0.01), "decision jitter"),
        SoccerFloat(nameof(SoccerSettings.PaceSpread), s => s.PaceSpread, (s, v) => s.PaceSpread = v, (0, 0.5, 0.01), "pace spread"),
        SoccerFloat(nameof(SoccerSettings.AccuracySpread), s => s.AccuracySpread, (s, v) => s.AccuracySpread = v, (0, 1, 0.05), "accuracy spread"),
        SoccerFloat(nameof(SoccerSettings.VisionSpread), s => s.VisionSpread, (s, v) => s.VisionSpread = v, (0, 1, 0.05), "vision spread"),
        SoccerFloat(nameof(SoccerSettings.AggressionSpread), s => s.AggressionSpread, (s, v) => s.AggressionSpread = v, (0, 1, 0.05), "aggression spread"),
        SoccerFloat(nameof(SoccerSettings.SlideSpeed), s => s.SlideSpeed, (s, v) => s.SlideSpeed = v, (0, 25, 0.5), "slide burst speed (m/s)"),
        SoccerFloat(nameof(SoccerSettings.PlayerSlideSpeed), s => s.PlayerSlideSpeed, (s, v) => s.PlayerSlideSpeed = v, (0, 50, 0.5), "your slide burst speed (m/s)"),
        SoccerFloat(nameof(SoccerSettings.SlideSeconds), s => s.SlideSeconds, (s, v) => s.SlideSeconds = v, (0, 2, 0.05), "slide slowdown time (s)"),
        SoccerFloat(nameof(SoccerSettings.SlideGetUpSeconds), s => s.SlideGetUpSeconds, (s, v) => s.SlideGetUpSeconds = v, (0, 3, 0.05), "getting up (s)"),
        SoccerFloat(nameof(SoccerSettings.SlideCooldownSeconds), s => s.SlideCooldownSeconds, (s, v) => s.SlideCooldownSeconds = v, (0, 12, 0.1), "tackle cooldown from start (s)"),
        SoccerFloat(nameof(SoccerSettings.PlayerSlideCooldownSeconds), s => s.PlayerSlideCooldownSeconds, (s, v) => s.PlayerSlideCooldownSeconds = v, (0, 12, 0.1), "your slide cooldown from start (s)"),
        SoccerFloat(nameof(SoccerSettings.SlideImmunitySeconds), s => s.SlideImmunitySeconds, (s, v) => s.SlideImmunitySeconds = v, (0, 4, 0.05), "immunity after stun (s)"),
        SoccerFloat(nameof(SoccerSettings.SlideBallSpeed), s => s.SlideBallSpeed, (s, v) => s.SlideBallSpeed = v, (0, 30, 0.5), "tackled ball speed (m/s)"),
        SoccerFloat(nameof(SoccerSettings.SlideSpreadDegrees), s => s.SlideSpreadDegrees, (s, v) => s.SlideSpreadDegrees = v, (0, 45, 1), "ball deflection spread (degrees)"),
        SoccerFloat(nameof(SoccerSettings.SlideMinMeters), s => s.SlideMinMeters, (s, v) => s.SlideMinMeters = v, (0, 8, 0.1), "NPC dribbler distance min (m)"),
        SoccerFloat(nameof(SoccerSettings.SlideMaxMeters), s => s.SlideMaxMeters, (s, v) => s.SlideMaxMeters = v, (0, 8, 0.1), "NPC dribbler distance max (m)"),
        SoccerFloat(nameof(SoccerSettings.SlideConeDegrees), s => s.SlideConeDegrees, (s, v) => s.SlideConeDegrees = v, (0, 90, 1), "NPC facing half angle (degrees)"),
        SoccerFloat(nameof(SoccerSettings.SlideChance), s => s.SlideChance, (s, v) => s.SlideChance = v, (0, 1, 0.05), "NPC chance per decision"),
        SoccerFloat(nameof(SoccerSettings.KeeperCatchSure), s => s.KeeperCatchSure, (s, v) => s.KeeperCatchSure = v, (0, 30, 0.5),
            "a ball reaching the goalie's hands in its zone slower than this is caught; faster ones less often"),
        SoccerFloat(nameof(SoccerSettings.KeeperCatchMax), s => s.KeeperCatchMax, (s, v) => s.KeeperCatchMax = v, (0, 40, 0.5),
            "the catch's chance falls to none at this speed: harder shots beat the goalie"),
        SoccerFloat(nameof(SoccerSettings.KeeperHoldSeconds), s => s.KeeperHoldSeconds, (s, v) => s.KeeperHoldSeconds = v, (0, 5, 0.1),
            "the goalie holds a caught ball this long while its team moves up, then punts it"),
        SoccerFloat(nameof(SoccerSettings.ClearanceMeters), s => s.ClearanceMeters, (s, v) => s.ClearanceMeters = v, (10, 90, 1),
            "the goalie's punt, and a clearance or goal kick with nobody free to pass to, lands this far upfield"),
        SoccerFloat(nameof(SoccerSettings.HumanRoomMates), s => s.HumanRoomMates, (s, v) => s.HumanRoomMates = v, (0, 20, 0.5), "team-mates keep from you (m)"),
        SoccerFloat(nameof(SoccerSettings.HumanRoomOpponents), s => s.HumanRoomOpponents, (s, v) => s.HumanRoomOpponents = v, (0, 30, 0.5), "opponents but your attacker keep (m)"),
        SoccerFloat(nameof(SoccerSettings.HumanLaneMeters), s => s.HumanLaneMeters, (s, v) => s.HumanLaneMeters = v, (0, 40, 0.5), "team-mates clear your run ahead (m)"),
        SoccerFloat(nameof(SoccerSettings.HumanLaneHalfWidth), s => s.HumanLaneHalfWidth, (s, v) => s.HumanLaneHalfWidth = v, (0, 10, 0.1), "… to each side of it (m)"),
        SoccerFloat(nameof(SoccerSettings.JumpHeight), s => s.JumpHeight, (s, v) => s.JumpHeight = v, (0, 3, 0.05), "jump height (m)"),
        SoccerFloat(nameof(SoccerSettings.PlayerJumpHeight), s => s.PlayerJumpHeight, (s, v) => s.PlayerJumpHeight = v, (0, 4, 0.05), "your jump height (m)"),
        SoccerFloat(nameof(SoccerSettings.JumpCooldownSeconds), s => s.JumpCooldownSeconds, (s, v) => s.JumpCooldownSeconds = v, (0, 5, 0.05), "wait after landing (s)"),
        SoccerFloat(nameof(SoccerSettings.HeaderReach), s => s.HeaderReach, (s, v) => s.HeaderReach = v, (0, 3, 0.05), "head meets the ball within (m)"),
        SoccerFloat(nameof(SoccerSettings.HeaderShotMeters), s => s.HeaderShotMeters, (s, v) => s.HeaderShotMeters = v, (0, 105, 1), "heads at the goal within (m)"),
        SoccerFloat(nameof(SoccerSettings.HeaderPassMin), s => s.HeaderPassMin, (s, v) => s.HeaderPassMin = v, (0, 60, 0.5), "heads to a team-mate from (m)"),
        SoccerFloat(nameof(SoccerSettings.HeaderPassMax), s => s.HeaderPassMax, (s, v) => s.HeaderPassMax = v, (0, 80, 0.5), "heads to a team-mate up to (m)"),
        SoccerFloat(nameof(SoccerSettings.HeaderSpreadDegrees), s => s.HeaderSpreadDegrees, (s, v) => s.HeaderSpreadDegrees = v, (0, 45, 0.5), "header spread (± degrees)"),
        SoccerFloat(nameof(SoccerSettings.ReceiveShare), s => s.ReceiveShare, (s, v) => s.ReceiveShare = v, (0, 1, 0.05), "receive instead of heading (share)"),
        SoccerFloat(nameof(SoccerSettings.BallShiftAlong), s => s.BallShiftAlong, (s, v) => s.BallShiftAlong = v, (0, 1, 0.01),
            "a home spot moves along the pitch by this share of the ball's offset from the middle"),
        SoccerFloat(nameof(SoccerSettings.BallShiftAcross), s => s.BallShiftAcross, (s, v) => s.BallShiftAcross = v, (0, 1, 0.01),
            "a home spot moves across the pitch by this share of the ball's offset from the middle"),
        SoccerFloat(nameof(SoccerSettings.WideShiftAcross), s => s.WideShiftAcross, (s, v) => s.WideShiftAcross = v, (0, 1, 0.01),
            "the same for the full-backs and wide mids, who keep the width"),
        SoccerFloat(nameof(SoccerSettings.PushUpMeters), s => s.PushUpMeters, (s, v) => s.PushUpMeters = v, (0, 40, 0.5),
            "the whole team moves this far toward the goal it attacks while it has the ball"),
        SoccerFloat(nameof(SoccerSettings.DropBackMeters), s => s.DropBackMeters, (s, v) => s.DropBackMeters = v, (0, 40, 0.5),
            "and this far back toward its own goal while the other team has it"),
        SoccerFloat(nameof(SoccerSettings.FieldMarginMeters), s => s.FieldMarginMeters, (s, v) => s.FieldMarginMeters = v, (0, 20, 0.5),
            "home spots stay this far inside the touch and goal lines"),
        SoccerFloat(nameof(SoccerSettings.DefenceFrom), s => s.DefenceFrom, (s, v) => s.DefenceFrom = v, (0, 1, 0.01), "the defenders' band along the pitch: from"),
        SoccerFloat(nameof(SoccerSettings.DefenceTo), s => s.DefenceTo, (s, v) => s.DefenceTo = v, (0, 1, 0.01), "the defenders' band along the pitch: to"),
        SoccerFloat(nameof(SoccerSettings.MidfieldFrom), s => s.MidfieldFrom, (s, v) => s.MidfieldFrom = v, (0, 1, 0.01), "the midfielders' band along the pitch: from"),
        SoccerFloat(nameof(SoccerSettings.MidfieldTo), s => s.MidfieldTo, (s, v) => s.MidfieldTo = v, (0, 1, 0.01), "the midfielders' band along the pitch: to"),
        SoccerFloat(nameof(SoccerSettings.AttackFrom), s => s.AttackFrom, (s, v) => s.AttackFrom = v, (0, 1, 0.01), "the forwards' band along the pitch: from"),
        SoccerFloat(nameof(SoccerSettings.AttackTo), s => s.AttackTo, (s, v) => s.AttackTo = v, (0, 1, 0.01), "the forwards' band along the pitch: to"),
        new(nameof(SoccerSettings.SupportSpots), s => s.SupportSpots, (s, v) => s.SupportSpots = v.AsBool(), null,
            "with the ball, midfielders and forwards that don't go for it move to spots with an open passing line (off: their home spots)"),
        SoccerFloat(nameof(SoccerSettings.SupportMinMeters), s => s.SupportMinMeters, (s, v) => s.SupportMinMeters = v, (0, 60, 0.5),
            "a support spot lies at least this far from the ball"),
        SoccerFloat(nameof(SoccerSettings.SupportMaxMeters), s => s.SupportMaxMeters, (s, v) => s.SupportMaxMeters = v, (0, 80, 0.5),
            "and at most this far"),
        SoccerFloat(nameof(SoccerSettings.SupportReachMeters), s => s.SupportReachMeters, (s, v) => s.SupportReachMeters = v, (0, 40, 0.5),
            "it is looked for up to this far from the player's home spot (a forward's run behind the last defender twice as far)"),
        SoccerFloat(nameof(SoccerSettings.SupportMarginSeconds), s => s.SupportMarginSeconds, (s, v) => s.SupportMarginSeconds = v, (0, 2, 0.05),
            "a low pass from the ball to the spot gets past every opponent (the goalie too) with this many seconds to spare, the passer's own test of an open line (or a lob lands there that much before them, less 0.5 s)"),
        SoccerFloat(nameof(SoccerSettings.SupportSpacingMeters), s => s.SupportSpacingMeters, (s, v) => s.SupportSpacingMeters = v, (0, 30, 0.5),
            "a support spot keeps this far from the team-mates' spots (and from you)"),
        SoccerFloat(nameof(SoccerSettings.SupportAheadWeight), s => s.SupportAheadWeight, (s, v) => s.SupportAheadWeight = v, (0, 5, 0.05),
            "how much a spot gains per 10 m ahead of the ball (it loses 0.5 per 10 m from its home spot; an open line gains up to 1)"),
        SoccerFloat(nameof(SoccerSettings.SupportBehindMeters), s => s.SupportBehindMeters, (s, v) => s.SupportBehindMeters = v, (0, 20, 0.5),
            "a forward also tries spots this far behind the opponents' last defender (no offside)"),
        SoccerFloat(nameof(SoccerSettings.JogSpeed), s => s.JogSpeed, (s, v) => s.JogSpeed = v, (0, 12, 0.1), "going to its spot from nearby"),
        SoccerFloat(nameof(SoccerSettings.PlayerSpeedFactor), s => s.PlayerSpeedFactor, (s, v) => s.PlayerSpeedFactor = v, (0.5, 3, 0.05), "your speed (× the run)"),
        SoccerFloat(nameof(SoccerSettings.RunSpeed), s => s.RunSpeed, (s, v) => s.RunSpeed = v, (0, 12, 0.1),
            "going to its spot from afar, pressing, or after a ball in the air (the chaser's run to a ball on the ground is the kind's kick run)"),
        SoccerFloat(nameof(SoccerSettings.FarMeters), s => s.FarMeters, (s, v) => s.FarMeters = v, (0, 40, 0.5),
            "farther from its spot it runs and faces where it runs; nearer it jogs facing the ball (sideways, backwards)"),
        SoccerFloat(nameof(SoccerSettings.SlowMeters), s => s.SlowMeters, (s, v) => s.SlowMeters = v, (0, 20, 0.5), "it slows down this near its spot"),
        SoccerFloat(nameof(SoccerSettings.StopMeters), s => s.StopMeters, (s, v) => s.StopMeters = v, (0, 10, 0.1), "it stops this near its spot"),
        SoccerFloat(nameof(SoccerSettings.StartMeters), s => s.StartMeters, (s, v) => s.StartMeters = v, (0, 10, 0.1),
            "once stopped it starts again only when its spot is farther than this (the dead zone)"),
        SoccerFloat(nameof(SoccerSettings.TurnRateDegrees), s => s.TurnRateDegrees, (s, v) => s.TurnRateDegrees = v, (10, 1080, 10),
            "how fast a field player turns to face the ball or where it runs"),
        SoccerFloat(nameof(SoccerSettings.SeparationMeters), s => s.SeparationMeters, (s, v) => s.SeparationMeters = v, (0, 10, 0.1),
            "team-mates closer than this push off each other"),
        SoccerFloat(nameof(SoccerSettings.SeparationSpeed), s => s.SeparationSpeed, (s, v) => s.SeparationSpeed = v, (0, 10, 0.1),
            "at up to this speed, on top of their step"),
        SoccerFloat(nameof(SoccerSettings.ChaserShare), s => s.ChaserShare, (s, v) => s.ChaserShare = v, (0, 1, 0.01),
            "another team-mate takes over the chase only when sooner at the ball by this share of the chaser's time"),
        SoccerFloat(nameof(SoccerSettings.ChaserMeters), s => s.ChaserMeters, (s, v) => s.ChaserMeters = v, (0, 20, 0.5),
            "and by this many metres at the run"),
        new(nameof(SoccerSettings.Pressure), s => s.Pressure, (s, v) => s.Pressure = v.AsBool(), null,
            "defending, the next sooner one closes in on the ball too"),
        SoccerFloat(nameof(SoccerSettings.PressureReach), s => s.PressureReach, (s, v) => s.PressureReach = v, (0, 60, 1), "it presses when this near the ball"),
        SoccerFloat(nameof(SoccerSettings.PressureGap), s => s.PressureGap, (s, v) => s.PressureGap = v, (0, 10, 0.1),
            "to a spot this far off the ball, on the side of its own goal"),
        SoccerFloat(nameof(SoccerSettings.ShootRange), s => s.ShootRange, (s, v) => s.ShootRange = v, (0, 105, 1),
            "the chaser kicks at the goal it attacks from this near its line's middle, else passes ahead or punts upfield (until task 3)"),
        new(nameof(SoccerSettings.LateAim), s => s.LateAim, (s, v) => s.LateAim = v.AsBool(), null,
            "an NPC's shot picks its corner at the contact, from where the goalie is then and where it is heading (off: the corner chosen when the wind-up began)"),
        SoccerFloat(nameof(SoccerSettings.PossessionGrace), s => s.PossessionGrace, (s, v) => s.PossessionGrace = v, (0, 5, 0.05),
            "a touch by the other team takes possession once it has stood this long"),
        SoccerFloat(nameof(SoccerSettings.LooseSeconds), s => s.LooseSeconds, (s, v) => s.LooseSeconds = v, (0, 30, 0.5),
            "a ball nobody touched for this long is nobody's"),
        SoccerFloat(nameof(SoccerSettings.KickOffArrive), s => s.KickOffArrive, (s, v) => s.KickOffArrive = v, (0, 10, 0.1),
            "the kick-off is taken once every field player is this near its kick-off spot"),
        SoccerFloat(nameof(SoccerSettings.KickOffTimeout), s => s.KickOffTimeout, (s, v) => s.KickOffTimeout = v, (0, 30, 0.5),
            "or after this long"),
        SoccerFloat(nameof(SoccerSettings.RestartTeleportSeconds), s => s.RestartTeleportSeconds, (s, v) => s.RestartTeleportSeconds = v, (0, 10, 0.1),
            "out of play this long, the ball and its restart's taker vanish in a puff and appear on the spot"),
        SoccerFloat(nameof(SoccerSettings.RestartWalkSeconds), s => s.RestartWalkSeconds, (s, v) => s.RestartWalkSeconds = v, (0, 10, 0.1),
            "a restart's taker that gets behind the spot within this long at its running pace walks there instead of poofing; 0 = always poofs"),
        SoccerFloat(nameof(SoccerSettings.RestartDistance), s => s.RestartDistance, (s, v) => s.RestartDistance = v, (0, 20, 0.05),
            "at a kick-in, corner or goal kick the opponents keep this far from the ball's spot"),
        SoccerFloat(nameof(SoccerSettings.ThinkSeconds), s => s.ThinkSeconds, (s, v) => s.ThinkSeconds = v, (0.02, 2, 0.02),
            "how often the team brain picks the chasers and the home spots anew"),
    };

    /// <summary>The teams' settings (<see cref="Mobs.Soccer"/>), the Soccer tab; they act on the next step.</summary>
    private IEnumerable<Tunable> SoccerTunables()
    {
        const string heading = "; SoccerSettings (scripts/SoccerFormation.cs)";
        SoccerSettings settings = Mobs.Soccer;
        foreach (SoccerProperty property in SoccerProperties)
            yield return new Tunable(SoccerSection, property.Key, heading, $"{property.Key} = ",
                () => property.Get(settings), Loaded(property.Get(settings)), v => property.Set(settings, v),
                TuningLayout.SoccerRow(property.Key), $"SoccerSettings.{property.Key}: {property.Tooltip}", property.Slider);
    }

    private IEnumerable<Tunable> MobKindTunables()
    {
        const string mixHeading = "; MobSpawnSettings.KindWeights (scripts/MobSpawning.cs), in kind order";
        foreach (MobKind kind in Enum.GetValues<MobKind>())
        {
            string name = MobKinds.Name(kind);
            yield return new Tunable(MobKindSection(kind), TuningLayout.MobSpawnWeight, mixHeading, $"{name}: ",
                () => Mobs.KindWeight(kind), Loaded(Mobs.KindWeight(kind)), v => Mobs.SetKindWeight(kind, (float)v.AsDouble()),
                TuningLayout.MobKindRow(kind, TuningLayout.MobSpawnWeight),
                $"KindWeights[{name}]: odds that a new mob is a {name}, relative to the other kinds; a change spawns them all anew", (0, 1, 0.01));
        }
        foreach (MobKind kind in Enum.GetValues<MobKind>())
        {
            MobKindSettings settings = Mobs.KindSettings(kind);
            string name = MobKinds.Name(kind);
            string heading = $"; MobKindSettings.Defaults() (scripts/MobKinds.cs), the {name}";
            foreach (MobKindProperty property in MobKindProperties)
            {
                string path = property.InBrain ? $"Brain.{property.Key}" : property.Key;
                yield return new Tunable(MobKindSection(kind), property.Key, heading, $"{name}.{path} = ",
                    () => property.Get(settings), Loaded(property.Get(settings)), v => SetMobKindValue(settings, property, v),
                    TuningLayout.MobKindRow(kind, property.Key), $"{name}.{path}: {property.Tooltip}", property.Slider);
            }
        }
    }

    /// <summary>
    /// Sets a kind's setting unless that makes <see cref="MobKindSettings.Validate"/> report
    /// more problems (a typed or saved value out of range): then it keeps the old value,
    /// warns, and rebuilds the rows so they show it.
    /// </summary>
    private void SetMobKindValue(MobKindSettings settings, MobKindProperty property, Variant value)
    {
        int problems = settings.Validate().Count;
        Variant before = property.Get(settings);
        property.Set(settings, value);
        List<string> errors = settings.Validate();
        if (errors.Count <= problems)
            return;
        property.Set(settings, before);
        GD.PushWarning($"TuningPanel: kept {MobKinds.Name(settings.Kind)} {property.Key} at {before}: {errors[^1]}");
        if (IsInsideTree())
            CallDeferred(MethodName.Rebuild);
    }

    /// <summary>
    /// Moves a saved file's mob keys from before spooky-mobs task 9 to where they live now:
    /// the old Mobs tab's wander-brain rows (<c>[Mobs] WalkSpeed</c>, <c>TurnRateDegrees</c>,
    /// the weights, lengths and Beta) bound every mob before the kinds came and the
    /// skeleton alone since spooky-mobs task 2, so they become the skeleton's
    /// (<c>[Mobs.skeleton]</c>), unless the file has that key already. Changes
    /// <paramref name="config"/>; the next save writes only the new keys.
    /// </summary>
    internal static void MigrateOldMobKeys(ConfigFile config)
    {
        const string oldSection = "Mobs";
        string skeleton = MobKindSection(MobKind.Skeleton);
        foreach (MobKindProperty property in MobKindProperties)
        {
            if (!property.InBrain || !config.HasSectionKey(oldSection, property.Key))
                continue;
            if (!config.HasSectionKey(skeleton, property.Key))
                config.SetValue(skeleton, property.Key, config.GetValue(oldSection, property.Key));
            config.EraseSectionKey(oldSection, property.Key);
        }
    }

    /// <summary>SunshineClouds2's settings (<see cref="Clouds.GetVolumetric"/>), by property of its
    /// effect (<c>addons/SunshineClouds2/SunshineClouds.gd</c>, slider ranges from its hints) or driver.
    /// Tunable while another cloud mode is shown; they apply once the volumetric clouds are made.</summary>
    private IEnumerable<Tunable> VolumetricTunables()
    {
        Tunable V(string property, string tooltip, (double, double, double)? slider = null, string[]? choices = null) =>
            new("VolumetricClouds", property, "; Clouds node: SunshineClouds2 settings (Clouds.SetVolumetric)", $"{property} = ",
                () => Clouds.GetVolumetric(property), () => Clouds.VolumetricDefault(property), v => Clouds.SetVolumetric(property, v),
                TuningLayout.Volumetric(property), $"{property}: {tooltip}", slider, Choices: choices);

        // Shape.
        yield return V("clouds_coverage", "share of the sky the cloud field covers", (0, 1, 0.001));
        yield return V("clouds_density", "extinction inside the clouds: thin and soft to dense and solid", (0, 2, 0.005));
        yield return V("cloud_floor", "height of the cloud bases above the ground (m)", (0, 10000, 50));
        yield return V("cloud_ceiling", "height of the highest tops (m)", (500, 30000, 100));
        yield return V("clouds_sharpness", "how crisply the edges cut off", (0, 2, 0.01));
        yield return V("clouds_detail_power", "how much the small noise erodes the edges", (0, 3, 0.01));
        yield return V("curl_noise_strength", "curl-noise distortion: billowing, swirled edges", (0, 50000, 100));
        yield return V("wind_swept_range", "height share over which the tops lean with the wind", (0, 1, 0.01));
        yield return V("wind_swept_strength", "how far the tops lean with the wind (m)", (0, 5000, 10));
        // Structure: noise sizes.
        yield return V("extra_large_noise_scale", "size of the weather pattern: where cloud fields are (m)", (100, 1000000, 1000));
        yield return V("large_noise_scale", "size of single clouds (m)", (100, 500000, 500));
        yield return V("medium_noise_scale", "size of their lobes (m)", (100, 100000, 100));
        yield return V("small_noise_scale", "size of the edge detail (m)", (100, 10000, 50));
        // Alligator detail (our patch of the addon): cauliflower lobes instead of the small noise's erosion.
        yield return V("alligator_detail", "displace the cloud surface with alligator noise (cauliflower lobes) instead of eroding it with the small noise");
        yield return V("alligator_cell", "largest puff size (m)", (100, 20000, 50));
        yield return V("alligator_octaves", "octaves, each half the size of the last", (1, 8, 1));
        yield return V("alligator_gain", "weight of each octave against the one before", (0, 1, 0.01));
        yield return V("alligator_roundness", "exponent per octave: below 1 rounds cones into domes", (0.1, 2, 0.01));
        yield return V("alligator_relief", "how far the puffs push the surface (m)", (0, 10000, 10));
        yield return V("alligator_inward", "scale of the inward push: below 1 keeps thin necks from being cut", (0, 2, 0.01));
        yield return V("alligator_gradient_step", "finite-difference step of the coarse shape's gradient, which turns it into a distance (m)", (1, 5000, 10));
        yield return V("alligator_surface", "coarse shape value where the undisplaced surface lies", (0, 1, 0.01));
        yield return V("alligator_edge", "softness of the displaced surface (m)", (1, 2000, 1));
        yield return V("alligator_fill", "least density inside the displaced surface", (0, 1, 0.01));
        // Light.
        yield return V("lighting_density", "how much light the cloud absorbs on its way from the sun: darker shadow sides", (0, 10, 0.01));
        yield return V("lighting_sharpness", "contrast between the lit and the shadowed sides", (0, 2, 0.01));
        yield return V("clouds_anisotropy", "forward scattering: brighter toward the sun, silver linings", (0, 1, 0.01));
        yield return V("clouds_powder", "powder effect: darker edges on the side facing the sun", (0, 1, 0.01));
        yield return V("cloud_ambient_color", "sky light on the clouds, times the tint (alpha: strength)");
        yield return V("cloud_ambient_tint", "multiplies the ambient colour");
        yield return V("ambient_occlusion_color", "colour of the occluded insides (alpha: strength)");
        // Cost.
        yield return V("resolution_scale", "march resolution, upscaled to the screen: the biggest cost factor",
            choices: new[] { "Native", "Half", "Quarter", "Eighth" });
        yield return V("max_step_count", "most steps along a view ray", (8, 1000, 1));
        yield return V("max_lighting_steps", "most light samples along a view ray", (1, 128, 1));
        yield return V(Clouds.LightSteps, "steps toward the sun per light sample (the driver's shadow steps)", (1, 64, 1));
        yield return V("min_step_distance", "step length near the camera (m)", (10, 5000, 10));
        yield return V("max_step_distance", "step length far away (m)", (10, 5000, 10));
        yield return V("lighting_travel_distance", "how far toward the sun light samples reach (m)", (100, 50000, 100));
        yield return V("lod_bias", "how soon the detail noise is dropped with distance", (0, 2, 0.01));
        yield return V("accumulation_decay", "share of last frames kept: smoother, but more smearing", (0, 1, 0.01));
        yield return V("blur_power", "upscale blur", (0, 20, 0.1));
        yield return V("blur_quality", "upscale blur samples", (0, 6, 1));
        yield return V("dither_speed", "how fast the step dither changes over frames", (0, 1000, 0.5));
        // Wind (the driver drifts each noise size on its own).
        yield return V("extra_large_structures_wind_speed", "drift of the weather pattern (m/s)", (0, 500, 1));
        yield return V("large_structures_wind_speed", "drift of single clouds (m/s)", (0, 500, 1));
        yield return V("medium_structures_wind_speed", "drift of their lobes (m/s)", (0, 500, 1));
        yield return V("small_structures_wind_speed", "drift and rise of the edge detail (m/s)", (0, 500, 1));
        // The addon's own haze: off, our sky is the atmosphere.
        yield return V("atmospheric_density", "its own Rayleigh/Mie haze over clouds and sky", (0, 2, 0.01));
        yield return V("fog_effect_ground", "its haze on the ground too (misses the grass: it draws later)", (0, 1, 0.01));
        yield return V("use_environment_fog", "its haze takes the fog colour instead of the atmosphere colour", (0, 1, 0.01));
        yield return V("atmosphere_color", "colour of its haze");
    }

    /// <summary>Sets a grass field property its chunks are built from; a change rebuilds the field.</summary>
    private static Action<Variant> Rebuilding(GrassField field, Func<float> get, Action<float> set) => v =>
    {
        float value = (float)v.AsDouble();
        if (get() == value)
            return;
        set(value);
        field.CallDeferred(GrassField.MethodName.Rebuild);
    };

    /// <summary>The current lighting preset's valley mist strength.</summary>
    private float ValleyMistDensityDefault => Settings.Lighting < Settings.Lightings.Count
        ? Settings.Lightings[Settings.Lighting].FogHeightDensity
        : 0f;
}
