using System;
using Godot;

namespace Meadow;

/// <summary>
/// When the attack's slash shows (<see cref="AttackSlash"/>): its head sweeps along the arc in
/// <see cref="SweepSeconds"/>, then the whole trail fades out over <see cref="FadeSeconds"/>. Each
/// slash goes the other way (<see cref="Direction"/>: 1 left to right, the first; −1 right to left);
/// a new attack cuts the last one off. Plain data, so the node only feeds it.
/// </summary>
public struct SlashTiming
{
    public const float SweepSeconds = 0.12f, FadeSeconds = 0.22f;

    private float _time;
    private bool _active;

    /// <summary>1: left to right; −1: right to left (0 before the first slash).</summary>
    public float Direction { get; private set; }

    public readonly bool Active => _active;

    /// <summary>How far along the arc the head is: 0 at its start … 1 at its end.</summary>
    public readonly float Head => _active ? MathF.Min(1f, _time / SweepSeconds) : 0f;

    /// <summary>The whole trail's opacity: 1 while sweeping, then down to 0.</summary>
    public readonly float Fade => _active ? Math.Clamp(1f - (_time - SweepSeconds) / FadeSeconds, 0f, 1f) : 0f;

    /// <summary>A slash begins, the other way from the last.</summary>
    public void Start()
    {
        Direction = Direction > 0f ? -1f : 1f;
        _time = 0f;
        _active = true;
    }

    /// <summary>Advances the slash by <paramref name="dt"/> s; it ends when faded out.</summary>
    public void Step(float dt)
    {
        if (!_active)
            return;
        _time += MathF.Max(0f, dt);
        if (_time > SweepSeconds + FadeSeconds)
            _active = false;
    }
}

/// <summary>
/// The attack made visible in first person (in third person the scythe's own trail shows it,
/// <see cref="WeaponTrail"/>): a white arc across the screen (on the HUD, over everything) that
/// sweeps from one side to the other when the player attacks (<see cref="PlayerController.Attacked"/>),
/// a bright head and a trail thinning and fading behind it, then fades out; the next attack sweeps
/// back (<see cref="SlashTiming"/>). It runs on the unscaled step, like the attack, so it shows with
/// time stopped too. Drawn in 2D: in the 3D view the grass hid a transparent arc close to the eyes.
/// <c>-- --slash-at=SECONDS</c> holds a left-to-right slash that far in, for screenshots.
/// </summary>
public partial class AttackSlash : Control
{
    [Export] public PlayerController Player { get; set; } = null!;

    // The arc's shape, as shares of the screen's height (so it keeps its shape at any aspect) about
    // the screen's middle: ArcHalfWidth to each side, its ends ArcLow below the middle, its top
    // ArcRise above them, the right end ArcTilt higher; ArcThickness at its thickest.
    private const float ArcHalfWidth = 0.62f, ArcLow = 0.2f, ArcRise = 0.17f, ArcTilt = 0.05f, ArcThickness = 0.04f;
    private const int ArcSegments = 64;
    /// <summary>The trail's length behind the head, a share of the arc.</summary>
    private const float Tail = 0.6f;
    private static readonly Color HeadColor = new(1f, 1f, 1f), TailColor = new(0.75f, 0.85f, 1f);

    private SlashTiming _timing;
    private float _holdAt = -1f;
    private readonly Vector2[] _quad = new Vector2[4];
    private readonly Color[] _colors = new Color[4];

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Player.Attacked += OnAttacked;
        if (float.TryParse(CommandLine.Value("--slash-at"), System.Globalization.CultureInfo.InvariantCulture, out float at))
        {
            _holdAt = Math.Max(0f, at);
            _timing.Start();
            _timing.Step(_holdAt);
        }
    }

    public override void _ExitTree()
    {
        if (Player != null && IsNodeReady())
            Player.Attacked -= OnAttacked;
    }

    private void OnAttacked()
    {
        // In third person the scythe draws its own trail (WeaponTrail).
        if (_holdAt < 0f && !Player.ThirdPerson)
            _timing.Start();
    }

    public override void _Process(double delta)
    {
        bool was = _timing.Active;
        if (_holdAt < 0f)
            _timing.Step((float)GameTime.Unscaled(delta));
        if (was || _timing.Active)
            QueueRedraw();
    }

    public override void _Draw()
    {
        if (!_timing.Active)
            return;
        Vector2 size = Size;
        float unit = size.Y, head = _timing.Head, fade = _timing.Fade;
        Vector2 middle = size / 2f;
        (Vector2 centre, Vector2 normal, float strength) previous = default;
        for (int n = 0; n <= ArcSegments; n++)
        {
            float u = (float)n / ArcSegments, s = 2f * u - 1f;
            // Along the arc and its normal (y down on screen: the top rises to −y).
            var centre = middle + unit * new Vector2(ArcHalfWidth * s, ArcLow - ArcRise * (1f - s * s) - ArcTilt * s);
            var tangent = new Vector2(ArcHalfWidth, 2f * ArcRise * s - ArcTilt).Normalized();
            var normal = new Vector2(-tangent.Y, tangent.X);
            // The trail: 1 at the head … 0 at its end, nothing ahead of the head; thinner towards the ends.
            float along = _timing.Direction > 0f ? u : 1f - u;
            float behind = (head - along) / Tail;
            float strength = behind >= 0f ? Math.Clamp(1f - behind, 0f, 1f) : 0f;
            if (n > 0 && (strength > 0f || previous.strength > 0f))
            {
                float taper0 = Taper(u - 1f / ArcSegments), taper1 = Taper(u);
                float half0 = 0.5f * unit * ArcThickness * taper0 * (0.3f + 0.7f * previous.strength);
                float half1 = 0.5f * unit * ArcThickness * taper1 * (0.3f + 0.7f * strength);
                _quad[0] = previous.centre - previous.normal * half0;
                _quad[1] = centre - normal * half1;
                _quad[2] = centre + normal * half1;
                _quad[3] = previous.centre + previous.normal * half0;
                Color c0 = TailColor.Lerp(HeadColor, previous.strength) with { A = 0.9f * fade * previous.strength * previous.strength };
                Color c1 = TailColor.Lerp(HeadColor, strength) with { A = 0.9f * fade * strength * strength };
                _colors[0] = c0;
                _colors[1] = c1;
                _colors[2] = c1;
                _colors[3] = c0;
                DrawPrimitive(_quad, _colors, null);
            }
            previous = (centre, normal, strength);
        }
    }

    // The arc's thickness along it: pointed at both ends (u 0 and 1), full in the middle.
    private static float Taper(float u) => MathF.Sqrt(MathF.Max(0f, MathF.Sin(MathF.PI * Math.Clamp(u, 0f, 1f))));
}
