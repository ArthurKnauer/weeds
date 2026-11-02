using System;
using Godot;

namespace Meadow;

/// <summary>
/// A uniform grid over a set of points (scene XZ), rebuilt whenever the points move:
/// square cells of <see cref="CellSize"/>, hashed into a table sized to the
/// point count, so the grid covers any area and allocates only when the count grows.
/// Points closer than a cell lie in the same or neighbouring cells, so
/// <see cref="CandidatePairs"/> finds every such pair by looking at nine cells per point
/// instead of every other point (O(n), not O(n²)). The start of the mobs' neighbour
/// grid (docs/spooky-mobs.md, task 12): <see cref="MobCollision"/> uses it for the
/// near mobs each frame.
///
/// Building is a counting sort by bucket: <c>_order</c> holds the point indices
/// bucket by bucket (ascending within one), <c>_start</c> where each bucket begins. Cells
/// that hash to the same bucket share it; every point keeps its own cell
/// (<c>_cell</c>), so a lookup skips the points of other cells.
/// </summary>
public sealed class MobGrid
{
    /// <summary>The cells' side (m), as given to the last <see cref="Build"/>.</summary>
    public float CellSize { get; private set; } = 1f;
    /// <summary>The points of the last <see cref="Build"/>.</summary>
    public int Count { get; private set; }

    private int[] _start = new int[1];
    private int[] _order = [];
    private Vector2I[] _cell = [];
    private int _mask;

    /// <summary>
    /// Sorts <paramref name="points"/> into cells of <paramref name="cellSize"/> (m, above 0):
    /// point k of the span is point k of the grid. Allocates only when there are more
    /// points than ever before.
    /// </summary>
    public void Build(ReadOnlySpan<Vector2> points, float cellSize)
    {
        if (!(cellSize > 0f) || !float.IsFinite(cellSize))
            throw new ArgumentOutOfRangeException(nameof(cellSize), cellSize, "cells must be larger than 0");
        int count = points.Length;
        CellSize = cellSize;
        Count = count;
        // Twice as many buckets as points (a power of two, at least 16): few cells share one.
        int buckets = 16;
        while (buckets < 2 * count)
            buckets <<= 1;
        if (_start.Length < buckets + 1)
            _start = new int[buckets + 1];
        if (_order.Length < count)
        {
            _order = new int[count];
            _cell = new Vector2I[count];
        }
        _mask = buckets - 1;
        Span<int> start = _start.AsSpan(0, buckets + 1);
        start.Clear();
        float inverse = 1f / cellSize;
        for (int k = 0; k < count; k++)
        {
            var cell = new Vector2I(Mathf.FloorToInt(points[k].X * inverse), Mathf.FloorToInt(points[k].Y * inverse));
            _cell[k] = cell;
            start[Bucket(cell)]++;
        }
        // Running sums: start[b] is where bucket b ends, until the fill below moves it to where b begins.
        for (int b = 1; b < buckets; b++)
            start[b] += start[b - 1];
        start[buckets] = count;
        for (int k = count - 1; k >= 0; k--)
            _order[--start[Bucket(_cell[k])]] = k;
    }

    /// <summary>
    /// Every pair of points (a, b) with a &lt; b that lie in the same or neighbouring cells,
    /// each pair once, written to <paramref name="pairs"/> as a, b, a, b, …; returns how
    /// many pairs. Every pair closer than <see cref="CellSize"/> is among them; the caller
    /// checks the real distance. The array grows (doubles) when it is too short.
    /// </summary>
    public int CandidatePairs(ref int[] pairs)
    {
        int found = 0;
        for (int a = 0; a < Count; a++)
        {
            Vector2I home = _cell[a];
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                var cell = new Vector2I(home.X + dx, home.Y + dz);
                int bucket = Bucket(cell);
                for (int s = _start[bucket], end = _start[bucket + 1]; s < end; s++)
                {
                    int b = _order[s];
                    // b > a: each pair from one side only; another cell sharing the bucket doesn't count.
                    if (b <= a || _cell[b] != cell)
                        continue;
                    if (2 * found + 2 > pairs.Length)
                        Array.Resize(ref pairs, Math.Max(64, 2 * pairs.Length));
                    pairs[2 * found] = a;
                    pairs[2 * found + 1] = b;
                    found++;
                }
            }
        }
        return found;
    }

    private int Bucket(Vector2I cell)
    {
        unchecked
        {
            return (int)(((uint)cell.X * 73856093u ^ (uint)cell.Y * 19349663u) & (uint)_mask);
        }
    }
}
