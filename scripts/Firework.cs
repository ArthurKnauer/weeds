using Godot;

namespace Meadow;

/// <summary>
/// A firework for a scored ball (<see cref="Goals.Celebrate"/>), timed to the three bangs of
/// <c>fireworks.wav</c>, which plays from the ball: a small burst at the goal's top left corner at once
/// (<see cref="Small"/>), another at its top right <see cref="SecondSeconds"/> later, and a big one right
/// at the ball at <see cref="BigSeconds"/> (<see cref="Big"/>: more sparks, faster, brighter). Each burst
/// is its own colour; its sparks fly out, fall and fade. Soft round billboards whose colour is their
/// emission (bright enough for the bloom), blended normally, so they show by day as well as at night.
/// The node frees itself once the last spark is out and the sound is over.
/// </summary>
public partial class Firework : Node3D
{
    /// <summary>When the second and the third bang go off (s after the first), as in fireworks.wav.</summary>
    public const float SecondSeconds = 0.21f, BigSeconds = 0.67f;

    /// <summary>A burst's look: how many sparks, how fast they fly out (m/s), how big and bright they are, how long they last (s).</summary>
    public readonly record struct BurstKind(int Sparks, float SpeedMin, float SpeedMax, float ScaleMin, float ScaleMax, float Energy, float Seconds);

    public static readonly BurstKind Small = new(60, 3.5f, 5.5f, 0.45f, 0.7f, 1.5f, 1.2f);
    public static readonly BurstKind Big = new(340, 11f, 16f, 0.8f, 1.3f, 4f, 1.9f);

    /// <summary>How far (m) the sound carries; within <see cref="SoundUnitSize"/> it plays at full volume.</summary>
    public const float SoundDistance = 200f, SoundUnitSize = 12f;
    /// <summary>The sound's volume (dB): twice its recorded amplitude.</summary>
    public const float SoundVolumeDb = 6f;

    private static GradientTexture2D? _dot;

    /// <summary>
    /// A firework under <paramref name="parent"/> for a ball scored at <paramref name="ball"/> through a goal
    /// whose top corners are <paramref name="left"/> and <paramref name="right"/> (scene space), playing
    /// <paramref name="sound"/> from the ball; <paramref name="seed"/> picks the colours.
    /// </summary>
    public static Firework Launch(Node parent, Vector3 ball, Vector3 left, Vector3 right, AudioStream? sound, uint seed)
    {
        var firework = new Firework();
        parent.AddChild(firework);
        firework.GlobalPosition = ball;
        uint rng = seed;
        firework.Add(left, Small, 0f, ref rng);
        firework.Add(right, Small, SecondSeconds, ref rng);
        firework.Add(ball, Big, BigSeconds, ref rng);
        float seconds = BigSeconds + Big.Seconds;
        if (sound != null)
        {
            var player = new AudioStreamPlayer3D { Stream = sound, MaxDistance = SoundDistance, UnitSize = SoundUnitSize, VolumeDb = SoundVolumeDb };
            firework.AddChild(player);
            player.Play();
            seconds = Mathf.Max(seconds, (float)sound.GetLength());
        }
        firework.GetTree().CreateTimer(seconds + 0.5f).Timeout += () =>
        {
            if (IsInstanceValid(firework))
                firework.QueueFree();
        };
        return firework;
    }

    // A burst of `kind` at `at` (scene space), going off `delay` s from now, in a colour from `rng`.
    private void Add(Vector3 at, BurstKind kind, float delay, ref uint rng)
    {
        GpuParticles3D burst = Burst(Color.FromHsv(MobRandom.Next01(ref rng), 1f, 1f), kind);
        AddChild(burst);
        burst.GlobalPosition = at;
        if (delay <= 0f)
        {
            burst.Emitting = true;
            return;
        }
        GetTree().CreateTimer(delay).Timeout += () =>
        {
            if (IsInstanceValid(burst))
                burst.Emitting = true;
        };
    }

    // A soft round spark: white, opaque in the middle, fading to nothing at the rim.
    private static GradientTexture2D Dot()
    {
        var falloff = new Gradient();
        falloff.SetColor(0, new Color(1f, 1f, 1f, 1f));
        falloff.SetColor(1, new Color(1f, 1f, 1f, 0f));
        falloff.AddPoint(0.35f, new Color(1f, 1f, 1f, 0.9f));
        return new GradientTexture2D
        {
            Gradient = falloff,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
            Width = 32,
            Height = 32,
        };
    }

    private static GpuParticles3D Burst(Color colour, BurstKind kind)
    {
        // The sparks' colour is their emission (bright, for the bloom); the ramp only fades them out.
        var fade = new Gradient();
        fade.SetColor(0, new Color(1f, 1f, 1f, 1f));
        fade.SetColor(1, new Color(1f, 1f, 1f, 0f));
        fade.AddPoint(0.6f, new Color(1f, 1f, 1f, 0.8f));
        var process = new ParticleProcessMaterial
        {
            Direction = Vector3.Up,
            Spread = 180f,
            InitialVelocityMin = kind.SpeedMin,
            InitialVelocityMax = kind.SpeedMax,
            Gravity = new Vector3(0f, -3.5f, 0f),
            DampingMin = 1.5f,
            DampingMax = 2.5f,
            ScaleMin = kind.ScaleMin,
            ScaleMax = kind.ScaleMax,
            ColorRamp = new GradientTexture1D { Gradient = fade },
        };
        _dot ??= Dot();
        var material = new StandardMaterial3D
        {
            AlbedoColor = Colors.Black, // nothing lit: the emission is the colour
            AlbedoTexture = _dot, // its alpha: soft round sparks
            VertexColorUseAsAlbedo = true, // the ramp's fade
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            EmissionEnabled = true,
            Emission = colour,
            EmissionEnergyMultiplier = kind.Energy,
            EmissionTexture = _dot,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
            DisableReceiveShadows = true,
            Roughness = 1f,
        };
        var spark = new QuadMesh { Size = new Vector2(0.3f, 0.3f), Material = material };
        return new GpuParticles3D
        {
            Amount = kind.Sparks,
            Lifetime = kind.Seconds,
            OneShot = true,
            Explosiveness = 1f,
            Emitting = false,
            ProcessMaterial = process,
            DrawPass1 = spark,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-20f, -20f, -20f), new Vector3(40f, 40f, 40f)),
        };
    }
}
