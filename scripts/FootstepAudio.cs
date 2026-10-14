using System;
using Godot;

namespace Meadow;

/// <summary>
/// Plays a footstep in the grass whenever the player's gait lands a foot
/// (<see cref="PlayerController.Footstep"/>). A handful of variants from
/// <see cref="FootstepSynth"/> are rendered at startup; an
/// <see cref="AudioStreamRandomizer"/> picks one per step (never the same
/// twice running) with a little pitch variation, and the step's strength sets
/// the level.
/// </summary>
public partial class FootstepAudio : Node
{
    [Export] public PlayerController? Player { get; set; }
    [Export(PropertyHint.Range, "-40,6,0.5")] public float VolumeDb { get; set; } = -9f;
    [Export(PropertyHint.Range, "1,16")] public int Variants { get; set; } = 6;

    private const int Rate = 44100;

    private AudioStreamPlayer? _player;

    public int StepsPlayed { get; private set; }

    public override void _Ready()
    {
        var steps = new AudioStreamRandomizer
        {
            PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats,
            RandomPitch = 1.08f,
        };
        for (int i = 0; i < Math.Max(Variants, 1); i++)
            steps.AddStream(i, ToWav(FootstepSynth.Render(Rate, 1000 + i)));

        // Steps overlap when sprinting; let a few play at once.
        _player = new AudioStreamPlayer { Stream = steps, MaxPolyphony = 3 };
        AddChild(_player);
        if (Player != null)
            Player.Footstep += OnFootstep;
        else
            GD.PushError("FootstepAudio: Player is not assigned.");
    }

    public override void _ExitTree()
    {
        if (Player != null)
            Player.Footstep -= OnFootstep;
    }

    private void OnFootstep(float strength)
    {
        if (_player == null)
            return;
        _player.VolumeDb = VolumeDb + Mathf.LinearToDb(Mathf.Clamp(strength, 0.05f, 1.5f));
        _player.Play();
        StepsPlayed++;
    }

    private static AudioStreamWav ToWav(float[] samples)
    {
        var pcm = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
            BitConverter.TryWriteBytes(pcm.AsSpan(i * 2), (short)Mathf.Clamp(samples[i] * 32767f, -32768f, 32767f));
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = pcm };
    }
}
