using Godot;

namespace Meadow;

/// <summary>
/// Things that block a walker sideways, without physics: an <see cref="IGround"/>
/// can implement this too when parts of it are too steep to step onto.
/// </summary>
public interface IObstacles
{
    /// <summary>
    /// Where a body of <paramref name="radius"/>, feet at <paramref name="from"/>, ends up when it
    /// moves toward <paramref name="to"/>: <paramref name="to"/> itself, or a position short of an
    /// obstacle rising more than <paramref name="stepHeight"/> above its feet.
    /// </summary>
    Vector3 Slide(Vector3 from, Vector3 to, float radius, float stepHeight);
}
