using System;
using Godot;

namespace Meadow;

/// <summary>What a ghost is doing (<see cref="GhostFlight"/>).</summary>
public enum GhostPhase : byte
{
    /// <summary>Round the playing field, weaving up and down and side to side (<see cref="GhostFlight.Patrol"/>).</summary>
    Patrol,
    /// <summary>Fetching a ball outside the playing field.</summary>
    Fetch,
    /// <summary>Carrying a ball toward the playing field's centre.</summary>
    Carry,
    /// <summary>Climbing about 20 m with a newly grabbed ball before turning toward the field.</summary>
    LiftBall,
}

/// <summary>
/// One ghost's flight: where it is, its speed and heading, how fast those change, and what it does.
/// <see cref="GhostFlight.Step"/> advances it.
/// </summary>
public struct GhostState
{
    public Vector3 Position;
    /// <summary>Speed (m/s) and how fast it changes (m/s²): the speed follows its target smoothly.</summary>
    public float Speed, SpeedRate;
    /// <summary>Which way it flies (a mob heading, radians) and how steeply (radians, up +), and how fast each turns (rad/s).</summary>
    public float Yaw, YawRate, Pitch, PitchRate;
    public GhostPhase Phase;
    /// <summary>Seconds in this phase.</summary>
    public float PhaseTime;
    /// <summary>Seconds since it appeared: the weave and the bob run on it.</summary>
    public float Age;
    /// <summary>The current retrieval arc (scene space), its exit tangent, handle length, and progress (0–1).</summary>
    public Vector3 ArcStart, ArcControl, ArcEnd, ArcExit;
    public float ArcHandle, ArcProgress;
    /// <summary>Whether the fetch is diving from its sweeping crest toward the ball.</summary>
    public bool FetchDive;
    /// <summary>Whether a ball is attached during the climb or the return arc.</summary>
    public readonly bool Carrying => Phase is GhostPhase.LiftBall or GhostPhase.Carry;
    public uint Rng;

    /// <summary>Where it flies, a unit vector.</summary>
    public readonly Vector3 Direction
    {
        get
        {
            Vector2 level = MobBrain.Forward(Yaw);
            (float sin, float cos) = MathF.SinCos(Pitch);
            return new Vector3(level.X * cos, sin, level.Y * cos);
        }
    }

    public readonly Vector3 Velocity => Direction * Speed;
}

/// <summary>
/// The patrol's loop (<see cref="GhostFlight.Patrol"/>): an ellipse round the field, its centre (scene XZ),
/// its long axis (unit) and its half axes (m).
/// </summary>
public readonly record struct PatrolLoop(Vector2 Centre, Vector2 Along, float HalfLength, float HalfWidth)
{
    /// <summary>The loop round <paramref name="field"/> (world XZ less <paramref name="worldOffset"/>), <see cref="GhostFlight.PatrolMargin"/> outside its edges.</summary>
    public static PatrolLoop Around(PlayingField field, Vector2 worldOffset) =>
        new(field.Centre - worldOffset, field.Along, 0.5f * field.Length + GhostFlight.PatrolMargin, 0.5f * field.Width + GhostFlight.PatrolMargin);

    public Vector2 Across => new(-Along.Y, Along.X);

    /// <summary>The point at <paramref name="angle"/> (radians round from the long axis), scaled out by <paramref name="scale"/>.</summary>
    public Vector2 At(float angle, float scale = 1f) =>
        Centre + (Along * (HalfLength * MathF.Cos(angle)) + Across * (HalfWidth * MathF.Sin(angle))) * scale;

    /// <summary>The angle round the loop of <paramref name="point"/> (scene XZ).</summary>
    public float AngleOf(Vector2 point)
    {
        Vector2 d = point - Centre;
        return MathF.Atan2(d.Dot(Across) / HalfWidth, d.Dot(Along) / HalfLength);
    }

    /// <summary>The length (m) round the rectangle the loop's half axes span (<see cref="Edge"/>): the field <see cref="GhostFlight.PatrolMargin"/> wider on every side.</summary>
    public float Perimeter => 4f * (HalfLength + HalfWidth);

    /// <summary>The point <paramref name="s"/> m round the rectangle (<see cref="Perimeter"/>, any s), from the middle of its end ahead, toward <see cref="Across"/>.</summary>
    public Vector2 Edge(float s)
    {
        float l = HalfLength, w = HalfWidth;
        s = ((s + w) % Perimeter + Perimeter) % Perimeter; // from the corner ahead on the −Across side
        (float along, float across) = s < 2f * w ? (l, s - w)
            : s < 2f * w + 2f * l ? (l - (s - 2f * w), w)
            : s < 4f * w + 2f * l ? (-l, w - (s - 2f * w - 2f * l))
            : (-l + (s - 4f * w - 2f * l), -w);
        return Centre + Along * along + Across * across;
    }

    /// <summary>How far round the rectangle (<see cref="Edge"/>, 0 … <see cref="Perimeter"/>) its point nearest <paramref name="point"/> (scene XZ) lies.</summary>
    public float EdgeOf(Vector2 point)
    {
        float l = HalfLength, w = HalfWidth;
        Vector2 d = point - Centre;
        float along = Math.Clamp(d.Dot(Along), -l, l), across = Math.Clamp(d.Dot(Across), -w, w);
        // The side it is nearest (inside) or beyond (outside), by the share of each half axis.
        float ua = along / l, uc = across / w;
        float s = MathF.Abs(ua) >= MathF.Abs(uc)
            ? ua >= 0f ? w + across : 3f * w + 2f * l - across
            : uc >= 0f ? 2f * w + l - along : 4f * w + 3f * l + along;
        return (s - w + Perimeter) % Perimeter;
    }

    /// <summary><paramref name="point"/> (scene XZ) pushed out of the field (<see cref="GhostFlight.PatrolMargin"/> inside the rectangle) widened by <paramref name="margin"/> m, to its nearest side.</summary>
    public Vector2 OutsideField(Vector2 point, float margin)
    {
        float l = HalfLength - GhostFlight.PatrolMargin + margin, w = HalfWidth - GhostFlight.PatrolMargin + margin;
        Vector2 d = point - Centre;
        float along = d.Dot(Along), across = d.Dot(Across);
        if (MathF.Abs(along) >= l || MathF.Abs(across) >= w)
            return point;
        if (l - MathF.Abs(along) < w - MathF.Abs(across))
            along = MathF.Sign(along == 0f ? 1f : along) * l;
        else
            across = MathF.Sign(across == 0f ? 1f : across) * w;
        return Centre + Along * along + Across * across;
    }
}

/// <summary>
/// The ghost's flight (<see cref="Ghosts"/>): smooth paths, never a jump in speed or turn. Patrolling, it
/// circles the field (<see cref="Patrol"/>) at <see cref="PatrolSpeed"/>, steering for a point a little
/// ahead on a loop <see cref="PatrolMargin"/> m outside the field's edges, the point weaving in and out by
/// <see cref="WeaveSide"/> and up and down by <see cref="WeaveUp"/> about <see cref="PatrolHeight"/> m over
/// the ground. The speed follows its target through a rate that itself changes at most
/// <see cref="SpeedJerk"/> (so it speeds up and slows down smoothly), and the heading and climb follow
/// theirs through turn rates that change at most <see cref="TurnAcceleration"/> rad/s² (so a turn eases in
/// and out). Fetching and carrying a ball it flies cubic arcs (<see cref="FetchBall"/>,
/// <see cref="StepArc"/>), and back on patrol it steers onto the loop again. Plain static functions.
/// </summary>
public static class GhostFlight
{
    /// <summary>The patrol: speed (m/s), the loop's distance outside the field (m), height over the ground (m) and its weave (m, and seconds per swing).</summary>
    public const float PatrolSpeed = 6f, PatrolMargin = 6f, PatrolHeight = 6f;
    public const float WeaveSide = 6f, WeaveSideSeconds = 7f, WeaveUp = 3f, WeaveUpSeconds = 4.3f;
    /// <summary>How far ahead round the loop it steers (radians), and its fastest turn (deg/s).</summary>
    public const float PatrolLead = 0.35f, PatrolTurnDegrees = 60f;
    /// <summary>
    /// Watching the ball (<see cref="Patrol"/>): how far ahead it foresees it (s, <see cref="Foresee"/>), the fastest it
    /// flies round the field to get there (m/s), how hard the speed follows the way left (1/s), the slowest it hovers
    /// there (m/s), how far ahead (m) round the field it steers, and how near the field's edge it may come (m).
    /// </summary>
    public const float WatchSeconds = 1.5f, WatchSpeed = 16f, WatchGain = 1.2f, WatchHover = 2f, WatchLead = 10f, WatchEdge = 1f;
    /// <summary>
    /// How fast it flies its arcs (m/s): fetching, climbing and carrying (halved from 44 on 2026-11-07, doubled from 22 on 2026-11-05),
    /// and how fast it speeds up to that (m/s²).
    /// </summary>
    public const float ArcSpeed = 22f, ArcAcceleration = 8f;
    /// <summary>
    /// The ball's offset in front of the face (its near side 0.9 m out, at the face of the ghost drawn <see cref="Ghosts.Size"/>),
    /// pickup reach, release distance from the centre, and carrying height (m).
    /// </summary>
    public const float CarryOffset = 0.9f + PumpkinKicks.Radius, PickupReach = 1.5f, DropDistance = 5f, CarryHeight = 3f;
    /// <summary>The ball's gentle horizontal speed toward the centre when released (m/s).</summary>
    public const float DropSpeed = 3f;
    /// <summary>The fetch's sweeping crest and the climb after pickup (m).</summary>
    public const float FetchArcHeight = 12f, BallClimb = 20f;
    /// <summary>How fast a turn rate may change (rad/s²), and how hard the turn chases its target (1/s).</summary>
    public const float TurnAcceleration = 4f, TurnGain = 2.5f;
    /// <summary>How fast the rate of speed change may change (m/s³), and how hard the speed chases its target (1/s).</summary>
    public const float SpeedJerk = 6f, SpeedGain = 1.5f, MaxAcceleration = 3f;

    /// <summary>A ghost at <paramref name="at"/> (scene space), flying level along <paramref name="yaw"/> at the patrol speed, its random stream from <paramref name="seed"/>.</summary>
    public static GhostState Spawn(Vector3 at, float yaw, uint seed) => new()
    {
        Position = at, Yaw = yaw, Pitch = 0f, Speed = PatrolSpeed, Rng = seed, Phase = GhostPhase.Patrol,
    };

    /// <summary>
    /// Where a ball at <paramref name="at"/> moving at <paramref name="velocity"/> (scene XZ) will be in
    /// <paramref name="seconds"/>, slowing by <paramref name="deceleration"/> (m/s², 0 in the air) until it stops.
    /// </summary>
    public static Vector2 Foresee(Vector2 at, Vector2 velocity, float deceleration, float seconds)
    {
        float speed = velocity.Length();
        if (speed < 1e-4f || !(seconds > 0f))
            return at;
        float t = deceleration > 0f ? MathF.Min(seconds, speed / deceleration) : seconds;
        return at + velocity / speed * (speed * t - 0.5f * MathF.Max(0f, deceleration) * t * t);
    }

    /// <summary>
    /// Where the patrol steers from <paramref name="ghost"/>: a point <see cref="PatrolLead"/> ahead round <paramref name="loop"/>,
    /// weaving in and out, and <paramref name="ground"/> (scene Y) plus the weaving height. Watching a ball foreseen at
    /// <paramref name="watch"/> (scene XZ) it goes the shorter way round the field's edge (<see cref="PatrolLoop.Edge"/>,
    /// <see cref="PatrolMargin"/> outside it) to the point off the ball, steering at most <see cref="WatchLead"/> ahead,
    /// and stays there.
    /// </summary>
    public static Vector3 PatrolTarget(in GhostState ghost, in PatrolLoop loop, float ground, Vector2? watch = null)
    {
        float height = ground + PatrolHeight + WeaveUp * MathF.Sin(MathF.Tau * ghost.Age / WeaveUpSeconds + 1f);
        if (watch is Vector2 w)
        {
            float from = loop.EdgeOf(new Vector2(ghost.Position.X, ghost.Position.Z));
            Vector2 edge = loop.Edge(from + Math.Clamp(EdgeWay(loop, from, w), -WatchLead, WatchLead));
            return new Vector3(edge.X, height, edge.Y);
        }
        float angle = loop.AngleOf(new Vector2(ghost.Position.X, ghost.Position.Z)) + PatrolLead;
        float radius = 0.5f * (loop.HalfLength + loop.HalfWidth);
        float side = 1f + WeaveSide / radius * MathF.Sin(MathF.Tau * ghost.Age / WeaveSideSeconds);
        Vector2 at = loop.At(angle, side);
        return new Vector3(at.X, height, at.Y);
    }

    // The shorter way (m, signed) round the field's edge from `from` (PatrolLoop.EdgeOf) to the point off `watch`.
    private static float EdgeWay(in PatrolLoop loop, float from, Vector2 watch)
    {
        float way = loop.EdgeOf(watch) - from, round = loop.Perimeter;
        way = ((way % round) + round) % round;
        return way > 0.5f * round ? way - round : way;
    }

    /// <summary>
    /// One step of the patrol (<see cref="GhostPhase.Patrol"/>) round <paramref name="loop"/> with the ground
    /// under the ghost <paramref name="ground"/> m high (scene Y): it steers for <see cref="PatrolTarget"/>. Watching a
    /// ball foreseen at <paramref name="watch"/> (scene XZ, <see cref="Foresee"/>) it hurries round the loop to the point
    /// off it, up to <see cref="WatchSpeed"/>, and slows to <see cref="WatchHover"/> there, ready to fetch it; without one
    /// it circles at <see cref="PatrolSpeed"/>.
    /// </summary>
    public static void Patrol(ref GhostState ghost, in PatrolLoop loop, float ground, float dt, Vector2? watch = null)
    {
        if (!(dt > 0f))
            return;
        ghost.Age += dt;
        ghost.PhaseTime += dt;
        Vector3 to = PatrolTarget(ghost, loop, ground, watch) - ghost.Position;
        float level = new Vector2(to.X, to.Z).Length();
        float yaw = MobBrain.HeadingTo(new Vector2(to.X, to.Z), ghost.Yaw);
        float pitch = Mathf.Clamp(MathF.Atan2(to.Y, MathF.Max(level, 1f)), -0.45f, 0.45f);
        if (watch is not Vector2 w)
        {
            Steer(ref ghost, yaw, pitch, PatrolSpeed, PatrolTurnDegrees, ground, dt);
            return;
        }
        float left = MathF.Abs(EdgeWay(loop, loop.EdgeOf(new Vector2(ghost.Position.X, ghost.Position.Z)), w));
        Steer(ref ghost, yaw, pitch, Math.Clamp(WatchGain * left, WatchHover, WatchSpeed), PatrolTurnDegrees, ground, dt);
        // Turning wide at speed it would cut over the field: it slides along WatchEdge outside it instead.
        // Never a jump (it may start over the field, just after dropping a ball at the centre): at most WatchSpeed m/s.
        Vector2 here = new(ghost.Position.X, ghost.Position.Z);
        Vector2 outside = here.MoveToward(loop.OutsideField(here, WatchEdge), WatchSpeed * dt);
        ghost.Position = new Vector3(outside.X, ghost.Position.Y, outside.Y);
    }

    /// <summary>Back on patrol (after a retrieval): it steers onto the loop from where it is.</summary>
    public static void BackToPatrol(ref GhostState ghost)
    {
        Begin(ref ghost, GhostPhase.Patrol);
        ghost.YawRate = 0f;
        ghost.PitchRate = 0f;
        ghost.SpeedRate = 0f;
    }

    // Turns toward yaw and pitch at most `turn` deg/s and speeds toward `speed`, every rate eased; below
    // a metre over the ground it pulls up.
    private static void Steer(ref GhostState ghost, float yaw, float pitch, float speed, float turn, float ground, float dt)
    {
        if (ghost.Position.Y < ground + 1f)
            pitch = MathF.Max(pitch, 0.5f);
        float maxTurn = Mathf.DegToRad(turn);
        ghost.YawRate = Ease(ghost.YawRate, Mathf.Clamp(TurnGain * MobBrain.WrapAngle(yaw - ghost.Yaw), -maxTurn, maxTurn), TurnAcceleration * dt);
        ghost.PitchRate = Ease(ghost.PitchRate, Mathf.Clamp(TurnGain * (pitch - ghost.Pitch), -maxTurn, maxTurn), TurnAcceleration * dt);
        ghost.SpeedRate = Ease(ghost.SpeedRate, Mathf.Clamp(SpeedGain * (speed - ghost.Speed), -MaxAcceleration, MaxAcceleration), SpeedJerk * dt);
        ghost.Yaw = MobBrain.WrapAngle(ghost.Yaw + ghost.YawRate * dt);
        ghost.Pitch = Mathf.Clamp(ghost.Pitch + ghost.PitchRate * dt, -Mathf.Pi / 2f, Mathf.Pi / 2f);
        ghost.Speed = MathF.Max(0f, ghost.Speed + ghost.SpeedRate * dt);
        ghost.Position += ghost.Velocity * dt;
    }

    /// <summary>How fast (1/s) the ghost's top turns to <see cref="UpTarget"/>: most of the way in a third of a second.</summary>
    public const float UpTurnRate = 4f;

    /// <summary>Where the ghost's top points: along its flight while it flies to get a ball (<see cref="GhostPhase.Fetch"/>), else straight up.</summary>
    public static Vector3 UpTarget(in GhostState ghost) => ghost.Phase == GhostPhase.Fetch ? ghost.Direction : Vector3.Up;

    /// <summary>
    /// The top <paramref name="up"/> (unit) turned toward <paramref name="target"/> (unit) over <paramref name="dt"/> s at
    /// <see cref="UpTurnRate"/>, eased (the nearer, the slower): no snap when the phase changes. Unit.
    /// </summary>
    public static Vector3 TurnUp(Vector3 up, Vector3 target, float dt)
    {
        if (!(dt > 0f))
            return up;
        up = up.LengthSquared() > 1e-10f ? up.Normalized() : Vector3.Up;
        target = target.LengthSquared() > 1e-10f ? target.Normalized() : up;
        float t = 1f - MathF.Exp(-UpTurnRate * dt);
        float dot = Math.Clamp(up.Dot(target), -1f, 1f);
        if (dot > 0.9995f)
            return up.Lerp(target, t).Normalized(); // a nearly zero cross product is not a reliable rotation axis
        if (dot < -0.999f)
        {
            // Opposite: turn about any axis across both (slerp has no single way round).
            Vector3 across = MathF.Abs(up.Y) < 0.9f ? Vector3.Up : Vector3.Right;
            return up.Rotated(up.Cross(across).Normalized(), MathF.PI * t).Normalized();
        }
        Vector3 axis = up.Cross(target).Normalized();
        return up.Rotated(axis, MathF.Acos(dot) * t).Normalized();
    }

    /// <summary>
    /// The exported mesh's +Y along <paramref name="up"/> (unit) and its textured face (-X) toward <paramref name="head"/>
    /// from <paramref name="position"/>, as far as perpendicular to the top allows. When the player lies along the top,
    /// projects <paramref name="previousFace"/> into the plane across it, with a perpendicular fallback if that too lies
    /// along it.
    /// </summary>
    public static Basis Orientation(Vector3 up, Vector3 position, Vector3 head, Vector3 previousFace)
    {
        Vector3 toPlayer = head - position;
        Vector3 face = toPlayer - up * toPlayer.Dot(up);
        if (face.LengthSquared() < 1e-6f)
            face = previousFace - up * previousFace.Dot(up);
        if (face.LengthSquared() < 1e-6f)
        {
            Vector3 fallback = MathF.Abs(up.Dot(Vector3.Up)) < 0.9f ? Vector3.Up : Vector3.Back;
            face = fallback - up * fallback.Dot(up);
        }
        face = face.Normalized();
        return new Basis(-face, up, up.Cross(face).Normalized());
    }

    /// <summary>
    /// Begins a sweeping fetch: an elevated crest offset sideways from the direct line, then a dive
    /// to the ball. The incoming flight direction is preserved at the start of each arc.
    /// </summary>
    public static void FetchBall(ref GhostState ghost, Vector3 ball)
    {
        Begin(ref ghost, GhostPhase.Fetch);
        ghost.FetchDive = false;
        Vector3 along = LevelDirection(ball - ghost.Position, ghost.Yaw);
        Vector3 side = Vector3.Up.Cross(along) * ((ghost.Rng & 1u) == 0u ? 1f : -1f);
        float sweep = MathF.Min(14f, ghost.Position.DistanceTo(ball) * 0.25f);
        Vector3 crest = (ghost.Position + ball) * 0.5f + side * sweep;
        crest.Y = MathF.Max(ghost.Position.Y, ball.Y) + FetchArcHeight;
        BeginArc(ref ghost, crest, along);
    }

    /// <summary>Dives from the fetch's crest to the ball, levelling out for a moving pickup.</summary>
    public static void DiveToBall(ref GhostState ghost, Vector3 ball)
    {
        ghost.FetchDive = true;
        BeginArc(ref ghost, ball + Vector3.Up * (CarryOffset + 0.2f), LevelDirection(ball - ghost.Position, ghost.Yaw));
    }

    /// <summary>Curves upward after pickup, gaining <see cref="BallClimb"/> m without stopping.</summary>
    public static void LiftBall(ref GhostState ghost)
    {
        Begin(ref ghost, GhostPhase.LiftBall);
        Vector3 forward = LevelDirection(ghost.Direction, ghost.Yaw);
        BeginArc(ref ghost, ghost.Position + forward * 8f + Vector3.Up * BallClimb, Vector3.Up);
    }

    /// <summary>Arcs from the climb toward the field centre, levelling out rather than braking to a halt.</summary>
    public static void ReturnBall(ref GhostState ghost, Vector3 centre)
    {
        Begin(ref ghost, GhostPhase.Carry);
        BeginArc(ref ghost, centre, LevelDirection(centre - ghost.Position, ghost.Yaw));
    }

    /// <summary>
    /// Advances along the current cubic arc, keeping flight speed through pickup, climb and delivery.
    /// Returns true at the end. Targets may move by updating <see cref="GhostState.ArcEnd"/> before a step.
    /// </summary>
    public static bool StepArc(ref GhostState ghost, float dt)
    {
        if (!(dt > 0f))
            return ghost.ArcProgress >= 1f;
        ghost.Age += dt;
        ghost.PhaseTime += dt;
        float before = ghost.Speed;
        ghost.Speed = Mathf.MoveToward(before, ArcSpeed, ArcAcceleration * dt);
        ghost.SpeedRate = (ghost.Speed - before) / dt;
        // Small substeps keep distance uniform through the tightest part of a sweeping curve.
        const int substeps = 8;
        for (int i = 0; i < substeps; i++)
        {
            float length = ArcTangent(ghost, ghost.ArcProgress).Length();
            ghost.ArcProgress = MathF.Min(1f, ghost.ArcProgress + ghost.Speed * dt / (substeps * MathF.Max(0.1f, length)));
        }
        float progress = ghost.ArcProgress, remaining = 1f - progress;
        Vector3 control = ghost.ArcEnd - ghost.ArcExit * ghost.ArcHandle;
        ghost.Position = remaining * remaining * remaining * ghost.ArcStart
            + 3f * remaining * remaining * progress * ghost.ArcControl
            + 3f * remaining * progress * progress * control + progress * progress * progress * ghost.ArcEnd;
        Vector3 tangent = ArcTangent(ghost, progress);
        ghost.Yaw = MobBrain.HeadingTo(new Vector2(tangent.X, tangent.Z), ghost.Yaw);
        ghost.Pitch = MathF.Atan2(tangent.Y, new Vector2(tangent.X, tangent.Z).Length());
        ghost.YawRate = 0f;
        ghost.PitchRate = 0f;
        return progress >= 1f;
    }

    private static Vector3 ArcTangent(in GhostState ghost, float progress)
    {
        float remaining = 1f - progress;
        Vector3 control = ghost.ArcEnd - ghost.ArcExit * ghost.ArcHandle;
        return 3f * remaining * remaining * (ghost.ArcControl - ghost.ArcStart)
            + 6f * remaining * progress * (control - ghost.ArcControl)
            + 3f * progress * progress * (ghost.ArcEnd - control);
    }

    private static void BeginArc(ref GhostState ghost, Vector3 target, Vector3 exit)
    {
        ghost.ArcStart = ghost.Position;
        ghost.ArcHandle = Math.Clamp(ghost.Position.DistanceTo(target) * 0.45f, 1f, 30f);
        ghost.ArcControl = ghost.Position + ghost.Direction * ghost.ArcHandle;
        ghost.ArcEnd = target;
        ghost.ArcExit = exit;
        ghost.ArcProgress = 0f;
    }

    private static Vector3 LevelDirection(Vector3 direction, float yaw)
    {
        Vector2 level = new(direction.X, direction.Z);
        level = level.LengthSquared() > 1e-6f ? level.Normalized() : MobBrain.Forward(yaw);
        return new Vector3(level.X, 0f, level.Y);
    }

    // A rate eased towards its target, by at most `step`.
    private static float Ease(float rate, float target, float step) => Mathf.MoveToward(rate, target, step);

    private static void Begin(ref GhostState ghost, GhostPhase phase)
    {
        ghost.Phase = phase;
        ghost.PhaseTime = 0f;
    }
}
