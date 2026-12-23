using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Streams an endless grass field around a target using a ring of square
/// chunks. All chunks share a handful of MultiMesh resources, one per LOD.
///
/// Every LOD is a prefix of the same low-discrepancy point set, so a coarser
/// LOD is simply "the first N blades" of the finest one. Each blade stores its
/// rank (index / count) and the shader thins blades by rank with the same
/// density curve used here, so LOD switches are invisible. Within each band
/// between two LOD counts the blades are sorted spatially (Morton order).
///
/// Chunks are keyed by world cell, so the field stays put when the
/// <see cref="WorldOrigin"/> shifts; each chunk passes its cell to the shader
/// (<c>chunk_cell</c>), which seeds every instance's randoms from it.
///
/// Blades are GPU-driven: their chunks are only records handed to
/// <see cref="GrassGpuField"/> each frame, whose compute shader culls their
/// blades and draws the survivors in two draws per segment tier; the same streaming and LOD
/// counts decide which blades it looks at. Cards are drawn per chunk, a
/// MultiMesh node each.
/// </summary>
public partial class GrassField : Node3D
{
    public enum GrassShape { Blades, StarCards }

    // Both references are required in the tree; they are nullable because a
    // field is also built off-tree, without them, for its settings maths (tests).
    // Initialize reports them missing and stops processing.
    /// <summary>The field streams around it. Required in the tree (see above).</summary>
    [Export] public Node3D? Target { get; set; }
    /// <summary>grass.gdshader for blades, grass_cards.gdshader for cards. Required in the tree (see above).</summary>
    [Export] public ShaderMaterial? GrassMaterial { get; set; }
    [Export] public GrassShape Shape { get; set; } = GrassShape.Blades;

    private bool _initialized;

    /// <summary>Whether this field draws through <see cref="GrassGpuField"/>: blades do, cards are drawn per chunk.</summary>
    public bool UsesGpu => Shape == GrassShape.Blades;

    [ExportGroup("Layout")]
    [Export(PropertyHint.Range, "1,64,or_greater")] public float ChunkSize { get; set; } = 12f;
    /// <summary>Instances (blades, or whole cards) per square metre; 0 disables the grass.</summary>
    [Export(PropertyHint.Range, "0,200,or_greater")] public float BladesPerSquareMeter { get => _bladesPerSquareMeter; set => SetBuilt(ref _bladesPerSquareMeter, value); }
    private float _bladesPerSquareMeter = 44f;
    /// <summary>Blade segments per distance tier, nearest first (<see cref="SegmentTiers"/>):
    /// far blades are a few pixels tall, so their bend needs fewer vertices. The few
    /// blades within 3.75 m get 16, for the same cost as 5 to 25 m and 2 beyond
    /// (docs/perf/2026-10-20-segment-tiers).</summary>
    [Export] public int[] TierSegments { get; set; } = { 16, 5, 3, 2, 1 };
    /// <summary>Where each tier but the last ends (m), rising; one fewer than <see cref="TierSegments"/>.</summary>
    [Export] public float[] TierEnds { get; set; } = { 3.75f, 11f, 25f, 100f };
    /// <summary>Blade height (m) the <see cref="TierEnds"/> hold for; taller blades keep their
    /// segments farther out. 0: by distance only.</summary>
    [Export(PropertyHint.Range, "0,2,0.05,or_greater")] public float TierHeightReference { get; set; }

    /// <summary>The segment tiers, `--segment-tiers=10@8,5@25,2` and `--tier-height=0.7` overriding the exports.</summary>
    public SegmentTiers Tiers
    {
        get
        {
            float height = float.TryParse(CommandLine.Value("--tier-height"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float h) ? h : TierHeightReference;
            if (CommandLine.Value("--segment-tiers") is string text)
            {
                try
                {
                    return SegmentTiers.Parse(text, height);
                }
                catch (FormatException e)
                {
                    GD.PushWarning(e.Message);
                }
            }
            return new SegmentTiers(TierSegments, TierEnds, height);
        }
    }
    /// <summary>Strip atlas metadata for cards (from tools/build_plant_cards.py).</summary>
    [Export(PropertyHint.File, "*.json")] public string CardStripsPath { get; set; } = "";
    [Export(PropertyHint.Range, "0.1,2,or_greater")] public float CardHeight { get => _cardHeight; set => SetBuilt(ref _cardHeight, value); }
    private float _cardHeight = 1.2f;
    /// <summary>Vertical stretch of the card texture: taller cards at the strip's width.</summary>
    [Export(PropertyHint.Range, "0.5,4,or_greater")] public float CardStretch { get; set; } = 2f;
    /// <summary>How far instances may reach beyond their chunk, so chunk culling bounds stay
    /// conservative; raised automatically to cover the scatter jitter and the bent reach of
    /// the tallest plant (see <see cref="MaxPlantHeight"/>).</summary>
    [Export(PropertyHint.Range, "0,10,or_greater")] public float BoundsMargin { get; set; } = 2.5f;
    [Export] public int Seed { get; set; } = 1337;

    [ExportGroup("Level of Detail")]
    [Export(PropertyHint.Range, "0.1,64,or_greater")] public float FullDensityDistance { get; set; } = 16f;
    [Export(PropertyHint.Range, "0.001,1,0.001")] public float MinDensityFraction { get; set; } = 0.03f;
    /// <summary>Density multiplier close to the viewer (on top of <see cref="BladesPerSquareMeter"/>),
    /// up to <see cref="NearDensityFadeStart"/>, blending back to the base density by <see cref="NearDensityFadeEnd"/>.</summary>
    [Export(PropertyHint.Range, "1,4,or_greater")] public float NearDensityMultiplier { get; set; } = 1f;
    [Export(PropertyHint.Range, "0,32,or_greater")] public float NearDensityFadeStart { get => _nearDensityFadeStart; set => SetBuilt(ref _nearDensityFadeStart, value); }
    private float _nearDensityFadeStart = 5f;
    /// <summary>A long fade hides the boost thinning out; a short one shows grass growing in as you walk.</summary>
    [Export(PropertyHint.Range, "0,32,or_greater")] public float NearDensityFadeEnd { get => _nearDensityFadeEnd; set => SetBuilt(ref _nearDensityFadeEnd, value); }
    private float _nearDensityFadeEnd = 10f;
    [Export(PropertyHint.Range, "1,500,or_greater")] public float MaxDistance { get => _maxDistance; set => SetBuilt(ref _maxDistance, value); }
    private float _maxDistance = 180f;
    /// <summary>Chunks whose nearest point is closer cast shadows, so it acts in steps of
    /// <see cref="ChunkSize"/>. Further out, grass shadows on grass don't show
    /// (docs/perf/2026-10-14-grass-shadow-distance).</summary>
    [Export(PropertyHint.Range, "0,100,or_greater")] public float ShadowCastingDistance
    {
        get => _shadowCastingDistance;
        set
        {
            _shadowCastingDistance = value;
            ForceUpdate(); // the chunks pick it up on their next update
        }
    }
    private float _shadowCastingDistance = 20f;
    /// <summary>Over this distance before <see cref="ShadowCastingDistance"/> plants stop casting
    /// shadows one at a time (shader <c>grass_shadow_keep</c>), so the shadows have no edge.</summary>
    [Export(PropertyHint.Range, "0,20,or_greater")] public float ShadowFadeLength { get; set; } = 4f;
    /// <summary>The field is re-evaluated after the target moves this far.</summary>
    [Export(PropertyHint.Range, "0,10,or_greater")] public float UpdateDistance { get; set; } = 2f;
    /// <summary>Blade count ratio between LOD levels. A chunk picks its level from its
    /// nearest point, so it submits up to 1/step times what its far side shows.
    /// A finer step measured slower despite submitting fewer blades, see
    /// docs/perf/2026-10-14-lod-step.</summary>
    [Export(PropertyHint.Range, "0.3,0.9,0.05")] public float LodStep { get; set; } = 0.5f;

    /// <summary>Shader parameters this node sets from its exports; tuning them on the material has no effect.</summary>
    public static readonly string[] DrivenShaderParameters =
    {
        "lod_full_distance", "lod_min_fraction", "max_distance", "lod_near_multiplier", "lod_near_fade_start", "lod_near_fade_end", "instance_density",
        "instance_seed", "shadow_fade_start", "shadow_fade_end",
    };

    /// <summary>Upper bound of the height noise factor (<c>HEIGHT_NOISE_MAX</c> in grass_canopy.gdshaderinc).</summary>
    public const float MaxHeightNoiseFactor = 1.6f;
    /// <summary>Caps the per-chunk instance buffer (64 MB of floats at this size).</summary>
    private const int MaxBladesPerChunk = 1 << 20;
    // Set on every chunk placed while streaming; a string would make a new StringName each time.
    private static readonly StringName ChunkCell = "chunk_cell";

    private readonly List<MultiMesh> _lods = new();
    private readonly List<int> _lodCounts = new();
    private GrassGpuField? _gpu;
    // Active chunks nearest first (GPU-driven: the order the compute shader writes them).
    private readonly List<Chunk> _ordered = new();
    private GrassGpuField.ChunkData[] _frameChunks = Array.Empty<GrassGpuField.ChunkData>();
    private SegmentTiers _tiers = new(new[] { 1 }, Array.Empty<float>());
    private int[] _classBounds = Array.Empty<int>();
    private Aabb[] _classAabbs = Array.Empty<Aabb>();
    private float _maxReach;
    private static readonly StringName SunDirection = "sun_direction";
    private float _plantHeight;
    private float _scatterJitter;
    private readonly List<float> _lodFractions = new();
    private readonly Dictionary<Vector2I, Chunk> _active = new();
    // Released chunks keep their node, LOD and shadow setting: a chunk streamed in at
    // the edge usually takes over one that left at the same LOD, so nothing changes.
    private readonly Stack<Chunk> _pool = new();
    private readonly HashSet<Vector2I> _wanted = new();
    private readonly List<Vector2I> _toRemove = new();

    private Vector3 _lastUpdatePosition;
    private bool _hasUpdated;

    // The view, camera and distance centre the culling keeps while frozen (scene space).
    private sealed class FrozenCull
    {
        public readonly Vector4[] Planes = new Vector4[6];
        public Vector3 Eye, Centre;
    }
    private FrozenCull? _frozen;
    private static readonly StringName PlayerPosition = "player_position";

    /// <summary>
    /// Debug view (H): the GPU-driven field keeps culling, thinning and streaming
    /// from the camera and player as they were when it was set, so flying away
    /// shows what that view drew; the blades are tinted by draw class
    /// (<see cref="GrassGpuField.FrameInput.Tint"/>). Needs the GPU-driven field.
    /// </summary>
    public bool CullFrozen
    {
        get => _frozen != null;
        set
        {
            if (value == CullFrozen)
                return;
            Camera3D? camera = GetViewport()?.GetCamera3D();
            if (!value || camera == null || _gpu == null)
            {
                _frozen = null;
                return;
            }
            var frozen = new FrozenCull { Eye = camera.GlobalPosition };
            GrassGpuCulling.FrustumPlanes(camera.GetCameraProjection(), camera.GlobalTransform, frozen.Planes);
            Variant centre = ShaderGlobals.Get(PlayerPosition);
            frozen.Centre = centre.VariantType == Variant.Type.Vector3 ? centre.AsVector3() : Target!.GlobalPosition;
            _frozen = frozen;
        }
    }

    public int ActiveChunkCount => _active.Count;
    public long ActiveBladeCount { get; private set; }

    /// <summary>Instance fraction of each LOD level, finest first.</summary>
    public IReadOnlyList<float> LodFractions => _lodFractions;

    /// <summary>World cells of the streamed chunks, for tests and diagnostics.</summary>
    public IEnumerable<Vector2I> ActiveCells => _active.Keys;

    /// <summary>Scene position of an active chunk's centre (its node's, when it has one), or null.</summary>
    public Vector3? ChunkPosition(Vector2I cell) =>
        _active.TryGetValue(cell, out Chunk? chunk) ? chunk.Instance?.GlobalPosition ?? chunk.Position : null;

    /// <summary>The world cell an active chunk seeds its blades from (its <c>chunk_cell</c>), or null.</summary>
    public Vector2I? ChunkSeedCell(Vector2I cell) =>
        !_active.TryGetValue(cell, out Chunk? chunk) ? null
        : chunk.Instance != null ? chunk.Instance.GetInstanceShaderParameter(ChunkCell).AsVector2I() : chunk.Cell;

    /// <summary>Added to the culling sphere's radius (m), for float rounding.</summary>
    private const float ReachMargin = 0.02f;

    /// <summary>
    /// Debug view (Ctrl+H): every drawn blade as an upright line from its root, as tall
    /// as its culling sphere's radius, cyan short to magenta the largest
    /// (<see cref="GrassGpuField.FrameInput.Radii"/>). With the frozen culling (H) the
    /// lines take the class colours, red where hidden.
    /// </summary>
    public bool CullRadii { get; set; }

    /// <summary>The GPU-driven field, while <see cref="UsesGpu"/>.</summary>
    public GrassGpuField? GpuField => _gpu;

    /// <summary>Upper bound on <see cref="ActiveChunkCount"/> for the current settings.</summary>
    public int MaxChunkCount
    {
        get
        {
            int span = Mathf.CeilToInt(2f * MaxDistance / ChunkSize) + 2;
            return span * span;
        }
    }

    /// <summary>A chunk and the settings last given to it. A card chunk has a node, only
    /// touched when a setting changes (each setter is a rendering server call, and a new
    /// MultiMesh rebuilds the instance there); a blade chunk is only this record.</summary>
    private sealed class Chunk
    {
        public MultiMeshInstance3D? Instance;
        public int Lod = -1;
        public bool CastsShadow;
        public Vector2I Cell;
        public Vector3 Position;
        public Basis Basis;
        /// <summary>Culling bounds in scene space.</summary>
        public Aabb Bounds;
        /// <summary>Nearest and farthest distance of the chunk's square from the target at the last update.</summary>
        public float Distance, FarDistance;
        /// <summary>GPU-driven: the segment tiers its blades may fall in until the next update (inclusive).</summary>
        public int FirstTier, LastTier;
    }

    public override void _EnterTree()
    {
        WorldOrigin.Shifted += OnOriginShifted;
        // Leaving the tree freed the GPU-driven field; _Ready does not run again.
        if (IsNodeReady() && _initialized && UsesGpu && _gpu == null)
            Rebuild();
    }

    public override void _ExitTree()
    {
        WorldOrigin.Shifted -= OnOriginShifted;
        _gpu?.Dispose();
        _gpu = null;
    }

    // Late: the GPU-driven field reads this frame's camera, wind and shader values.
    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.Plants;
        // `--grass-distance=220`: the blades' MaxDistance, for measuring draw distances.
        if (UsesGpu && float.TryParse(CommandLine.Value("--grass-distance"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float distance) && distance > 0f)
            MaxDistance = distance;
        Initialize();
    }

    private bool _rebuildQueued;

    /// <summary>
    /// Sets a setting the chunks are built from. A change once the field is built
    /// rebuilds it at the end of the frame, once however many settings change.
    /// </summary>
    private void SetBuilt(ref float field, float value)
    {
        if (field == value)
            return;
        field = value;
        if (!_initialized || _rebuildQueued)
            return;
        _rebuildQueued = true;
        Callable.From(() =>
        {
            _rebuildQueued = false;
            if (IsInstanceValid(this) && IsInsideTree())
                Rebuild();
        }).CallDeferred();
    }

    /// <summary>Drops every chunk and LOD and builds them again from the current settings.</summary>
    public void Rebuild()
    {
        foreach (Chunk chunk in _active.Values)
            Release(chunk);
        _active.Clear();
        _ordered.Clear();
        // Card chunks keep their pooled nodes, without a LOD.
        foreach (Chunk chunk in _pool)
        {
            chunk.Lod = -1;
            if (chunk.Instance != null)
                chunk.Instance.Multimesh = null;
        }
        _gpu?.Dispose();
        _gpu = null;
        _lods.Clear();
        _lodCounts.Clear();
        _lodFractions.Clear();
        ActiveBladeCount = 0;
        Initialize();
    }

    /// <summary>Whether chunks within <see cref="ShadowCastingDistance"/> cast shadows (off to measure what the shadows cost).</summary>
    public bool CastsShadows
    {
        get => _castsShadows;
        set
        {
            _castsShadows = value;
            ForceUpdate();
        }
    }

    private bool _castsShadows = true;

    /// <summary>Set by the lit <see cref="Torch"/> with shadows: the blades (GPU-driven ones) cast its shadows within
    /// <see cref="TorchCastingDistance"/>, whatever <see cref="ShadowCastingDistance"/> says about the sun's.</summary>
    public bool TorchCasts
    {
        get => _torchCasts;
        set
        {
            if (_torchCasts == value)
                return;
            _torchCasts = value;
            ForceUpdate();
        }
    }
    private bool _torchCasts;
    /// <summary>How far from the player blades cast the torch's shadows (m).</summary>
    public const float TorchCastingDistance = 12f;

    /// <summary>How far plants cast now, for either light.</summary>
    private float CastingDistance => _torchCasts && _gpu != null ? Mathf.Max(ShadowCastingDistance, TorchCastingDistance) : ShadowCastingDistance;

    /// <summary>
    /// The near-boost fade as MSAA coverage instead of the pixel dither: the
    /// material switches to a variant of its shader compiled with
    /// <see cref="NearFadeCoverageDefine"/> (grass.gdshader), which runs in the
    /// alpha pass and costs more (docs/perf/2026-10-16-blade-alpha-to-coverage).
    /// Off until set; <see cref="AppCommands.NearFadeCoverage"/> turns it on while MSAA is on. For blades only
    /// (flower cards ignore the define).
    /// </summary>
    public bool NearFadeCoverage
    {
        get => ShaderVariants.Has(GrassMaterial?.Shader, NearFadeCoverageDefine);
        set
        {
            if (GrassMaterial?.Shader is not Shader current || value == NearFadeCoverage)
                return;
            GrassMaterial.Shader = value ? ShaderVariants.With(current, NearFadeCoverageDefine) : ShaderVariants.Without(current, NearFadeCoverageDefine);
        }
    }

    public const string NearFadeCoverageDefine = "NEAR_FADE_COVERAGE";

    private const string TuftsParam = "tufts";

    /// <summary>Whether blades grow in tufts (<c>tufts</c> in grass.gdshader, key 9); flower cards have none.</summary>
    public bool Tufts
    {
        get => MaterialValues.Value(GrassMaterial, TuftsParam).AsBool();
        set => GrassMaterial?.SetShaderParameter(TuftsParam, value);
    }

    private const string WindTurnParam = "wind_turn";

    /// <summary>Whether blades turn their face into the wind in gusts (<c>wind_turn</c> in grass_blade.gdshaderinc, key 4, off by default); flower cards don't.</summary>
    public bool WindTurn
    {
        get => MaterialValues.Value(GrassMaterial, WindTurnParam).AsBool();
        set => GrassMaterial?.SetShaderParameter(WindTurnParam, value);
    }

    /// <summary>Re-evaluates the chunks on the next frame, even if the target has not moved.</summary>
    public void ForceUpdate() => _hasUpdated = false;

    private void Initialize()
    {
        _hasUpdated = false;
        _publishedShadowDistance = float.NaN;
        var errors = ValidateSettings();
        _plantHeight = MaxPlantHeight();
        _scatterJitter = MaxScatterJitter();
        if (GrassMaterial == null)
            errors.Add("GrassMaterial is not assigned.");
        if (Target == null)
            errors.Add("Target is not assigned.");
        foreach (string error in errors)
            GD.PushError("GrassField: " + error);
        if (errors.Count > 0 || BladeCountPerChunk() == 0)
        {
            SetProcess(false);
            return;
        }
        SetProcess(true);
        _initialized = true;
        // Farthest any point of a blade gets from its root: the bend keeps the stem's
        // length (grass_bent_point), so the stem stays within its height, and the width
        // adds half of itself sideways: blade_width x 1.3 (its random) x max_widen x the
        // tallest plant's share of blade_height ^ width_follows_height (grass_blade).
        float widest = MaterialFloat("blade_width", 0.035f) * 1.3f * MaterialFloat("max_widen", 5.8f)
            * Mathf.Pow(Mathf.Max(_plantHeight / Mathf.Max(MaterialFloat("blade_height", 0.825f), 1e-3f), 1f),
                Mathf.Clamp(MaterialFloat("width_follows_height", 0.5f), 0f, 1f));
        _maxReach = _plantHeight + widest * 0.5f + ReachMargin;

        GrassMaterial!.SetShaderParameter("lod_full_distance", FullDensityDistance);
        GrassMaterial.SetShaderParameter("lod_min_fraction", MinDensityFraction);
        GrassMaterial.SetShaderParameter("max_distance", MaxDistance);
        GrassMaterial.SetShaderParameter("lod_near_multiplier", NearDensityMultiplier);
        GrassMaterial.SetShaderParameter("lod_near_fade_start", NearDensityFadeStart);
        GrassMaterial.SetShaderParameter("lod_near_fade_end", NearDensityFadeEnd);
        GrassMaterial.SetShaderParameter("instance_density", BladesPerSquareMeter * NearDensityMultiplier);
        GrassMaterial.SetShaderParameter("instance_seed", Seed);

        BuildLods();
    }

    /// <summary>Problems with the exported settings that would break streaming; empty when valid.</summary>
    public List<string> ValidateSettings()
    {
        var errors = new List<string>();
        if (!(ChunkSize > 0f))
            errors.Add($"ChunkSize must be positive (is {ChunkSize}).");
        if (!(BladesPerSquareMeter >= 0f))
            errors.Add($"BladesPerSquareMeter must not be negative (is {BladesPerSquareMeter}).");
        else if (ChunkSize > 0f && (double)BladesPerSquareMeter * NearDensityMultiplier * ChunkSize * ChunkSize > MaxBladesPerChunk)
            errors.Add($"BladesPerSquareMeter * NearDensityMultiplier * ChunkSize^2 exceeds {MaxBladesPerChunk} blades per chunk.");
        if (!(NearDensityMultiplier >= 1f))
            errors.Add($"NearDensityMultiplier must be at least 1 (is {NearDensityMultiplier}).");
        if (!(NearDensityFadeStart >= 0f))
            errors.Add($"NearDensityFadeStart must not be negative (is {NearDensityFadeStart}).");
        if (!(NearDensityFadeEnd >= NearDensityFadeStart))
            errors.Add($"NearDensityFadeEnd ({NearDensityFadeEnd}) must not be below NearDensityFadeStart ({NearDensityFadeStart}).");
        if (!(FullDensityDistance > 0f))
            errors.Add($"FullDensityDistance must be positive (is {FullDensityDistance}).");
        if (!(MinDensityFraction > 0f && MinDensityFraction <= 1f))
            errors.Add($"MinDensityFraction must be in (0, 1] (is {MinDensityFraction}).");
        if (!(MaxDistance > 0f))
            errors.Add($"MaxDistance must be positive (is {MaxDistance}).");
        if (!(UpdateDistance >= 0f))
            errors.Add($"UpdateDistance must not be negative (is {UpdateDistance}).");
        if (!(LodStep > 0f && LodStep < 1f))
            errors.Add($"LodStep must be in (0, 1) (is {LodStep}).");
        if (Shape == GrassShape.Blades)
            errors.AddRange(Tiers.Validate());
        if (Shape != GrassShape.Blades)
        {
            if (!(CardHeight > 0f))
                errors.Add($"CardHeight must be positive (is {CardHeight}).");
            if (!(CardStretch > 0f))
                errors.Add($"CardStretch must be positive (is {CardStretch}).");
            if (string.IsNullOrEmpty(CardStripsPath))
                errors.Add("CardStripsPath must be set for cards.");
        }
        return errors;
    }

    /// <summary>
    /// Tallest a plant of this field can grow (m), from its material as set up:
    /// blade height and variation (grass.gdshader) or the card height times
    /// scale_max (grass_cards.gdshader), times the height noise, dry growth and (blades) tuft height maxima.
    /// </summary>
    public float MaxPlantHeight() => Shape == GrassShape.Blades
        ? MaterialFloat("blade_height", 0.825f) * (1f + MaterialFloat("blade_height_variation", 0.35f)) * MaxHeightNoiseFactor * DryGrowth
            * (1f + 0.4f * Mathf.Clamp(MaterialFloat("clump_height", 0f), 0f, 1f))
        : CardHeight * MaterialFloat("scale_max", 1.2f) * MaxHeightNoiseFactor * DryGrowth;

    /// <summary>
    /// Farthest an instance is moved from its layout point (m): the shader caps the scatter
    /// jitter at the tunable <c>scatter_jitter_max</c> (grass_scatter in grass_common.gdshaderinc).
    /// </summary>
    public float MaxScatterJitter() => Mathf.Abs(MaterialFloat("scatter_jitter_max", 0.6f));

    // Dryness is at most 1 (meadow_dryness at its maximum).
    private float DryGrowth => 1f + Mathf.Max(MaterialFloat("dry_growth", 0.15f), 0f);

    /// <summary>A float parameter of the material, or the shader's default, or <paramref name="fallback"/>.</summary>
    public float MaterialFloat(string name, float fallback) => MaterialValues.Float(GrassMaterial, name, fallback);

    private int BladeCountPerChunk() => Mathf.CeilToInt(BladesPerSquareMeter * NearDensityMultiplier * ChunkSize * ChunkSize);

    public override void _Process(double delta)
    {
        using (FrameProfiler.Measure("Grass streaming"))
        {
            Vector3 position = Target!.GlobalPosition; // processing only runs once Initialize found it
            Vector2 moved = new(position.X - _lastUpdatePosition.X, position.Z - _lastUpdatePosition.Z);
            if (_frozen == null && (!_hasUpdated || moved.LengthSquared() >= UpdateDistance * UpdateDistance))
            {
                _lastUpdatePosition = position;
                _hasUpdated = true;
                UpdateChunks(WorldOrigin.ToWorld(position));
            }
        }
        if (_gpu != null)
        {
            using var _ = FrameProfiler.Measure("Grass GPU submit");
            SubmitGpuFrame(delta);
        }
    }

    /// <summary>Keeps chunks where they are in the world when the scene origin moves.</summary>
    private void OnOriginShifted(Vector3 shift)
    {
        foreach (Chunk chunk in _active.Values)
        {
            if (chunk.Instance != null)
                chunk.Instance.GlobalPosition -= shift;
            chunk.Position -= shift;
            chunk.Bounds.Position -= shift;
        }
        _lastUpdatePosition -= shift;
        if (_frozen != null)
        {
            // n . (p + shift) + w = n . p + (w + n . shift): the same planes in the new scene space.
            for (int i = 0; i < 6; i++)
            {
                Vector4 plane = _frozen.Planes[i];
                _frozen.Planes[i] = plane with { W = plane.W + new Vector3(plane.X, plane.Y, plane.Z).Dot(shift) };
            }
            _frozen.Eye -= shift;
            _frozen.Centre -= shift;
        }
        if (_gpu != null)
            UpdateGpuClasses();
    }

    /// <summary>
    /// Hands this frame's chunks to the GPU-driven field: those whose bounds the
    /// camera sees, and those near enough to cast shadows into view.
    /// </summary>
    private void SubmitGpuFrame(double delta)
    {
        bool visible = IsVisibleInTree();
        _gpu!.Visible = visible;
        Camera3D? camera = GetViewport()?.GetCamera3D();
        if (!visible || camera == null)
            return;
        Span<Vector4> planes = stackalloc Vector4[6];
        if (_frozen != null)
            _frozen.Planes.CopyTo(planes);
        else
            GrassGpuCulling.FrustumPlanes(camera.GetCameraProjection(), camera.GlobalTransform, planes);
        if (_frameChunks.Length < _ordered.Count)
            _frameChunks = new GrassGpuField.ChunkData[_ordered.Count + _ordered.Count / 2];
        int count = 0;
        Array.Clear(_classBounds);
        foreach (Chunk chunk in _ordered)
        {
            if (!chunk.CastsShadow && !GrassGpuCulling.Intersects(planes, chunk.Bounds))
                continue;
            int n = _lodCounts[chunk.Lod];
            _frameChunks[count++] = new GrassGpuField.ChunkData(chunk.Basis, chunk.Position, chunk.Cell, n, chunk.CastsShadow);
            for (int c = 0; c < _classBounds.Length; c++)
                if (MayHold(chunk, c))
                    _classBounds[c] += n;
        }
        // The buffers grow to what the views so far needed (all of the field only
        // when it is all in view, as from high above), never to the worst case at once.
        _gpu.EnsureCapacity(_classBounds);
        _gpu.SetSunCasters(ShadowCastingDistance > 0f);
        _gpu.AttachHzb(camera);
        Variant sun = ShaderGlobals.Get(SunDirection);
        var input = new GrassGpuField.FrameInput
        {
            Plane0 = planes[0], Plane1 = planes[1], Plane2 = planes[2], Plane3 = planes[3], Plane4 = planes[4], Plane5 = planes[5],
            Sun = sun.VariantType == Variant.Type.Vector3 ? sun.AsVector3() : Vector3.Up,
            Eye = _frozen?.Eye ?? camera.GlobalPosition,
            FrozenCentre = _frozen?.Centre,
            Tint = _frozen != null,
            Radii = CullRadii,
            CastsSunShadows = _castsShadows && ShadowCastingDistance > 0f,
            CastsTorchShadows = _castsShadows && _torchCasts,
            Origin = WorldOrigin.Offset,
            Tiers = _tiers,
            MaxPlantHeight = _plantHeight,
            MaxReach = _maxReach,
            MaxShadowLength = MaxShadowLength,
        };
        _gpu.Submit(_frameChunks.AsSpan(0, count), input, delta);
    }

    /// <summary>Longest shadow (m) a blade outside the view may cast into it (a low sun casts them longer).</summary>
    private const float MaxShadowLength = 20f;

    /// <summary>Whether a chunk may hold blades of a GPU draw class until the next update.</summary>
    private static bool MayHold(Chunk chunk, int c) =>
        GrassGpuField.ClassTier(c) >= chunk.FirstTier && GrassGpuField.ClassTier(c) <= chunk.LastTier
        && (!GrassGpuField.ClassCasts(c) || chunk.CastsShadow);

    /// <summary>After the chunks changed: which classes each may hold, and each class's culling bounds.</summary>
    private void UpdateGpuClasses()
    {
        // Blades sit up to the scatter jitter outside their chunk, and the target may
        // get up to the update distance closer before the next update.
        float margin = UpdateDistance + _scatterJitter;
        int classes = _classAabbs.Length;
        var bounds = new Aabb?[classes];
        foreach (Chunk chunk in _ordered)
        {
            (chunk.FirstTier, chunk.LastTier) = _tiers.TiersBetween(Mathf.Max(chunk.Distance - margin, 0f), chunk.FarDistance + margin, _plantHeight);
            for (int c = 0; c < classes; c++)
                if (MayHold(chunk, c))
                    bounds[c] = bounds[c] is Aabb b ? b.Merge(chunk.Bounds) : chunk.Bounds;
        }
        for (int c = 0; c < classes; c++)
            _classAabbs[c] = bounds[c] ?? new Aabb(Vector3.Zero, Vector3.One);
        _gpu!.SetBounds(_classAabbs);
    }

    private float DensityFraction(float distance) =>
        GrassLod.DensityFraction(distance, FullDensityDistance, MinDensityFraction, NearDensityMultiplier, NearDensityFadeStart, NearDensityFadeEnd);

    private void BuildLods()
    {
        int fullCount = BladeCountPerChunk();
        float[] full = GrassInstances.Generate(fullCount, ChunkSize, Seed);
        var levels = GrassLod.PlanLods(fullCount, MinDensityFraction / NearDensityMultiplier, LodStep);
        GrassInstances.SortWithinBands(full, levels.ConvertAll(l => l.Count), ChunkSize);

        foreach (var level in levels)
            _lodCounts.Add(level.Count);
        if (UsesGpu)
        {
            // Every blade's distance picks its segments; the LOD levels only set counts.
            _tiers = Tiers;
            var meshes = new Mesh[_tiers.Count];
            for (int t = 0; t < meshes.Length; t++)
            {
                ArrayMesh mesh = GrassBladeMesh.Create(_tiers.Segments[t]);
                mesh.SurfaceSetMaterial(0, GrassMaterial);
                meshes[t] = mesh;
            }
            _gpu = new GrassGpuField(GrassMaterial!, meshes, GetWorld3D().Scenario);
            _classBounds = new int[_gpu.Classes];
            _classAabbs = new Aabb[_gpu.Classes];
            _gpu.SetLayout(full);
            foreach (var level in levels)
                _lodFractions.Add(level.Fraction);
            return;
        }

        ArrayMesh cards = GrassCardMesh.Create(GrassCardMesh.LoadStrips(CardStripsPath), CardHeight, CardStretch);
        cards.SurfaceSetMaterial(0, GrassMaterial);
        foreach (var (count, fraction) in levels)
        {
            var multiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = cards,
            };
            multiMesh.InstanceCount = count;
            multiMesh.Buffer = full[..(count * GrassInstances.FloatsPerInstance)];

            _lods.Add(multiMesh);
            _lodFractions.Add(fraction);
        }
    }

    /// <param name="center">Target position in world XZ.</param>
    private void UpdateChunks(Vector2 center)
    {
        float range = MaxDistance;
        int minX = Mathf.FloorToInt((center.X - range) / ChunkSize);
        int maxX = Mathf.FloorToInt((center.X + range) / ChunkSize);
        int minZ = Mathf.FloorToInt((center.Y - range) / ChunkSize);
        int maxZ = Mathf.FloorToInt((center.Y + range) / ChunkSize);

        _wanted.Clear();
        ActiveBladeCount = 0;
        PublishShadowFade();

        for (int cz = minZ; cz <= maxZ; cz++)
        {
            for (int cx = minX; cx <= maxX; cx++)
            {
                float distance = DistanceToChunk(center, cx, cz);
                if (distance > range)
                    continue;

                var key = new Vector2I(cx, cz);
                _wanted.Add(key);

                if (!_active.TryGetValue(key, out Chunk? chunk))
                {
                    chunk = AcquireChunk();
                    PlaceChunk(chunk, key);
                    _active.Add(key, chunk);
                }
                chunk.Distance = distance;
                chunk.FarDistance = FarDistanceToChunk(center, cx, cz);

                // Be conservative by the update distance: the target may get
                // that much closer before we re-evaluate.
                int lod = SelectLod(Mathf.Max(0f, distance - UpdateDistance));
                if (lod != chunk.Lod)
                {
                    chunk.Lod = lod;
                    if (chunk.Instance != null)
                        chunk.Instance.Multimesh = _lods[lod];
                }

                // Plants fade out of the shadows by ShadowCastingDistance (shader); a chunk casts
                // while any of its plants may be nearer, until the next update.
                bool castsShadow = _castsShadows && CastingDistance > 0f && distance < CastingDistance + UpdateDistance;
                if (castsShadow != chunk.CastsShadow)
                {
                    chunk.CastsShadow = castsShadow;
                    if (chunk.Instance != null)
                        chunk.Instance.CastShadow = castsShadow
                            ? GeometryInstance3D.ShadowCastingSetting.On
                            : GeometryInstance3D.ShadowCastingSetting.Off;
                }

                ActiveBladeCount += _lodCounts[lod];
            }
        }

        _toRemove.Clear();
        foreach (var (key, chunk) in _active)
        {
            if (!_wanted.Contains(key))
            {
                Release(chunk);
                _toRemove.Add(key);
            }
        }
        foreach (var key in _toRemove)
            _active.Remove(key);

        if (_gpu != null)
        {
            _ordered.Clear();
            _ordered.AddRange(_active.Values);
            _ordered.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            UpdateGpuClasses();
        }
    }

    private float _publishedShadowDistance = float.NaN;

    /// <summary>Hands the shadow fade band to the shader when the shadow distance changed.</summary>
    private void PublishShadowFade()
    {
        float end = CastingDistance;
        if (end == _publishedShadowDistance || GrassMaterial == null)
            return;
        GrassMaterial.SetShaderParameter("shadow_fade_end", end);
        GrassMaterial.SetShaderParameter("shadow_fade_start", Mathf.Max(end - ShadowFadeLength, 0f));
        _publishedShadowDistance = end;
    }

    private int SelectLod(float distance) => GrassLod.SelectLevel(_lodFractions, DensityFraction(distance));

    private float FarDistanceToChunk(Vector2 point, int cx, int cz)
    {
        float x0 = cx * ChunkSize;
        float z0 = cz * ChunkSize;
        float dx = Mathf.Max(Mathf.Abs(x0 - point.X), Mathf.Abs(x0 + ChunkSize - point.X));
        float dz = Mathf.Max(Mathf.Abs(z0 - point.Y), Mathf.Abs(z0 + ChunkSize - point.Y));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private float DistanceToChunk(Vector2 point, int cx, int cz)
    {
        float x0 = cx * ChunkSize;
        float z0 = cz * ChunkSize;
        float dx = Mathf.Max(Mathf.Max(x0 - point.X, point.X - (x0 + ChunkSize)), 0f);
        float dz = Mathf.Max(Mathf.Max(z0 - point.Y, point.Y - (z0 + ChunkSize)), 0f);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private void Release(Chunk chunk)
    {
        if (chunk.Instance != null)
            chunk.Instance.Visible = false;
        _pool.Push(chunk);
    }

    private Chunk AcquireChunk()
    {
        if (_pool.Count > 0)
        {
            Chunk pooled = _pool.Pop();
            if (pooled.Instance != null)
                pooled.Instance.Visible = true;
            return pooled;
        }
        if (UsesGpu)
            return new Chunk();

        // A new node starts without shadows, matching CastsShadow = false.
        var instance = new MultiMeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(instance);
        return new Chunk { Instance = instance };
    }

    private void PlaceChunk(Chunk chunk, Vector2I key)
    {
        float half = ChunkSize * 0.5f;
        double worldX = key.X * (double)ChunkSize + half;
        double worldZ = key.Y * (double)ChunkSize + half;
        float centerX = (float)worldX;
        float centerZ = (float)worldZ;

        // Rotate each chunk by a multiple of 90 degrees to hide the tiling.
        int quarterTurns = (int)(WorldNoise.Hash(key.X, key.Y) * 4f);
        var basis = new Basis(Vector3.Up, quarterTurns * Mathf.Pi * 0.5f);
        chunk.Cell = key;
        chunk.Basis = basis;
        chunk.Position = WorldOrigin.ToScene(worldX, 0f, worldZ);
        MultiMeshInstance3D? instance = chunk.Instance;
        if (instance != null)
        {
            instance.GlobalTransform = new Transform3D(basis, chunk.Position);
            instance.SetInstanceShaderParameter(ChunkCell, key);
        }

        // Instances sit at y = 0 and are lifted onto the terrain in the shader,
        // so frustum culling needs explicit bounds that include the terrain.
        float minH = float.MaxValue;
        float maxH = float.MinValue;
        const int samples = 4;
        for (int z = 0; z <= samples; z++)
        {
            for (int x = 0; x <= samples; x++)
            {
                float h = WorldNoise.Height(
                    centerX + (x / (float)samples - 0.5f) * ChunkSize,
                    centerZ + (z / (float)samples - 0.5f) * ChunkSize);
                minH = Mathf.Min(minH, h);
                maxH = Mathf.Max(maxH, h);
            }
        }

        // Reach of instances beyond the chunk: scatter jitter plus a bend of up to
        // ~0.95 of the plant height (or half a card's width), at least BoundsMargin.
        float margin = Mathf.Max(BoundsMargin, _scatterJitter + _plantHeight);
        var local = new Aabb(
            new Vector3(-half - margin, minH - margin, -half - margin),
            new Vector3(ChunkSize + margin * 2f, maxH - minH + _plantHeight + margin * 2f, ChunkSize + margin * 2f));
        // Square around the centre: the quarter turns leave it as it is.
        chunk.Bounds = new Aabb(local.Position + chunk.Position, local.Size);
        if (instance != null)
            instance.CustomAabb = local;
    }
}
