using System;
using Godot;

namespace Meadow;

/// <summary>
/// The pumpkins' sounds, where they happen (<see cref="Pumpkins"/>): a kick or the player's hit
/// (<see cref="Pumpkins.Kicked"/>) plays <c>ball_kick_01.wav</c> and <c>ball_kick_02.wav</c> together
/// from their start, mixed by a random share each time (<see cref="FlightAudio.Mix"/>, equal power) at
/// one random pitch for both; a bounce off the ground (<see cref="Pumpkins.Bounced"/>) plays one of the
/// <c>ball_hit_NN.wav</c> (split from ball_hit_grass.wav by tools/split_sounds.py, never the same twice
/// running) as loud as its impact speed says (<see cref="HitVolumeDb"/>), and nothing under
/// <see cref="MinHitSpeed"/>; a pumpkin stunning a skeleton (<see cref="Pumpkins.SkeletonHit"/>) plays one of
/// the three <c>hit_by_ball_NN.wav</c> (split by tools/split_sounds.py), on top of the stun's rattle, and
/// so does a ball bouncing off a goal's post or crossbar from <see cref="MinHitSpeed"/> on
/// (<see cref="Pumpkins.PostHit"/>); a ball through a goal plays <c>goal.wav</c> (<see cref="Pumpkins.Scored"/>); a steal plays <c>whiff.wav</c> at the ball (<see cref="Mobs.Stole"/>) and a goal makes the scoring team cheer (<see cref="Mobs.Cheered"/>, <see cref="SoccerCheers"/>). They play on a pool of <see cref="Voices"/> positional players, a sound
/// finding all busy taking the longest-playing one; farther from the camera than
/// <see cref="Distance"/> they aren't played.
/// </summary>
public partial class PumpkinAudio : Node3D
{
    [Export] public Pumpkins Pumpkins { get; set; } = null!;
    [Export(PropertyHint.Range, "-40,24,0.5")] public float KickVolumeDb { get; set; } = 8f;
    /// <summary>A bounce at <see cref="FullHitSpeed"/> or faster plays at this volume.</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float HitVolumeDbMax { get; set; } = 8f;
    /// <summary>A pumpkin stunning a skeleton plays one of the <c>hit_by_ball_NN.wav</c> at this volume, on top of the stun's rattle (<see cref="MobAudio"/>).</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float SkeletonHitVolumeDb { get; set; } = 0f;
    /// <summary>A ball through a goal plays <c>goal.wav</c> at this volume, as it starts to glow.</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float GoalVolumeDb { get; set; } = 6f;
    /// <summary>A kick that met no ball: one of the eight whooshes (kick_air_NN.wav, from kick_air_8.wav by tools/split_sounds.py --floor -48), at the kicker's knee.</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float AirKickVolumeDb { get; set; } = 0f;
    /// <summary>A puff of smoke at a restart (<see cref="Pumpkins.Poofed"/>): poof.wav as the ball or the taker vanishes, poof_reversed.wav as it appears.</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float PoofVolumeDb { get; set; } = 12f;
    /// <summary>A steal (<see cref="Mobs.Stole"/>): whiff.wav at the ball, heard as far as <see cref="Distance"/>.</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float WhiffVolumeDb { get; set; } = 6f;
    /// <summary>A goal's cheers (<see cref="Mobs.Cheered"/>, <see cref="SoccerCheers"/>): a near player's own voice, within <see cref="CheerDistance"/> of the camera.</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float CheerVolumeDb { get; set; } = 9f; // twice the amplitude of the 3 dB it was (the user's call, 2026-11-08)
    /// <summary>The far players' shared yay_many.wav (laugh.wav after an own goal), at the median of their places; it fills the pitch (<see cref="CrowdUnitSize"/>, <see cref="CrowdDistance"/>).</summary>
    [Export(PropertyHint.Range, "-40,24,0.5")] public float CrowdVolumeDb { get; set; } = 3f;
    /// <summary>A near cheer plays at full volume within this many metres, and is silent beyond <see cref="CheerDistance"/>.</summary>
    [Export(PropertyHint.Range, "0.1,50,0.1")] public float CheerUnitSize { get; set; } = 4f;
    [Export(PropertyHint.Range, "1,300,0.5")] public float CheerDistance { get; set; } = 80f;
    /// <summary>The far cheer's own reach: the field is about 100 m long, so it carries across it, and the median stands far from the listener.</summary>
    [Export(PropertyHint.Range, "0.1,100,0.1")] public float CrowdUnitSize { get; set; } = 30f;
    [Export(PropertyHint.Range, "1,500,0.5")] public float CrowdDistance { get; set; } = 250f;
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
    private AudioStreamRandomizer _whiff = null!, _crowd = null!, _laugh = null!;
    private readonly AudioStreamRandomizer[][] _cheers = new AudioStreamRandomizer[2][];
    /// <summary>Cheers waiting out their delay: when (seconds of play from now, counted down by the frame), what, where and how.</summary>
    private readonly System.Collections.Generic.List<(float Wait, Cheer Cheer, int Team)> _pending = [];
    private AudioStreamRandomizer _hits = null!, _skeletonHits = null!, _goal = null!, _airKicks = null!, _poof = null!, _poofReversed = null!;
    /// <summary>The skeleton's hit sound plays this high (m) above its feet: the chest, where the rattle plays.</summary>
    private const float SkeletonHitHeight = 1.2f;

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
        _skeletonHits = SoundFiles.Variants("hit_by_ball", RandomPitch);
        _goal = SoundFiles.Variants("goal", 1f);
        _airKicks = SoundFiles.Variants("kick_air", RandomPitch);
        _poof = SoundFiles.Variants("poof", 1f);
        _poofReversed = SoundFiles.Variants("poof_reversed", 1f);
        _whiff = SoundFiles.Variants("whiff", 1f);
        _crowd = SoundFiles.Variants(SoccerCheers.SoundName(0, SoccerCheers.Crowd), 1f);
        _laugh = SoundFiles.Variants(SoccerCheers.SoundName(0, SoccerCheers.Laugh), 1f);
        for (int team = 0; team < 2; team++)
        {
            _cheers[team] = new AudioStreamRandomizer[SoccerCheers.Voices];
            for (int v = 0; v < SoccerCheers.Voices; v++)
                _cheers[team][v] = SoundFiles.Variants(SoccerCheers.SoundName(team, v + 1), 1f);
        }
        _voices = new AudioStreamPlayer3D[Math.Max(2, Voices)];
        for (int v = 0; v < _voices.Length; v++)
        {
            _voices[v] = new AudioStreamPlayer3D { UnitSize = UnitSize, MaxDistance = Distance };
            AddChild(_voices[v]);
        }
        Pumpkins.Kicked += OnKicked;
        Pumpkins.Bounced += OnBounced;
        Pumpkins.SkeletonHit += OnSkeletonHit;
        Pumpkins.PostHit += OnPostHit;
        Pumpkins.Scored += OnScored;
        Pumpkins.AirKicked += OnAirKicked;
        Pumpkins.Poofed += OnPoofed;
        Pumpkins.Mobs.Stole += OnStole;
        Pumpkins.Mobs.Cheered += OnCheered;
    }

    public override void _Process(double delta)
    {
        for (int n = _pending.Count - 1; n >= 0; n--)
        {
            (float wait, Cheer cheer, int team) = _pending[n];
            wait -= (float)delta;
            if (wait > 0f)
            {
                _pending[n] = (wait, cheer, team);
                continue;
            }
            _pending.RemoveAt(n);
            bool crowd = cheer.Voice is SoccerCheers.Crowd or SoccerCheers.Laugh;
            float reach = crowd ? CrowdDistance : CheerDistance;
            if (Audible(cheer.At + new Vector3(0f, 1.2f, 0f), reach))
                Play(cheer.Voice == SoccerCheers.Laugh ? _laugh : crowd ? _crowd : _cheers[team][cheer.Voice - 1], cheer.At + new Vector3(0f, 1.2f, 0f),
                    crowd ? CrowdVolumeDb : CheerVolumeDb, 1f, crowd ? CrowdUnitSize : CheerUnitSize, reach);
        }
    }

    private void OnStole(Vector3 at)
    {
        if (Audible(at))
            Play(_whiff, at, WhiffVolumeDb, 1f);
    }

    // A goal's cheer: starts after its own delay (drawn in SoccerCheers.Plan); a new match or goal doesn't cancel the earlier ones, they are short.
    private void OnCheered(int team, Cheer cheer) => _pending.Add((cheer.Delay, cheer, team));

    public override void _ExitTree()
    {
        if (_voices.Length == 0) // subscribed along with them
            return;
        Pumpkins.Kicked -= OnKicked;
        Pumpkins.Bounced -= OnBounced;
        Pumpkins.SkeletonHit -= OnSkeletonHit;
        Pumpkins.PostHit -= OnPostHit;
        Pumpkins.Scored -= OnScored;
        Pumpkins.AirKicked -= OnAirKicked;
        Pumpkins.Poofed -= OnPoofed;
        Pumpkins.Mobs.Stole -= OnStole;
        Pumpkins.Mobs.Cheered -= OnCheered;
    }

    private void OnPoofed(Vector3 at, bool appearing)
    {
        if (Audible(at))
            Play(appearing ? _poofReversed : _poof, at, PoofVolumeDb, 1f);
    }

    private void OnAirKicked(Vector3 feet)
    {
        Vector3 at = feet + new Vector3(0f, 0.5f, 0f);
        if (Audible(at))
            Play(_airKicks, at, AirKickVolumeDb, 1f); // the randomizer varies the pitch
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

    private void OnSkeletonHit(Vector3 feet)
    {
        Vector3 at = feet + new Vector3(0f, SkeletonHitHeight, 0f);
        if (Audible(at))
            Play(_skeletonHits, at, SkeletonHitVolumeDb, 1f); // the randomizer varies the pitch
    }

    // A ball off a goal's post or bar: the skeleton's boing, from MinHitSpeed on.
    private void OnPostHit(Vector3 at, float speed)
    {
        if (speed >= MinHitSpeed && Audible(at))
            Play(_skeletonHits, at, SkeletonHitVolumeDb, 1f);
    }

    private void OnScored(Vector3 at)
    {
        if (Audible(at))
            Play(_goal, at, GoalVolumeDb, 1f);
    }

    private bool Audible(Vector3 at, float reach = -1f)
    {
        if (reach < 0f)
            reach = Distance;
        Camera3D? camera = GetViewport().GetCamera3D();
        return camera == null || camera.GlobalPosition.DistanceSquaredTo(at) <= reach * reach;
    }

    // unitSize / maxDistance: the sound's own reach (negative: the pool's UnitSize and Distance).
    private void Play(AudioStream stream, Vector3 at, float volumeDb, float pitch, float unitSize = -1f, float maxDistance = -1f)
    {
        AudioStreamPlayer3D voice = Voice();
        voice.UnitSize = unitSize >= 0f ? unitSize : UnitSize;
        voice.MaxDistance = maxDistance >= 0f ? maxDistance : Distance;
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
