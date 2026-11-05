using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Where the scythe cut the grass: world cells of <see cref="CellSize"/> m, kept in a grid of
/// <see cref="Size"/> × <see cref="Size"/> slots addressed by the cell modulo the size (so it
/// never moves or copies as the player walks). Each slot holds the key of the cell cut there
/// (<see cref="Key"/>: which <see cref="Size"/>-cell tile it lies in, and a set top bit), so a
/// slot read for a cell of another tile isn't cut: cuts are remembered within ±128 m of
/// anywhere, and forgotten once a cell 256 m away is cut into their slot. The grass compute
/// pass reads the same keys (<c>grass_cut</c> in grass_cull.glsl.gdshaderinc) and draws a cut
/// blade as stubble <see cref="StubbleHeight"/> tall. Plain data; <see cref="GrassCutting"/>
/// stamps it and <see cref="GrassGpuField.UploadCuts"/> takes the rows that changed.
/// </summary>
public sealed class GrassCutMap
{
    public const float CellSize = 0.25f;
    public const int Shift = 10;
    public const int Size = 1 << Shift;
    /// <summary>How tall cut grass stands (m), ±25 % per blade.</summary>
    public const float StubbleHeight = 0.06f;

    /// <summary>The key of each slot (row z, column x); 0: never cut.</summary>
    public readonly uint[] Keys = new uint[Size * Size];
    private readonly bool[] _dirtyRows = new bool[Size];
    private bool _dirty;

    /// <summary>The world cell a world xz (m) lies in.</summary>
    public static Vector2I CellOf(double x, double z) => new((int)Math.Floor(x / CellSize), (int)Math.Floor(z / CellSize));

    /// <summary>A cut cell's key: its tile (the cell shifted down by <see cref="Shift"/>) in 15 + 16 bits, top bit set.</summary>
    public static uint Key(Vector2I cell) => 0x80000000u | ((uint)(cell.X >> Shift) & 0x7FFFu) << 16 | ((uint)(cell.Y >> Shift) & 0xFFFFu);

    /// <summary>The slot a cell lies in (row-major: z, then x).</summary>
    public static int Slot(Vector2I cell) => (cell.Y & (Size - 1)) * Size + (cell.X & (Size - 1));

    public bool IsCut(Vector2I cell) => Keys[Slot(cell)] == Key(cell);

    /// <summary>Cuts a cell; true when it wasn't cut before.</summary>
    public bool Cut(Vector2I cell)
    {
        int slot = Slot(cell);
        uint key = Key(cell);
        if (Keys[slot] == key)
            return false;
        Keys[slot] = key;
        _dirtyRows[slot / Size] = true;
        _dirty = true;
        return true;
    }

    /// <summary>
    /// Cuts every cell whose centre lies within <paramref name="margin"/> m of the quad
    /// <paramref name="a"/>, <paramref name="b"/>, <paramref name="c"/>, <paramref name="d"/> (world
    /// xz, in order round it; it may fold to a line), adding the newly cut ones to
    /// <paramref name="cut"/> when given. Returns how many were newly cut.
    /// </summary>
    public int CutQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float margin, List<Vector2I>? cut = null)
    {
        Span<Vector2> quad = stackalloc Vector2[] { a, b, c, d };
        Vector2 min = a.Min(b).Min(c.Min(d)) - Vector2.One * margin, max = a.Max(b).Max(c.Max(d)) + Vector2.One * margin;
        Vector2I lo = CellOf(min.X, min.Y), hi = CellOf(max.X, max.Y);
        // Too large a quad (a teleport mid-swing): nothing, rather than a stall.
        if ((long)(hi.X - lo.X + 1) * (hi.Y - lo.Y + 1) > 64 * 64)
            return 0;
        int count = 0;
        for (int z = lo.Y; z <= hi.Y; z++)
            for (int x = lo.X; x <= hi.X; x++)
            {
                var centre = new Vector2((x + 0.5f) * CellSize, (z + 0.5f) * CellSize);
                if (DistanceToQuad(centre, quad) > margin)
                    continue;
                var cell = new Vector2I(x, z);
                if (Cut(cell))
                {
                    count++;
                    cut?.Add(cell);
                }
            }
        return count;
    }

    /// <summary>Twice the area (m²) below which a quad counts as folded to a line: a thousandth of a cell.</summary>
    private const float FoldedArea = 2e-3f * CellSize * CellSize;

    /// <summary>The distance from <paramref name="p"/> to a quad (0 inside it; a folded quad counts by its edges).</summary>
    public static float DistanceToQuad(Vector2 p, ReadOnlySpan<Vector2> quad)
    {
        // Inside a convex quad, either winding: p on the same side of every edge. A folded quad
        // has no inside (every point on its line's extension lies "on" every edge).
        bool left = true, right = true;
        float nearest = float.MaxValue, area = 0f;
        for (int i = 0; i < quad.Length; i++)
        {
            Vector2 from = quad[i], to = quad[(i + 1) % quad.Length];
            float side = (to - from).Cross(p - from);
            left &= side >= 0f;
            right &= side <= 0f;
            area += (from - quad[0]).Cross(to - quad[0]); // twice the area, relative to a corner for precision
            nearest = MathF.Min(nearest, DistanceToSegment(p, from, to));
        }
        return (left || right) && MathF.Abs(area) > FoldedArea ? 0f : nearest;
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSquared = ab.LengthSquared();
        float t = lengthSquared > 1e-12f ? Math.Clamp((p - a).Dot(ab) / lengthSquared, 0f, 1f) : 0f;
        return p.DistanceTo(a + ab * t);
    }

    /// <summary>Every row counts as changed: a new GPU buffer gets all the cuts.</summary>
    public void MarkAllDirty()
    {
        System.Array.Fill(_dirtyRows, true);
        _dirty = true;
    }

    /// <summary>
    /// The runs of rows cut into since the last call (first row, row count), in slot order,
    /// and forgets them.
    /// </summary>
    public List<(int First, int Count)> TakeDirtyRows()
    {
        var runs = new List<(int, int)>();
        if (!_dirty)
            return runs;
        for (int row = 0; row < Size; row++)
        {
            if (!_dirtyRows[row])
                continue;
            int first = row;
            while (row < Size && _dirtyRows[row])
                _dirtyRows[row++] = false;
            runs.Add((first, row - first));
        }
        _dirty = false;
        return runs;
    }
}
