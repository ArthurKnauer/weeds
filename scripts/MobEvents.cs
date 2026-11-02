using Godot;

namespace Meadow;

/// <summary>What happened to a mob, for the sounds (<see cref="MobAudio"/>).</summary>
public enum MobEventKind : byte
{
    /// <summary>A foot landed (a rigged mob walking near the player, <see cref="MobRig.Stepped"/>).</summary>
    Step,
    /// <summary>The player's attack hit it (<see cref="MobAction.Stunned"/>, also a hit again).</summary>
    Stunned,
    /// <summary>The player landed on it (<see cref="MobAction.Squashed"/>).</summary>
    Squashed,
}

/// <summary>
/// One thing that happened to a mob of <paramref name="Kind"/> this frame, at its feet
/// (<paramref name="Position"/>, scene space): <see cref="Mobs.Happened"/> tells them.
/// </summary>
public readonly record struct MobEvent(MobEventKind What, MobKind Kind, Vector3 Position)
{
    /// <summary>Mob <paramref name="i"/>'s event, at its feet as the store has them.</summary>
    public static MobEvent Of(MobStore store, int i, MobEventKind what) =>
        new(what, store.Kind[i], new Vector3(store.Position[i].X, store.GroundHeight[i], store.Position[i].Y));
}
