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
/// (instance uniform <c>canopy_caster</c>). Lighting presets keep setting
/// the sun: when its energy changes from outside, that becomes the total.
/// </summary>
public partial class CanopyShadow : DirectionalLight3D
{
    [Export] public DirectionalLight3D? Sun { get; set; }
    [Export] public Terrain? Terrain { get; set; }

    /// <summary>Share of the sunlight the canopy's shadow takes away.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float Factor { get; set; } = 0.75f;

    [Export] public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            if (IsNodeReady() && !float.IsNaN(_sunEnergySet))
                Apply();
        }
    }

    /// <summary>Render layer (1-based) of the canopy caster; only this light casts shadows from it.</summary>
    public const int CasterLayer = 20;
    private const uint CasterBit = 1u << (CasterLayer - 1);

    /// <summary>Cells of the caster grid per side; with the terrain's 3 m step, 84 m across.</summary>
    private const int CasterCells = 28;

    private bool _enabled = true;
    private MeshInstance3D? _caster;
    private float _totalEnergy;
    private float _sunEnergySet = float.NaN;

    public override void _Ready()
    {
        if (Sun == null || Terrain?.TerrainMaterial == null)
        {
            GD.PushError("CanopyShadow: needs the Sun and a Terrain with its material.");
            SetProcess(false);
            return;
        }
        Sun.ShadowCasterMask &= ~CasterBit;
        ShadowCasterMask = 1u | CasterBit; // the default layer (ground, flowers) and the canopy
        ShadowEnabled = true;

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
        // The split starts on the first frame: SceneSettings captures golden hour
        // from the whole sun in its _Ready, after this one.
        Visible = false;
        _caster.Visible = false;
    }

    public override void _ExitTree()
    {
        // Leave the sun whole (the scene's resources outlive it).
        if (Sun != null && IsInstanceValid(Sun) && !float.IsNaN(_sunEnergySet))
            Sun.LightEnergy = _totalEnergy;
    }

    public override void _Process(double delta)
    {
        if (Sun == null)
            return;
        // First frame, or a lighting preset set the sun: that is the new total.
        if (float.IsNaN(_sunEnergySet) || !Mathf.IsEqualApprox(Sun.LightEnergy, _sunEnergySet))
            _totalEnergy = Sun.LightEnergy;
        LightColor = Sun.LightColor;
        ShadowBlur = Sun.ShadowBlur;
        // Shadows only as far as the canopy reaches.
        float end = (float)MaterialValues.Float(Terrain?.TerrainMaterial, "canopy_shadow_end", 35f);
        DirectionalShadowMaxDistance = end + 5f;
        Apply();
    }

    private void Apply()
    {
        if (Sun == null)
            return;
        float share = _enabled ? Mathf.Clamp(Factor, 0f, 1f) : 0f;
        Visible = _enabled;
        if (_caster != null)
            _caster.Visible = _enabled;
        LightEnergy = _totalEnergy * share;
        Sun.LightEnergy = _sunEnergySet = _totalEnergy * (1f - share);
    }
}
