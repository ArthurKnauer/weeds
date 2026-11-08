using Godot;

namespace Meadow;

/// <summary>What happened to a mob, for the sounds (<see cref="MobAudio"/>) and the ball (<see cref="Pumpkins"/>).</summary>
public enum MobEventKind : byte
{
    /// <summary>A foot landed (a rigged mob walking near the player, <see cref="MobRig.Stepped"/>).</summary>
    Step,
    /// <summary>The player's attack hit it (<see cref="MobAction.Stunned"/>, also a hit again).</summary>
    Stunned,
    /// <summary>
    /// Its kick met the ball (<see cref="SoccerKick"/>, at the swing's contact): <see cref="MobEvent.Pumpkin"/> says
    /// which, <see cref="MobEvent.Kick"/> how, <see cref="MobEvent.Speed"/> how fast and <see cref="MobEvent.Aim"/> where.
    /// </summary>
    Kicked,
    /// <summary>The extended foot swept through a ball; Aim is the start of that sweep.</summary>
    TackledBall,
    /// <summary>A jumping head met the ball (<see cref="SoccerHeader"/>): it arcs to <see cref="MobEvent.Aim"/> (scene XZ), to <see cref="MobEvent.Target"/> if a team-mate.</summary>
    Headed,
    /// <summary>A slide tackle began (<see cref="SoccerSlide"/>): <see cref="MobAudio"/>'s slide.</summary>
    Slid,
}

/// <summary>
/// One thing that happened to a mob of <paramref name="Kind"/> this frame, at its feet
/// (<paramref name="Position"/>, scene space): <see cref="Mobs.Happened"/> tells them. A kick or a touch
/// names the ball's id (<paramref name="Pumpkin"/>, <see cref="MobStore.KickPumpkin"/>; else −1)
/// and the kicker's (<paramref name="Mob"/>, <see cref="MobStore.Id"/>; else −1), and a kick where it goes:
/// <paramref name="Aim"/> (scene XZ) and whom (<paramref name="Target"/>, <see cref="MobStore.KickAimMob"/>).
/// </summary>
public readonly record struct MobEvent(MobEventKind What, MobKind Kind, Vector3 Position, int Pumpkin = -1, int Mob = -1,
    int Target = -1, Vector2 Aim = default)
{
    /// <summary>The mob's size against its kind's (<see cref="MobStore.Scale"/>): a goalie's kick reaches farther.</summary>
    public float Scale { get; init; } = 1f;
    /// <summary>A kick's kind (<see cref="SoccerKickKind"/>) and launch speed (m/s, its strength with its error).</summary>
    public SoccerKickKind Kick { get; init; }
    public float Speed { get; init; }
    public float LoftDegrees { get; init; } = -1f;
    /// <summary>Timed shot target height, locked on release; null for other kicks.</summary>
    public float? TargetHeight { get; init; }
    /// <summary>A human J pass, validated on input, launches without waiting for the foot's facing or animation.</summary>
    public bool AssistedPass { get; init; }
    /// <summary>A touch's new velocity for the ball (scene XZ, m/s).</summary>
    public Vector2 Velocity { get; init; }

    /// <summary>Mob <paramref name="i"/>'s event, at its feet as the store has them.</summary>
    public static MobEvent Of(MobStore store, int i, MobEventKind what) =>
        new(what, store.Kind[i], new Vector3(store.Position[i].X, store.GroundHeight[i], store.Position[i].Y)) { Scale = store.Scale[i] };
}
