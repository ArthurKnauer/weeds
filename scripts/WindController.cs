using Godot;

namespace Meadow;

/// <summary>
/// Owns the global wind shader parameters. Direction slowly wanders and the
/// strength breathes, so the field never settles into a visible loop. The gust
/// samples' travelled offsets and the wave phase are integrated here (not from
/// the shader clock), so the CPU knows exactly where every gust is: see
/// <see cref="Amount"/>. The field itself: shaders/wind.gdshaderinc.
/// Only simulates: <see cref="Strength"/> is set by the pause menu and the
/// tuning panel (F7 → Wind).
/// </summary>
public partial class WindController : Node
{
    [Export(PropertyHint.Range, "0,3,0.05")] public float Strength { get; set; } = 1f;
    [Export(PropertyHint.Range, "0,1,0.05")] public float Breathing { get; set; } = 0.3f;
    [Export(PropertyHint.Range, "-180,180")] public float DirectionDegrees { get; set; } = -75f;
    [Export] public float DirectionWanderDegrees { get; set; } = 20f;
    /// <summary>Gust noise texture; the same resource the grass and terrain materials sample.
    /// When it regenerates (its noise tuned), the CPU copy follows.</summary>
    [Export] public Texture2D Noise { get; set; } = null!;
    /// <summary>Speed at which gusts travel across the field at strength 1, m/s. It follows
    /// the square root of the current strength (the bend goes with the drag, about the
    /// wind speed squared), lulls included: light air carries its gusts slowly.</summary>
    [Export(PropertyHint.Range, "0,30,0.1")] public float Speed { get; set; } = 7f;
    /// <summary>Noise UV per metre across the wind (smaller: larger gusts).</summary>
    [Export(PropertyHint.Range, "0.001,0.1,0.0005")] public float Scale { get; set; } = 0.011f;
    /// <summary>Gust length along the wind over their width across it.</summary>
    [Export(PropertyHint.Range, "0.5,4,0.05")] public float GustStretch { get; set; } = 2f;
    /// <summary>Speed of the second gust sample relative to the first: below 1 the
    /// two drift apart, so gusts form and fade as they travel (1: a frozen pattern).</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public float GustEvolution { get; set; } = 0.7f;

    /// <summary>Bend (strength x gust²) at which swaying grass shows about two thirds of the
    /// lightness it would lying flat (<c>wind_sheen_lightness</c>). The gust sheen saturates
    /// past it: patches contrast most around strength = this / the typical gust² (0.3), and
    /// even out in a gale, when the whole field lies flat.</summary>
    [Export(PropertyHint.Range, "0.05,2,0.01")] public float SheenSaturation { get; set; } = 0.4f;

    [ExportGroup("Honami waves")]
    /// <summary>Distance between wave crests, m: 1 to 4 plant heights, longer in
    /// stronger wind (Py et al. 2006); 2.5 m is about 3.5 x the 0.7 m grass.</summary>
    [Export(PropertyHint.Range, "0.5,10,0.05")] public float WaveLength { get; set; } = 2.5f;
    /// <summary>Crests passing a plant per second: the plants' own sway frequency,
    /// so it does not change with the wind strength. Measured on 0.7 m crops:
    /// alfalfa 1.05 Hz, wheat 2.5 Hz (Py et al. 2006); soft meadow grass is
    /// closer to alfalfa.</summary>
    [Export(PropertyHint.Range, "0.1,3,0.01")] public float WaveFrequency { get; set; } = 1f;
    /// <summary>Wave bend relative to the gusts'.</summary>
    [Export(PropertyHint.Range, "0,2,0.01")] public float WaveStrength { get; set; } = 0.6f;
    /// <summary>Size (m) of one tile of the noise that groups the waves into patches.</summary>
    [Export(PropertyHint.Range, "5,300,1")] public float WaveGroupSize { get; set; } = 120f;
    /// <summary>Distance (m) at which the waves have faded out (from half of it).</summary>
    [Export(PropertyHint.Range, "5,200,1")] public float WaveFadeEnd { get; set; } = 60f;

    /// <summary>Upper end of <see cref="Strength"/> for the menu and the tuning panel.</summary>
    public const float MaxStrength = 3f;
    private double _time;

    // Set every frame: a StringName made from a string each call would be finalizable garbage.
    private static readonly StringName WindDirection = "wind_direction", SheenShape = "wind_sheen_shape";

    private Vector2 _gustA, _gustB, _group;
    // The field's gust² without and with the waves, for the mean sheen; rebuilt with the noise or the wave strength.
    private float[]? _calmGusts, _wavedGusts;
    private float _histogramWaveStrength = float.NaN;
    private float _wavePhase;

    public float CurrentStrength { get; private set; }
    public Vector2 Direction { get; private set; } = Vector2.Right;
    /// <summary>The field as the shaders see it this frame.</summary>
    public WindState State { get; private set; }
    /// <summary>CPU copy of the gust field; null until the noise texture has been generated.</summary>
    public WindField? Field { get; private set; }

    /// <summary>Field bend amount at a world XZ position (see <see cref="WorldOrigin"/>), as the grass feels it this frame.</summary>
    public float Amount(Vector2 xz) => Field?.Amount(xz, State) ?? 0f;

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

        State = Advance((float)delta);

        // NoiseTexture2D generates its image asynchronously after load and after each change.
        if (Field == null && Noise.GetImage() is Image image)
        {
            if (image.IsCompressed())
                image.Decompress();
            Field = WindField.FromImage(image);
            _histogramWaveStrength = float.NaN;
        }
        PublishSheen();

        ShaderGlobals.Publish(WindDirection, Direction);
        State.Apply();
    }

    /// <summary>The sheen's saturation and the field's mean lightness at the current strength
    /// (without and with the waves), so the gust sheen leaves the average brightness alone.</summary>
    private void PublishSheen()
    {
        if (Field == null)
            return;
        if (WaveStrength != _histogramWaveStrength)
        {
            _calmGusts = Field.GustHistogram(WaveStrength, 0f);
            _wavedGusts = Field.GustHistogram(WaveStrength, 1f);
            _histogramWaveStrength = WaveStrength;
        }
        ShaderGlobals.Publish(SheenShape, new Vector3(SheenSaturation,
            WindField.MeanSheen(_calmGusts!, CurrentStrength, SheenSaturation),
            WindField.MeanSheen(_wavedGusts!, CurrentStrength, SheenSaturation)));
    }

    /// <summary>Moves the gusts with the wind and the crests at their own frequency.
    /// Offsets are in texture UV and wrap at one (seamless) tile.</summary>
    private WindState Advance(float dt)
    {
        float axisAngle = Mathf.DegToRad(DirectionDegrees);
        var axis = new Vector2(Mathf.Cos(axisAngle), Mathf.Sin(axisAngle));
        // Wind velocity in the field's frame: along and across the mean wind.
        Vector2 v = Direction * Speed * Mathf.Sqrt(Mathf.Max(CurrentStrength, 0f));
        var frame = new Vector2(v.Dot(axis), v.Dot(new Vector2(-axis.Y, axis.X)));
        float stretch = Mathf.Max(GustStretch, 0.01f);
        float groupScale = 1f / Mathf.Max(WaveGroupSize, 0.01f);

        _gustA = Wrap(_gustA + new Vector2(frame.X / stretch, frame.Y) * Scale * dt);
        Vector2 b = frame * GustEvolution;
        _gustB = Wrap(_gustB + new Vector2(b.Y, -b.X / stretch) * Scale * WindField.LayerBScale * dt);
        _group = Wrap(_group + frame * groupScale * dt);
        _wavePhase = Mathf.PosMod(_wavePhase + WaveFrequency * dt, 1f);

        return new WindState(CurrentStrength, axis, Scale,
            new Vector4(_gustA.X, _gustA.Y, _gustB.X, _gustB.Y),
            new Vector4(_wavePhase, 1f / Mathf.Max(WaveLength, 0.01f), _group.X, _group.Y),
            new Vector4(stretch, WaveStrength, groupScale, Mathf.Max(WaveFadeEnd, 0.01f)));
    }

    private static Vector2 Wrap(Vector2 uv) => new(Mathf.PosMod(uv.X, 1f), Mathf.PosMod(uv.Y, 1f));
}
