using Godot;

namespace Meadow;

/// <summary>
/// Runs the canopy simulation near the player (shaders/canopy_sim.gdshader;
/// background: docs/wind-research.md, R3). Two half-float SubViewports take
/// turns: each frame one steps the state the other finished last frame. The
/// grass, flower and terrain materials get both states and read the one
/// <c>canopy_sim.y</c> names, always last frame's, so the order in which
/// Godot renders the viewports does not matter. Key 3 toggles it
/// (<see cref="AppCommands"/>); off, the plants follow the wind field directly.
/// </summary>
public partial class CanopySim : Node
{
    /// <summary>CANOPY_SIM_CELL: metres per cell.</summary>
    public const float CellSize = 0.25f;
    /// <summary>CANOPY_SIM_SIZE: cells along each side of the window.</summary>
    public const int GridSize = 256;
    /// <summary>Longest step simulated per frame: the coupled springs are stable
    /// up to it; a slower frame slows the canopy down instead.</summary>
    public const float MaxStep = 1f / 30f;

    [Export] public WindController Wind { get; set; } = null!;
    /// <summary>The window follows it (the player).</summary>
    [Export] public Node3D Target { get; set; } = null!;
    [Export] public GrassField Grass { get; set; } = null!;
    [Export] public GrassField Flowers { get; set; } = null!;
    [Export] public Terrain Terrain { get; set; } = null!;
    [Export] public Shader SimShader { get; set; } = null!;

    [Export] public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            _restart = true;
            if (!value)
                RenderingServer.GlobalShaderParameterSet(StateGlobal, Vector2.Zero);
        }
    }

    /// <summary>1: critically damped, no overshoot; lower: the canopy swings back past its rest.
    /// Single wheat shoots measure 0.08 (Berry et al.); leaves and neighbours add some.</summary>
    [Export(PropertyHint.Range, "0.05,1.5,0.01")] public float DampingRatio { get; set; } = 0.15f;
    /// <summary>Speed (m/s) at which waves pass from plant to plant. The step stays
    /// stable up to about 0.7 x CellSize / MaxStep = 5 m/s.</summary>
    [Export(PropertyHint.Range, "0,4,0.05")] public float CouplingSpeed { get; set; } = 1f;

    private static readonly StringName StateGlobal = "canopy_sim";
    private static readonly StringName WindowOrigin = "window_origin", PreviousOrigin = "previous_origin",
        PlayerWorld = "player_world", StepTime = "step_time", NaturalFrequency = "natural_frequency",
        Damping = "damping_ratio", Coupling = "coupling_speed";

    private readonly SubViewport[] _states = new SubViewport[2];
    private readonly ShaderMaterial[] _steps = new ShaderMaterial[2];
    private bool _enabled = true;
    private bool _restart = true;
    private bool _hasState;
    private int _next; // the state stepped this frame
    private Vector2 _previousOrigin;

    /// <summary>The state stepped most recently (rendered at the end of that frame); null before the first step.</summary>
    public SubViewport? LatestState => _hasState ? _states[1 - _next] : null;

    /// <summary>The first world cell of the window around a world position.</summary>
    public static Vector2 WindowOriginAt(Vector2 world) =>
        new(Mathf.Floor(world.X / CellSize) - GridSize / 2, Mathf.Floor(world.Y / CellSize) - GridSize / 2);

    // After the wind (its globals drive the step) and the player.
    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.CanopySim;
        if (!NodeRefs.Validate(this))
            return;
        for (int i = 0; i < 2; i++)
        {
            _steps[i] = new ShaderMaterial { Shader = SimShader };
            _steps[i].SetShaderParameter("wind_noise", Wind.Noise);
            _states[i] = new SubViewport
            {
                Name = $"State{i}",
                Size = new Vector2I(GridSize, GridSize),
                UseHdr2D = true, // RGBA half floats, signed
                TransparentBg = true,
                Disable3D = true,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            };
            _states[i].AddChild(new ColorRect { Size = new Vector2(GridSize, GridSize), Material = _steps[i] });
            AddChild(_states[i]);
        }
        for (int i = 0; i < 2; i++)
            _steps[i].SetShaderParameter("previous", _states[1 - i].GetTexture());
        foreach (ShaderMaterial? material in new[] { Grass.GrassMaterial, Flowers.GrassMaterial, Terrain.TerrainMaterial })
        {
            material?.SetShaderParameter("canopy_state_a", _states[0].GetTexture());
            material?.SetShaderParameter("canopy_state_b", _states[1].GetTexture());
        }
        RenderingServer.GlobalShaderParameterSet(StateGlobal, Vector2.Zero);
        if (CommandLine.Value("--canopy-sim") is string flag)
            Enabled = flag != "off";
    }

    // Plants must not read the states once they are gone (e.g. tests leaving the scene).
    public override void _ExitTree() => RenderingServer.GlobalShaderParameterSet(StateGlobal, Vector2.Zero);

    public override void _Process(double delta)
    {
        if (!_enabled || _states[0] == null)
            return;
        using var _ = FrameProfiler.Measure("Canopy sim");

        Vector2 player = WorldOrigin.ToWorld(Target.GlobalPosition);
        Vector2 origin = WindowOriginAt(player);
        if (_restart)
        {
            // No cell was in the previous window: every cell starts at its target.
            _previousOrigin = origin + new Vector2(GridSize * 4, 0f);
            _hasState = false;
            _restart = false;
        }

        ShaderMaterial step = _steps[_next];
        step.SetShaderParameter(WindowOrigin, origin);
        step.SetShaderParameter(PreviousOrigin, _previousOrigin);
        step.SetShaderParameter(PlayerWorld, player);
        step.SetShaderParameter(StepTime, Mathf.Min((float)delta, MaxStep));
        step.SetShaderParameter(NaturalFrequency, Wind.WaveFrequency);
        step.SetShaderParameter(Damping, DampingRatio);
        step.SetShaderParameter(Coupling, CouplingSpeed);
        _states[_next].RenderTargetUpdateMode = SubViewport.UpdateMode.Once;

        // The plants read the state finished last frame (none yet right after a restart).
        RenderingServer.GlobalShaderParameterSet(StateGlobal, new Vector2(_hasState ? 1f : 0f, 1 - _next));
        _hasState = true;
        _previousOrigin = origin;
        _next = 1 - _next;
    }
}
