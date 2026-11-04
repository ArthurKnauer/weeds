using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the ghost's flight (scripts/GhostFlight.cs): it rises 5 m, wanders smoothly (its speed and turn
// rates never jump), keeps above the ground, flies close by a player near it and then leaves into the sky,
// and leaves on its own if it never meets the player. Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float GhostDt = 1f / 60f;

    [Test("Ghost retrieval: sweeping fetch, a moving 20 m climb, delivery through an origin shift, and a high departure stay above ground")]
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
            for (int frame = 0; frame < 10; frame++)
                pumpkins._Process(GhostDt);
            Check(ghosts.Count == 0, "an outside ball made a ghost appear");
            AppearAtCentre(ghosts, field, ground);
            for (int frame = 0; frame < 10; frame++)
                pumpkins._Process(GhostDt);
            Check(ghosts.Count == 1 && ghosts.Spawned == 1, "the same ball summoned multiple ghosts");

            var ghost = (Node3D)ghosts.GetChild(0);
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
            float releasedHeight = ghost.GlobalPosition.Y, departedHeight = releasedHeight;
            for (int frame = 0; frame < 60 * 30 && ghosts.Count > 0; frame++)
            {
                ghosts._Process(GhostDt);
                if (ghosts.Count > 0)
                {
                    departedHeight = MathF.Max(departedHeight, ghost.GlobalPosition.Y);
                    CheckGhostGround(ghost, ground);
                }
            }
            Check(ghosts.Count == 0, "the ghost did not fly up and despawn after delivery");
            Check(departedHeight > releasedHeight + GhostFlight.GoneHeight - 1f, "the departing ghost despawned before flying high");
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

    [Test("Ghost retrieval: after delivering a ball, the ghost fetches the next outside one instead of leaving")]
    private async Task GhostCollectsTheNextOutsideBall()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        try
        {
            var pumpkins = main.GetNode<Pumpkins>("Mobs/Pumpkins");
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
            AppearAtCentre(ghosts, field, ground);
            int carries = 0;
            bool wasCarrying = false;
            for (int frame = 0; frame < 60 * 240 && carries < 2 && ghosts.Count > 0; frame++)
            {
                pumpkins._Process(GhostDt);
                ghosts._Process(GhostDt);
                bool carrying = balls[0].CollisionLayer == 0 || balls[1].CollisionLayer == 0;
                if (carrying && !wasCarrying)
                    carries++;
                wasCarrying = carrying;
            }
            Check(ghosts.Spawned == 1, $"{ghosts.Spawned} ghosts appeared for one goal's");
            Check(carries == 2, $"the ghost carried {carries} of the two outside balls before leaving");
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
        ghost.Pitch = 0f;
        ghost.Speed = GhostFlight.FlyBySpeed;
        Vector3 pickup = ghost.Position, incoming = ghost.Direction;
        GhostFlight.LiftBall(ref ghost);
        Check(ghost.Direction.Dot(incoming) > 0.9999f, "pickup reset the flight direction");
        int frames = 0;
        while (!GhostFlight.StepArc(ref ghost, GhostDt) && frames++ < 60 * 15)
            Check(ghost.Speed >= GhostFlight.FlyBySpeed - 1e-3f, "the climb slowed to a stop");
        Check(ghost.Position.Y >= pickup.Y + GhostFlight.BallClimb - 1e-3f, "the climb did not gain 20 m");
        incoming = ghost.Direction;
        GhostFlight.ReturnBall(ref ghost, new Vector3(0f, 3f, 0f));
        GhostFlight.StepArc(ref ghost, GhostDt);
        Check(ghost.Direction.Dot(incoming) > 0.99f && ghost.Speed >= GhostFlight.FlyBySpeed - 1e-3f,
            "the turn toward the centre stopped or snapped the flight");
        Vector3 paused = ghost.Position;
        GhostFlight.StepArc(ref ghost, 0f);
        Check(ghost.Position == paused, "a paused arc kept moving");
    }

    // A ghost appears 1 m above the field centre's ground, as one freed by a goal there would.
    private static void AppearAtCentre(Ghosts ghosts, PlayingField field, IGround ground)
    {
        Vector3 centre = WorldOrigin.ToScene(field.Centre.X, 0f, field.Centre.Y);
        ground.TryGetHeight(centre + Vector3.Up * 1e6f, out float height);
        ghosts.Appear(centre + Vector3.Up * (height + 1f));
    }

    [Test("Ghost retrieval: a ball already back inside cancels the fetch, and removing a carrier releases its ball")]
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
            ball.Freeze = true;
            ball.GlobalPosition = spot;
            AppearAtCentre(ghosts, field, (IGround)pumpkins.Ground);
            pumpkins._Process(GhostDt);
            Check(ghosts.Count == 1, "an outside ball made a ghost appear");
            ball.GlobalPosition = inside;
            for (int frame = 0; frame < 60 * 30 && ghosts.Count > 0; frame++)
                ghosts._Process(GhostDt);
            Check(ghosts.Count == 0 && ball.CollisionLayer != 0 && ball.GlobalPosition == inside,
                "a ball back inside was grabbed or left a stranded ghost");

            ball.GlobalPosition = spot;
            AppearAtCentre(ghosts, field, (IGround)pumpkins.Ground);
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
        ghost.Phase = GhostPhase.Wander;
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

    [Test("Ghost: spins around its flight while rising, settling to face the player at the top")]
    private static void GhostSpinsOnRise()
    {
        GhostState ghost = GhostFlight.Spawn(Vector3.Zero, 0f, 1u);
        Vector3 head = new(10f, 0f, 0f);
        Basis start = GhostFlight.Orientation(ghost, head, Vector3.Back).Rotated(ghost.Direction, GhostFlight.RiseSpin(ghost));
        Check(MathF.Abs(GhostFlight.RiseSpin(ghost) - 2f * Mathf.Tau) < 1e-4f, "the spawn dance is not two turns");
        ghost.Position.Y = GhostFlight.RiseMetres * (1f - MathF.Sqrt(0.125f));
        Basis middle = GhostFlight.Orientation(ghost, head, Vector3.Back).Rotated(ghost.Direction, GhostFlight.RiseSpin(ghost));
        Check(MathF.Abs(start.X.Dot(middle.X)) < 1e-4f, "the dance is not rotating twice as fast");
        Check(middle.Y.Dot(Vector3.Up) > 0.9999f, "the rise spin tilted its top away from flight");
        ghost.Position.Y = ghost.RiseTo;
        Basis top = GhostFlight.Orientation(ghost, head, Vector3.Back).Rotated(ghost.Direction, GhostFlight.RiseSpin(ghost));
        ghost.Phase = GhostPhase.Wander;
        Basis flying = GhostFlight.Orientation(ghost, head, Vector3.Back).Rotated(ghost.Direction, GhostFlight.RiseSpin(ghost));
        Check(top.IsEqualApprox(flying), "the rise ends with a jump in orientation");
        Check((-top.X).Dot(Vector3.Right) > 0.9999f, "the spin did not settle toward the player");
    }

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
