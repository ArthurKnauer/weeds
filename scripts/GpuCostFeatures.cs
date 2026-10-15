using Godot;

namespace Meadow;

/// <summary>
/// Scene features for a <see cref="GpuCostProbe"/>, shared by the perf panel
/// and the grass bench. Kept out of the probe, which has no engine dependency.
/// </summary>
public static class GpuCostFeatures
{
    /// <summary>A feature that hides the node, then restores its visibility.</summary>
    public static GpuCostProbe.Feature Hide(string name, Node3D node)
    {
        bool visible = true;
        return new GpuCostProbe.Feature(name, () => { visible = node.Visible; node.Visible = false; }, () => node.Visible = visible);
    }
}
