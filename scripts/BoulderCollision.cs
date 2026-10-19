using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The placed boulders as collision: a grid of scene-space buckets, each
/// boulder's top surface from its shape's <see cref="BoulderMesh.TopMap"/>.
/// <see cref="Top"/> answers "how high does any boulder rise near here",
/// which <see cref="Boulders"/> turns into ground to stand on and walls to
/// slide along. Scene coordinates: the owner refills it after an origin shift.
/// </summary>
public sealed class BoulderCollision
{
    /// <summary>A boulder as placed: its mesh origin (scene), uniform scale, yaw and shape.</summary>
    public readonly record struct Placed(Vector3 Origin, float Size, float Yaw, int Shape);

    private readonly record struct Entry(Vector3 Origin, float Size, Basis ToLocal, BoulderMesh.TopMap Top);

    private const float BucketSize = 8f;
    // Points on the circle around the query point (besides its centre).
    private const int RingPoints = 8;

    private readonly Dictionary<Vector2I, List<Entry>> _buckets = new();
    private readonly BoulderMesh.TopMap[] _tops;
    // Farthest any boulder's footprint reaches from its origin: half its size times √2.
    private float _reach;

    public BoulderCollision(BoulderMesh.TopMap[] tops) => _tops = tops;

    public int Count { get; private set; }

    public void Clear()
    {
        foreach (List<Entry> bucket in _buckets.Values)
            bucket.Clear();
        _reach = 0f;
        Count = 0;
    }

    public void Add(Placed p)
    {
        var key = Bucket(p.Origin.X, p.Origin.Z);
        if (!_buckets.TryGetValue(key, out List<Entry>? bucket))
            _buckets[key] = bucket = new List<Entry>();
        bucket.Add(new Entry(p.Origin, p.Size, new Basis(Vector3.Up, p.Yaw).Inverse(), _tops[p.Shape]));
        _reach = Mathf.Max(_reach, p.Size * 0.7072f);
        Count++;
    }

    /// <summary>
    /// The highest boulder surface at scene (<paramref name="x"/>, <paramref name="z"/>) and on a circle of
    /// <paramref name="radius"/> around it (a body that wide touches all of them); −∞ where no boulder is.
    /// </summary>
    public float Top(float x, float z, float radius = 0f)
    {
        float reach = _reach + radius;
        if (Count == 0)
            return float.NegativeInfinity;
        float top = float.NegativeInfinity;
        Vector2I lo = Bucket(x - reach, z - reach), hi = Bucket(x + reach, z + reach);
        for (int bz = lo.Y; bz <= hi.Y; bz++)
        for (int bx = lo.X; bx <= hi.X; bx++)
        {
            if (!_buckets.TryGetValue(new Vector2I(bx, bz), out List<Entry>? bucket))
                continue;
            foreach (Entry e in bucket)
            {
                float dx = x - e.Origin.X, dz = z - e.Origin.Z;
                float near = e.Size * 0.7072f + radius;
                if (dx * dx + dz * dz > near * near)
                    continue;
                top = Mathf.Max(top, TopOf(e, x, z));
                for (int i = 0; i < RingPoints && radius > 0f; i++)
                {
                    float a = i * Mathf.Tau / RingPoints;
                    top = Mathf.Max(top, TopOf(e, x + radius * Mathf.Cos(a), z + radius * Mathf.Sin(a)));
                }
            }
        }
        return top;
    }

    private static float TopOf(Entry e, float x, float z)
    {
        Vector3 local = e.ToLocal * new Vector3(x - e.Origin.X, 0f, z - e.Origin.Z) / e.Size;
        float h = e.Top.At(local.X, local.Z);
        return float.IsNegativeInfinity(h) ? h : e.Origin.Y + h * e.Size;
    }

    /// <summary>
    /// Moves a body of <paramref name="radius"/> with its feet at <paramref name="from"/> toward
    /// <paramref name="to"/>, stopping at boulders that rise more than <paramref name="stepHeight"/>
    /// above its feet: blocked moves slide along one axis or stay. A body already inside such a
    /// boulder (spawned or teleported there, or the layout changed) moves freely, so it can walk out.
    /// </summary>
    public Vector3 Slide(Vector3 from, Vector3 to, float radius, float stepHeight)
    {
        float limit = from.Y + stepHeight;
        bool Blocked(float x, float z) => Top(x, z, radius) > limit;
        if (!Blocked(to.X, to.Z) || Blocked(from.X, from.Z))
            return to;
        if (!Blocked(to.X, from.Z))
            return to with { Z = from.Z };
        if (!Blocked(from.X, to.Z))
            return to with { X = from.X };
        return to with { X = from.X, Z = from.Z };
    }

    private static Vector2I Bucket(float x, float z) =>
        new(Mathf.FloorToInt(x / BucketSize), Mathf.FloorToInt(z / BucketSize));
}
