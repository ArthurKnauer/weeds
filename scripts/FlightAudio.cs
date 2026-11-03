using System;
using Godot;

namespace Meadow;

/// <summary>
/// A rush of air when the player takes off flying (<see cref="PlayerController.TookOff"/>: F, the
/// double jump or the menu): the two recordings <c>fly_01.wav</c> and <c>fly_02.wav</c>
/// (<see cref="SoundFiles"/>) played together from their start, mixed by a random share each time
/// (<see cref="Mix"/>), at one random pitch for both so they stay in step.
/// </summary>
public partial class FlightAudio : Node
{
    [Export] public PlayerController Player { get; set; } = null!;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float VolumeDb { get; set; } = -15f;
    /// <summary>Both recordings' pitch is varied by up to this factor, the same for both (1: none).</summary>
    [Export(PropertyHint.Range, "1,1.5,0.01")] public float RandomPitch { get; set; } = 1.06f;

    private AudioStreamPlayer? _first;
    private AudioStreamPlayer? _second;

    public int TakeoffsPlayed { get; private set; }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _first = new AudioStreamPlayer { Stream = SoundFiles.Variants("fly_01", 1f) };
        AddChild(_first);
        _second = new AudioStreamPlayer { Stream = SoundFiles.Variants("fly_02", 1f) };
        AddChild(_second);
        Player.TookOff += OnTookOff;
    }

    public override void _ExitTree()
    {
        if (_first == null) // subscribed along with it
            return;
        Player.TookOff -= OnTookOff;
    }

    /// <summary>
    /// The two recordings' gains (linear) for a mix of <paramref name="share"/> (0: only the first,
    /// 1: only the second, clamped): an equal-power crossfade, so every mix sounds as loud.
    /// </summary>
    public static (float First, float Second) Mix(float share)
    {
        float angle = Math.Clamp(share, 0f, 1f) * MathF.PI / 2f;
        return (MathF.Cos(angle), MathF.Sin(angle));
    }

    private void OnTookOff()
    {
        (float first, float second) = Mix(GD.Randf());
        float pitch = RandomPitch > 1f ? (float)GD.RandRange(1.0 / RandomPitch, RandomPitch) : 1f;
        Play(_first!, first, pitch);
        Play(_second!, second, pitch);
        TakeoffsPlayed++;
    }

    private void Play(AudioStreamPlayer player, float gain, float pitch)
    {
        player.VolumeDb = VolumeDb + Mathf.LinearToDb(Mathf.Max(gain, 1e-4f));
        player.PitchScale = pitch;
        player.Play();
    }
}
