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

    [ExportGroup("Layout")]
    [Export(PropertyHint.Range, "1,64,or_greater")] public float ChunkSize { get; set; } = 12f;
    /// <summary>Instances (blades, or whole cards) per square metre; 0 disables the grass.</summary>
    [Export(PropertyHint.Range, "0,200,or_greater")] public float BladesPerSquareMeter { get; set; } = 44f;
    [Export(PropertyHint.Range, "2,8")] public int BladeSegments { get; set; } = 5;
    /// <summary>Segments of blades in LOD levels never used closer than <see cref="FarBladeDistance"/>:
    /// far blades are a few pixels tall, so their bend needs fewer vertices.</summary>
    [Export(PropertyHint.Range, "1,8")] public int FarBladeSegments { get; set; } = 2;
    [Export(PropertyHint.Range, "0,200,or_greater")] public float FarBladeDistance { get; set; } = 25f;
    /// <summary>Strip atlas metadata for cards (from tools/build_plant_cards.py).</summary>
    [Export(PropertyHint.File, "*.json")] public string CardStripsPath { get; set; } = "";
    [Export(PropertyHint.Range, "0.1,2,or_greater")] public float CardHeight { get; set; } = 1.2f;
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
    [Export(PropertyHint.Range, "0,32,or_greater")] public float NearDensityFadeStart { get; set; } = 5f;
    /// <summary>A long fade hides the boost thinning out; a short one shows grass growing in as you walk.</summary>
    [Export(PropertyHint.Range, "0,32,or_greater")] public float NearDensityFadeEnd { get; set; } = 10f;
    [Export(PropertyHint.Range, "1,500,or_greater")] public float MaxDistance { get; set; } = 180f;
    /// <summary>Chunks whose nearest point is closer cast shadows, so it acts in steps of
    /// <see cref="ChunkSize"/>. Further out, grass shadows on grass don't show
    /// (docs/perf/2026-10-14-grass-shadow-distance).</summary>
    [Export(PropertyHint.Range, "0,100,or_greater")] public float ShadowCastingDistance { get; set; } = 20f;
    /// <summary>Over this distance before <see cref="ShadowDistance"/> plants stop casting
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
    private float _plantHeight;
    private float _scatterJitter;
    private readonly List<float> _lodFractions = new();
    private readonly List<int> _lodSegments = new();
    private readonly Dictionary<Vector2I, Chunk> _active = new();
    // Released chunks keep their node, LOD and shadow setting: a chunk streamed in at
    // the edge usually takes over one that left at the same LOD, so nothing changes.
    private readonly Stack<Chunk> _pool = new();
    private readonly HashSet<Vector2I> _wanted = new();
    private readonly List<Vector2I> _toRemove = new();

    private Vector3 _lastUpdatePosition;
    private bool _hasUpdated;

    public int ActiveChunkCount => _active.Count;
    public long ActiveBladeCount { get; private set; }

    /// <summary>Detail multipliers (see <see cref="SetDetail"/>) on top of the exported values.</summary>
    public float DensityScale { get; private set; } = 1f;
    public float DistanceScale { get; private set; } = 1f;
    public float ShadowScale { get; private set; } = 1f;

    private float Density => BladesPerSquareMeter * DensityScale;
    /// <summary>Draw distance after the detail preset.</summary>
    public float DrawDistance => MaxDistance * DistanceScale;
    /// <summary>Distance (to a chunk's nearest point) up to which chunks cast shadows, after the detail preset.</summary>
    public float ShadowDistance => ShadowCastingDistance * ShadowScale;

    /// <summary>Instance fraction of each LOD level, finest first.</summary>
    public IReadOnlyList<float> LodFractions => _lodFractions;
    /// <summary>Blade segments of each LOD level, finest first (empty for cards).</summary>
    public IReadOnlyList<int> LodSegments => _lodSegments;

    /// <summary>World cells of the streamed chunks, for tests and diagnostics.</summary>
    public IEnumerable<Vector2I> ActiveCells => _active.Keys;

    /// <summary>Scene node of an active chunk, or null.</summary>
    public MultiMeshInstance3D? ChunkInstance(Vector2I cell) => _active.TryGetValue(cell, out Chunk? chunk) ? chunk.Instance : null;

    /// <summary>Upper bound on <see cref="ActiveChunkCount"/> for the current settings.</summary>
    public int MaxChunkCount
    {
        get
        {
            int span = Mathf.CeilToInt(2f * DrawDistance / ChunkSize) + 2;
            return span * span;
        }
    }

    /// <summary>A chunk node and the settings last given to it; the node is only touched
    /// when one changes (each setter is a rendering server call, and a new MultiMesh
    /// rebuilds the instance there).</summary>
    private sealed class Chunk
    {
        public required MultiMeshInstance3D Instance;
        public int Lod = -1;
        public bool CastsShadow;
    }

    public override void _EnterTree() => WorldOrigin.Shifted += OnOriginShifted;

    public override void _ExitTree() => WorldOrigin.Shifted -= OnOriginShifted;

    public override void _Ready() => Initialize();

    /// <summary>
    /// Scales density, draw distance and shadow distance relative to the
    /// exported values (detail presets), and rebuilds the field.
    /// </summary>
    public void SetDetail(float densityScale, float distanceScale, float shadowScale)
    {
        DensityScale = densityScale;
        DistanceScale = distanceScale;
        ShadowScale = shadowScale;
        if (IsInsideTree())
            Rebuild();
    }

    /// <summary>Drops every chunk and LOD and builds them again from the current settings.</summary>
    public void Rebuild()
    {
        foreach (Chunk chunk in _active.Values)
            Release(chunk);
        _active.Clear();
        foreach (Chunk pooled in _pool)
        {
            pooled.Instance.Multimesh = null;
            pooled.Lod = -1;
        }
        _lods.Clear();
        _lodFractions.Clear();
        _lodSegments.Clear();
        ActiveBladeCount = 0;
        Initialize();
    }

    /// <summary>Whether chunks within <see cref="ShadowDistance"/> cast shadows (off to measure what the shadows cost).</summary>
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
            Shader baseShader = ShaderVariants.BaseOf(current);
            GrassMaterial.Shader = value ? ShaderVariants.With(baseShader, NearFadeCoverageDefine) : baseShader;
        }
    }

    public const string NearFadeCoverageDefine = "NEAR_FADE_COVERAGE";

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

        GrassMaterial!.SetShaderParameter("lod_full_distance", FullDensityDistance);
        GrassMaterial.SetShaderParameter("lod_min_fraction", MinDensityFraction);
        GrassMaterial.SetShaderParameter("max_distance", DrawDistance);
        GrassMaterial.SetShaderParameter("lod_near_multiplier", NearDensityMultiplier);
        GrassMaterial.SetShaderParameter("lod_near_fade_start", NearDensityFadeStart);
        GrassMaterial.SetShaderParameter("lod_near_fade_end", NearDensityFadeEnd);
        GrassMaterial.SetShaderParameter("instance_density", Density * NearDensityMultiplier);
        GrassMaterial.SetShaderParameter("instance_seed", Seed);

        BuildLods();
    }

    /// <summary>Problems with the exported settings that would break streaming; empty when valid.</summary>
    public List<string> ValidateSettings()
    {
        var errors = new List<string>();
        if (!(ChunkSize > 0f))
            errors.Add($"ChunkSize must be positive (is {ChunkSize}).");
        if (!(Density >= 0f))
            errors.Add($"BladesPerSquareMeter must not be negative (is {BladesPerSquareMeter}, detail x{DensityScale}).");
        else if (ChunkSize > 0f && (double)Density * NearDensityMultiplier * ChunkSize * ChunkSize > MaxBladesPerChunk)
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
        if (!(DrawDistance > 0f))
            errors.Add($"MaxDistance must be positive (is {MaxDistance}, detail x{DistanceScale}).");
        if (!(UpdateDistance >= 0f))
            errors.Add($"UpdateDistance must not be negative (is {UpdateDistance}).");
        if (!(LodStep > 0f && LodStep < 1f))
            errors.Add($"LodStep must be in (0, 1) (is {LodStep}).");
        if (FarBladeSegments < 1)
            errors.Add($"FarBladeSegments must be at least 1 (is {FarBladeSegments}).");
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

    private int BladeCountPerChunk() => Mathf.CeilToInt(Density * NearDensityMultiplier * ChunkSize * ChunkSize);

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Grass streaming");

        Vector3 position = Target!.GlobalPosition; // processing only runs once Initialize found it
        Vector2 moved = new(position.X - _lastUpdatePosition.X, position.Z - _lastUpdatePosition.Z);
        if (_hasUpdated && moved.LengthSquared() < UpdateDistance * UpdateDistance)
            return;

        _lastUpdatePosition = position;
        _hasUpdated = true;
        UpdateChunks(WorldOrigin.ToWorld(position));
    }

    /// <summary>Keeps chunks where they are in the world when the scene origin moves.</summary>
    private void OnOriginShifted(Vector3 shift)
    {
        foreach (Chunk chunk in _active.Values)
            chunk.Instance.GlobalPosition -= shift;
        _lastUpdatePosition -= shift;
    }

    private float DensityFraction(float distance) =>
        GrassLod.DensityFraction(distance, FullDensityDistance, MinDensityFraction, NearDensityMultiplier, NearDensityFadeStart, NearDensityFadeEnd);

    private void BuildLods()
    {
        int fullCount = BladeCountPerChunk();
        float[] full = GrassInstances.Generate(fullCount, ChunkSize, Seed);
        var levels = GrassLod.PlanLods(fullCount, MinDensityFraction / NearDensityMultiplier, LodStep);
        GrassInstances.SortWithinBands(full, levels.ConvertAll(l => l.Count), ChunkSize);

        Func<int, Mesh> meshOf;
        if (Shape == GrassShape.StarCards)
        {
            ArrayMesh cards = GrassCardMesh.Create(GrassCardMesh.LoadStrips(CardStripsPath), CardHeight, CardStretch);
            cards.SurfaceSetMaterial(0, GrassMaterial);
            meshOf = _ => cards;
        }
        else
        {
            // SelectLod never uses a level before its start distance (it subtracts the update margin).
            var starts = levels.ConvertAll(l => GrassLod.StartDistance(l.Fraction, FullDensityDistance, MinDensityFraction, NearDensityMultiplier, NearDensityFadeStart, NearDensityFadeEnd, DrawDistance));
            _lodSegments.AddRange(GrassLod.PlanSegments(starts, BladeSegments, FarBladeSegments, FarBladeDistance));
            var meshes = new Dictionary<int, Mesh>();
            meshOf = level =>
            {
                int segments = _lodSegments[level];
                if (!meshes.TryGetValue(segments, out Mesh? mesh))
                {
                    ArrayMesh blade = GrassBladeMesh.Create(segments);
                    blade.SurfaceSetMaterial(0, GrassMaterial);
                    meshes[segments] = mesh = blade;
                }
                return mesh;
            };
        }

        for (int level = 0; level < levels.Count; level++)
        {
            var (count, fraction) = levels[level];
            var multiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = meshOf(level),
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
        float range = DrawDistance;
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
                    PlaceChunk(chunk.Instance, key);
                    _active.Add(key, chunk);
                }

                // Be conservative by the update distance: the target may get
                // that much closer before we re-evaluate.
                int lod = SelectLod(Mathf.Max(0f, distance - UpdateDistance));
                if (lod != chunk.Lod)
                {
                    chunk.Lod = lod;
                    chunk.Instance.Multimesh = _lods[lod];
                }

                // Plants fade out of the shadows by ShadowDistance (shader); a chunk casts
                // while any of its plants may be nearer, until the next update.
                bool castsShadow = _castsShadows && ShadowDistance > 0f && distance < ShadowDistance + UpdateDistance;
                if (castsShadow != chunk.CastsShadow)
                {
                    chunk.CastsShadow = castsShadow;
                    chunk.Instance.CastShadow = castsShadow
                        ? GeometryInstance3D.ShadowCastingSetting.On
                        : GeometryInstance3D.ShadowCastingSetting.Off;
                }

                ActiveBladeCount += _lods[lod].InstanceCount;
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
    }

    private float _publishedShadowDistance = float.NaN;

    /// <summary>Hands the shadow fade band to the shader when the shadow distance changed.</summary>
    private void PublishShadowFade()
    {
        float end = ShadowDistance;
        if (end == _publishedShadowDistance || GrassMaterial == null)
            return;
        GrassMaterial.SetShaderParameter("shadow_fade_end", end);
        GrassMaterial.SetShaderParameter("shadow_fade_start", Mathf.Max(end - ShadowFadeLength, 0f));
        _publishedShadowDistance = end;
    }

    private int SelectLod(float distance) => GrassLod.SelectLevel(_lodFractions, DensityFraction(distance));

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
        chunk.Instance.Visible = false;
        _pool.Push(chunk);
    }

    private Chunk AcquireChunk()
    {
        if (_pool.Count > 0)
        {
            Chunk pooled = _pool.Pop();
            pooled.Instance.Visible = true;
            return pooled;
        }

        // A new node starts without shadows, matching CastsShadow = false.
        var instance = new MultiMeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(instance);
        return new Chunk { Instance = instance };
    }

    private void PlaceChunk(MultiMeshInstance3D instance, Vector2I key)
    {
        float half = ChunkSize * 0.5f;
        double worldX = key.X * (double)ChunkSize + half;
        double worldZ = key.Y * (double)ChunkSize + half;
        float centerX = (float)worldX;
        float centerZ = (float)worldZ;

        // Rotate each chunk by a multiple of 90 degrees to hide the tiling.
        int quarterTurns = (int)(WorldNoise.Hash(key.X, key.Y) * 4f);
        var basis = new Basis(Vector3.Up, quarterTurns * Mathf.Pi * 0.5f);
        instance.GlobalTransform = new Transform3D(basis, WorldOrigin.ToScene(worldX, 0f, worldZ));
        instance.SetInstanceShaderParameter(ChunkCell, key);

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
        instance.CustomAabb = new Aabb(
            new Vector3(-half - margin, minH - margin, -half - margin),
            new Vector3(ChunkSize + margin * 2f, maxH - minH + _plantHeight + margin * 2f, ChunkSize + margin * 2f));
    }
}
