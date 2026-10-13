using Godot;

namespace Meadow;

/// <summary>
/// A walkable surface. Lets the player stand on anything that can answer
/// "how high is the ground here", independent of how the terrain is made
/// (analytic height field, heightmap, physics raycast, ...).
/// </summary>
public interface IGround
{
    /// <summary>
    /// Height of the ground beneath <paramref name="position"/>. The full
    /// position is passed so implementations with overhangs or caves can pick
    /// the surface below the query point. Returns false where there is no ground.
    /// </summary>
    bool TryGetHeight(Vector3 position, out float height);
}
