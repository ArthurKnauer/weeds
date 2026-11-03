using System.Collections.Generic;
using Godot;

namespace Meadow.Tests;

// Tests of the scythe's cut map (GrassCutMap): world cells in a wrapping grid, keyed by
// their tile, so a cell 256 m away in the same slot isn't cut; the swept quad cut cell by
// cell; the rows that changed for the GPU. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Grass cut map: cells wrap into slots, keyed by their tile; negative cells too; 256 m away is another cell")]
    private static void GrassCutMapWraps()
    {
        var map = new GrassCutMap();
        var cell = new Vector2I(-3, 5);
        Check(!map.IsCut(cell), "a new map has a cut cell");
        Check(map.Cut(cell) && !map.Cut(cell), "cutting a cell twice: new the first time only");
        Check(map.IsCut(cell), "the cut cell isn't cut");
        var far = new Vector2I(cell.X + GrassCutMap.Size, cell.Y);
        Check(GrassCutMap.Slot(far) == GrassCutMap.Slot(cell), "a cell one grid away shares the slot");
        Check(!map.IsCut(far), "a cell 256 m away reads as cut");
        map.Cut(far);
        Check(map.IsCut(far) && !map.IsCut(cell), "cutting the far cell doesn't forget the near one's slot");
        Check(GrassCutMap.CellOf(-0.01, 0.26) == new Vector2I(-1, 1), $"cell of (-0.01, 0.26) is {GrassCutMap.CellOf(-0.01, 0.26)}");
        Check(GrassCutMap.Key(new Vector2I(0, 0)) != 0u, "a key is 0, the never-cut value");
    }

    [Test("Grass cut map: a quad cuts the cells whose centres lie in it or within the margin, a folded quad along its line")]
    private static void GrassCutMapQuad()
    {
        var map = new GrassCutMap();
        var cut = new List<Vector2I>();
        // 1 m × 0.5 m, cell centres at 0.125 + 0.25 k: 4 × 2 cells.
        int n = map.CutQuad(new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), 0f, cut);
        Check(n == 8 && cut.Count == 8, $"cut {n} cells, expected 8");
        Check(map.IsCut(new Vector2I(3, 1)) && !map.IsCut(new Vector2I(4, 1)) && !map.IsCut(new Vector2I(0, 2)), "the wrong cells are cut");
        Check(map.CutQuad(new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), 0f) == 0, "cutting again cut new cells");
        // A line (the first frame of a swing) along x = 2.125 with a margin of 0.1: the 4 cells centred on it.
        var line = new GrassCutMap();
        int along = line.CutQuad(new Vector2(2.125f, 0f), new Vector2(2.125f, 1f), new Vector2(2.125f, 1f), new Vector2(2.125f, 0f), 0.1f);
        Check(along == 4 && line.IsCut(new Vector2I(8, 0)) && !line.IsCut(new Vector2I(7, 0)), $"the line cut {along} cells, expected the 4 on it");
        Check(GrassCutMap.DistanceToQuad(new Vector2(0.5f, 0.25f),
            new[] { new Vector2(0f, 0f), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0f) }) == 0f, "the other winding isn't inside");
    }

    [Test("Grass cut map: the rows cut into come out once, in runs; all of them after MarkAllDirty")]
    private static void GrassCutMapDirtyRows()
    {
        var map = new GrassCutMap();
        Check(map.TakeDirtyRows().Count == 0, "a new map has changed rows");
        map.Cut(new Vector2I(0, 3));
        map.Cut(new Vector2I(5, 4));
        map.Cut(new Vector2I(0, -1)); // row Size - 1
        List<(int First, int Count)> runs = map.TakeDirtyRows();
        Check(runs.Count == 2 && runs[0] == (3, 2) && runs[1] == (GrassCutMap.Size - 1, 1), $"runs {string.Join(", ", runs)}");
        Check(map.TakeDirtyRows().Count == 0, "the rows came out twice");
        map.MarkAllDirty();
        runs = map.TakeDirtyRows();
        Check(runs.Count == 1 && runs[0] == (0, GrassCutMap.Size), $"after MarkAllDirty: {string.Join(", ", runs)}");
    }
}
