using Godot;

namespace Meadow;

/// <summary>
/// Soft sun shadows of the grass canopy, without casting a shadow from every
/// blade. A point under the canopy should get
/// <c>sun × shadow × (1 − Factor × canopy shadow)</c>, but Godot gives a
/// light one shadow map and no way to weight a second. Light adds up, so
/// this node splits the sun in two with the same direction:
///
/// - the <see cref="Sun"/> keeps (1 − Factor) of the energy and casts shadows
///   from everything except the canopy;
/// - this light, a child of the sun, gets Factor of it and casts shadows from
///   the canopy and the ground (hills still shadow hills).
///
/// The canopy is a shadow-only copy of the terrain grid near the player on
/// <see cref="CasterLayer"/>, lifted to the canopy height in terrain.gdshader
/// (instance uniform <c>canopy_caster</c>).
///
/// With <see cref="DepthShadow"/> (the default) there is no second sun: the
/// plants' and the ground's light() dim the direct sun by the depth below
/// the canopy top (canopy_light.gdshaderinc, global <c>canopy_sun_shadow</c>),
/// with no shadow map, so no range and no edge
/// (docs/canopy-shadow-edge.md, section 4).
///
/// This node owns the sunlight: the lighting presets set the total through
/// <see cref="TotalEnergy"/> and <see cref="SunColor"/>, never the sun's
/// own energy, and every setter pushes the split at once (no polling).
/// </summary>
public partial class CanopyShadow : DirectionalLight3D
{
    [Export] public DirectionalLight3D Sun { get; set; } = null!;
    [Export] public Terrain Terrain { get; set; } = null!;

    /// <summary>Share of the sunlight the canopy's shadow takes away.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float Factor
    {
        get => _factor;
        set
        {
            _factor = value;
            Apply();
        }
    }

    [Export] public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            Apply();
        }
    }

    /// <summary>
    /// The canopy's shadow from its depth in the shaders' light() instead of
    /// a second sun with a shadow map (see the class summary).
    /// </summary>
    [Export] public bool DepthShadow
    {
        get => _depthShadow;
        set
        {
            _depthShadow = value;
            Apply();
        }
    }

    /// <summary>
    /// One shadow cascade over the whole range instead of two. With two, the
    /// far cascade's texels (and Godot's bias, which scales with them) are about
    /// ten times larger and swallow the ~0.5 m gap between the canopy and the
    /// ground: the shadow ends in a line about a tenth of the range away
    /// (docs/canopy-shadow-edge.md).
    /// </summary>
    [Export] public bool SingleCascade
    {
        get => _singleCascade;
        set
        {
            _singleCascade = value;
            DirectionalShadowMode = value ? ShadowMode.Orthogonal : ShadowMode.Parallel2Splits;
        }
    }

    /// <summary>
    /// Distance from the player (m) where the canopy caster has sunk back to the
    /// ground (terrain.gdshader <c>canopy_shadow_end</c>); this light's shadows
    /// reach 5 m beyond, and the caster mesh is sized to reach it.
    /// </summary>
    [Export(PropertyHint.Range, "0,100,0.5")] public float FadeEnd
    {
        get => _fadeEnd;
        set
        {
            _fadeEnd = value;
            ApplyFadeEnd();
        }
    }

    /// <summary>Energy of the whole sun, split between the <see cref="Sun"/> and this light.</summary>
    public float TotalEnergy
    {
        get => _split ? _totalEnergy : Sun.LightEnergy;
        set
        {
            _totalEnergy = value;
            if (_split)
                Apply();
            else
                Sun.LightEnergy = value;
        }
    }

    /// <summary>Colour of the sun, for both lights.</summary>
    public Color SunColor
    {
        get => Sun.LightColor;
        set
        {
            LightColor = value;
            Sun.LightColor = value;
        }
    }

    /// <summary>Render layer (1-based) of the canopy caster; only this light casts shadows from it.</summary>
    public const int CasterLayer = 20;
    private const uint CasterBit = 1u << (CasterLayer - 1);

    private const float ShadowBeyondFade = 5f;
    private const string CanopySunShadow = "canopy_sun_shadow";

    private float _factor = 0.75f;
    private bool _enabled = true;
    private bool _depthShadow = true;
    private float _fadeEnd = 100f;
    private bool _singleCascade = true;
    private MeshInstance3D? _caster;
    private float _totalEnergy;
    /// <summary>The sun is split (from <see cref="_Ready"/> until the node leaves the tree).</summary>
    private bool _split;

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        Sun.ShadowCasterMask &= ~CasterBit;
        ShadowCasterMask = 1u | CasterBit; // the default layer (ground, flowers) and the canopy
        ShadowEnabled = true;
        LightColor = Sun.LightColor;
        ShadowBlur = Sun.ShadowBlur;

        SingleCascade = _singleCascade;
        _caster = new MeshInstance3D
        {
            Name = "CanopyCaster",
            Layers = CasterBit,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
        };
        _caster.SetInstanceShaderParameter("canopy_caster", true);
        Terrain.AddChild(_caster); // follows the terrain's snapped grid

        // The sun as authored is the whole sun (SceneSettings captures golden
        // hour through TotalEnergy).
        _totalEnergy = Sun.LightEnergy;
        _split = true;
        ApplyFadeEnd();
        Apply();
    }

    public override void _ExitTree()
    {
        // Leave the sun whole (the scene's resources outlive it).
        if (_split && IsInstanceValid(Sun))
            Sun.LightEnergy = _totalEnergy;
        ShaderGlobals.Reset(CanopySunShadow);
        _split = false;
    }

    private void Apply()
    {
        if (!_split)
            return;
        float share = _enabled ? Mathf.Clamp(_factor, 0f, 1f) : 0f;
        bool secondSun = _enabled && !_depthShadow;
        Visible = secondSun;
        if (_caster != null)
            _caster.Visible = secondSun;
        float sunShare = secondSun ? share : 0f;
        LightEnergy = _totalEnergy * sunShare;
        Sun.LightEnergy = _totalEnergy * (1f - sunShare);
        ShaderGlobals.Set(CanopySunShadow, secondSun ? 0f : share);
    }

    private void ApplyFadeEnd()
    {
        if (!_split)
            return;
        Terrain.TerrainMaterial.SetShaderParameter("canopy_shadow_end", _fadeEnd);
        // Shadows only as far as the canopy reaches.
        DirectionalShadowMaxDistance = _fadeEnd + ShadowBeyondFade;
        ResizeCaster();
    }

    /// <summary>
    /// Sizes the caster grid to reach <see cref="FadeEnd"/> in every direction,
    /// where it has sunk back to the ground, so its edge never shows.
    /// </summary>
    private void ResizeCaster()
    {
        if (_caster == null)
            return;
        int cells = CasterCells(_fadeEnd, Terrain.GridStep);
        if (_caster.Mesh is PlaneMesh current && current.SubdivideWidth == cells - 1)
            return;
        float half = cells * Terrain.GridStep * 0.5f;
        PlaneMesh mesh = Terrain.CreateMesh(2f * half, cells);
        mesh.Material = Terrain.TerrainMaterial;
        _caster.Mesh = mesh;
        // Lifted in the shader: bounds must include the canopy.
        _caster.CustomAabb = new Aabb(new Vector3(-half, -100f, -half), new Vector3(2f * half, 200f, 2f * half));
    }

    /// <summary>
    /// Cells per side of a caster grid that reaches <paramref name="fadeEnd"/>
    /// metres from the player in every direction. The grid follows the
    /// terrain's snapping, so its centre is up to a step from the player; the
    /// count is even so its vertices fall on the terrain's grid nodes.
    /// </summary>
    public static int CasterCells(float fadeEnd, float gridStep) =>
        2 * Mathf.Max(1, Mathf.CeilToInt((Mathf.Max(fadeEnd, 0f) + gridStep) / gridStep));
}
