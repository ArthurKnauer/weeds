using System;
using Godot;

namespace Meadow.Tests;

// Tests of the goals (scripts/GoalLayout.cs) and the player's hit direction (PumpkinKicks.HitDirection):
// the goals stand the same for a seed, sparse, inside their cells; a ball scores through the mouth either
// way, not wide of the posts, over the bar or without crossing. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Goals: Poisson disk, the same goals for a seed whatever order the cells are asked in, each in its own cell, never closer than 110 m, evenly spread")]
    private static void GoalsLayout()
    {
        var goals = new System.Collections.Generic.List<Goal>();
        var cache = new System.Collections.Generic.Dictionary<Vector2I, bool>();
        var backwards = new System.Collections.Generic.Dictionary<Vector2I, bool>();
        const int half = 20;
        // Asked from the far corner first, the answers are the same (they depend on the ranks only).
        for (int z = half - 1; z >= -half; z--)
            for (int x = half - 1; x >= -half; x--)
                GoalLayout.InCell(x, z, 977, out _, backwards);
        for (int z = -half; z < half; z++)
        {
            for (int x = -half; x < half; x++)
            {
                bool here = GoalLayout.InCell(x, z, 977, out Goal goal, cache);
                bool again = GoalLayout.InCell(x, z, 977, out Goal same);
                Check(here == again && goal == same && here == backwards[new Vector2I(x, z)], $"cell ({x}, {z}) changed between looks");
                if (!here)
                    continue;
                Check(GoalLayout.CellOf(goal.Centre) == new Vector2I(x, z), $"the goal of cell ({x}, {z}) stands in {GoalLayout.CellOf(goal.Centre)}");
                goals.Add(goal);
            }
        }
        float closest = float.PositiveInfinity;
        for (int i = 0; i < goals.Count; i++)
            for (int j = i + 1; j < goals.Count; j++)
                closest = MathF.Min(closest, goals[i].Centre.DistanceTo(goals[j].Centre));
        Check(closest >= GoalLayout.MinSpacing, $"two goals stand {closest:F1} m apart, closer than {GoalLayout.MinSpacing} m");
        float area = (2 * half * GoalLayout.CellSize) * (2 * half * GoalLayout.CellSize);
        float perGoal = area / goals.Count;
        Check(perGoal > 14000f && perGoal < 26000f, $"one goal per {perGoal:F0} m², expected about 20 000");
        // Evenly spread, the gaps filled: dart throwing leaves hardly a spot farther than the spacing from every
        // goal (it would have taken a candidate there); plain random placement at this density leaves
        // e^(−λπr²) ≈ 15 %. Sampled on a 10 m grid inside the area, away from its edges.
        int far = 0, spots = 0;
        for (float z = -800f; z < 800f; z += 10f)
        {
            for (float x = -800f; x < 800f; x += 10f)
            {
                spots++;
                var spot = new Vector2(x, z);
                if (!goals.Exists(g => g.Centre.DistanceSquaredTo(spot) < GoalLayout.MinSpacing * GoalLayout.MinSpacing))
                    far++;
            }
        }
        float gaps = (float)far / spots;
        Check(gaps < 0.03f, $"{gaps:P1} of the ground lies farther than {GoalLayout.MinSpacing} m from every goal (random placement: about 15 %): gaps not filled");
        GD.Print($"    goal layout: one goal per {perGoal:F0} m², closest {closest:F0} m, {gaps:P1} of the ground farther than {GoalLayout.MinSpacing} m from a goal");
        int other = 0;
        for (int x = 0; x < 100; x++)
            if (GoalLayout.InCell(x, 0, 977, out _) != GoalLayout.InCell(x, 0, 978, out _))
                other++;
        Check(other > 5, "another seed puts the goals in the same cells");
    }

    [Test("Goals: a ball through the mouth scores either way; wide of the posts, over the bar, under the foot or not crossing it doesn't")]
    private static void GoalsCrossing()
    {
        // The goal at the origin facing +Z (yaw 0): its line runs along X, the mouth 12 m wide and 6 m high, its foot at 1 m.
        Vector2 centre = Vector2.Zero;
        const float yaw = 0f, foot = 1f;
        Check(GoalLayout.Crosses(centre, yaw, foot, new Vector3(0f, 2f, -1f), new Vector3(0f, 2f, 1f)), "straight through the middle");
        Check(GoalLayout.Crosses(centre, yaw, foot, new Vector3(5.5f, 6.5f, 1f), new Vector3(5.5f, 6.5f, -1f)), "back through, near a post and the bar");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(6.5f, 2f, -1f), new Vector3(6.5f, 2f, 1f)), "wide of the post scored");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(0f, 7.5f, -1f), new Vector3(0f, 7.5f, 1f)), "over the bar scored");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(0f, 0.5f, -1f), new Vector3(0f, 0.5f, 1f)), "under the foot scored");
        Check(!GoalLayout.Crosses(centre, yaw, foot, new Vector3(0f, 2f, 1f), new Vector3(0f, 2f, 3f)), "a ball in front, not crossing, scored");
        // Turned 90°: the line runs along Z, so a ball along X goes through.
        Check(GoalLayout.Crosses(centre, Mathf.Pi / 2f, foot, new Vector3(-1f, 2f, 0.5f), new Vector3(1f, 2f, 0.5f)), "through a turned goal");
        Check(!GoalLayout.Crosses(centre, Mathf.Pi / 2f, foot, new Vector3(0.5f, 2f, -1f), new Vector3(0.5f, 2f, 1f)), "beside a turned goal's line, along it, scored");
    }

    [Test("Player hit: the view direction tilted 30° up, at most 85°; a view straight down takes the body's heading")]
    private static void PlayerHitDirection()
    {
        Vector3 level = PumpkinKicks.HitDirection(new Vector3(0f, 0f, -1f), 0f, 30f);
        Check(level.DistanceTo(new Vector3(0f, 0.5f, -MathF.Sqrt(3f) / 2f)) < 1e-4f, $"looking level along -Z: {level}, expected 30° up");
        Vector3 down = PumpkinKicks.HitDirection(new Vector3(0f, -MathF.Sin(Mathf.DegToRad(20f)), -MathF.Cos(Mathf.DegToRad(20f))), 0f, 30f);
        Check(MathF.Abs(MathF.Asin(down.Y) - Mathf.DegToRad(10f)) < 1e-4f, $"looking 20° down: {Mathf.RadToDeg(MathF.Asin(down.Y)):F1}° up, expected 10°");
        Vector3 steep = PumpkinKicks.HitDirection(new Vector3(0f, 0.9f, -0.1f).Normalized(), 0f, 30f);
        Check(MathF.Abs(MathF.Asin(steep.Y) - Mathf.DegToRad(85f)) < 1e-3f, $"looking steeply up: {Mathf.RadToDeg(MathF.Asin(steep.Y)):F1}°, expected the 85° cap");
        Vector3 straightDown = PumpkinKicks.HitDirection(Vector3.Down, Mathf.Pi / 2f, 30f);
        Check(straightDown.DistanceTo(new Vector3(MathF.Sqrt(3f) / 2f, 0.5f, 0f)) < 1e-4f, $"looking straight down, heading +X: {straightDown}, expected +X 30° up");
        Check(MathF.Abs(level.Length() - 1f) < 1e-5f, "not a unit vector");
    }
}
