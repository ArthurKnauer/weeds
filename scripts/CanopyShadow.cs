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
/// This node owns the sunlight: the lighting presets set the total through
/// <see cref="TotalEnergy"/> and <see cref="SunColor"/>, never the sun's
/// own energy, and every setter pushes the split at once (no polling).
/// </summary>
public partial class CanopyShadow : DirectionalLight3D
{
    [Export] public DirectionalLight3D? Sun { get; set; }
    [Export] public Terrain? Terrain { get; set; }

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
    /// Distance from the player (m) where the canopy caster has sunk back to the
    /// ground (terrain.gdshader <c>canopy_shadow_end</c>); this light's shadows
    /// reach 5 m beyond.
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
        get => _split ? _totalEnergy : Sun?.LightEnergy ?? 0f;
        set
        {
            _totalEnergy = value;
            if (_split)
                Apply();
            else if (Sun != null)
                Sun.LightEnergy = value;
        }
    }

    /// <summary>Colour of the sun, for both lights.</summary>
    public Color SunColor
    {
        get => Sun?.LightColor ?? LightColor;
        set
        {
            LightColor = value;
            if (Sun != null)
                Sun.LightColor = value;
        }
    }

    /// <summary>Render layer (1-based) of the canopy caster; only this light casts shadows from it.</summary>
    public const int CasterLayer = 20;
    private const uint CasterBit = 1u << (CasterLayer - 1);

    /// <summary>Cells of the caster grid per side; with the terrain's 3 m step, 84 m across.</summary>
    private const int CasterCells = 28;

    private const float ShadowBeyondFade = 5f;

    private float _factor = 0.75f;
    private bool _enabled = true;
    private float _fadeEnd = 35f;
    private MeshInstance3D? _caster;
    private float _totalEnergy;
    /// <summary>The sun is split (from <see cref="_Ready"/> until the node leaves the tree).</summary>
    private bool _split;

    public override void _Ready()
    {
        if (Sun == null || Terrain?.TerrainMaterial == null)
        {
            GD.PushError("CanopyShadow: needs the Sun and a Terrain with its material.");
            return;
        }
        Sun.ShadowCasterMask &= ~CasterBit;
        ShadowCasterMask = 1u | CasterBit; // the default layer (ground, flowers) and the canopy
        ShadowEnabled = true;
        LightColor = Sun.LightColor;
        ShadowBlur = Sun.ShadowBlur;

        PlaneMesh mesh = Terrain.CreateMesh(CasterCells * Terrain.GridStep, CasterCells);
        mesh.Material = Terrain.TerrainMaterial;
        _caster = new MeshInstance3D
        {
            Name = "CanopyCaster",
            Mesh = mesh,
            Layers = CasterBit,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
            // Lifted in the shader: bounds must include the canopy.
            CustomAabb = new Aabb(new Vector3(-60f, -100f, -60f), new Vector3(120f, 200f, 120f)),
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
        if (_split && Sun != null && IsInstanceValid(Sun))
            Sun.LightEnergy = _totalEnergy;
        _split = false;
    }

    private void Apply()
    {
        if (!_split || Sun == null)
            return;
        float share = _enabled ? Mathf.Clamp(_factor, 0f, 1f) : 0f;
        Visible = _enabled;
        if (_caster != null)
            _caster.Visible = _enabled;
        LightEnergy = _totalEnergy * share;
        Sun.LightEnergy = _totalEnergy * (1f - share);
    }

    private void ApplyFadeEnd()
    {
        if (!_split)
            return;
        Terrain?.TerrainMaterial?.SetShaderParameter("canopy_shadow_end", _fadeEnd);
        // Shadows only as far as the canopy reaches.
        DirectionalShadowMaxDistance = _fadeEnd + ShadowBeyondFade;
    }
}
