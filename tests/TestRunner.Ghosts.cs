using System;
using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the ghost (scripts/Ghosts.cs, GhostFlight.cs): one, for good, circling the field smoothly and
// weaving, above the ground. SoccerRules covers retrieval and authorized set-down.
// Marked [Test], run by TestRunner.
public partial class TestRunner
{
    private const float GhostDt = 1f / 60f;

    [Test("Ghost: alpha colour follows large grass draws while foreground foliage and opaque surfaces retain depth occlusion")]
    private async Task GhostAlphaDepthOrdering()
    {
        var viewport = new SubViewport
        {
            Size = new Vector2I(128, 128), OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        AddChild(viewport);
        try
        {
            viewport.AddChild(new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 4f, Current = true });
            var grass = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Colors.Green,
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
            var blades = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = 2 };
            blades.SetInstanceTransform(0, new Transform3D(Basis.Identity.Scaled(new Vector3(4f, 4f, 1f)), new Vector3(0f, 0f, -8f)));
            blades.SetInstanceTransform(1, new Transform3D(Basis.Identity.Scaled(new Vector3(0.6f, 4f, 1f)), new Vector3(-1f, 0f, -2f)));
            // Like the GPU grass: one draw spans near and far geometry, whose sorting centre is near the camera.
            viewport.AddChild(new MultiMeshInstance3D { Multimesh = blades, MaterialOverride = grass,
                CustomAabb = new Aabb(new Vector3(-20f, -20f, -30f), new Vector3(40f, 40f, 60f)) });
            viewport.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.6f, 4f) },
                Position = new Vector3(1f, 0f, -2f), MaterialOverride = new StandardMaterial3D
                { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Colors.Red } });
            var material = Ghosts.CreateMaterial(null, new Color(1f, 1f, 1f, 0.5f));
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            var ghost = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(3f, 3f) },
                Position = new Vector3(0f, 0f, -4f), MaterialOverride = material, Visible = false };
            viewport.AddChild(ghost);
            async Task<Image> Capture(string suffix)
            {
                for (int n = 0; n < 3; n++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                Image image = viewport.GetTexture().GetImage();
                if (CommandLine.Value("--ghost-capture") is string path) image.SavePng(path + suffix + ".png");
                return image;
            }
            using Image reference = await Capture("-occluders");
            ghost.Visible = true;
            material.RenderPriority = 0;
            using Image before = await Capture("-before");
            material.RenderPriority = Ghosts.AlphaPriority;
            using Image after = await Capture("-after");
            Check(before.GetPixel(64, 64).R < 0.1f, "test did not reproduce distant grass overwriting the ghost");
            Check(after.GetPixel(64, 64).R > 0.5f, "distant grass still overwrites the ghost");
            foreach (int x in new[] { 32, 96 })
            {
                Color actual = after.GetPixel(x, 64), expected = reference.GetPixel(x, 64);
                Check(MathF.Abs(actual.R - expected.R) + MathF.Abs(actual.G - expected.G) + MathF.Abs(actual.B - expected.B) < 0.02f,
                    x == 32 ? "ghost draws through foreground foliage" : "ghost draws through opaque terrain");
            }
        }
        finally { viewport.QueueFree(); }
    }

    [Test("Ghost: nearly parallel upright targets stay finite and normalized over long flights")]
    private static void GhostNearlyParallelUp()
    {
        Vector3 up = Vector3.Up;
        for (int n = 0; n < 6000; n++)
        {
            Vector3 target = new Vector3(MathF.Sin(n * 0.01f) * 0.0001f, 1.000001f, MathF.Cos(n * 0.01f) * 0.0001f);
            up = GhostFlight.TurnUp(up, target, GhostDt);
            Check(up.IsFinite() && MathF.Abs(up.Length() - 1f) < 1e-4f, "near-parallel orientation became invalid");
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



    [Test("Ghost: its exported -X face looks toward the player about its top (+Y), including a player along the top; upright, its top along its flight only fetching a ball")]
    private static void GhostFacesPlayer()
    {
        GhostState ghost = GhostFlight.Spawn(new Vector3(3f, 5f, -2f), 0.7f, 1u);
        ghost.Pitch = 0.3f;
        Vector3 head = new(-4f, 1.7f, 8f);
        Check(GhostFlight.UpTarget(ghost) == Vector3.Up, "patrolling, its top does not point straight up");
        foreach (Vector3 up in new[] { Vector3.Up, ghost.Direction })
        {
            Basis orientation = GhostFlight.Orientation(up, ghost.Position, head, Vector3.Back);
            Vector3 toPlayer = head - ghost.Position;
            Vector3 projected = (toPlayer - up * toPlayer.Dot(up)).Normalized();
            Check((-orientation.X).Dot(projected) > 0.9999f, $"the textured face (-X) does not face the player (top {up})");
            Check(orientation.Y.Dot(up) > 0.9999f, $"the top (+Y) is not {up}");
        }

        // Both the player and the old face along the top: the fallback still needs a valid basis.
        Basis along = GhostFlight.Orientation(ghost.Direction, ghost.Position, ghost.Position + ghost.Direction * 10f, ghost.Direction);
        Check(MathF.Abs(along.Determinant() - 1f) < 1e-4f, "looking along the top produced a degenerate orientation");
        Check(MathF.Abs(along.X.Dot(along.Y)) < 1e-4f, "the face and top are not perpendicular");

        // Fetching, its top turns along its flight, eased (no snap), and back upright after.
        GhostFlight.FetchBall(ref ghost, new Vector3(20f, 0f, 10f));
        Check(GhostFlight.UpTarget(ghost) == ghost.Direction, "fetching, its top does not follow its flight");
        Vector3 top = Vector3.Up;
        float largest = 0f;
        for (int n = 0; n < 120; n++)
        {
            Vector3 next = GhostFlight.TurnUp(top, ghost.Direction, GhostDt);
            largest = MathF.Max(largest, top.AngleTo(next));
            Check(MathF.Abs(next.Length() - 1f) < 1e-4f, "the turned top is not a unit vector");
            top = next;
        }
        Check(top.Dot(ghost.Direction) > 0.999f, "after 2 s its top had not turned along its flight");
        Check(largest < GhostFlight.UpTurnRate * GhostDt * MathF.PI, $"its top turned {Mathf.RadToDeg(largest):F1} degrees in one step");
        Check(GhostFlight.TurnUp(-Vector3.Up, Vector3.Up, GhostDt).Dot(-Vector3.Up) < 0.9999f, "a top upside down did not start to turn");
        Check(GhostFlight.TurnUp(top, Vector3.Up, 0f) == top, "a paused ghost's top turned");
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
        for (int n = 0; n < 60 * 240; n++)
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
        Check(laps > 3f, $"it went round {laps:F1} times in 240 s");
        Check(inner > 0.8f && outer < 1.25f && outer - inner > 0.05f, $"it strayed or never wove sideways: {inner:F2} to {outer:F2} of the loop");
        Check(lowest > 1f && highest - lowest > 2f, $"its height ran {lowest:F1} to {highest:F1} m");
    }

    [Test("Ghost foresight: a rolling ball slows to a stop and never turns back, a flying one keeps its speed, a still one stays")]
    private static void GhostForesees()
    {
        Vector2 at = new(3f, -2f), v = new(6f, 8f); // 10 m/s
        Check(GhostFlight.Foresee(at, v, 0f, 1.5f).DistanceTo(at + v * 1.5f) < 1e-4f, "in the air: not straight on at its speed");
        Vector2 rolled = GhostFlight.Foresee(at, v, 2f, 1.5f);
        Check(MathF.Abs(rolled.DistanceTo(at) - (10f * 1.5f - 0.5f * 2f * 1.5f * 1.5f)) < 1e-3f, $"rolling 1.5 s: {rolled.DistanceTo(at):F2} m");
        Vector2 stopped = GhostFlight.Foresee(at, v, 2f, 60f);
        Check(MathF.Abs(stopped.DistanceTo(at) - 25f) < 1e-3f, $"rolling to a stop: {stopped.DistanceTo(at):F2} m, not v²/2a = 25 m");
        Check(GhostFlight.Foresee(at, Vector2.Zero, 2f, 1.5f) == at, "a still ball moved");
    }

    [Test("Ghost edge: the rectangle round the field runs on, its point nearest a point lies where it was measured, and a point in the field is pushed out to its nearest side")]
    private static void GhostEdge()
    {
        var field = new PlayingField(new Vector2(40f, -30f), 0.5f, 100f, 64f);
        PatrolLoop loop = PatrolLoop.Around(field, new Vector2(10f, 5f));
        float step = loop.Perimeter / 400f;
        for (int n = 0; n < 400; n++)
        {
            float s = n * step;
            Check(loop.Edge(s).DistanceTo(loop.Edge(s + step)) < step + 1e-3f, $"the edge jumps at {s:F1} m");
            Check(MathF.Abs(MobBrain.WrapAngle((loop.EdgeOf(loop.Edge(s)) - s) / loop.Perimeter * Mathf.Tau)) < 1e-3f, $"EdgeOf(Edge({s:F1})) is {loop.EdgeOf(loop.Edge(s)):F1}");
        }
        Check(loop.Edge(-step).DistanceTo(loop.Edge(loop.Perimeter - step)) < 1e-3f, "a negative way round is not the same point");
        Vector2 nearEnd = loop.Centre + loop.Along * (0.5f * field.Length - 2f) + loop.Across * 3f;
        Vector2 pushed = loop.OutsideField(nearEnd, 1f);
        Check(MathF.Abs((pushed - loop.Centre).Dot(loop.Along) - (0.5f * field.Length + 1f)) < 1e-3f && MathF.Abs((pushed - loop.Centre).Dot(loop.Across) - 3f) < 1e-3f,
            "a point 2 m inside the end line was not pushed out over it, 1 m past");
        Vector2 outside = loop.Centre + loop.Along * (0.5f * field.Length + 3f);
        Check(loop.OutsideField(outside, 1f) == outside, "a point outside moved");
    }

    [Test("Ghost watch: it goes round the field the shorter way to the point off the foreseen ball, hurries there and hovers by it, never over the field; speed and turns change smoothly")]
    private static void GhostWatchesBall()
    {
        var field = new PlayingField(new Vector2(40f, -30f), 0.5f, 100f, 64f);
        Vector2 offset = new(10f, 5f);
        PatrolLoop loop = PatrolLoop.Around(field, offset);
        Vector2 start = loop.At(0f);
        foreach (float ballAngle in new[] { 1.2f, -1.2f, 2.8f })
        {
            GhostState ghost = GhostFlight.Spawn(new Vector3(start.X, GhostFlight.PatrolHeight, start.Y), MobBrain.HeadingTo(loop.At(0.01f) - start, 0f), 9u);
            // The ball lies in the field towards the loop's point at ballAngle.
            Vector2 ball = loop.Centre + (loop.At(ballAngle) - loop.Centre) * 0.6f;
            float fastest = 0f, farthest = 0f;
            for (int n = 0; n < 60 * 30; n++)
            {
                GhostState before = ghost;
                GhostFlight.Patrol(ref ghost, loop, 0f, GhostDt, ball);
                Check(MathF.Abs(ghost.SpeedRate - before.SpeedRate) <= GhostFlight.SpeedJerk * GhostDt + 1e-4f, $"the speed's rate jumped at {n}");
                Check(MathF.Abs(ghost.YawRate - before.YawRate) <= GhostFlight.TurnAcceleration * GhostDt + 1e-4f, $"the turn rate jumped at {n}");
                fastest = MathF.Max(fastest, ghost.Speed);
                Vector2 at = new(ghost.Position.X, ghost.Position.Z);
                if (n > 60 * 20)
                    farthest = MathF.Max(farthest, at.DistanceTo(loop.Edge(loop.EdgeOf(ball))));
                Check(!field.Contains(at + offset, -GhostFlight.WatchEdge + 1e-3f), $"ball at {ballAngle}: the ghost flew over the field at {n}");
            }
            Check(fastest > 1.5f * GhostFlight.PatrolSpeed, $"ball at {ballAngle}: it never hurried (fastest {fastest:F1} m/s)");
            Check(farthest < 6f, $"ball at {ballAngle}: after 20 s it strays {farthest:F1} m from the point off the ball");
        }
    }
}
