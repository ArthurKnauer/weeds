using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the ghost (scripts/Ghosts.cs, GhostFlight.cs): one, for good, circling the field smoothly and
// weaving, above the ground; it fetches outside balls one after another, carries them to the centre, and
// goes back to circling. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float GhostDt = 1f / 60f;

    [Test("Ghost retrieval: sweeping fetch, a moving 20 m climb, delivery through an origin shift, and back to circling the field, above ground")]
    private async Task GhostRetrievesOutsideBall()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        Vector2I shifted = Vector2I.Zero;
        try
        {
            var goals = main.GetNode<Goals>("Goals");
            var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
            var ghosts = main.GetNode<Ghosts>("Ghosts");
            for (int frame = 0; frame < 8 && pumpkins.Count == 0; frame++)
                await NextFrame();
            Check(goals.Field != null && pumpkins.Count > 0, "the playing field and balls did not spawn");
            main.ProcessMode = ProcessModeEnum.Disabled;
            PlayingField field = goals.Field!;
            var ball = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
            Vector2 outside = field.At(0.5f, 1f) + field.Across * 15f;
            Vector3 spot = WorldOrigin.ToScene(outside.X, 0f, outside.Y);
            var ground = (IGround)pumpkins.Ground;
            ground.TryGetHeight(spot + Vector3.Up * 1e6f, out float height);
            ball.Freeze = true;
            ball.GlobalPosition = spot + Vector3.Up * (height + PumpkinKicks.Radius);
            uint layer = ball.CollisionLayer, mask = ball.CollisionMask;
            ghosts._Process(GhostDt);
            Check(ghosts.Count == 1, $"{ghosts.Count} ghosts once the field is placed, expected 1");
            for (int frame = 0; frame < 10; frame++)
                pumpkins._Process(GhostDt);
            Check(ghosts.Count == 1 && ghosts.Phase == GhostPhase.Fetch, $"the outside ball: {ghosts.Count} ghosts, {ghosts.Phase}");

            Node3D ghost = ghosts.GhostNode!;
            float previousHeight = ghost.GlobalPosition.Y;
            bool sweptUp = false, sweptDown = false;
            for (int frame = 0; frame < 60 * 90 && ball.CollisionLayer != 0; frame++)
            {
                pumpkins._Process(GhostDt);
                ghosts._Process(GhostDt);
                float change = ghost.GlobalPosition.Y - previousHeight;
                sweptUp |= change > 0.02f;
                sweptDown |= change < -0.02f;
                previousHeight = ghost.GlobalPosition.Y;
                CheckGhostGround(ghost, ground);
            }
            Check(ball.Freeze && ball.CollisionLayer == 0 && ball.CollisionMask == 0, "the ghost never grabbed the ball");
            Check(sweptUp && sweptDown, "the fetch did not sweep up and down");
            Check(!pumpkins.Carry(0), "a second carrier could grab the same ball");
            pumpkins._PhysicsProcess(GhostDt);
            Check(ball.Freeze, "normal ball physics unfroze the carried ball");
            Vector3 front = ghost.GlobalPosition - ghost.GlobalBasis.X.Normalized() * GhostFlight.CarryOffset;
            Check(ball.GlobalPosition.DistanceTo(front) < 1e-4f, "the ball is not attached to the ghost's front");
            Vector3 paused = ball.GlobalPosition;
            ghosts._Process(0f);
            Check(ball.GlobalPosition == paused, "time stop moved a carried ball");

            Vector2 beforeShift = WorldOrigin.ToWorld(ball.GlobalPosition);
            shifted = new Vector2I(256, -256);
            WorldOrigin.Shift(shifted);
            Check(WorldOrigin.ToWorld(ball.GlobalPosition).DistanceTo(beforeShift) < 1e-3f, "origin shift moved the ball in world space");
            float pickupHeight = ghost.GlobalPosition.Y, highest = pickupHeight;
            // Update the rendered node after the shift before measuring its per-frame movement.
            Vector3 previous = ghost.GlobalPosition - new Vector3(shifted.X, 0f, shifted.Y);
            for (int frame = 0; frame < 60 * 90 && ball.CollisionLayer == 0; frame++)
            {
                ghosts._Process(GhostDt);
                Vector3 position = ghost.GlobalPosition;
                Check(position.DistanceTo(previous) > 1e-5f, "the carrier stopped between pickup and release");
                highest = MathF.Max(highest, position.Y);
                previous = position;
                CheckGhostGround(ghost, ground);
                ground.TryGetHeight(ball.GlobalPosition + Vector3.Up * 1e6f, out float ballGround);
                Check(ball.GlobalPosition.Y - PumpkinKicks.Radius >= ballGround - 1e-3f, "the carried ball went below ground");
            }
            Check(!ball.Freeze && ball.CollisionLayer == layer && ball.CollisionMask == mask, "the ball did not regain physics and collisions");
            Check(highest >= pickupHeight + GhostFlight.BallClimb - 0.5f,
                $"the carrier climbed only {highest - pickupHeight:F2} m before delivery");
            Vector2 released = WorldOrigin.ToWorld(ball.GlobalPosition);
            float distance = released.DistanceTo(field.Centre);
            Check(field.Contains(released) && distance > 1f && distance < GhostFlight.DropDistance + 2f,
                $"the ghost dropped the ball {distance:F2} m from the centre, outside the intended drop zone");
            Vector2 velocity = new(ball.LinearVelocity.X, ball.LinearVelocity.Z);
            Check(velocity.Dot(field.Centre - released) > 0f, "the dropped ball is not moving toward the centre");
            Check(ghosts.Phase == GhostPhase.Patrol, $"after delivery: {ghosts.Phase}, expected circling");
            // Back out on its loop round the field within 20 s, and on it.
            PatrolLoop loop = PatrolLoop.Around(field, (Vector2)WorldOrigin.Offset);
            float outermost = 0f;
            for (int frame = 0; frame < 60 * 20; frame++)
            {
                ghosts._Process(GhostDt);
                CheckGhostGround(ghost, ground);
                Vector2 at = new(ghost.GlobalPosition.X, ghost.GlobalPosition.Z);
                outermost = MathF.Max(outermost, (at - loop.Centre).Dot(loop.Across) / loop.HalfWidth);
            }
            Check(ghosts.Count == 1 && outermost > 0.8f, $"the ghost did not go back round the field ({outermost:F2} of the loop's width out)");
        }
        finally
        {
            if (shifted != Vector2I.Zero)
                WorldOrigin.Shift(-shifted);
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }


    [Test("Ghost retrieval: after delivering a ball, the ghost fetches the next outside one before circling again")]
    private async Task GhostCollectsTheNextOutsideBall()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
            pumpkins.BallCount = 2; // one by default (docs/soccer.md): two to fetch one after the other
            var ghosts = main.GetNode<Ghosts>("Ghosts");
            for (int frame = 0; frame < 8 && pumpkins.Count == 0; frame++)
                await NextFrame();
            Check(pumpkins.Count >= 2, "fewer than two balls spawned");
            main.ProcessMode = ProcessModeEnum.Disabled;
            PlayingField field = pumpkins.Goals!.Field!;
            var ground = (IGround)pumpkins.Ground;
            var balls = new[] { pumpkins.GetNode<RigidBody3D>("Pumpkin0"), pumpkins.GetNode<RigidBody3D>("Pumpkin1") };
            for (int b = 0; b < balls.Length; b++)
            {
                Vector2 outside = field.At(0.3f + 0.4f * b, 1f) + field.Across * 12f;
                Vector3 spot = WorldOrigin.ToScene(outside.X, 0f, outside.Y);
                ground.TryGetHeight(spot + Vector3.Up * 1e6f, out float height);
                balls[b].Freeze = true;
                balls[b].GlobalPosition = spot + Vector3.Up * (height + PumpkinKicks.Radius);
            }
            int carries = 0;
            bool wasCarrying = false, patrolled = false;
            for (int frame = 0; frame < 60 * 240 && carries < 2; frame++)
            {
                pumpkins._Process(GhostDt);
                ghosts._Process(GhostDt);
                bool carrying = balls[0].CollisionLayer == 0 || balls[1].CollisionLayer == 0;
                if (carrying && !wasCarrying)
                    carries++;
                wasCarrying = carrying;
                patrolled |= carries == 1 && ghosts.Phase == GhostPhase.Patrol;
            }
            Check(ghosts.Count == 1, $"{ghosts.Count} ghosts");
            Check(carries == 2 && !patrolled, $"the ghost carried {carries} of the two outside balls, circling between them: {patrolled}");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }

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

    [Test("Ghost retrieval: a ball already back inside cancels the fetch, and removing the carrier releases its ball")]
    private async Task GhostRetrievalCancelsAndCleansUp()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
            var ghosts = main.GetNode<Ghosts>("Ghosts");
            for (int frame = 0; frame < 8 && pumpkins.Count == 0; frame++)
                await NextFrame();
            main.ProcessMode = ProcessModeEnum.Disabled;
            PlayingField field = pumpkins.Goals!.Field!;
            var ball = pumpkins.GetNode<RigidBody3D>("Pumpkin0");
            Vector3 inside = ball.GlobalPosition;
            Vector2 outside = field.At(0.5f, 1f) + field.Across * 10f;
            Vector3 spot = WorldOrigin.ToScene(outside.X, inside.Y, outside.Y);
            ((IGround)pumpkins.Ground).TryGetHeight(spot + Vector3.Up * 1e6f, out float height);
            spot.Y = height + PumpkinKicks.Radius;
            ghosts._Process(GhostDt);
            ball.Freeze = true;
            ball.GlobalPosition = spot;
            pumpkins._Process(GhostDt);
            Check(ghosts.Phase == GhostPhase.Fetch, $"the outside ball: {ghosts.Phase}");
            ball.GlobalPosition = inside;
            ghosts._Process(GhostDt);
            Check(ghosts.Count == 1 && ghosts.Phase == GhostPhase.Patrol && ball.CollisionLayer != 0 && ball.GlobalPosition == inside,
                $"a ball back inside was grabbed or the ghost kept fetching ({ghosts.Phase})");

            ball.GlobalPosition = spot;
            pumpkins._Process(GhostDt);
            for (int frame = 0; frame < 60 * 90 && ball.CollisionLayer != 0; frame++)
                ghosts._Process(GhostDt);
            Check(ball.CollisionLayer == 0, "the next retrieval did not grab the ball");
            main.RemoveChild(ghosts);
            ghosts.Free();
            Check(!ball.Freeze && ball.CollisionLayer != 0 && ball.CollisionMask != 0, "removing its carrier stranded the ball");
            Check(!pumpkins.Carry(-100), "a missing ball could be grabbed");
        }
        finally
        {
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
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
