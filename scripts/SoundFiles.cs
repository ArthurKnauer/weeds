using Godot;

namespace Meadow;

/// <summary>The recorded sounds in <see cref="Folder"/>, one file each or numbered variants.</summary>
public static class SoundFiles
{
    public const string Folder = "res://assets/sounds/";

    /// <summary>
    /// <paramref name="name"/>.wav, or its numbered variants <paramref name="name"/>_01.wav, _02.wav, …
    /// (as many as there are), in a randomizer that picks one per play (never the same twice
    /// running when there are several) at a pitch varied by up to <paramref name="randomPitch"/>
    /// (a factor, 1 none). Missing altogether: an empty randomizer, and an error.
    /// </summary>
    public static AudioStreamRandomizer Variants(string name, float randomPitch)
    {
        var variants = new AudioStreamRandomizer { RandomPitch = randomPitch };
        if (ResourceLoader.Exists(Folder + name + ".wav"))
            variants.AddStream(-1, GD.Load<AudioStream>(Folder + name + ".wav"));
        for (int n = 1; ResourceLoader.Exists($"{Folder}{name}_{n:00}.wav"); n++)
            variants.AddStream(-1, GD.Load<AudioStream>($"{Folder}{name}_{n:00}.wav"));
        if (variants.StreamsCount == 0)
            GD.PushError($"No sound {Folder}{name}.wav or {name}_01.wav");
        variants.PlaybackMode = variants.StreamsCount > 1
            ? AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats
            : AudioStreamRandomizer.PlaybackModeEnum.Random;
        return variants;
    }
}
