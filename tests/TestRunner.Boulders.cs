using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Meadow.Tests;

// Tests of the boulders: layout statistics and determinism, mesh shape; marked [Test], run by TestRunner.
public partial class TestRunner
{
    private static List<BoulderLayout.Boulder> BouldersIn(BoulderLayout layout, int cells)
    {
        var found = new List<BoulderLayout.Boulder>();
        for (int cz = -cells / 2; cz < cells / 2; cz++)
        for (int cx = -cells / 2; cx < cells / 2; cx++)
            layout.Cell(cx, cz, found);
        return found;
    }

    [Test("Upper normal quantile matches known values")]
    private static void BoulderUpperQuantile()
    {
        foreach (var (p, z) in new[] { (0.5f, 0f), (0.1587f, 1f), (0.05f, 1.6449f), (0.02275f, 2f), (0.01f, 2.3263f), (0.001f, 3.0902f) })
            Check(Mathf.Abs(BoulderLayout.UpperQuantile(p) - z) < 2e-3f, $"z for {p}: {BoulderLayout.UpperQuantile(p)}, expected {z}");
    }

    [Test("Boulder sizes are log-normal around the median, with the set share above max")]
    private static void BoulderSizesAreLogNormal()
    {
        // ln(max / median) = ln 2, z = 2: s = 0.347. Min 4.5 s below the median: hardly any redraws.
        var layout = new BoulderLayout { PerHectare = 300f, MedianSize = 1f, MaxSize = 2f, ShareAboveMax = 0.02275f, MinSize = 0.2f };
        Check(Mathf.Abs(layout.LogSpread - Mathf.Log(2f) / 2f) < 1e-3f, $"log spread {layout.LogSpread}, expected ln 2 / 2");
        float[] sizes = BouldersIn(layout, 200).Select(b => b.Size).ToArray(); // ~12 000 boulders
        Check(sizes.Length > 10000, $"only {sizes.Length} boulders");
        double[] logs = sizes.Select(s => Math.Log(s)).ToArray();
        double mean = logs.Average();
        double sigma = Math.Sqrt(logs.Select(l => (l - mean) * (l - mean)).Average());
        Check(Math.Abs(mean - Math.Log(layout.MedianSize)) < 0.01, $"mean of ln(size) {mean:F3}, expected ln(median) {Math.Log(layout.MedianSize):F3}");
        Check(Math.Abs(sigma - layout.LogSpread) < 0.02 * layout.LogSpread, $"spread of ln(size) {sigma:F3}, expected {layout.LogSpread:F3}");
        double below = sizes.Count(s => s < layout.MedianSize) / (double)sizes.Length;
        Check(Math.Abs(below - 0.5) < 0.015, $"{below:P1} below the median");
        double above = sizes.Count(s => s > layout.MaxSize) / (double)sizes.Length;
        Check(Math.Abs(above - layout.ShareAboveMax) < 0.005, $"{above:P2} above max, expected {layout.ShareAboveMax:P2}");
        // Skewed: the long tail pulls the mean above the median, to median · e^(s²/2).
        Check(Math.Abs(sizes.Average() - layout.MedianSize * Math.Exp(sigma * sigma / 2)) < 0.01, $"mean size {sizes.Average():F3}");
    }

    [Test("Boulder minimum holds without piling boulders up at it")]
    private static void BoulderSizeBounds()
    {
        // A third of the distribution lies below the minimum: ln(0.3 / 0.4) = -0.29 = -0.43 s.
        var layout = new BoulderLayout { PerHectare = 300f, MedianSize = 0.4f, MaxSize = 1.2f, ShareAboveMax = 0.05f, MinSize = 0.3f };
        float[] sizes = BouldersIn(layout, 200).Select(b => b.Size).ToArray();
        Check(sizes.All(s => s >= layout.MinSize), $"a size below {layout.MinSize}: {sizes.Min()}");
        // Clamped only when every draw misses: 0.33^8 of the time, well under 0.1 %.
        int atMin = sizes.Count(s => s == layout.MinSize);
        Check(atMin < sizes.Length / 1000, $"{atMin} of {sizes.Length} boulders piled up at the minimum");
        Check(sizes.Any(s => s > layout.MaxSize), "no boulder beyond max, which is not a bound");
    }

    [Test("Boulders per hectare match the layout's density and every shape is used")]
    private static void BoulderDensity()
    {
        var layout = new BoulderLayout();
        var found = BouldersIn(layout, 200); // 400 ha
        double perHectare = found.Count / (200 * 200 * layout.CellSize * layout.CellSize / 10000.0);
        Check(Math.Abs(perHectare - layout.PerHectare) < 0.05 * layout.PerHectare, $"{perHectare:F1} boulders per hectare, expected {layout.PerHectare}");
        int[] perShape = Enumerable.Range(0, layout.Variants).Select(v => found.Count(b => b.Variant == v)).ToArray();
        Check(perShape.All(n => n > found.Count / layout.Variants / 2), $"boulders per shape: {string.Join(", ", perShape)}");
    }

    [Test("A boulder cell lays out the same however it is reached")]
    private static void BoulderCellsAreDeterministic()
    {
        var layout = new BoulderLayout { PerHectare = 300f };
        var alone = new List<BoulderLayout.Boulder>();
        layout.Cell(7, -3, alone);
        var around = new List<BoulderLayout.Boulder>();
        layout.Around(7.5f * layout.CellSize, -2.5f * layout.CellSize, layout.CellSize * 3f, around);
        Check(alone.Count > 0, "the test cell is empty");
        Check(alone.All(around.Contains), "Around() lays out the cell differently from Cell()");
        Check(alone.All(b => b.X >= 7 * layout.CellSize && b.X < 8 * layout.CellSize && b.Z >= -3 * layout.CellSize && b.Z < -2 * layout.CellSize),
            "a boulder lies outside its cell");
        var otherSeed = new List<BoulderLayout.Boulder>();
        new BoulderLayout { PerHectare = 300f, Seed = layout.Seed + 1 }.Cell(7, -3, otherSeed);
        Check(!alone.SequenceEqual(otherSeed), "the seed does not change the layout");
    }

    [Test("Boulder meshes are 1 m wide, stand on y = 0 and face outward")]
    private static void BoulderMeshShape()
    {
        for (int seed = 0; seed < 6; seed++)
        {
            BoulderMesh.Shape shape = BoulderMesh.Create(seed);
            var arrays = shape.Mesh.SurfaceGetArrays(0);
            Vector3[] positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            Vector3[] normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            Aabb box = shape.Mesh.GetAabb();
            Check(Mathf.Abs(Mathf.Max(box.Size.X, box.Size.Z) - 1f) < 1e-3f, $"shape {seed}: {box.Size} is not 1 m wide");
            Check(Mathf.Abs(box.Position.Y) < 1e-4f, $"shape {seed}: lowest point at y {box.Position.Y}");
            Check(Mathf.IsEqualApprox(shape.Height, box.Size.Y), $"shape {seed}: height {shape.Height}, mesh {box.Size.Y}");
            Check(shape.Height > 0.3f && shape.Height < 0.95f, $"shape {seed}: height over width {shape.Height}");
            Vector3 centre = box.GetCenter();
            int outward = positions.Zip(normals).Count(p => (p.First - centre).Dot(p.Second) > 0f);
            Check(outward > positions.Length * 0.98, $"shape {seed}: only {outward} of {positions.Length} normals face outward");
            // Godot's front faces wind clockwise seen from outside: the face normal (c - a) × (b - a) points out.
            int front = 0;
            for (int t = 0; t < indices.Length; t += 3)
            {
                Vector3 a = positions[indices[t]], b = positions[indices[t + 1]], c = positions[indices[t + 2]];
                if ((c - a).Cross(b - a).Dot((a + b + c) / 3f - centre) > 0f)
                    front++;
            }
            Check(front > indices.Length / 3 * 0.98, $"shape {seed}: only {front} of {indices.Length / 3} triangles face outward");
        }
    }

    /// <summary>A shape placed in the scene: its triangles moved like the render instance, for ray casts.</summary>
    private static (BoulderCollision Collision, Vector3[] World, int[] Indices) PlacedBoulder(BoulderCollision.Placed placed)
    {
        BoulderMesh.Shape shape = BoulderMesh.Create(placed.Shape);
        var arrays = shape.Mesh.SurfaceGetArrays(0);
        var transform = new Transform3D(new Basis(Vector3.Up, placed.Yaw).Scaled(Vector3.One * placed.Size), placed.Origin);
        Vector3[] world = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Select(p => transform * p).ToArray();
        var tops = new BoulderMesh.TopMap[placed.Shape + 1];
        tops[placed.Shape] = shape.Top;
        var collision = new BoulderCollision(tops);
        collision.Add(placed);
        return (collision, world, arrays[(int)Mesh.ArrayType.Index].AsInt32Array());
    }

    [Test("Boulder collision follows the placed mesh's top")]
    private static void BoulderCollisionMatchesMesh()
    {
        var placed = new BoulderCollision.Placed(new Vector3(12f, 3f, -7f), 1.8f, 0.9f, 2);
        var (collision, world, indices) = PlacedBoulder(placed);
        var rng = new RandomNumberGenerator { Seed = 5 };
        int agree = 0, hits = 0, samples = 400;
        for (int n = 0; n < samples; n++)
        {
            float x = placed.Origin.X + rng.RandfRange(-0.6f, 0.6f) * placed.Size, z = placed.Origin.Z + rng.RandfRange(-0.6f, 0.6f) * placed.Size;
            float mesh = BoulderMesh.TopAt(world, indices, x, z), top = collision.Top(x, z);
            if (float.IsNegativeInfinity(mesh) != float.IsNegativeInfinity(top))
                continue; // the footprint's edge, within a cell
            if (!float.IsNegativeInfinity(mesh))
            {
                hits++;
                if (Mathf.Abs(mesh - top) > 0.06f * placed.Size)
                    continue;
            }
            agree++;
        }
        Check(hits > samples / 5, $"only {hits} of {samples} samples hit the boulder");
        Check(agree > samples * 0.95, $"collision and mesh agree at only {agree} of {samples} points");
        float peak = collision.Top(placed.Origin.X, placed.Origin.Z);
        Check(peak > placed.Origin.Y && peak <= placed.Origin.Y + placed.Size, $"top at the centre {peak}");
        Check(float.IsNegativeInfinity(collision.Top(placed.Origin.X + 2f * placed.Size, placed.Origin.Z)), "a boulder far away has a top");
        Check(!float.IsNegativeInfinity(collision.Top(placed.Origin.X + 2f * placed.Size, placed.Origin.Z, 2f * placed.Size)),
            "the radius must reach a boulder that far away");
    }

    [Test("Walkers slide along tall boulders, step onto low ones and walk out of them")]
    private static void BoulderCollisionSlides()
    {
        var placed = new BoulderCollision.Placed(Vector3.Zero, 2f, 0.3f, 1);
        var (collision, _, _) = PlacedBoulder(placed);
        float top = collision.Top(0f, 0f);
        Check(top > 0.6f, $"test boulder only {top} m high");
        // Walking straight at it along +x, from 3 m away: stops short, at least the body radius from its surface.
        var feet = new Vector3(-3f, 0f, 0f);
        for (int i = 0; i < 200; i++)
            feet = collision.Slide(feet, feet + new Vector3(0.05f, 0f, 0f), 0.3f, 0.45f);
        Check(feet.X < -0.3f && float.IsNegativeInfinity(collision.Top(feet.X, feet.Z)), $"walked into the boulder, to {feet}");
        Check(collision.Top(feet.X, feet.Z, 0.35f) > 0.45f, $"stopped at {feet.X}, short of the boulder");
        // Diagonal: blocked across, it slides along z.
        Vector3 slid = collision.Slide(feet, feet + new Vector3(0.05f, 0f, 0.05f), 0.3f, 0.45f);
        Check(slid.X == feet.X && slid.Z > feet.Z, $"diagonal move did not slide: {slid}");
        // A body that steps that high walks on.
        Check(collision.Slide(feet, feet + new Vector3(0.05f, 0f, 0f), 0.3f, top + 0.1f).X > feet.X, "a high step must not be blocked");
        // Inside (teleported there): free to walk out.
        var inside = new Vector3(0.1f, 0f, 0f);
        Check(collision.Slide(inside, inside + new Vector3(0.05f, 0f, 0f), 0.3f, 0.45f).X > inside.X, "stuck inside a boulder");
    }
}
