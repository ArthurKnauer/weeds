using Godot;

namespace Meadow;

/// <summary>
/// A woosh whenever the player attacks (<see cref="PlayerController.Attacked"/>), hit or miss:
/// one of the woosh recordings (<see cref="SoundFiles"/>, <c>woosh_NN.wav</c>) at random, never
/// the same twice running, with a little pitch variation. A swing that cuts grass
/// (<see cref="GrassCutting.Cut"/>) adds a cut (<c>grass_cut_NN.wav</c>) and turns its woosh
/// down by <see cref="CutWooshDb"/>.
/// </summary>
public partial class AttackAudio : Node
{
    [Export] public PlayerController Player { get; set; } = null!;
    [Export] public GrassCutting Cutting { get; set; } = null!;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float VolumeDb { get; set; } = -10f;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float CutVolumeDb { get; set; } = -10f;
    /// <summary>The woosh's change when the swing cuts grass: −6 dB, half as loud.</summary>
    [Export(PropertyHint.Range, "-24,0,0.5")] public float CutWooshDb { get; set; } = -6f;

    private AudioStreamPlayer? _player;
    private AudioStreamPlayer? _cut;

    public int WooshesPlayed { get; private set; }
    public int CutsPlayed { get; private set; }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _player = new AudioStreamPlayer { Stream = SoundFiles.Variants("woosh", 1.06f), MaxPolyphony = 2 };
        AddChild(_player);
        _cut = new AudioStreamPlayer { Stream = SoundFiles.Variants("grass_cut", 1.06f), MaxPolyphony = 2 };
        AddChild(_cut);
        Player.Attacked += OnAttacked;
        Cutting.Cut += OnCut;
    }

    public override void _ExitTree()
    {
        if (_player == null) // subscribed along with it
            return;
        Player.Attacked -= OnAttacked;
        Cutting.Cut -= OnCut;
    }

    private void OnAttacked()
    {
        _player!.VolumeDb = VolumeDb;
        _player.Play();
        WooshesPlayed++;
    }

    /// <summary>The cut comes as the blade meets the grass, just after the swing's woosh started: turned down as it plays.</summary>
    private void OnCut()
    {
        _player!.VolumeDb = VolumeDb + CutWooshDb;
        _cut!.VolumeDb = CutVolumeDb;
        _cut.Play();
        CutsPlayed++;
    }
}
