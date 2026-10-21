using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Scatters the photo-cloud sprites built by <c>tools/build_clouds.py</c>
/// through the sky and streams their cards to <c>shaders/sky.gdshader</c>.
/// Clouds drift with the upper wind and wrap around the viewer, so the
/// field never runs out; near clouds visibly move, distant ones barely.
///
/// Among them stands one relightable tower (<see cref="SixWayCard"/>): a
/// cumulonimbus baked from six sun directions, lit in the shader by the real
/// sun. It stays at a fixed bearing and distance from the viewer, so it is
/// easy to find and to turn against the sun (F7 → Sky → Relit tower). A
/// second, mirrored copy can stand in front of it, to see how the silver
/// linings look where two clouds overlap.
/// </summary>
public partial class CloudField : Node
{
    /// <summary>Must match <c>MAX_CLOUDS</c> in <c>shaders/sky.gdshader</c> (checked by a test).</summary>
    public const int MaxClouds = 200;
    /// <summary>Slots of <see cref="MaxClouds"/> kept for the relit tower.</summary>
    public const int TowerSlots = 2;

    [Export] public WorldEnvironment WorldEnvironment { get; set; } = null!;
    [Export] public Node3D Viewer { get; set; } = null!;
    [Export(PropertyHint.File, "*.json")] public string MetadataPath { get; set; } = "res://assets/clouds/clouds.json";
    [Export] public int Seed { get; set; } = 11;
    /// <summary>Upper-level wind in metres per second (x, z).</summary>
    [Export] public Vector2 DriftVelocity { get; set; } = new(6f, 2.5f);
    /// <summary>Distance at which aerial perspective has absorbed ~63% of a cloud's contrast.</summary>
    [Export] public float HazeDistance { get; set; } = 150_000f;
    /// <summary>Metres over which a cloud dissolves when it drifts out of its band.</summary>
    [Export] public float FadeDistance { get; set; } = 2_500f;

    /// <summary>Hides the photo clouds (e.g. for GPU cost measurements).</summary>
    [Export] public bool CloudsVisible { get; set; } = true;
    /// <summary>Shows the photo cards; off: only the relit towers (and the noise layer).</summary>
    [Export] public bool PhotoCardsVisible { get; set; } = false;

    /// <summary>Shows the sky shader's clouds: the photo cards (unless <see cref="CloudsVisible"/>
    /// is off) and the noise layer. Off while another cloud system is picked (<see cref="Clouds"/>).</summary>
    [Export]
    public bool Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            _sky?.SetShaderParameter(NoiseLayer, value);
        }
    }

    private bool _shown = true;

    /// <summary>The six-way card's metadata (<c>tools/pack_six_way.py</c>); its textures sit beside it.</summary>
    [Export(PropertyHint.File, "*.json")] public string TowerPath { get; set; } = "res://assets/clouds/cloud7.json";
    /// <summary>Shows the relit tower (with the photo clouds only).</summary>
    [Export] public bool TowerVisible { get; set; } = true;
    /// <summary>Compass bearing of the tower from the viewer in degrees: 0 north (-Z), 90 east (+X).
    /// The default puts it left of the golden-hour sun in the start view, lit from behind and the side.</summary>
    [Export] public float TowerBearing { get; set; } = 255f;
    /// <summary>Horizontal distance of the tower from the viewer in metres.</summary>
    [Export] public float TowerDistance { get; set; } = 35_000f;
    /// <summary>Size of the tower's card relative to the baked cloud (1: 10.9 km wide, 9.6 km tall).</summary>
    [Export] public float TowerScale { get; set; } = 3f;
    /// <summary>Shows a second, mirrored tower in front of the first.</summary>
    [Export] public bool Tower2Visible { get; set; } = true;
    /// <summary>Bearing of the second tower relative to <see cref="TowerBearing"/> in degrees
    /// (negative: to the left as seen from the viewer).</summary>
    [Export] public float Tower2BearingOffset { get; set; } = -10f;
    /// <summary>Horizontal distance of the second tower from the viewer in metres.</summary>
    [Export] public float Tower2Distance { get; set; } = 25_000f;
    /// <summary>Size of the second tower's card relative to the baked cloud.</summary>
    [Export] public float Tower2Scale { get; set; } = 1.5f;
    /// <summary>Altitude of the towers' bases (the cards' bottom edges), as the fair-weather cumulus bases.</summary>
    [Export] public float TowerBaseAltitude { get; set; } = 1_500f;

    /// <summary>Multiplies the sunlight on the tower (1: as baked).</summary>
    [Export]
    public float TowerSunlight
    {
        get => _towerSunlight;
        set { _towerSunlight = value; _sky?.SetShaderParameter(SixWaySunlight, value); }
    }

    /// <summary>Multiplies the skylight on the tower (1: as a Cycles sky-only render of a baked tower).</summary>
    [Export]
    public float TowerSkylight
    {
        get => _towerSkylight;
        set { _towerSkylight = value; _sky?.SetShaderParameter(SixWaySkylight, value); }
    }

    /// <summary>Skylight from the six lightmaps (the sky as six lights: lobes, a bright top, a
    /// darker base); off: a flat skylight times the card's opacity.</summary>
    [Export]
    public bool TowerDirectionalSky
    {
        get => _towerDirectionalSky;
        set { _towerDirectionalSky = value; _sky?.SetShaderParameter(SixWayDirectionalSky, value); }
    }

    private float _towerSunlight = 1f, _towerSkylight = 0.5f; // 1 washes out the lobes at golden hour
    private bool _towerDirectionalSky = true;
    private SixWayCard? _tower;

    /// <summary><c>cloud_dir.w</c> of the tower's card: the shader draws it from the six-way textures.</summary>
    private const float TowerSlice = -1f;

    /// <summary>Distances, altitudes and widths in metres. Fair-weather cumulus share
    /// one base altitude; the photos are cloud clusters, hence the widths.
    /// Within a band clouds are spread evenly over the ground, so most land far
    /// away and perspective packs them into a dense band along the horizon. The
    /// far band reaches past the ~140 km at which Earth's curvature starts hiding
    /// a 1.5 km cloud base; at that range whole cloud fields merge, so its clouds
    /// are wider and fewer than an even density would ask for.</summary>
    public static readonly CloudBand[] DefaultBands =
    {
        new(CloudKind.Horizon, 50, 70_000f, 200_000f, 1_400f, 1_800f, 8_000f, 18_000f),
        new(CloudKind.Horizon, 96, 10_000f, 70_000f, 1_400f, 1_700f, 3_500f, 9_000f),
        new(CloudKind.Puff, 16, 5_000f, 12_000f, 1_400f, 1_700f, 1_200f, 2_800f),
        new(CloudKind.Wisp, 30, 4_000f, 18_000f, 2_500f, 5_000f, 1_500f, 4_500f),
    };

    private readonly List<CloudSprite> _sprites = new();
    private List<CloudInstance> _clouds = new();
    private ShaderMaterial? _sky;
    private Vector2 _drift;

    private readonly Vector4[] _dir = new Vector4[MaxClouds];
    private readonly Vector4[] _size = new Vector4[MaxClouds];
    private readonly Vector4[] _rect = new Vector4[MaxClouds];
    private readonly List<(float Distance, int Index)> _order = new();

    // Set every frame: StringNames made from strings each call would be finalizable garbage.
    private static readonly StringName CloudCount = "cloud_count", HorizonDip = "horizon_dip",
        CloudDir = "cloud_dir", CloudSize = "cloud_size", CloudRect = "cloud_rect", NoiseLayer = "noise_layer",
        SixWaySunlight = "six_way_sunlight", SixWaySkylight = "six_way_skylight",
        SixWayDirectionalSky = "six_way_directional_sky";

    public int VisibleCount { get; private set; }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _sky = WorldEnvironment.Environment?.Sky?.SkyMaterial as ShaderMaterial;
        if (_sky == null)
        {
            NodeRefs.Fail(this, "WorldEnvironment must use a ShaderMaterial sky");
            return;
        }

        _sprites.AddRange(LoadSprites(MetadataPath));
        _clouds = CloudLayout.Scatter(_sprites, DefaultBands, Seed);
        int photoSlots = MaxClouds - TowerSlots;
        if (_clouds.Count > photoSlots)
        {
            GD.PushWarning($"CloudField: {_clouds.Count} clouds exceed the shader limit of {photoSlots} (and {TowerSlots} tower); extras are dropped.");
            _clouds.RemoveRange(photoSlots, _clouds.Count - photoSlots);
        }
        if (CommandLine.Value("--tower-card") is { } card)
            TowerPath = card;
        LoadTower();
        if (float.TryParse(CommandLine.Value("--tower-bearing"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float bearing))
            TowerBearing = bearing;
        if (float.TryParse(CommandLine.Value("--tower-skylight"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float skylight))
            TowerSkylight = skylight;
        Shown = _shown;
    }

    private void LoadTower()
    {
        try
        {
            _tower = SixWayCard.Load(TowerPath);
        }
        catch (Exception e)
        {
            GD.PushError($"CloudField: no relit tower: {e.Message}");
            return;
        }
        _sky!.SetShaderParameter("six_way_pos", GD.Load<Texture2D>(SixWayCard.PositivePath(TowerPath)));
        _sky.SetShaderParameter("six_way_neg", GD.Load<Texture2D>(SixWayCard.NegativePath(TowerPath)));
        _sky.SetShaderParameter("six_way_scale", _tower.Scale);
        _sky.SetShaderParameter("six_way_width", (float)_tower.SizePx.X);
        TowerSunlight = _towerSunlight;
        TowerSkylight = _towerSkylight;
        TowerDirectionalSky = _towerDirectionalSky;
    }

    /// <summary>A tower as a cloud of its own: a sprite covering the whole texture with its
    /// base at the bottom edge, <paramref name="scale"/> times the baked size,
    /// <paramref name="distance"/> metres away at compass bearing <paramref name="bearingDeg"/>.</summary>
    private (CloudInstance Cloud, CloudSprite Sprite, Vector2 Relative) TowerPlacement(SixWayCard tower,
        float scale, float distance, float bearingDeg)
    {
        var sprite = new CloudSprite((int)TowerSlice, CloudKind.Horizon, new Vector4(0f, 0f, 1f, 1f), 1f, tower.Extent.X / tower.Extent.Y);
        var cloud = new CloudInstance(0, Vector2.Zero, TowerBaseAltitude, tower.Extent.X * scale, false, 0f, float.MaxValue, float.MaxValue);
        float bearing = Mathf.DegToRad(bearingDeg);
        return (cloud, sprite, new Vector2(Mathf.Sin(bearing), -Mathf.Cos(bearing)) * distance);
    }

    public override void _Process(double delta)
    {
        if (_sky == null)
            return;
        using var _ = FrameProfiler.Measure("Clouds");

        _drift += DriftVelocity * (float)delta;
        // World position: clouds stay put when the floating origin shifts.
        Vector3 eye = Viewer.GlobalPosition;
        Vector2 viewer = WorldOrigin.ToWorld(eye);
        _sky.SetShaderParameter(HorizonDip, CloudLayout.HorizonDip(eye.Y));
        if (!_shown || !CloudsVisible)
        {
            VisibleCount = 0;
            _sky.SetShaderParameter(CloudCount, 0);
            return;
        }

        // Back to front, so the shader can composite with a plain "over".
        _order.Clear();
        if (PhotoCardsVisible)
            for (int i = 0; i < _clouds.Count; i++)
                _order.Add((CloudLayout.Relative(_clouds[i], _drift, viewer).Length(), i));
        const int towerIndex = -1, tower2Index = -2;
        if (_tower != null && TowerVisible)
        {
            _order.Add((TowerDistance, towerIndex));
            if (Tower2Visible)
                _order.Add((Tower2Distance, tower2Index));
        }
        _order.Sort((a, b) => b.Distance.CompareTo(a.Distance));

        int count = 0;
        foreach (var (distance, index) in _order)
        {
            if (index < 0)
            {
                bool second = index == tower2Index;
                var (tower, towerSprite, relative) = second
                    ? TowerPlacement(_tower!, Tower2Scale, Tower2Distance, TowerBearing + Tower2BearingOffset)
                    : TowerPlacement(_tower!, TowerScale, TowerDistance, TowerBearing);
                CloudCard towerCard = CloudLayout.Project(tower, towerSprite, relative, eye.Y);
                _dir[count] = new Vector4(towerCard.Direction.X, towerCard.Direction.Y, towerCard.Direction.Z, TowerSlice);
                // The second tower is mirrored (negative width), so it doesn't read as a copy.
                float halfWidth = second ? -towerCard.HalfSize.X : towerCard.HalfSize.X;
                _size[count] = new Vector4(halfWidth, towerCard.HalfSize.Y, 1f, Haze(towerCard.Distance));
                _rect[count] = towerSprite.Rect;
                count++;
                continue;
            }
            CloudInstance cloud = _clouds[index];
            float fade = CloudLayout.BandFade(cloud, distance, FadeDistance);
            if (fade <= 0f)
                continue;

            CloudSprite sprite = _sprites[cloud.Sprite];
            CloudCard card = CloudLayout.Project(cloud, sprite, CloudLayout.Relative(cloud, _drift, viewer), eye.Y);
            float haze = Haze(card.Distance);
            _dir[count] = new Vector4(card.Direction.X, card.Direction.Y, card.Direction.Z, sprite.Layer);
            _size[count] = new Vector4(cloud.Flip ? -card.HalfSize.X : card.HalfSize.X, card.HalfSize.Y, fade, haze);
            _rect[count] = sprite.Rect;
            count++;
        }

        VisibleCount = count;
        _sky.SetShaderParameter(CloudCount, VisibleCount);
        // An array Variant owns a native copy; disposing it at once keeps it off the finalizer queue.
        using (Variant dir = _dir)
            _sky.SetShaderParameter(CloudDir, dir);
        using (Variant size = _size)
            _sky.SetShaderParameter(CloudSize, size);
        using (Variant rect = _rect)
            _sky.SetShaderParameter(CloudRect, rect);
    }

    private float Haze(float distance) => 1f - Mathf.Exp(-distance / HazeDistance);

    public static List<CloudSprite> LoadSprites(string path)
    {
        var sprites = new List<CloudSprite>();
        var root = Json.ParseString(FileAccess.GetFileAsString(path)).AsGodotDictionary();
        var layers = root["layers"].AsGodotArray();
        for (int i = 0; i < layers.Count; i++)
        {
            var layer = layers[i].AsGodotDictionary();
            float[] r = layer["rect"].AsFloat32Array();
            CloudKind kind = layer["kind"].AsString() switch
            {
                "horizon" => CloudKind.Horizon,
                "puff" => CloudKind.Puff,
                _ => CloudKind.Wisp,
            };
            sprites.Add(new CloudSprite(i, kind, new Vector4(r[0], r[1], r[2], r[3]),
                (float)layer["base_v"].AsDouble(), (float)layer["aspect"].AsDouble()));
        }
        return sprites;
    }
}
