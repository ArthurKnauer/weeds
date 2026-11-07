using Godot;

namespace Meadow;

/// <summary>
/// The one place that decides what a head looks at (the players' through <c>Mobs.LookAtBall</c>, the wandering Death's,
/// the player's Death's, all through <see cref="Pumpkins.LookTarget"/>): pure logic, no scene.
/// </summary>
public static class LookTargets
{
    /// <summary>
    /// The point (scene space) a head looks at, null for straight ahead. A dribbler looks where it is going (null); while
    /// someone else dribbles, everyone looks at the dribbler's head (<paramref name="dribblerHead"/>); with no dribbler, at the
    /// ghost while it collects a ball (<paramref name="collector"/>), else at <paramref name="nearestBall"/>.
    /// </summary>
    public static Vector3? Choose(bool lookerDribbles, Vector3? dribblerHead, Vector3? collector, Vector3? nearestBall)
    {
        if (lookerDribbles)
            return null;
        return dribblerHead ?? collector ?? nearestBall;
    }
}
