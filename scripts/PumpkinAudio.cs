using System;
using Godot;

namespace Meadow;

/// <summary>
/// The pumpkins' sounds, where they happen (<see cref="Pumpkins"/>): a kick
/// (<see cref="Pumpkins.Kicked"/>) plays <c>ball_kick_01.wav</c> and <c>ball_kick_02.wav</c> together
/// from their start, mixed by a random share each time (<see cref="FlightAudio.Mix"/>, equal power) at
/// one random pitch for both; a bounce off the ground (<see cref="Pumpkins.Bounced"/>) plays one of the
/// <c>ball_hit_NN.wav</c> (split from ball_hit_grass.wav by tools/split_sounds.py, never the same twice
/// running) as loud as its impact speed says (<see cref="HitVolumeDb"/>), and nothing under
/// <see cref="MinHitSpeed"/>. They play on a pool of <see cref="Voices"/> positional players, a sound
/// finding all busy taking the longest-playing one; farther from the camera than
/// <see cref="Distance"/> they aren't played.
/// </summary>
public partial class PumpkinAudio : Node3D
{
    [Export] public Pumpkins Pumpkins { get; set; } = null!;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float KickVolumeDb { get; set; } = -4f;
    /// <summary>A bounce at <see cref="FullHitSpeed"/> or faster plays at this volume.</summary>
    [Export(PropertyHint.Range, "-40,12,0.5")] public float HitVolumeDbMax { get; set; } = -4f;
    /// <summary>Bounces slower than this (m/s, into the ground) are silent.</summary>
    [Export(PropertyHint.Range, "0,10,0.1")] public float MinHitSpeed { get; set; } = 1f;
    /// <summary>A bounce this fast (m/s) or faster plays at full volume; slower ones by their share of it (in amplitude).</summary>
    [Export(PropertyHint.Range, "0.5,30,0.5")] public float FullHitSpeed { get; set; } = 10f;
    /// <summary>Sounds farther away (m) than this are silent.</summary>
    [Export(PropertyHint.Range, "1,200,0.5")] public float Distance { get; set; } = 60f;
    /// <summary>The distance (m) within which a sound plays at its full volume; beyond, it falls off.</summary>
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float UnitSize { get; set; } = 3f;
    /// <summary>How many sounds play at once at most; read at start.</summary>
    [Export(PropertyHint.Range, "2,64")] public int Voices { get; set; } = 10;
    /// <summary>Each sound's pitch is varied by up to this factor (1: none).</summary>
    [Export(PropertyHint.Range, "1,1.5,0.01")] public float RandomPitch { get; set; } = 1.06f;

    private AudioStreamPlayer3D[] _voices = [];
    /// <summary>The voice to try first: the one after the last started, so the busy one taken is the longest-playing.</summary>
    private int _next;
    private AudioStream _kickFirst = null!, _kickSecond = null!;
    private AudioStreamRandomizer _hits = null!;

    public int SoundsPlayed { get; private set; }

    /// <summary>
    /// The volume (dB) of a bounce at <paramref name="speed"/> (m/s into the ground): null (silent) under
    /// <paramref name="minSpeed"/>, else <paramref name="maxDb"/> scaled by the speed's share of
    /// <paramref name="fullSpeed"/> in amplitude, at most <paramref name="maxDb"/> (a bounce at a tenth of
    /// the full speed is 20 dB quieter).
    /// </summary>
    public static float? HitVolumeDb(float speed, float minSpeed, float fullSpeed, float maxDb)
    {
        if (!(speed >= minSpeed) || !(speed > 0f))
            return null;
        float share = fullSpeed > 0f ? MathF.Min(1f, speed / fullSpeed) : 1f;
        return maxDb + Mathf.LinearToDb(share);
    }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _kickFirst = SoundFiles.Variants("ball_kick_01", 1f);
        _kickSecond = SoundFiles.Variants("ball_kick_02", 1f);
        _hits = SoundFiles.Variants("ball_hit", RandomPitch);
        _voices = new AudioStreamPlayer3D[Math.Max(2, Voices)];
        for (int v = 0; v < _voices.Length; v++)
        {
            _voices[v] = new AudioStreamPlayer3D { UnitSize = UnitSize, MaxDistance = Distance };
            AddChild(_voices[v]);
        }
        Pumpkins.Kicked += OnKicked;
        Pumpkins.Bounced += OnBounced;
    }

    public override void _ExitTree()
    {
        if (_voices.Length == 0) // subscribed along with them
            return;
        Pumpkins.Kicked -= OnKicked;
        Pumpkins.Bounced -= OnBounced;
    }

    private void OnKicked(Vector3 at)
    {
        if (!Audible(at))
            return;
        (float first, float second) = FlightAudio.Mix(GD.Randf());
        float pitch = RandomPitch > 1f ? (float)GD.RandRange(1.0 / RandomPitch, RandomPitch) : 1f;
        Play(_kickFirst, at, KickVolumeDb + Mathf.LinearToDb(Mathf.Max(first, 1e-4f)), pitch);
        Play(_kickSecond, at, KickVolumeDb + Mathf.LinearToDb(Mathf.Max(second, 1e-4f)), pitch);
    }

    private void OnBounced(Vector3 at, float speed)
    {
        if (HitVolumeDb(speed, MinHitSpeed, FullHitSpeed, HitVolumeDbMax) is float volume && Audible(at))
            Play(_hits, at, volume, 1f); // the randomizer varies the pitch
    }

    private bool Audible(Vector3 at)
    {
        Camera3D? camera = GetViewport().GetCamera3D();
        return camera == null || camera.GlobalPosition.DistanceSquaredTo(at) <= Distance * Distance;
    }

    private void Play(AudioStream stream, Vector3 at, float volumeDb, float pitch)
    {
        AudioStreamPlayer3D voice = Voice();
        voice.Stream = stream;
        voice.VolumeDb = volumeDb;
        voice.PitchScale = pitch;
        voice.GlobalPosition = at;
        voice.Play();
        SoundsPlayed++;
    }

    /// <summary>A voice that isn't playing, else the longest-playing one.</summary>
    private AudioStreamPlayer3D Voice()
    {
        for (int n = 0; n < _voices.Length; n++)
        {
            AudioStreamPlayer3D voice = _voices[(_next + n) % _voices.Length];
            if (voice.Playing)
                continue;
            _next = (_next + n + 1) % _voices.Length;
            return voice;
        }
        AudioStreamPlayer3D stolen = _voices[_next];
        _next = (_next + 1) % _voices.Length;
        return stolen;
    }
}
