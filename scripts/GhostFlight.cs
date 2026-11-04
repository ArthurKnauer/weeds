using System;
using Godot;

namespace Meadow;

/// <summary>What a ghost is doing (<see cref="GhostFlight"/>).</summary>
public enum GhostPhase : byte
{
    /// <summary>Up from where it appeared, <see cref="GhostFlight.RiseMetres"/>.</summary>
    Rise,
    /// <summary>Off in a random direction at a random speed, picking anew now and then; the player near starts a fly-by.</summary>
    Wander,
    /// <summary>At the player, fast, to pass close beside its head.</summary>
    FlyBy,
    /// <summary>Up into the sky; gone once high enough (<see cref="GhostFlight.Gone"/>).</summary>
    Leave,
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
    /// <summary>Seconds in this phase, and until the wander picks a new course.</summary>
    public float PhaseTime, ToNextCourse;
    /// <summary>The wander's course: heading, speed (m/s) and height above the ground (m).</summary>
    public float CourseYaw, CourseSpeed, CourseHeight;
    /// <summary>The height (scene Y) it rises to from where it appeared.</summary>
    public float RiseTo;
    /// <summary>Seconds since it appeared.</summary>
    public float Age;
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
/// The ghosts' flight (<see cref="Ghosts"/>): smooth paths, never a jump in speed or turn. The speed
/// follows its target through a rate that itself changes at most <see cref="SpeedJerk"/> (so it speeds
/// up and slows down smoothly), and the heading and climb follow theirs through turn rates that change
/// at most <see cref="TurnAcceleration"/> rad/s² (so a turn eases in and out, fast for a big change of
/// course and slow for a small one, up to each phase's fastest turn). A ghost rises
/// <see cref="RiseMetres"/> where it appears, then wanders: a random course (heading, speed, height
/// above the ground) held for a few seconds and then another. The player within
/// <see cref="NoticeRadius"/> turns it into a fly-by: fast at a point <see cref="FlyByOffset"/> beside
/// the player's head, and once it has passed the player (or got within <see cref="PassRadius"/>) it
/// leaves, climbing steeply into the sky, and is gone <see cref="GoneHeight"/> above the player. One
/// that never meets the player leaves after <see cref="WanderSeconds"/>. Plain static functions.
/// </summary>
public static class GhostFlight
{
    public const float RiseMetres = 5f, RiseSpeed = 2.5f;
    public const float NoticeRadius = 30f, FlyByOffset = 1.5f, PassRadius = 3f, FlyBySpeed = 11f;
    public const float LeaveSpeed = 13f, LeavePitchDegrees = 55f, GoneHeight = 60f, WanderSeconds = 40f;
    public const float WanderSpeedMin = 3f, WanderSpeedMax = 8f, CourseSecondsMin = 2f, CourseSecondsMax = 5f;
    public const float HeightMin = 3f, HeightMax = 10f;
    /// <summary>The fastest turn (deg/s) in each phase: lazy while wandering, sharp in the fly-by.</summary>
    public const float WanderTurnDegrees = 50f, FlyByTurnDegrees = 140f, LeaveTurnDegrees = 70f;
    /// <summary>How fast a turn rate may change (rad/s²), and how hard the turn chases its target (1/s).</summary>
    public const float TurnAcceleration = 4f, TurnGain = 2.5f;
    /// <summary>How fast the rate of speed change may change (m/s³), and how hard the speed chases its target (1/s).</summary>
    public const float SpeedJerk = 12f, SpeedGain = 1.5f, MaxAcceleration = 6f;

    /// <summary>A ghost appearing at <paramref name="at"/> (scene space), facing <paramref name="yaw"/>, its random stream from <paramref name="seed"/>.</summary>
    public static GhostState Spawn(Vector3 at, float yaw, uint seed) => new()
    {
        Position = at, Yaw = yaw, Pitch = Mathf.Pi / 2f, RiseTo = at.Y + RiseMetres, Rng = seed, Phase = GhostPhase.Rise,
    };

    /// <summary>Whether it is gone: left, and <see cref="GoneHeight"/> above the player's feet (<paramref name="playerFeet"/>, scene Y).</summary>
    public static bool Gone(in GhostState ghost, float playerFeet) =>
        ghost.Phase == GhostPhase.Leave && ghost.Position.Y > playerFeet + GoneHeight;

    /// <summary>
    /// Advances <paramref name="ghost"/> by <paramref name="dt"/> s with the player's feet at
    /// <paramref name="player"/> (scene space, eyes <paramref name="playerHeight"/> above) and the ground
    /// under the ghost <paramref name="ground"/> m high (scene Y).
    /// </summary>
    public static void Step(ref GhostState ghost, Vector3 player, float playerHeight, float ground, float dt)
    {
        if (!(dt > 0f))
            return;
        ghost.Age += dt;
        ghost.PhaseTime += dt;
        Vector3 head = player + new Vector3(0f, playerHeight, 0f);
        var toPlayer = new Vector2(player.X - ghost.Position.X, player.Z - ghost.Position.Z);
        float yaw = ghost.Yaw, pitch = 0f, speed = 0f, turn = WanderTurnDegrees;
        switch (ghost.Phase)
        {
            case GhostPhase.Rise:
                // Straight up, easing in and out, then off on a course.
                pitch = Mathf.Pi / 2f;
                speed = Mathf.Min(RiseSpeed, 1.5f * (ghost.RiseTo - ghost.Position.Y));
                if (ghost.Position.Y >= ghost.RiseTo - 0.05f)
                {
                    Begin(ref ghost, GhostPhase.Wander);
                    NewCourse(ref ghost);
                }
                break;
            case GhostPhase.Wander:
                ghost.ToNextCourse -= dt;
                if (ghost.ToNextCourse <= 0f)
                    NewCourse(ref ghost);
                yaw = ghost.CourseYaw;
                speed = ghost.CourseSpeed;
                // Climb or sink towards the course's height above the ground, at most 25°.
                pitch = Mathf.Clamp(0.15f * (ground + ghost.CourseHeight - ghost.Position.Y), -0.45f, 0.45f);
                if (toPlayer.LengthSquared() < NoticeRadius * NoticeRadius)
                    Begin(ref ghost, GhostPhase.FlyBy);
                else if (ghost.Age > WanderSeconds)
                    Begin(ref ghost, GhostPhase.Leave);
                break;
            case GhostPhase.FlyBy:
            {
                // At a point beside the player's head, off the line it comes in on, fast.
                Vector2 come = toPlayer.LengthSquared() > 1e-4f ? toPlayer.Normalized() : MobBrain.Forward(ghost.Yaw);
                var side = new Vector3(-come.Y, 0f, come.X);
                Vector3 to = head + side * FlyByOffset - ghost.Position;
                yaw = MobBrain.HeadingTo(new Vector2(to.X, to.Z), ghost.Yaw);
                pitch = MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length());
                speed = FlyBySpeed;
                turn = FlyByTurnDegrees;
                float distance = ghost.Position.DistanceTo(head);
                bool passed = new Vector2(ghost.Velocity.X, ghost.Velocity.Z).Dot(toPlayer) < 0f && distance < 3f * PassRadius;
                if (distance < PassRadius || passed || ghost.PhaseTime > 12f)
                    Begin(ref ghost, GhostPhase.Leave);
                break;
            }
            case GhostPhase.Leave:
                // On its way, climbing steeply, faster and faster.
                pitch = Mathf.DegToRad(LeavePitchDegrees);
                speed = LeaveSpeed;
                turn = LeaveTurnDegrees;
                break;
        }
        // Not into the ground: below a metre over it, it pulls up.
        if (ghost.Phase != GhostPhase.Rise && ghost.Position.Y < ground + 1f)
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

    // A rate eased towards its target, by at most `step`.
    private static float Ease(float rate, float target, float step) => Mathf.MoveToward(rate, target, step);

    private static void Begin(ref GhostState ghost, GhostPhase phase)
    {
        ghost.Phase = phase;
        ghost.PhaseTime = 0f;
    }

    // A new wander course: any heading, a speed and a height above the ground, held for a few seconds.
    private static void NewCourse(ref GhostState ghost)
    {
        ghost.CourseYaw = MobRandom.Range(ref ghost.Rng, -Mathf.Pi, Mathf.Pi);
        ghost.CourseSpeed = MobRandom.Range(ref ghost.Rng, WanderSpeedMin, WanderSpeedMax);
        ghost.CourseHeight = MobRandom.Range(ref ghost.Rng, HeightMin, HeightMax);
        ghost.ToNextCourse = MobRandom.Range(ref ghost.Rng, CourseSecondsMin, CourseSecondsMax);
    }
}
