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
/// density curve used here, so LOD switches are invisible.
///
/// Chunks are keyed by world cell, so the field stays put when the
/// <see cref="WorldOrigin"/> shifts; each chunk passes its cell to the shader
/// (<c>chunk_cell</c>), which seeds every instance's randoms from it.
/// </summary>
public partial class GrassField : Node3D
{
    public enum GrassShape { Blades, StarCards }

    [Export] public Node3D? Target { get; set; }
    /// <summary>grass.gdshader for blades, grass_cards.gdshader for cards.</summary>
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
    /// up to <see cref="NearDensityDistance"/> and blending back by 1.5x that distance.</summary>
    [Export(PropertyHint.Range, "1,4,or_greater")] public float NearDensityMultiplier { get; set; } = 1f;
    [Export(PropertyHint.Range, "0,16,or_greater")] public float NearDensityDistance { get; set; } = 5f;
    [Export(PropertyHint.Range, "1,500,or_greater")] public float MaxDistance { get; set; } = 180f;
    [Export(PropertyHint.Range, "0,100,or_greater")] public float ShadowCastingDistance { get; set; } = 20f;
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
        "lod_full_distance", "lod_min_fraction", "max_distance", "lod_near_multiplier", "lod_near_distance", "instance_density",
        "instance_seed",
    };

    /// <summary>Upper bound of the height noise factor (<c>HEIGHT_NOISE_MAX</c> in grass_common.gdshaderinc).</summary>
    public const float MaxHeightNoiseFactor = 1.6f;
    /// <summary>Near density boost blends out between NearDensityDistance and this multiple of it
    /// (mirrored in <c>density_fraction</c>, guarded by the GPU parity test).</summary>
    public const float NearBlendFactor = 1.5f;
    /// <summary>Plants fade out from this fraction of the draw distance to all of it
    /// (<c>FADE_START</c> in grass_common.gdshaderinc).</summary>
    public const float FadeStartFraction = 0.7f;
    /// <summary>Caps the per-chunk instance buffer (64 MB of floats at this size).</summary>
    private const int MaxBladesPerChunk = 1 << 20;

    private readonly List<MultiMesh> _lods = new();
    private float _plantHeight;
    private readonly List<float> _lodFractions = new();
    private readonly List<int> _lodSegments = new();
    private readonly Dictionary<Vector2I, Chunk> _active = new();
    private readonly Stack<MultiMeshInstance3D> _pool = new();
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
    private float Range => MaxDistance * DistanceScale;
    /// <summary>Draw distance after the detail preset.</summary>
    public float DrawDistance => Range;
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
            int span = Mathf.CeilToInt(2f * Range / ChunkSize) + 2;
            return span * span;
        }
    }

    private sealed class Chunk
    {
        public required MultiMeshInstance3D Instance;
        public int Lod = -1;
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
            Release(chunk.Instance);
        _active.Clear();
        foreach (MultiMeshInstance3D pooled in _pool)
            pooled.Multimesh = null;
        _lods.Clear();
        _lodFractions.Clear();
        _lodSegments.Clear();
        ActiveBladeCount = 0;
        Initialize();
    }

    /// <summary>Re-evaluates the chunks on the next frame, even if the target has not moved.</summary>
    public void ForceUpdate() => _hasUpdated = false;

    private void Initialize()
    {
        _hasUpdated = false;
        var errors = ValidateSettings();
        _plantHeight = MaxPlantHeight();
        if (GrassMaterial == null)
            errors.Add("GrassMaterial is not assigned.");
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
        GrassMaterial.SetShaderParameter("max_distance", Range);
        GrassMaterial.SetShaderParameter("lod_near_multiplier", NearDensityMultiplier);
        GrassMaterial.SetShaderParameter("lod_near_distance", NearDensityDistance);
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
        if (!(NearDensityDistance >= 0f))
            errors.Add($"NearDensityDistance must not be negative (is {NearDensityDistance}).");
        if (!(FullDensityDistance > 0f))
            errors.Add($"FullDensityDistance must be positive (is {FullDensityDistance}).");
        if (!(MinDensityFraction > 0f && MinDensityFraction <= 1f))
            errors.Add($"MinDensityFraction must be in (0, 1] (is {MinDensityFraction}).");
        if (!(Range > 0f))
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
    /// scale_max (grass_cards.gdshader), times the height noise and dryness maxima.
    /// </summary>
    public float MaxPlantHeight() => Shape == GrassShape.Blades
        ? MaterialFloat("blade_height", 0.825f) * (1f + MaterialFloat("blade_height_variation", 0.35f)) * MaxHeightNoiseFactor * 1.15f
        : CardHeight * MaterialFloat("scale_max", 1.2f) * MaxHeightNoiseFactor * 1.1f;

    /// <summary>A float parameter of the material, or the shader's default, or <paramref name="fallback"/>.</summary>
    public float MaterialFloat(string name, float fallback) => MaterialFloat(GrassMaterial, name, fallback);

    /// <summary>A float parameter of any material, or its shader's default, or <paramref name="fallback"/>.</summary>
    public static float MaterialFloat(ShaderMaterial? material, string name, float fallback)
    {
        Variant value = MaterialValue(material, name);
        return value.VariantType == Variant.Type.Nil ? fallback : (float)value.AsDouble();
    }

    /// <summary>A parameter of a material as it renders: its own value, else its shader's default (Nil if neither).</summary>
    public static Variant MaterialValue(ShaderMaterial? material, string name)
    {
        if (material?.Shader is not Shader shader)
            return default;
        Variant value = material.GetShaderParameter(name);
        return value.VariantType == Variant.Type.Nil ? RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name) : value;
    }

    private int BladeCountPerChunk() => Mathf.CeilToInt(Density * NearDensityMultiplier * ChunkSize * ChunkSize);

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Grass streaming");

        if (Target == null)
            return;

        Vector3 position = Target.GlobalPosition;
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
        DensityFraction(distance, FullDensityDistance, MinDensityFraction, NearDensityMultiplier, NearDensityDistance);

    /// <summary>
    /// Fraction of a chunk's instances shown at a distance. Mirrors
    /// <c>density_fraction</c> in grass_common.gdshaderinc (guarded by a GPU parity test).
    /// </summary>
    public static float DensityFraction(float distance, float fullDistance, float minFraction, float nearMultiplier, float nearDistance)
    {
        float f = fullDistance / Mathf.Max(distance, fullDistance);
        float baseFraction = Mathf.Max(f * f, minFraction);
        float near = 1f - Mathf.SmoothStep(nearDistance, nearDistance * NearBlendFactor + 1e-3f, distance);
        return baseFraction * (1f + (nearMultiplier - 1f) * near) / nearMultiplier;
    }

    /// <summary>
    /// Blade count and density fraction per LOD, finest first: the count shrinks
    /// by <paramref name="step"/> (in (0, 1)) per level, and the last level is
    /// exactly <paramref name="minFraction"/> (which must be in (0, 1]): the
    /// shader never shows fewer, and far chunks, most of the field, need no more.
    /// Empty when there are no blades.
    /// </summary>
    public static List<(int Count, float Fraction)> PlanLods(int fullCount, float minFraction, float step)
    {
        var levels = new List<(int, float)>();
        if (fullCount <= 0)
            return levels;

        float fraction = 1f;
        while (true)
        {
            levels.Add(Level(fraction));
            if (fraction * step < minFraction)
            {
                if (fraction > minFraction)
                    levels.Add(Level(minFraction));
                return levels;
            }
            fraction *= step;
        }

        (int, float) Level(float f) => (Mathf.Max(1, Mathf.CeilToInt(fullCount * f)), f);
    }

    /// <summary>
    /// Nearest distance at which <see cref="DensityFraction(float, float, float, float, float)"/>
    /// drops to <paramref name="fraction"/>: where a LOD level holding that
    /// fraction starts to be used. 0 if it already is at the viewer, -1 if it
    /// never is within <paramref name="maxDistance"/>.
    /// </summary>
    public static float LodStartDistance(float fraction, float fullDistance, float minFraction, float nearMultiplier, float nearDistance, float maxDistance)
    {
        float F(float d) => DensityFraction(d, fullDistance, minFraction, nearMultiplier, nearDistance);
        float lo = 0f, hi = maxDistance;
        if (F(lo) <= fraction)
            return 0f;
        if (F(hi) > fraction)
            return -1f;
        for (int i = 0; i < 40; i++)
        {
            float mid = (lo + hi) * 0.5f;
            if (F(mid) <= fraction)
                hi = mid;
            else
                lo = mid;
        }
        return hi;
    }

    /// <summary>
    /// Blade segments per LOD level from where each level starts (see
    /// <see cref="LodStartDistance"/>): levels never used closer than
    /// <paramref name="farDistance"/> get <paramref name="farSegments"/>, but
    /// never more than <paramref name="segments"/>.
    /// </summary>
    public static int[] PlanSegments(IReadOnlyList<float> startDistances, int segments, int farSegments, float farDistance)
    {
        int far = Mathf.Min(farSegments, segments);
        var plan = new int[startDistances.Count];
        for (int i = 0; i < plan.Length; i++)
            plan[i] = startDistances[i] < 0f || startDistances[i] >= farDistance ? far : segments;
        return plan;
    }

    private void BuildLods()
    {
        int fullCount = BladeCountPerChunk();
        float[] full = GenerateInstanceBuffer(fullCount);
        var levels = PlanLods(fullCount, MinDensityFraction / NearDensityMultiplier, LodStep);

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
            var starts = levels.ConvertAll(l => LodStartDistance(l.Fraction, FullDensityDistance, MinDensityFraction, NearDensityMultiplier, NearDensityDistance, Range));
            _lodSegments.AddRange(PlanSegments(starts, BladeSegments, FarBladeSegments, FarBladeDistance));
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
            multiMesh.Buffer = full[..(count * FloatsPerInstance)];

            _lods.Add(multiMesh);
            _lodFractions.Add(fraction);
        }
    }

    private const int FloatsPerInstance = 16; // 3x4 transform + 4 custom floats

    /// <summary>
    /// Points from the R2 low-discrepancy sequence (every prefix is evenly
    /// spread) with a little jitter, centred on the chunk origin.
    /// </summary>
    private float[] GenerateInstanceBuffer(int count)
    {
        const float a1 = 0.7548776662f;
        const float a2 = 0.5698402910f;
        var rng = new RandomNumberGenerator { Seed = (ulong)Seed };
        float jitter = 0.35f / Mathf.Sqrt(count);

        var buffer = new float[count * FloatsPerInstance];
        for (int i = 0; i < count; i++)
        {
            float u = Mathf.PosMod(0.5f + a1 * i + rng.RandfRange(-jitter, jitter), 1f);
            float v = Mathf.PosMod(0.5f + a2 * i + rng.RandfRange(-jitter, jitter), 1f);

            int o = i * FloatsPerInstance;
            // Row-major 3x4 transform: identity basis, origin in the last column.
            buffer[o + 0] = 1f;
            buffer[o + 3] = (u - 0.5f) * ChunkSize;
            buffer[o + 5] = 1f;
            buffer[o + 10] = 1f;
            buffer[o + 11] = (v - 0.5f) * ChunkSize;
            // Custom data: r = density rank.
            buffer[o + 12] = (float)i / count;
        }
        return buffer;
    }

    /// <param name="center">Target position in world XZ.</param>
    private void UpdateChunks(Vector2 center)
    {
        float range = Range;
        int minX = Mathf.FloorToInt((center.X - range) / ChunkSize);
        int maxX = Mathf.FloorToInt((center.X + range) / ChunkSize);
        int minZ = Mathf.FloorToInt((center.Y - range) / ChunkSize);
        int maxZ = Mathf.FloorToInt((center.Y + range) / ChunkSize);

        _wanted.Clear();
        ActiveBladeCount = 0;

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
                    chunk = new Chunk { Instance = AcquireInstance() };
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

                chunk.Instance.CastShadow = distance < ShadowDistance
                    ? GeometryInstance3D.ShadowCastingSetting.On
                    : GeometryInstance3D.ShadowCastingSetting.Off;

                ActiveBladeCount += _lods[lod].InstanceCount;
            }
        }

        _toRemove.Clear();
        foreach (var (key, chunk) in _active)
        {
            if (!_wanted.Contains(key))
            {
                Release(chunk.Instance);
                _toRemove.Add(key);
            }
        }
        foreach (var key in _toRemove)
            _active.Remove(key);
    }

    private int SelectLod(float distance)
    {
        float required = DensityFraction(distance);
        // Coarsest level that still contains every blade the shader may show.
        for (int i = _lodFractions.Count - 1; i >= 0; i--)
        {
            if (_lodFractions[i] >= required)
                return i;
        }
        return 0;
    }

    private float DistanceToChunk(Vector2 point, int cx, int cz)
    {
        float x0 = cx * ChunkSize;
        float z0 = cz * ChunkSize;
        float dx = Mathf.Max(Mathf.Max(x0 - point.X, point.X - (x0 + ChunkSize)), 0f);
        float dz = Mathf.Max(Mathf.Max(z0 - point.Y, point.Y - (z0 + ChunkSize)), 0f);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private void Release(MultiMeshInstance3D instance)
    {
        instance.Visible = false;
        _pool.Push(instance);
    }

    private MultiMeshInstance3D AcquireInstance()
    {
        if (_pool.Count > 0)
        {
            var pooled = _pool.Pop();
            pooled.Visible = true;
            return pooled;
        }

        var instance = new MultiMeshInstance3D();
        AddChild(instance);
        return instance;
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
        instance.SetInstanceShaderParameter("chunk_cell", key);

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

        // Reach of instances beyond the chunk: scatter jitter (0.6 m) plus a bend of
        // up to ~0.95 of the plant height (or half a card's width), at least BoundsMargin.
        float margin = Mathf.Max(BoundsMargin, 0.6f + _plantHeight);
        instance.CustomAabb = new Aabb(
            new Vector3(-half - margin, minH - margin, -half - margin),
            new Vector3(ChunkSize + margin * 2f, maxH - minH + _plantHeight + margin * 2f, ChunkSize + margin * 2f));
    }
}
