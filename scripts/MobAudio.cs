using System;
using Godot;

namespace Meadow;

/// <summary>
/// The skeletons' sounds, where they happen (<see cref="Mobs.Happened"/>): a footstep when a foot
/// lands (<see cref="MobEventKind.Step"/>; a zombie's are <c>zombie_footstep_NN.wav</c>), a rattle when the player's attack or a ball hits one
/// (<see cref="MobEventKind.Stunned"/>; a zombie growls instead, <c>zombie_growl_NN.wav</c>), a slide as a
/// slide tackle starts (<see cref="MobEventKind.Slid"/>, <c>slide.wav</c>), from the
/// recordings (<see cref="SoundFiles"/>: the footsteps' variants at random, never the same twice running).
/// They play on a pool of <see cref="Voices"/> positional players: a footstep finding all of them busy is
/// dropped, a rattle or a growl takes the longest-playing one. Sounds farther from the camera than
/// their distance aren't played at all.
/// </summary>
public partial class MobAudio : Node3D
{
    [Export] public Mobs Mobs { get; set; } = null!;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float StepVolumeDb { get; set; } = -8f;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float RattleVolumeDb { get; set; } = -6f;
    /// <summary>A slide tackle's sound (slide.wav), at its start, heard as far as a hit.</summary>
    [Export(PropertyHint.Range, "-40,12,0.5")] public float SlideVolumeDb { get; set; } = -2f;
    /// <summary>Footsteps farther away (m) than this are silent.</summary>
    [Export(PropertyHint.Range, "1,200,0.5")] public float StepDistance { get; set; } = 25f;
    /// <summary>Rattles and growls farther away (m) than this are silent.</summary>
    [Export(PropertyHint.Range, "1,200,0.5")] public float HitDistance { get; set; } = 60f;
    /// <summary>The distance (m) within which a sound plays at its full volume; beyond, it falls off.</summary>
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float UnitSize { get; set; } = 3f;
    /// <summary>How many sounds play at once at most; read at start.</summary>
    [Export(PropertyHint.Range, "1,64")] public int Voices { get; set; } = 12;

    // The sounds' heights above the feet (m): steps at the feet, the rattle at the chest.
    private const float StepHeight = 0f, RattleHeight = 1.2f;

    private AudioStreamPlayer3D[] _voices = [];
    /// <summary>The voice to try first: the one after the last started, so the busy one taken is the longest-playing.</summary>
    private int _next;
    private AudioStreamRandomizer _steps = null!, _zombieSteps = null!, _rattle = null!, _growl = null!, _slide = null!;

    public int SoundsPlayed { get; private set; }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _steps = SoundFiles.Variants("skeleton_footstep", 1.1f);
        _zombieSteps = SoundFiles.Variants("zombie_footstep", 1.1f);
        _rattle = SoundFiles.Variants("skeleton_rattle", 1.08f);
        _growl = SoundFiles.Variants("zombie_growl", 1.05f);
        _slide = SoundFiles.Variants("slide", 1.06f);
        _voices = new AudioStreamPlayer3D[Math.Max(1, Voices)];
        for (int v = 0; v < _voices.Length; v++)
        {
            _voices[v] = new AudioStreamPlayer3D { UnitSize = UnitSize };
            AddChild(_voices[v]);
        }
        Mobs.Happened += OnHappened;
    }

    public override void _ExitTree()
    {
        if (_voices.Length > 0) // subscribed along with them
            Mobs.Happened -= OnHappened;
    }

    private void OnHappened(MobEvent happened)
    {
        if (!MobKinds.IsSkeletal(happened.Kind) || happened.What is not (MobEventKind.Step or MobEventKind.Stunned or MobEventKind.Slid))
            return; // a kick: the ball's sound (PumpkinAudio)
        bool step = happened.What == MobEventKind.Step;
        (AudioStream stream, float volume, float distance, float height) = happened.What switch
        {
            MobEventKind.Step => (happened.Kind == MobKind.Zombie ? _zombieSteps : _steps, StepVolumeDb, StepDistance, StepHeight),
            MobEventKind.Slid => (_slide, SlideVolumeDb, HitDistance, StepHeight),
            _ => (happened.Kind == MobKind.Zombie ? _growl : _rattle, RattleVolumeDb, HitDistance, RattleHeight),
        };
        Vector3 at = happened.Position + new Vector3(0f, height, 0f);
        Camera3D? camera = GetViewport().GetCamera3D();
        if (camera != null && camera.GlobalPosition.DistanceSquaredTo(at) > distance * distance)
            return;
        AudioStreamPlayer3D? voice = Voice(steal: !step);
        if (voice == null)
            return;
        voice.Stream = stream;
        voice.VolumeDb = volume;
        voice.MaxDistance = distance;
        voice.UnitSize = UnitSize;
        voice.GlobalPosition = at;
        voice.Play();
        SoundsPlayed++;
    }

    /// <summary>A voice that isn't playing, or with <paramref name="steal"/> the longest-playing one; else null.</summary>
    private AudioStreamPlayer3D? Voice(bool steal)
    {
        for (int n = 0; n < _voices.Length; n++)
        {
            int v = (_next + n) % _voices.Length;
            if (!_voices[v].Playing)
            {
                _next = (v + 1) % _voices.Length;
                return _voices[v];
            }
        }
        if (!steal)
            return null;
        AudioStreamPlayer3D taken = _voices[_next];
        _next = (_next + 1) % _voices.Length;
        return taken;
    }
}
