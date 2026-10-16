using System;
using Godot;

namespace Meadow;

/// <summary>
/// Frustum maths shared by <see cref="GrassField"/> (chunks, on the CPU) and
/// the GPU-driven field's compute shader (blades), which reads the planes in
/// this form: xyz the inward normal, w the offset, a point p inside every
/// plane when dot(xyz, p) + w &gt;= 0.
/// </summary>
public static class GrassGpuCulling
{
    /// <summary>The six frustum planes of a camera with this projection at this transform, scene space.</summary>
    public static void FrustumPlanes(Projection projection, Transform3D camera, Span<Vector4> planes)
    {
        for (int i = 0; i < 6; i++)
        {
            // Godot's planes face out of the frustum: inside, Normal . p - D <= 0.
            Plane p = camera * projection.GetProjectionPlane((Projection.Planes)i);
            planes[i] = new Vector4(-p.Normal.X, -p.Normal.Y, -p.Normal.Z, p.D);
        }
    }

    /// <summary>Whether a box may touch the frustum (false only when it lies wholly outside one plane).</summary>
    public static bool Intersects(ReadOnlySpan<Vector4> planes, Aabb box)
    {
        Vector3 min = box.Position, max = box.End;
        foreach (Vector4 plane in planes)
        {
            // The corner farthest along the inward normal.
            float x = plane.X >= 0f ? max.X : min.X;
            float y = plane.Y >= 0f ? max.Y : min.Y;
            float z = plane.Z >= 0f ? max.Z : min.Z;
            if (plane.X * x + plane.Y * y + plane.Z * z + plane.W < 0f)
                return false;
        }
        return true;
    }

    /// <summary>Whether a sphere may touch the frustum (the compute shader's in_frustum).</summary>
    public static bool Intersects(ReadOnlySpan<Vector4> planes, Vector3 centre, float radius)
    {
        foreach (Vector4 plane in planes)
            if (plane.X * centre.X + plane.Y * centre.Y + plane.Z * centre.Z + plane.W < -radius)
                return false;
        return true;
    }
}
