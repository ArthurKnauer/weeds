using System;
using Godot;

namespace Meadow.Tests;

// Tests of the ghost's flight (scripts/GhostFlight.cs): it rises 5 m, wanders smoothly (its speed and turn
// rates never jump), keeps above the ground, flies close by a player near it and then leaves into the sky,
// and leaves on its own if it never meets the player. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float GhostDt = 1f / 60f;

    [Test("Ghost: rises 5 m where it appears, then wanders off")]
    private static void GhostRises()
    {
        GhostState ghost = GhostFlight.Spawn(new Vector3(0f, 2f, 0f), 0f, 11u);
        Vector3 far = new(500f, 0f, 0f);
        int n = 0;
        while (ghost.Phase == GhostPhase.Rise && n++ < 60 * 10)
            GhostFlight.Step(ref ghost, far, 1.7f, 0f, GhostDt);
        Check(ghost.Phase == GhostPhase.Wander, $"still {ghost.Phase} after 10 s");
        Check(MathF.Abs(ghost.Position.Y - 7f) < 0.3f && new Vector2(ghost.Position.X, ghost.Position.Z).Length() < 0.3f,
            $"rose to {ghost.Position}, expected 5 m straight up to (0, 7, 0)");
    }

    [Test("Ghost: its speed and turn rates change smoothly, within their limits, over a whole flight; it keeps above the ground")]
    private static void GhostFliesSmoothly()
    {
        GhostState ghost = GhostFlight.Spawn(new Vector3(0f, 1f, 0f), 0.3f, 23u);
        var player = new Vector3(200f, 0f, 0f);
        float lowest = float.PositiveInfinity;
        for (int n = 0; n < 60 * 60 && !GhostFlight.Gone(ghost, player.Y); n++)
        {
            if (n == 60 * 20)
                player = ghost.Position + new Vector3(20f, -ghost.Position.Y, 5f); // the player comes near
            GhostState before = ghost;
            GhostFlight.Step(ref ghost, player, 1.7f, 0f, GhostDt);
            Check(MathF.Abs(ghost.SpeedRate - before.SpeedRate) <= GhostFlight.SpeedJerk * GhostDt + 1e-4f, $"the speed's rate jumped at {n}");
            Check(MathF.Abs(ghost.YawRate - before.YawRate) <= GhostFlight.TurnAcceleration * GhostDt + 1e-4f, $"the turn rate jumped at {n}");
            Check(MathF.Abs(ghost.PitchRate - before.PitchRate) <= GhostFlight.TurnAcceleration * GhostDt + 1e-4f, $"the climb's rate jumped at {n}");
            Check(MathF.Abs(ghost.SpeedRate) <= GhostFlight.MaxAcceleration + 1e-4f, $"accelerating at {ghost.SpeedRate} m/s² at {n}");
            if (ghost.Phase == GhostPhase.Wander)
                lowest = MathF.Min(lowest, ghost.Position.Y);
        }
        Check(lowest > 0.5f, $"wandering it came down to {lowest:F2} m over the ground");
    }

    [Test("Ghost: the player near draws a close fly-by beside its head, then it leaves into the sky and is gone")]
    private static void GhostFliesBy()
    {
        var player = new Vector3(0f, 0f, 0f);
        GhostState ghost = GhostFlight.Spawn(new Vector3(20f, 1f, 8f), 2f, 5u);
        Vector3 head = player + new Vector3(0f, 1.7f, 0f);
        float closest = float.PositiveInfinity;
        bool flewBy = false;
        int n = 0;
        for (; n < 60 * 60 && !GhostFlight.Gone(ghost, player.Y); n++)
        {
            GhostFlight.Step(ref ghost, player, 1.7f, 0f, GhostDt);
            flewBy |= ghost.Phase == GhostPhase.FlyBy;
            if (ghost.Phase != GhostPhase.Leave)
                closest = MathF.Min(closest, ghost.Position.DistanceTo(head));
        }
        Check(flewBy, "no fly-by with the player 22 m off");
        Check(closest < 5f, $"it came no closer than {closest:F1} m to the player's head");
        Check(closest > 0.5f, $"it flew through the player's head ({closest:F2} m)");
        Check(GhostFlight.Gone(ghost, player.Y), $"not gone after 60 s: {ghost.Phase} at {ghost.Position}");
    }

    [Test("Ghost: one that never meets the player leaves after its wander and is gone")]
    private static void GhostLeavesAlone()
    {
        GhostState ghost = GhostFlight.Spawn(Vector3.Zero, 0f, 7u);
        var player = new Vector3(5000f, 0f, 0f);
        int n = 0;
        while (!GhostFlight.Gone(ghost, player.Y) && n++ < 60 * 90)
            GhostFlight.Step(ref ghost, player, 1.7f, 0f, GhostDt);
        Check(GhostFlight.Gone(ghost, player.Y), $"not gone after 90 s: {ghost.Phase}");
        Check(n > 60 * (int)GhostFlight.WanderSeconds, $"gone after {n / 60f:F1} s, before its {GhostFlight.WanderSeconds} s wander");
    }
}
