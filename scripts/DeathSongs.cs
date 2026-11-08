using System;
using Godot;

namespace Meadow;

/// <summary>
/// The order Death's songs play in (<see cref="DeathSongs"/>), as plain logic: a random order of all of them, one after
/// another; once all have played, a new random order that doesn't start with the song just heard. <see cref="Reset"/> (a
/// new match) draws a new order from its start.
/// </summary>
public sealed class DeathPlaylist
{
	private readonly int[] _order;
	private uint _rng;

	/// <summary>The songs in the order they play this round (indices 0 … count − 1), and the one playing now.</summary>
	public ReadOnlySpan<int> Order => _order;
	public int Position { get; private set; }
	public int Current => _order.Length > 0 ? _order[Position] : -1;

	public DeathPlaylist(int count, uint seed)
	{
		_order = new int[Math.Max(0, count)];
		_rng = seed;
		Reset();
	}

	/// <summary>A new random order, from its first song.</summary>
	public void Reset() => Shuffle(-1);

	/// <summary>The next song (returned): the next of this order, or the first of a new one.</summary>
	public int Next()
	{
		if (_order.Length == 0)
			return -1;
		if (Position + 1 < _order.Length)
			Position++;
		else
			Shuffle(Current);
		return Current;
	}

	// Fisher-Yates over all songs, `avoid` (the one just played) kept off the first place while there are two or more.
	private void Shuffle(int avoid)
	{
		for (int k = 0; k < _order.Length; k++)
			_order[k] = k;
		for (int k = _order.Length - 1; k > 0; k--)
		{
			int j = (int)(MobRandom.Next(ref _rng) % (uint)(k + 1));
			(_order[k], _order[j]) = (_order[j], _order[k]);
		}
		if (_order.Length > 1 && _order[0] == avoid)
			(_order[0], _order[^1]) = (_order[^1], _order[0]);
		Position = 0;
	}
}

/// <summary>
/// Death's music: the songs in assets/music/ (<see cref="Files"/>, mono Ogg Vorbis from the WAVs in
/// ~/Documents/assets/spooky/songs/) one after another from where Death walks, in the <see cref="DeathPlaylist"/>'s random
/// order; a new match (<see cref="Pumpkins.MatchReset"/>) starts a new order. Heard across the pitch
/// (<see cref="UnitSize"/>, <see cref="MaxDistance"/>). A child of the <see cref="DeathWalker"/>, at its chest.
/// </summary>
public partial class DeathSongs : AudioStreamPlayer3D
{
	public static readonly string[] Files =
	[
		"res://assets/music/audiocoffee_halloween_1.ogg", "res://assets/music/audiocoffee_halloween_2.ogg",
		"res://assets/music/audiocoffee_halloween_3.ogg", "res://assets/music/audiocoffee_halloween_4.ogg",
		"res://assets/music/audiocoffee_halloween_5.ogg", "res://assets/music/audiocoffee_halloween_6.ogg",
		"res://assets/music/audiocoffee_halloween_7.ogg", "res://assets/music/audiocoffee_halloween_8.ogg",
	];
	/// <summary>Loudness (dB, 0.375 of full), full within this many metres, silent beyond the distance (m); and how high on Death it plays.</summary>
	public const float SongVolumeDb = -10.0f, SongUnitSize = 20f, SongDistance = 250f, ChestHeight = 2f;
	/// <summary>The "radio" filter, a little: the songs' band (Hz) on their own bus, and the mild distortion (0-1) of a small speaker.</summary>
	public const float RadioLowHz = 180f, RadioHighHz = 7000f, RadioDrive = 0.05f;
	/// <summary>The songs play at this share of their speed, so slower and lower (pitch scale).</summary>
	public const float SongSpeed = 0.75f;
	private const string RadioBus = "DeathRadio";

	private AudioStream?[] _songs = [];
	private DeathPlaylist? _playlist;
	private Pumpkins? _pumpkins;

	public override void _Ready()
	{
		Name = "DeathSongs";
		Position = new Vector3(0f, ChestHeight, 0f);
		UnitSize = SongUnitSize;
		MaxDistance = SongDistance;
		VolumeDb = SongVolumeDb;
		PitchScale = SongSpeed;
		Bus = EnsureRadioBus();
		_songs = Array.ConvertAll(Files, f => ResourceLoader.Exists(f) ? GD.Load<AudioStream>(f) : null);
		if (Array.IndexOf(_songs, null) is int missing && missing >= 0)
			GD.PushError($"Death's song {Files[missing]} is missing");
		// A random order each launch; the same in an automated run (bench, screenshot, tests).
		uint seed = CommandLine.AutomatedRun ? MobRandom.Seed(1313, 0xD5) : (uint)System.Random.Shared.Next() | 1u;
		_playlist = new DeathPlaylist(_songs.Length, seed);
		Finished += () => PlaySong(_playlist.Next());
		PlaySong(_playlist.Current);
	}

	// A bus with a high-pass, a low-pass and a touch of distortion, made once.
	private static string EnsureRadioBus()
	{
		if (AudioServer.GetBusIndex(RadioBus) >= 0)
			return RadioBus;
		AudioServer.AddBus();
		int bus = AudioServer.BusCount - 1;
		AudioServer.SetBusName(bus, RadioBus);
		AudioServer.AddBusEffect(bus, new AudioEffectHighPassFilter { CutoffHz = RadioLowHz });
		AudioServer.AddBusEffect(bus, new AudioEffectLowPassFilter { CutoffHz = RadioHighHz });
		AudioServer.AddBusEffect(bus, new AudioEffectDistortion { Mode = AudioEffectDistortion.ModeEnum.Overdrive, Drive = RadioDrive, PostGain = -1f });
		return RadioBus;
	}

	public override void _Process(double delta)
	{
		// The pumpkins exist once the field has; a new match restarts the music in a new order.
		if (_pumpkins == null && GetParent()?.GetParent()?.GetNodeOrNull<Pumpkins>("Pumpkins") is Pumpkins pumpkins)
		{
			_pumpkins = pumpkins;
			_pumpkins.MatchReset += OnMatchReset;
			SetProcess(false);
		}
	}

	public override void _ExitTree()
	{
		if (_pumpkins != null && IsInstanceValid(_pumpkins))
			_pumpkins.MatchReset -= OnMatchReset;
	}

	private void OnMatchReset()
	{
		if (_playlist == null)
			return;
		_playlist.Reset();
		PlaySong(_playlist.Current);
	}

	private void PlaySong(int song)
	{
		if (song < 0 || song >= _songs.Length || _songs[song] is not AudioStream stream)
			return;
		Stream = stream;
		Play();
	}
}
