using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Godot;

namespace Meadow;

/// <summary>
/// Wind sound driven by the same gust field the grass shows (via
/// <see cref="WindController.Amount"/>): the rumble and whoosh follow the wind
/// at the listener, flying the airstream too (<see cref="AirWind"/>), the rustle
/// follows the grass around them, sampled on rings
/// out to 50 m and panned by side, so an approaching gust is heard from its
/// direction before it arrives. Each sample counts as the meadow area it
/// stands for under inverse-square spreading plus ground absorption (see
/// <see cref="RustleWeight"/>), as a real field of rustling grass would.
/// Synthesis is <see cref="WindSynth"/>, on a thread of its own: the main
/// thread only publishes <see cref="Current"/>, so a hitch (shader
/// compilation, say) doesn't starve the audio buffer.
/// <c>-- --wind-wav=out.wav</c> records 15 s of the output (plus the driving
/// levels per frame in out.wav.csv), then quits.
/// </summary>
public partial class WindAudio : Node
{
    [Export] public WindController Wind { get; set; } = null!;
    /// <summary>Usually the camera: position and facing of the ears.</summary>
    [Export] public Node3D Listener { get; set; } = null!;
    /// <summary>Flying, its speed through the air adds to the wind at the ears (<see cref="AirWind"/>).</summary>
    [Export] public PlayerController Player { get; set; } = null!;
    [Export(PropertyHint.Range, "-40,6,0.5")] public float VolumeDb { get; set; } = -10f;
    [Export(PropertyHint.Range, "0,3,0.05")] public float RumbleGain { get; set; } = 1f;
    [Export(PropertyHint.Range, "0,3,0.05")] public float WhooshGain { get; set; } = 1f;
    [Export(PropertyHint.Range, "0,3,0.05")] public float RustleGain { get; set; } = 1f;
    /// <summary>The typical wind amount at the ears (standing, default wind strength). At this
    /// wind every layer plays at its reference level, whatever the exponents.</summary>
    [Export(PropertyHint.Range, "0.05,2,0.01")] public float ReferenceWind { get; set; } = 0.25f;
    /// <summary>How much each layer rises with the wind: level = reference level x (wind / ReferenceWind)^exponent.
    /// Each doubling of the wind adds 6 dB x exponent: 0 keeps the level constant, 1 is proportional,
    /// 2 rises steeply. Heard most when the wind strength changes (the menu or F7).</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float RumbleExponent { get; set; } = 2f;
    [Export(PropertyHint.Range, "0,3,0.05")] public float WhooshExponent { get; set; } = 1.5f;
    [Export(PropertyHint.Range, "0,3,0.05")] public float RustleExponent { get; set; } = 1.3f;
    /// <summary>How much the whoosh pitch rises with the wind, the same way (0: constant pitch).</summary>
    [Export(PropertyHint.Range, "0,3,0.05")] public float PitchExponent { get; set; } = 1f;
    /// <summary>Shifts the whole wind sound in pitch (every filter frequency): lower is gentler.</summary>
    [Export(PropertyHint.Range, "0.3,1.5,0.01")] public float PitchScale { get; set; } = 0.7f;
    /// <summary>Gentle low-pass corner (Hz) taking the hiss off the top; 0 turns it off.</summary>
    [Export(PropertyHint.Range, "0,16000,10")] public float HighCut { get; set; } = 2500f;
    /// <summary>Extra loss over the meadow beyond spreading (sound skimming over grass and
    /// soft ground), in dB per 100 m; it sets how far out the field is still heard.</summary>
    [Export(PropertyHint.Range, "0,60,0.5")] public float GroundAbsorptionDb { get; set; } = 15f;
    /// <summary>Flying, the wind amount at the ears per m/s of the player's speed (<see cref="AirWind"/>):
    /// 0.03 makes the flight speed (24 m/s) about three times the reference wind.</summary>
    [Export(PropertyHint.Range, "0,0.2,0.001")] public float FlightWindPerSpeed { get; set; } = 0.03f;
    /// <summary>The most the flight adds (a wind amount), so a sprint doesn't roar without end.</summary>
    [Export(PropertyHint.Range, "0,5,0.05")] public float MaxFlightWind { get; set; } = 2f;

    // Rings roughly doubling in radius: under inverse-square spreading every
    // doubling of distance holds about as much rustle as the last.
    private static readonly float[] RingRadii = { 1f, 2f, 4f, 7f, 12f, 20f, 32f, 50f };
    private static readonly float[] RingAreas = SampleAreas(RingRadii, RingDirections);
    private const int RingDirections = 16;
    private const float ReferenceEarHeight = PlayerController.StandingEyeHeight;

    // Layer levels (and whoosh pitch, 0..1) at the reference wind; the defaults
    // reproduce the earlier fixed curves at a wind amount of 0.25.
    private const float RumbleAtReference = 0.01f;
    private const float WhooshAtReference = 0.0375f;
    private const float RustleAtReference = 0.058f;
    private const float PitchAtReference = 0.167f;
    /// <summary>Where the rustle comes from: the middle of the grass, not the ground.</summary>
    private const float CanopyHeight = 0.6f;
    private const float RecordSeconds = 15f;

    private readonly WindSynth _synth;
    private readonly int _rate;
    private AudioStreamGeneratorPlayback? _playback;

    // Synthesis thread: renders fixed blocks into one reused array (no garbage),
    // from the levels the main thread last published under _lock.
    private const int Block = 256;
    private readonly Vector2[] _block = new Vector2[Block];
    private readonly object _lock = new();
    private WindSound _target;
    private float _pitchScale, _highCut;
    private Thread? _thread;
    private volatile bool _running;

    // Recording (--wind-wav).
    private string? _recordPath;
    private List<Vector2>? _recording;
    private Vector2[] _recordBuffer = Array.Empty<Vector2>();
    private double _recordDebt;
    private StringBuilder? _levels;

    public WindSound Current { get; private set; }
    /// <summary>Times the audio ran dry (buffer underruns) since it started.</summary>
    public long Skips => _playback?.GetSkips() ?? 0;

    public WindAudio()
    {
        _rate = 44100;
        _synth = new WindSynth(_rate, seed: 20261012);
    }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        var player = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = _rate, BufferLength = 0.12f },
            VolumeDb = VolumeDb,
        };
        AddChild(player);
        player.Play();
        _playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;

        _recordPath = CommandLine.Value("--wind-wav");
        if (_recordPath != null)
        {
            _recording = new List<Vector2>();
            _levels = new StringBuilder("time,rumble,whoosh,pitch,rustle_left,rustle_right\n");
        }

        if (_recording == null && _playback != null)
        {
            Publish(default);
            _running = true;
            _thread = new Thread(Synthesize) { IsBackground = true, Name = "Wind audio" };
            _thread.Start();
        }
    }

    private void Publish(WindSound sound)
    {
        lock (_lock)
        {
            _target = sound;
            _pitchScale = PitchScale;
            _highCut = HighCut;
        }
    }

    /// <summary>Keeps the generator's buffer full until the node leaves the tree.</summary>
    private void Synthesize()
    {
        while (_running)
        {
            WindSound target;
            lock (_lock)
            {
                target = _target;
                _synth.PitchScale = _pitchScale;
                _synth.HighCut = _highCut;
            }
            while (_running && _playback!.GetFramesAvailable() >= Block)
            {
                _synth.Render(_block, target);
                _playback.PushBuffer(_block);
            }
            Thread.Sleep(5);
        }
    }

    public override void _ExitTree()
    {
        _running = false;
        _thread?.Join();
        _thread = null;
        // Drop our reference to the playback, or it outlives the engine at quit.
        _playback?.Dispose();
        _playback = null;
    }

    public override void _Process(double delta)
    {
        using var _ = FrameProfiler.Measure("Wind audio");
        Current = Listen();
        if (_recording == null)
        {
            Publish(Current);
            return;
        }

        // Recording renders here instead, exactly real time, so the file has no gaps.
        _recordDebt += delta * _rate;
        int frames = (int)_recordDebt;
        _recordDebt -= frames;
        if (frames <= 0)
            return;
        if (_recordBuffer.Length != frames)
            _recordBuffer = new Vector2[frames];
        _synth.PitchScale = PitchScale;
        _synth.HighCut = HighCut;
        _synth.Render(_recordBuffer, Current);
        if (_playback != null && _playback.GetFramesAvailable() >= frames)
            _playback.PushBuffer(_recordBuffer);

        _levels!.AppendLine(FormattableString.Invariant(
            $"{_recording.Count / (double)_rate:0.000},{Current.Rumble:0.0000},{Current.Whoosh:0.0000},{Current.Pitch:0.0000},{Current.RustleLeft:0.0000},{Current.RustleRight:0.0000}"));
        _recording.AddRange(_recordBuffer);
        if (_recording.Count >= RecordSeconds * _rate)
            SaveRecording();
    }

    /// <summary>What the ears and the surrounding grass experience right now.</summary>
    private WindSound Listen()
    {
        Vector3 ear = Listener.GlobalPosition;
        Vector2 at = WorldOrigin.ToWorld(ear);
        float height = Mathf.Max(ear.Y - WorldNoise.Height(at.X, at.Y), 0.1f);

        // Wind at the ears: the field here, stronger higher above the grass.
        float local = Wind.Amount(at);
        float earWind = AirWind(local * Mathf.Clamp(0.85f + 0.1f * height, 1f, 2.5f),
            Player.FlightSpeed, FlightWindPerSpeed, MaxFlightWind);

        // Grass around the listener, weighted by distance and split by side.
        Vector3 right3 = Listener.GlobalBasis.X;
        Vector2 right = new Vector2(right3.X, right3.Z).Normalized();
        float left = 0f, rightSum = 0f;
        for (int ring = 0; ring < RingRadii.Length; ring++)
        {
            float radius = RingRadii[ring];
            float weight = RustleWeight(radius, RingAreas[ring], height, GroundAbsorptionDb);
            for (int i = 0; i < RingDirections; i++)
            {
                float angle = (i + (radius % 1f)) * Mathf.Tau / RingDirections;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float motion = Wind.Amount(at + dir * radius);
                var (gainLeft, gainRight) = SideGains(dir, right);
                left += motion * weight * gainLeft;
                rightSum += motion * weight * gainRight;
            }
        }
        // Normalised to the weight at standing height: rising above the grass
        // makes it quieter, standing in it doesn't.
        float norm = 1f / (RingWeight(ReferenceEarHeight) * Mathf.Sqrt(0.5f));
        left *= norm;
        rightSum *= norm;

        return new WindSound(
            Rumble: RumbleGain * Level(earWind, ReferenceWind, RumbleAtReference, RumbleExponent),
            Whoosh: WhooshGain * Level(earWind, ReferenceWind, WhooshAtReference, WhooshExponent),
            Pitch: Mathf.Clamp(Level(earWind, ReferenceWind, PitchAtReference, PitchExponent), 0f, 1f),
            RustleLeft: RustleGain * Level(left, ReferenceWind, RustleAtReference, RustleExponent),
            RustleRight: RustleGain * Level(rightSum, ReferenceWind, RustleAtReference, RustleExponent));
    }

    /// <summary>
    /// The wind amount at the ears flying at <paramref name="speed"/> (m/s) through
    /// <paramref name="wind"/>: the airstream, <paramref name="perSpeed"/> per m/s up to
    /// <paramref name="max"/>, added to the wind as perpendicular speeds add (the root of the
    /// sum of squares), so the faster one sets the sound and standing still changes nothing.
    /// </summary>
    public static float AirWind(float wind, float speed, float perSpeed, float max)
    {
        float air = Mathf.Min(Mathf.Max(speed, 0f) * Mathf.Max(perSpeed, 0f), Mathf.Max(max, 0f));
        return Mathf.Sqrt(wind * wind + air * air);
    }

    /// <summary>Equal-power gains (left, right) of a sound from <paramref name="dir"/> for ears facing
    /// along <paramref name="right"/>'s normal. The side is clamped: a sample straight to the side can
    /// come out a rounding error past 1, and the root of the negative would make the channel NaN.</summary>
    public static (float Left, float Right) SideGains(Vector2 dir, Vector2 right)
    {
        float side = Mathf.Clamp(dir.Dot(right), -1f, 1f); // -1 left .. 1 right
        return (Mathf.Sqrt(0.5f * (1f - side)), Mathf.Sqrt(0.5f * (1f + side)));
    }

    /// <summary>A layer's level for a wind amount: <paramref name="atReference"/> at the reference
    /// wind, changing by 6 dB x <paramref name="exponent"/> per doubling of the wind.</summary>
    public static float Level(float wind, float reference, float atReference, float exponent) =>
        atReference * Mathf.Pow(Mathf.Max(wind, 0f) / reference, exponent);

    /// <summary>
    /// How much one sample of the grass around the listener counts: the meadow
    /// area it stands for, spread by the inverse-square law over its distance
    /// from the ears to the middle of the grass, and attenuated by the ground.
    /// </summary>
    public static float RustleWeight(float radius, float area, float earHeight, float absorptionDbPer100m)
    {
        float above = Mathf.Max(earHeight - CanopyHeight, 0.3f);
        float d2 = radius * radius + above * above;
        float loss = Mathf.Pow(10f, -absorptionDbPer100m * Mathf.Sqrt(d2) / 1000f);
        return area / d2 * loss;
    }

    /// <summary>Meadow area (m²) each of <paramref name="directions"/> samples on a ring stands for:
    /// the ring's annulus, bounded halfway to its neighbours (from the centre out to past the last ring).</summary>
    public static float[] SampleAreas(float[] radii, int directions)
    {
        var areas = new float[radii.Length];
        for (int i = 0; i < radii.Length; i++)
        {
            float inner = i == 0 ? 0f : (radii[i - 1] + radii[i]) * 0.5f;
            float outer = i == radii.Length - 1 ? radii[i] * 1.25f : (radii[i] + radii[i + 1]) * 0.5f;
            areas[i] = Mathf.Pi * (outer * outer - inner * inner) / directions;
        }
        return areas;
    }

    private float RingWeight(float height)
    {
        float sum = 0f;
        for (int ring = 0; ring < RingRadii.Length; ring++)
            sum += RustleWeight(RingRadii[ring], RingAreas[ring], height, GroundAbsorptionDb) * RingDirections;
        return sum;
    }

    private void SaveRecording()
    {
        var pcm = new byte[_recording!.Count * 4];
        for (int i = 0; i < _recording.Count; i++)
        {
            BitConverter.TryWriteBytes(pcm.AsSpan(i * 4), (short)Mathf.Clamp(_recording[i].X * 32767f, -32768f, 32767f));
            BitConverter.TryWriteBytes(pcm.AsSpan(i * 4 + 2), (short)Mathf.Clamp(_recording[i].Y * 32767f, -32768f, 32767f));
        }
        var wav = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, Stereo = true, MixRate = _rate, Data = pcm };
        Error error = wav.SaveToWav(_recordPath!);
        using (var csv = FileAccess.Open(_recordPath + ".csv", FileAccess.ModeFlags.Write))
            csv?.StoreString(_levels!.ToString());
        GD.Print(error == Error.Ok
            ? $"Wind audio: recorded {_recording.Count / (float)_rate:0.0} s to {_recordPath}"
            : $"Wind audio: could not save {_recordPath}: {error}");
        _recording = null;
        GetTree().Quit();
    }
}
