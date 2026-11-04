using System;
using Godot;

namespace Meadow;

/// <summary>
/// A ghost's song (<see cref="GhostSynth"/>), looped from where the ghost flies, with a Doppler
/// shift: the pitch follows how fast the distance to the camera changes (<see cref="GhostSynth.DopplerPitch"/>,
/// smoothed over <see cref="SmoothSeconds"/>), so a fly-by sings high coming and low going. Measuring the
/// distance, not velocities, keeps it steady through floating-origin shifts, which move both ends; a
/// jump faster than half the speed of sound (a teleport) is ignored. It starts at the tune's first note
/// as the ghost appears. Frozen time holds the pitch.
/// </summary>
public partial class GhostVoice : AudioStreamPlayer3D
{
    public const float SpeedOfSound = 343f, SmoothSeconds = 0.1f;

    /// <summary>The ghost's fade-in (0 to 1), scaling the volume.</summary>
    public float Loudness { get; set; } = 1f;
    /// <summary>The volume (dB) at full loudness.</summary>
    public float SongVolumeDb { get; set; }

    private float _distance = -1f, _closingRate;

    public override void _Ready() => Play(); // from the tune's first note

    public override void _Process(double delta)
    {
        VolumeDb = SongVolumeDb + Mathf.LinearToDb(Mathf.Max(Loudness, 1e-4f));
        Camera3D? camera = GetViewport().GetCamera3D();
        float dt = (float)delta;
        if (camera == null || !(dt > 0f))
            return;
        float distance = GlobalPosition.DistanceTo(camera.GlobalPosition);
        if (_distance >= 0f)
        {
            float rate = (distance - _distance) / dt;
            if (MathF.Abs(rate) < 0.5f * SpeedOfSound)
                _closingRate += (rate - _closingRate) * (1f - MathF.Exp(-dt / SmoothSeconds));
        }
        _distance = distance;
        PitchScale = GhostSynth.DopplerPitch(_closingRate, SpeedOfSound);
    }
}
