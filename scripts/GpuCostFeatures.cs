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

    /// <summary>A feature switched off through a flag, then restored to what it was.</summary>
    public static GpuCostProbe.Feature Switch(string name, System.Func<bool> get, System.Action<bool> set)
    {
        bool was = true;
        return new GpuCostProbe.Feature(name, () => { was = get(); set(false); }, () => set(was));
    }
}
