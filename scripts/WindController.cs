using Godot;

namespace Meadow;

/// <summary>
/// Owns the global wind shader parameters. Direction slowly wanders and the
/// strength breathes, so the field never settles into a visible loop. The gust
/// pattern's travelled offset is integrated here (not from the shader clock),
/// so the CPU knows exactly where every gust is: see <see cref="Amount"/>.
/// Only simulates: <see cref="Strength"/> is set by the wind keys
/// (<see cref="AppCommands"/>) and the pause menu.
/// </summary>
public partial class WindController : Node
{
    [Export(PropertyHint.Range, "0,3,0.05")] public float Strength { get; set; } = 1f;
    [Export(PropertyHint.Range, "0,1,0.05")] public float Breathing { get; set; } = 0.3f;
    [Export(PropertyHint.Range, "-180,180")] public float DirectionDegrees { get; set; } = 35f;
    [Export] public float DirectionWanderDegrees { get; set; } = 20f;
    /// <summary>Gust noise texture; the same resource the grass and terrain materials sample.
    /// When it regenerates (its noise tuned), the CPU copy follows.</summary>
    [Export] public Texture2D Noise { get; set; } = null!;
    /// <summary>Speed at which gusts travel across the field, m/s.</summary>
    [Export(PropertyHint.Range, "0,30,0.1")] public float Speed { get; set; } = 7f;
    /// <summary>Noise UV per metre (smaller: larger gusts).</summary>
    [Export(PropertyHint.Range, "0.001,0.1,0.0005")] public float Scale { get; set; } = 0.011f;

    /// <summary>Upper end of <see cref="Strength"/> for the wind keys and the menu.</summary>
    public const float MaxStrength = 3f;
    private double _time;

    // Set every frame: StringNames made from strings each call would be finalizable garbage.
    private static readonly StringName WindDirection = "wind_direction", WindStrength = "wind_strength",
        WindOffset = "wind_offset", WindScale = "wind_scale";

    public float CurrentStrength { get; private set; }
    public Vector2 Direction { get; private set; } = Vector2.Right;
    public Vector2 Offset { get; private set; }
    /// <summary>CPU copy of the gust field; null until the noise texture has been generated.</summary>
    public WindField? Field { get; private set; }

    /// <summary>Field bend amount at a world XZ position (see <see cref="WorldOrigin"/>), as the grass feels it this frame.</summary>
    public float Amount(Vector2 xz) => Field?.Amount(xz, Offset, Scale, CurrentStrength) ?? 0f;

    // Before the wind's CPU readers, e.g. WindAudio (see ProcessOrder).
    public override void _Ready()
    {
        ProcessPriority = ProcessOrder.Wind;
        if (NodeRefs.Validate(this))
            Noise.Changed += () => Field = null;
    }

    /// <summary>The generator behind <see cref="Noise"/>, when it is a <see cref="NoiseTexture2D"/> of one.</summary>
    public FastNoiseLite? NoiseGenerator => (Noise as NoiseTexture2D)?.Noise as FastNoiseLite;

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Wind");

        _time += delta;
        float t = (float)_time;

        float wander = (Mathf.Sin(t * 0.031f) + Mathf.Sin(t * 0.077f + 1.3f) * 0.5f) / 1.5f;
        float angle = Mathf.DegToRad(DirectionDegrees + wander * DirectionWanderDegrees);
        Direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        float breath = (Mathf.Sin(t * 0.21f) * 0.6f + Mathf.Sin(t * 0.53f + 2.1f) * 0.4f) * Breathing;
        CurrentStrength = Strength * (1f + breath);

        Offset = WindField.WrapOffset(Offset + Direction * Speed * (float)delta, Scale);

        // NoiseTexture2D generates its image asynchronously after load and after each change.
        if (Field == null && Noise.GetImage() is Image image)
        {
            if (image.IsCompressed())
                image.Decompress();
            Field = WindField.FromImage(image);
        }

        RenderingServer.GlobalShaderParameterSet(WindDirection, Direction);
        RenderingServer.GlobalShaderParameterSet(WindStrength, CurrentStrength);
        RenderingServer.GlobalShaderParameterSet(WindOffset, Offset);
        RenderingServer.GlobalShaderParameterSet(WindScale, Scale);
    }
}
