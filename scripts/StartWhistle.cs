using Godot;

namespace Meadow;

/// <summary>The referee's whistle (whistle.wav, <see cref="SoundFiles"/>) once as the game starts.</summary>
public partial class StartWhistle : AudioStreamPlayer
{
    public override void _Ready()
    {
        Name = "StartWhistle";
        Stream = GD.Load<AudioStream>(SoundFiles.Folder + "whistle.wav");
        Play();
    }
}
