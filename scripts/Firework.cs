using Godot;

namespace Meadow;

/// <summary>
/// A firework for a scored ball (<see cref="Goals.Celebrate"/>), timed to the three bangs of
/// <c>fireworks.wav</c>, which plays from the ball: a small burst at the goal's top left corner at once
/// (<see cref="Small"/>), another at its top right <see cref="SecondSeconds"/> later, and a big one right
/// at the ball at <see cref="BigSeconds"/> (<see cref="Big"/>: more sparks, faster, brighter). Each burst
/// is its own colour; its sparks fly out, fall and fade. Soft round billboards whose colour is their
/// emission (bright enough for the bloom), blended normally, so they show by day as well as at night.
/// Prepared instances retain their GPU resources and audio player between celebrations.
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

    private GpuParticles3D[] _bursts = [];
    private AudioStreamPlayer3D _player = null!;
    private float _elapsed, _duration;
    private int _nextBurst, _warmFrames;
    public bool Busy { get; private set; }

    /// <summary>Allocate and silently render every burst at startup, before the first score.</summary>
    public static Firework Prepare(Node parent, AudioStream? sound)
    {
        var firework = new Firework();
        parent.AddChild(firework);
        firework._bursts = [Burst(Colors.White, Small), Burst(Colors.White, Small), Burst(Colors.White, Big)];
        foreach (GpuParticles3D burst in firework._bursts) firework.AddChild(burst);
        firework._player = new AudioStreamPlayer3D
        {
            Stream = sound, MaxDistance = SoundDistance, UnitSize = SoundUnitSize, VolumeDb = -80f,
        };
        firework.AddChild(firework._player);
        firework._duration = Mathf.Max(BigSeconds + Big.Seconds, (float)(sound?.GetLength() ?? 0)) + 0.5f;
        // Exercise the same launch path (including audio playback allocation) while inaudible.
        firework.Play(Vector3.Zero, Vector3.Zero, Vector3.Zero, 1, warm: true);
        foreach (GpuParticles3D burst in firework._bursts)
        {
            var material = (StandardMaterial3D)burst.DrawPass1.SurfaceGetMaterial(0);
            material.AlbedoColor = new Color(0f, 0f, 0f, 0f);
            material.EmissionEnergyMultiplier = 0f;
            burst.Preprocess = 0.1;
            burst.Restart();
        }
        firework._warmFrames = 6;
        return firework;
    }

    /// <summary>Reuse the prepared particles and player, preserving the three original bang timings.</summary>
    public void Play(Vector3 ball, Vector3 left, Vector3 right, uint seed, bool warm = false)
    {
        _player.VolumeDb = warm ? -80f : SoundVolumeDb;
        _warmFrames = 0;
        GlobalPosition = ball;
        Vector3[] positions = [left, right, ball];
        for (int i = 0; i < _bursts.Length; i++)
        {
            GpuParticles3D burst = _bursts[i];
            burst.GlobalPosition = positions[i];
            burst.Visible = false;
            burst.Preprocess = 0;
            var material = (StandardMaterial3D)burst.DrawPass1.SurfaceGetMaterial(0);
            material.AlbedoColor = Colors.Black;
            material.Emission = Color.FromHsv(MobRandom.Next01(ref seed), 1f, 1f);
            material.EmissionEnergyMultiplier = i == 2 ? Big.Energy : Small.Energy;
        }
        _elapsed = 0f;
        _nextBurst = 0;
        Busy = true;
        SetProcess(true);
        EmitNext();
        if (_player.Stream != null) _player.Play();
    }

    private void EmitNext()
    {
        GpuParticles3D burst = _bursts[_nextBurst++];
        burst.Visible = true;
        burst.Restart(); // clear the previous celebration, even when replayed immediately
    }

    public override void _Process(double delta)
    {
        if (_warmFrames > 0)
        {
            // Hidden nodes don't compile their draw pipelines: render transparent sparks in view.
            Camera3D? camera = GetViewport().GetCamera3D();
            if (camera == null) return;
            GlobalPosition = camera.GlobalPosition - camera.GlobalBasis.Z * 3f;
            foreach (GpuParticles3D burst in _bursts) burst.Visible = true;
            if (--_warmFrames == 0)
            {
                _player.Stop();
                _player.VolumeDb = SoundVolumeDb;
                Stop();
            }
            return;
        }
        _elapsed += (float)delta;
        if (_nextBurst == 1 && _elapsed >= SecondSeconds) EmitNext();
        if (_nextBurst == 2 && _elapsed >= BigSeconds) EmitNext();
        if (_elapsed >= _duration) Stop();
    }

    private void Stop()
    {
        foreach (GpuParticles3D burst in _bursts)
        {
            burst.Emitting = false;
            burst.Visible = false;
        }
        Busy = false;
        SetProcess(false);
    }

    /// <summary>Warm the scored ball's transparent emissive shader with an invisible copy of its mesh.</summary>
    public static async void PrepareGlow(MeshInstance3D source, StandardMaterial3D glow)
    {
        var invisible = (StandardMaterial3D)glow.Duplicate();
        invisible.AlbedoColor = new Color(1f, 1f, 1f, 0f);
        invisible.EmissionEnergyMultiplier = 0f;
        var copy = new MeshInstance3D { Mesh = source.Mesh, MaterialOverride = invisible, CastShadow = source.CastShadow };
        // A copy at the ball can be offscreen or hidden by its parent. Warm in the
        // active camera's view, independently of the playable ball's visibility.
        source.GetViewport().AddChild(copy);
        try
        {
            int rendered = 0;
            while (rendered < 6)
            {
                if (!IsInstanceValid(source) || !source.IsInsideTree() || !IsInstanceValid(copy)) return;
                Camera3D? camera = source.GetViewport().GetCamera3D();
                if (camera != null)
                {
                    copy.GlobalTransform = new Transform3D(source.GlobalBasis, camera.GlobalPosition - camera.GlobalBasis.Z * 3f);
                    rendered++;
                }
                await RenderingServer.Singleton.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
        }
        finally
        {
            if (IsInstanceValid(copy)) copy.QueueFree();
        }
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
