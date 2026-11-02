using Godot;

namespace Meadow;

/// <summary>
/// A woosh whenever the player attacks (<see cref="PlayerController.Attacked"/>), hit or miss:
/// one of the woosh recordings (<see cref="SoundFiles"/>, <c>woosh_NN.wav</c>) at random, never
/// the same twice running, with a little pitch variation.
/// </summary>
public partial class AttackAudio : Node
{
    [Export] public PlayerController Player { get; set; } = null!;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float VolumeDb { get; set; } = -10f;

    private AudioStreamPlayer? _player;

    public int WooshesPlayed { get; private set; }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _player = new AudioStreamPlayer { Stream = SoundFiles.Variants("woosh", 1.06f), MaxPolyphony = 2 };
        AddChild(_player);
        Player.Attacked += OnAttacked;
    }

    public override void _ExitTree()
    {
        if (_player != null) // subscribed along with it
            Player.Attacked -= OnAttacked;
    }

    private void OnAttacked()
    {
        _player!.VolumeDb = VolumeDb;
        _player.Play();
        WooshesPlayed++;
    }
}
