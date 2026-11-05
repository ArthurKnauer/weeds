using System;
using Godot;

namespace Meadow.Tests;

// Tests of the ghost (scripts/Ghosts.cs, GhostFlight.cs): one, for good, circling the field smoothly and
// weaving, above the ground. SoccerRules covers retrieval and authorized set-down.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float GhostDt = 1f / 60f;




    private static void CheckGhostGround(Node3D ghost, IGround ground)
    {
        ground.TryGetHeight(ghost.GlobalPosition + Vector3.Up * 1e6f, out float height);
        Check(ghost.GlobalPosition.Y >= height + 0.75f - 1e-3f, "the ghost's body went below ground");
    }

    [Test("Ghost retrieval arcs: the climb gains 20 m, keeps speed, and joins the return with a continuous tangent")]
    private static void GhostCarryArcsKeepMoving()
    {
        GhostState ghost = GhostFlight.Spawn(new Vector3(50f, 2f, 10f), 0.4f, 3u);
        ghost.Speed = GhostFlight.ArcSpeed;
        Vector3 pickup = ghost.Position, incoming = ghost.Direction;
        GhostFlight.LiftBall(ref ghost);
        Check(ghost.Direction.Dot(incoming) > 0.9999f, "pickup reset the flight direction");
        int frames = 0;
        while (!GhostFlight.StepArc(ref ghost, GhostDt) && frames++ < 60 * 15)
            Check(ghost.Speed >= GhostFlight.ArcSpeed - 1e-3f, "the climb slowed to a stop");
        Check(ghost.Position.Y >= pickup.Y + GhostFlight.BallClimb - 1e-3f, "the climb did not gain 20 m");
        incoming = ghost.Direction;
        GhostFlight.ReturnBall(ref ghost, new Vector3(0f, 3f, 0f));
        GhostFlight.StepArc(ref ghost, GhostDt);
        Check(ghost.Direction.Dot(incoming) > 0.99f && ghost.Speed >= GhostFlight.ArcSpeed - 1e-3f,
            "the turn toward the centre stopped or snapped the flight");
        Vector3 paused = ghost.Position;
        GhostFlight.StepArc(ref ghost, 0f);
        Check(ghost.Position == paused, "a paused arc kept moving");
    }



    [Test("Ghost: its exported -X face looks toward the player while +Y follows flight, including a player along flight")]
    private static void GhostFacesPlayer()
    {
        GhostState ghost = GhostFlight.Spawn(new Vector3(3f, 5f, -2f), 0.7f, 1u);
        ghost.Pitch = 0.3f;
        Vector3 head = new(-4f, 1.7f, 8f);
        Basis orientation = GhostFlight.Orientation(ghost, head, Vector3.Back);
        Vector3 toPlayer = head - ghost.Position;
        Vector3 projected = (toPlayer - ghost.Direction * toPlayer.Dot(ghost.Direction)).Normalized();
        Check((-orientation.X).Dot(projected) > 0.9999f, "the textured face (-X) does not face the player");
        Check(orientation.Y.Dot(ghost.Direction) > 0.9999f, "the top (+Y) does not follow flight");

        // Both the player and the old face along the flight: the fallback still needs a valid basis.
        orientation = GhostFlight.Orientation(ghost, ghost.Position + ghost.Direction * 10f, ghost.Direction);
        Check(MathF.Abs(orientation.Determinant() - 1f) < 1e-4f, "looking along flight produced a degenerate orientation");
        Check(MathF.Abs(orientation.X.Dot(orientation.Y)) < 1e-4f, "the face and top are not perpendicular");
    }

    [Test("Ghost patrol: circles the field again and again, weaving in and out and up and down; speed and turns change smoothly; above the ground")]
    private static void GhostPatrols()
    {
        var field = new PlayingField(new Vector2(40f, -30f), 0.5f, 100f, 64f);
        Vector2 offset = new(10f, 5f);
        PatrolLoop loop = PatrolLoop.Around(field, offset);
        Vector2 start = loop.At(0f);
        GhostState ghost = GhostFlight.Spawn(new Vector3(start.X, GhostFlight.PatrolHeight, start.Y), MobBrain.HeadingTo(loop.At(0.01f) - start, 0f), 9u);
        float turned = 0f, previousAngle = loop.AngleOf(start);
        float lowest = float.PositiveInfinity, highest = float.NegativeInfinity, inner = float.PositiveInfinity, outer = 0f;
        for (int n = 0; n < 60 * 120; n++)
        {
            GhostState before = ghost;
            GhostFlight.Patrol(ref ghost, loop, 0f, GhostDt);
            Check(MathF.Abs(ghost.SpeedRate - before.SpeedRate) <= GhostFlight.SpeedJerk * GhostDt + 1e-4f, $"the speed's rate jumped at {n}");
            Check(MathF.Abs(ghost.YawRate - before.YawRate) <= GhostFlight.TurnAcceleration * GhostDt + 1e-4f, $"the turn rate jumped at {n}");
            Check(MathF.Abs(ghost.PitchRate - before.PitchRate) <= GhostFlight.TurnAcceleration * GhostDt + 1e-4f, $"the climb's rate jumped at {n}");
            Vector2 at = new(ghost.Position.X, ghost.Position.Z);
            float angle = loop.AngleOf(at);
            turned += MobBrain.WrapAngle(angle - previousAngle);
            previousAngle = angle;
            if (n > 60 * 20)
            {
                lowest = MathF.Min(lowest, ghost.Position.Y);
                highest = MathF.Max(highest, ghost.Position.Y);
                // How far out it is against the loop at its angle (1: on it).
                float scale = (at - loop.Centre).Length() / (loop.At(angle) - loop.Centre).Length();
                inner = MathF.Min(inner, scale);
                outer = MathF.Max(outer, scale);
            }
        }
        float laps = MathF.Abs(turned) / Mathf.Tau;
        Check(laps > 3f, $"it went round {laps:F1} times in 120 s");
        Check(inner > 0.8f && outer < 1.25f && outer - inner > 0.05f, $"it strayed or never wove sideways: {inner:F2} to {outer:F2} of the loop");
        Check(lowest > 1f && highest - lowest > 2f, $"its height ran {lowest:F1} to {highest:F1} m");
    }
}
