using Godot;

namespace Meadow;

/// <summary>
/// Other walkers that block a walker sideways, without physics (the mobs,
/// <see cref="Mobs"/>): upright capsules (<see cref="MobBody"/>), unlike the
/// ground's <see cref="IObstacles"/> they have a height span, so a walker can pass
/// over one in a jump.
/// </summary>
public interface IBodies
{
    /// <summary>
    /// Where a walker of <paramref name="radius"/>, feet at <paramref name="from"/> and
    /// <paramref name="height"/> tall, ends up moving toward <paramref name="to"/>:
    /// <paramref name="to"/> pushed out of the bodies it would overlap, so it slides round
    /// them. One already inside a body may move out of it, not deeper.
    /// </summary>
    Vector3 Slide(Vector3 from, Vector3 to, float radius, float height);
}
