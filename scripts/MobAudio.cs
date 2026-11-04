using System;
using Godot;

namespace Meadow;

/// <summary>
/// The skeletons' sounds, where they happen (<see cref="Mobs.Happened"/>): a footstep when a foot
/// lands (<see cref="MobEventKind.Step"/>), a rattle when the player's attack or a ball hits one
/// (<see cref="MobEventKind.Stunned"/>; a zombie growls instead, <c>zombie_growl_NN.wav</c>) and an oof when the player squashes one
/// (<see cref="MobEventKind.Squashed"/>), from the recordings (<see cref="SoundFiles"/>: the
/// footsteps' variants at random, never the same twice running). They play on a pool of
/// <see cref="Voices"/> positional players: a footstep finding all of them busy is dropped,
/// a rattle or an oof takes the longest-playing one. Sounds farther from the camera than
/// their distance aren't played at all.
/// </summary>
public partial class MobAudio : Node3D
{
    [Export] public Mobs Mobs { get; set; } = null!;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float StepVolumeDb { get; set; } = -8f;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float RattleVolumeDb { get; set; } = -6f;
    [Export(PropertyHint.Range, "-40,12,0.5")] public float OofVolumeDb { get; set; } = -3f;
    /// <summary>Footsteps farther away (m) than this are silent.</summary>
    [Export(PropertyHint.Range, "1,200,0.5")] public float StepDistance { get; set; } = 25f;
    /// <summary>Rattles and oofs farther away (m) than this are silent.</summary>
    [Export(PropertyHint.Range, "1,200,0.5")] public float HitDistance { get; set; } = 60f;
    /// <summary>The distance (m) within which a sound plays at its full volume; beyond, it falls off.</summary>
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float UnitSize { get; set; } = 3f;
    /// <summary>How many sounds play at once at most; read at start.</summary>
    [Export(PropertyHint.Range, "1,64")] public int Voices { get; set; } = 12;

    // The sounds' heights above the feet (m): steps at the feet, the rattle at the chest, the oof flat on the ground.
    private const float StepHeight = 0f, RattleHeight = 1.2f, OofHeight = 0.3f;

    private AudioStreamPlayer3D[] _voices = [];
    /// <summary>The voice to try first: the one after the last started, so the busy one taken is the longest-playing.</summary>
    private int _next;
    private AudioStreamRandomizer _steps = null!, _rattle = null!, _growl = null!, _oof = null!;

    public int SoundsPlayed { get; private set; }

    public override void _Ready()
    {
        if (!NodeRefs.Validate(this))
            return;
        _steps = SoundFiles.Variants("skeleton_footstep", 1.1f);
        _rattle = SoundFiles.Variants("skeleton_rattle", 1.08f);
        _growl = SoundFiles.Variants("zombie_growl", 1.05f);
        _oof = SoundFiles.Variants("skeleton_oof", 1.05f);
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
        if (!MobKinds.IsSkeletal(happened.Kind) || happened.What == MobEventKind.Kicked)
            return;
        (AudioStream stream, float volume, float distance, float height) = happened.What switch
        {
            MobEventKind.Step => (_steps, StepVolumeDb, StepDistance, StepHeight),
            MobEventKind.Stunned => (happened.Kind == MobKind.Zombie ? _growl : _rattle, RattleVolumeDb, HitDistance, RattleHeight),
            _ => ((AudioStream)_oof, OofVolumeDb, HitDistance, OofHeight),
        };
        Vector3 at = happened.Position + new Vector3(0f, height, 0f);
        Camera3D? camera = GetViewport().GetCamera3D();
        if (camera != null && camera.GlobalPosition.DistanceSquaredTo(at) > distance * distance)
            return;
        AudioStreamPlayer3D? voice = Voice(steal: happened.What != MobEventKind.Step);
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
