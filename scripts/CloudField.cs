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
/// easy to find and to turn against the sun (F7 → Sky → Relit tower). More
/// copies of it, mirrored at random, can be scattered around it
/// (<see cref="TowerField"/>), to see how silver linings overlap; the towers
/// shade each other (<see cref="CardShadow"/>).
/// </summary>
public partial class CloudField : Node
{
    /// <summary>Must match <c>MAX_CLOUDS</c> in <c>shaders/sky.gdshader</c> (checked by a test).</summary>
    public const int MaxClouds = 256;
    /// <summary>Slots of <see cref="MaxClouds"/> kept for the relit towers.</summary>
    public const int TowerSlots = 50;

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
    /// <summary>Number of relit towers: the first (above) and more scattered around it
    /// (<see cref="TowerField"/>), up to <see cref="TowerSlots"/>.</summary>
    [Export(PropertyHint.Range, "1,50,1")] public int TowerCount { get; set; } = 50;
    /// <summary>Seed of the scattered towers.</summary>
    [Export] public int TowerSeed { get; set; } = 1;

    /// <summary>The towers shade each other: a tower's sunlight is dimmed where another
    /// tower stands between it and the sun (<see cref="CardShadow"/>).</summary>
    [Export]
    public bool TowerShadows
    {
        get => _towerShadows;
        set { _towerShadows = value; _sky?.SetShaderParameter(SixWayShadows, value); }
    }

    /// <summary>Blur of the cloud-on-cloud shadows in metres: stands in for the clouds' depth
    /// (the cards are flat, real towers kilometres deep).</summary>
    [Export]
    public float TowerShadowSoftness
    {
        get => _towerShadowSoftness;
        set { _towerShadowSoftness = value; _sky?.SetShaderParameter(SixWayShadowSoftness, value); }
    }

    /// <summary>Each tower is shaded only by the towers <see cref="CardShadow.Occluders"/> lists
    /// as able to (an optimisation); off: the sky tests every other tower, so the two can be
    /// compared (they should match). Off swaps the sky to a variant compiled with
    /// <c>SIX_WAY_ALL_OCCLUDERS</c> (the first switch compiles it, a short hitch).</summary>
    [Export]
    public bool TowerShadowCulling
    {
        get => _towerShadowCulling;
        set
        {
            _towerShadowCulling = value;
            if (_sky?.Shader is not Shader shader)
                return;
            _sky.Shader = value ? ShaderVariants.Without(shader, AllOccludersDefine) : ShaderVariants.With(shader, AllOccludersDefine);
            _listedFor = null;
        }
    }

    private const string AllOccludersDefine = "SIX_WAY_ALL_OCCLUDERS";

    /// <summary>Size of the cloud-on-cloud shadows: each tower's outline scaled about its centre
    /// as it casts its shadow (1: the tower's own size).</summary>
    [Export]
    public float TowerShadowScale
    {
        get => _towerShadowScale;
        set { _towerShadowScale = Mathf.Max(value, 0.01f); _sky?.SetShaderParameter(SixWayShadowScale, _towerShadowScale); }
    }

    /// <summary>Metres towards the sun from an occluding tower's (flat) plane over which its
    /// shadow builds up, so the plane cutting through another tower leaves no straight line.
    /// Short, as clouds are nearly opaque within a few hundred metres.</summary>
    [Export]
    public float TowerShadowFadeIn
    {
        get => _towerShadowFadeIn;
        set { _towerShadowFadeIn = Mathf.Max(value, 0f); _sky?.SetShaderParameter(SixWayShadowFadeIn, _towerShadowFadeIn); }
    }

    /// <summary>The sun, for the cloud-on-cloud shadows (set by <see cref="Clouds"/>).</summary>
    public DirectionalLight3D? Sun { get; set; }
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

    /// <summary>Skylight from the baked sky-only render (lobes, a bright top, a darker base);
    /// off: a flat skylight times the card's opacity.</summary>
    [Export]
    public bool TowerDirectionalSky
    {
        get => _towerDirectionalSky;
        set { _towerDirectionalSky = value; _sky?.SetShaderParameter(SixWayDirectionalSky, value); }
    }

    private float _towerSunlight = 1f, _towerSkylight = 0.5f; // 1 washes out the lobes at golden hour
    private bool _towerShadows = true, _towerShadowCulling = true;
    private float _towerShadowSoftness = 300f, _towerShadowScale = 1f, _towerShadowFadeIn = 500f;
    private int _placedCount = -1, _placedSeed;
    private readonly List<TowerPlacement> _placements = new();
    private readonly List<ShadowCard> _shadowCards = new();
    private (Vector3 Sun, float Bearing, float Distance, float Scale, float Base, int Count, int Seed, float ShadowScale)? _listedFor;
    private readonly int[] _towerSlot = new int[TowerSlots];
    private readonly Vector2[] _towerSpans = new Vector2[TowerSlots];
    private readonly float[] _occluderIndices = new float[CardShadow.MaxOccluderIndices];
    private readonly Vector4[] _occluderIndicesPacked = new Vector4[CardShadow.MaxOccluderIndices / 4];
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
    private readonly Vector4[] _occluders = new Vector4[MaxClouds];
    private readonly List<(float Distance, int Index)> _order = new();

    // Set every frame: StringNames made from strings each call would be finalizable garbage.
    private static readonly StringName CloudCount = "cloud_count", HorizonDip = "horizon_dip",
        CloudDir = "cloud_dir", CloudSize = "cloud_size", CloudRect = "cloud_rect", NoiseLayer = "noise_layer",
        SixWaySunlight = "six_way_sunlight", SixWaySkylight = "six_way_skylight",
        SixWayDirectionalSky = "six_way_directional_sky", CloudOccluders = "cloud_occluders", OccluderIndices = "occluder_indices",
        SixWayShadows = "six_way_shadows", SixWayShadowSoftness = "six_way_shadow_softness", SixWayShadowScale = "six_way_shadow_scale",
        SixWayShadowFadeIn = "six_way_shadow_fade_in";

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
        if (int.TryParse(CommandLine.Value("--tower-count"), out int towers))
            TowerCount = towers;
        if (CommandLine.Value("--tower-shadows") is { } shadows)
            TowerShadows = shadows != "off";
        if (float.TryParse(CommandLine.Value("--tower-shadow-softness"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float softness))
            TowerShadowSoftness = softness;
        if (float.TryParse(CommandLine.Value("--tower-shadow-fade-in"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float fadeIn))
            TowerShadowFadeIn = fadeIn;
        if (CommandLine.Value("--tower-shadow-culling") is { } culling)
            TowerShadowCulling = culling != "off";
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
        _sky.SetShaderParameter("six_way_sky_scale", _tower.SkyScale);
        _sky.SetShaderParameter("six_way_width", (float)_tower.SizePx.X);
        TowerSunlight = _towerSunlight;
        TowerSkylight = _towerSkylight;
        TowerDirectionalSky = _towerDirectionalSky;
        TowerShadows = _towerShadows;
        TowerShadowSoftness = _towerShadowSoftness;
        TowerShadowScale = _towerShadowScale;
        TowerShadowFadeIn = _towerShadowFadeIn;
    }

    /// <summary>The towers' placements: the first, then <see cref="TowerField.Scatter"/>'s.</summary>
    private List<TowerPlacement> Placements()
    {
        int count = Math.Clamp(TowerCount, 1, TowerSlots);
        if (count != _placedCount || TowerSeed != _placedSeed)
        {
            _placements.Clear();
            _placements.Add(new TowerPlacement(0f, 0f, 0f, false)); // the first: TowerDistance, TowerScale
            _placements.AddRange(TowerField.Scatter(count - 1, TowerSeed));
            (_placedCount, _placedSeed) = (count, TowerSeed);
        }
        return _placements;
    }

    /// <summary>A tower as a cloud of its own: a sprite covering the whole texture with its
    /// base at the bottom edge, <paramref name="scale"/> times the baked size,
    /// <paramref name="distance"/> metres away at compass bearing <paramref name="bearingDeg"/>.</summary>
    private (CloudInstance Cloud, CloudSprite Sprite, Vector2 Relative) PlaceTower(SixWayCard tower,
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
        // Towers as negative indices: -1 - their index in Placements().
        List<TowerPlacement> placements = Placements();
        if (_tower != null && TowerVisible)
            for (int k = 0; k < placements.Count; k++)
                _order.Add((k == 0 ? TowerDistance : placements[k].Distance, -1 - k));
        _order.Sort((a, b) => b.Distance.CompareTo(a.Distance));

        int count = 0;
        _shadowCards.Clear();
        foreach (var (distance, index) in _order)
        {
            if (index < 0)
            {
                int k = -1 - index;
                TowerPlacement placement = placements[k];
                var (tower, towerSprite, relative) = k == 0
                    ? PlaceTower(_tower!, TowerScale, TowerDistance, TowerBearing)
                    : PlaceTower(_tower!, placement.Scale, placement.Distance, TowerBearing + placement.BearingOffset);
                CloudCard towerCard = CloudLayout.Project(tower, towerSprite, relative, eye.Y);
                _dir[count] = new Vector4(towerCard.Direction.X, towerCard.Direction.Y, towerCard.Direction.Z, TowerSlice);
                // Mirrored towers (negative width) don't read as copies of one card.
                float halfWidth = placement.Mirrored ? -towerCard.HalfSize.X : towerCard.HalfSize.X;
                _size[count] = new Vector4(halfWidth, towerCard.HalfSize.Y, 1f, Haze(towerCard.Distance));
                // A tower covers its whole texture: its rect holds the range to its centre instead.
                float range = tower.Width / (2f * towerCard.HalfSize.X);
                _rect[count] = new Vector4(range, 0f, 0f, 0f);
                _towerSlot[_shadowCards.Count] = count;
                _shadowCards.Add(new ShadowCard(towerCard.Direction, new Vector2(halfWidth, towerCard.HalfSize.Y), range));
                _occluders[count] = new Vector4(-1f, -1f, -1f, -1f);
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
            _occluders[count] = new Vector4(-1f, -1f, -1f, -1f);
            count++;
        }
        TowerOccluders();

        VisibleCount = count;
        _sky.SetShaderParameter(CloudCount, VisibleCount);
        // An array Variant owns a native copy; disposing it at once keeps it off the finalizer queue.
        using (Variant dir = _dir)
            _sky.SetShaderParameter(CloudDir, dir);
        using (Variant size = _size)
            _sky.SetShaderParameter(CloudSize, size);
        using (Variant rect = _rect)
            _sky.SetShaderParameter(CloudRect, rect);
        using (Variant occluders = _occluders)
            _sky.SetShaderParameter(CloudOccluders, occluders);
    }

    /// <summary>Which towers may shade which (<see cref="CardShadow.Occluders"/>): per card, the
    /// start and count of its run in <c>occluder_indices</c> (slots of this frame's cards).</summary>
    private void TowerOccluders()
    {
        // Without the culling the sky tests every tower and reads no lists.
        if (!_towerShadows || !_towerShadowCulling || Sun == null || _shadowCards.Count < 2)
            return;
        // Which tower shades which depends on the sun and the towers' placement only: they
        // move with the viewer, and the eye's height shifts them all alike.
        Vector3 sun = Sun.GlobalBasis.Z.Normalized();
        var key = (sun, TowerBearing, TowerDistance, TowerScale, TowerBaseAltitude, _placedCount, _placedSeed, _towerShadowScale);
        if (_listedFor != key)
        {
            int dropped = CardShadow.Occluders(_shadowCards, sun, _towerSpans, _occluderIndices, _towerShadowScale);
            if (dropped > 0)
                GD.PushWarning($"CloudField: {dropped} tower shadows dropped, more than {CardShadow.MaxOccluderIndices} occluders");
            _listedFor = key;
        }
        // Tower numbers to this frame's slots (drifting photo cards move the towers' slots).
        int used = 0;
        for (int i = 0; i < _shadowCards.Count; i++)
        {
            _occluders[_towerSlot[i]] = new Vector4(_towerSpans[i].X, _towerSpans[i].Y, 0f, 0f);
            used = Math.Max(used, (int)(_towerSpans[i].X + _towerSpans[i].Y));
        }
        for (int k = 0; k < used; k++)
            _occluderIndicesPacked[k / 4][k % 4] = _towerSlot[(int)_occluderIndices[k]];
        using (Variant packed = _occluderIndicesPacked)
            _sky!.SetShaderParameter(OccluderIndices, packed);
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
