using System;
using Godot;

namespace Meadow;

/// <summary>What a pumpkin is doing, for the kick planner (<see cref="PumpkinKicks.Plan"/>).</summary>
public enum PumpkinState : byte
{
    /// <summary>Thrown (kicked or hit) and not down yet: nobody goes for it.</summary>
    Flying,
    /// <summary>Bouncing or rolling, down at least once since its last throw: the nearest skeleton intercepts it.</summary>
    Loose,
    /// <summary>Lying still: a skeleton near it goes round it and kicks it.</summary>
    Resting,
}

/// <summary>
/// A pumpkin as the kick planner sees it: its id (<see cref="Pumpkins"/>), where it is and how fast it
/// moves (scene XZ, m and m/s), what it does, who hit it last: a mob's <see cref="MobStore.Id"/>,
/// <see cref="PumpkinKicks.PlayerHitter"/> or <see cref="PumpkinKicks.NoHitter"/>, and whether a loose one
/// picks its chaser again now (<see cref="Pumpkins"/> says so once every <see cref="PumpkinKicks.RepickSeconds"/>).
/// </summary>
public readonly record struct KickablePumpkin(int Id, Vector2 Position, PumpkinState State, Vector2 Velocity = default,
    int LastHitter = PumpkinKicks.NoHitter, bool Repick = false)
{
    /// <summary>How high its bottom is above the ground (m) and how fast it rises (m/s, down negative): when a kick can meet it (<see cref="PumpkinKicks.LowAt"/>).</summary>
    public float Height { get; init; }
    public float RiseSpeed { get; init; }

    public bool Resting => State == PumpkinState.Resting;
}

/// <summary>
/// The pumpkins' ball maths: where a rolling one will be (<see cref="Predict"/>, <see cref="Lead"/>)
/// and the arcs they fly (<see cref="Launch"/>). Which skeleton kicks which is the utility's
/// (<see cref="MobUtility"/>), the kick the brain's (<see cref="MobAction.Kick"/>).
/// </summary>
public static class PumpkinKicks
{
    /// <summary>A pumpkin's <see cref="KickablePumpkin.LastHitter"/>: nobody has hit it yet, or the player did.</summary>
    public const int NoHitter = -1, PlayerHitter = -2;

    /// <summary>
    /// A kick meets a pumpkin whose bottom is at most this high (m) above the ground: a bouncing one higher up it
    /// misses. The foot's reach, not the ball's size (it was set with the 1.2 m ball and kept for the 0.55 m one;
    /// the skeleton's hips are about 1.1 m up).
    /// </summary>
    public const float KickHeight = 1.2f;

    /// <summary>
    /// Whether <paramref name="ball"/> will be low enough for a kick (<see cref="KickHeight"/>) in
    /// <paramref name="seconds"/>, falling under <paramref name="gravity"/> (m/s²) with no bounce: a ball
    /// that would be below the ground by then has come down (its bounce is no higher in that time).
    /// </summary>
    public static bool LowAt(in KickablePumpkin ball, float seconds, float gravity) =>
        ball.Height + ball.RiseSpeed * seconds - 0.5f * gravity * seconds * seconds <= KickHeight;

    /// <summary>
    /// The ball's radius (m): its sphere collider is 0.55 m across (docs/soccer.md: big enough to see in the grass,
    /// small enough to dribble; 1.2 m until 2026-11-05).
    /// </summary>
    public const float Radius = 0.275f;

    /// <summary>The pumpkin mesh (0.3 m across as exported, tools/export_pumpkin.py) is drawn this many times larger: as large as the ball.</summary>
    public const float MeshScale = Radius / 0.15f;

    /// <summary>
    /// Where <paramref name="pumpkin"/> will be (scene XZ) when a mob of <paramref name="kind"/> at
    /// <paramref name="mob"/> can meet it with its foot: after the run there at
    /// <see cref="MobKindSettings.KickRunSpeed"/> and the kick up to its contact
    /// (<see cref="MobRig.KickContactShare"/> of <see cref="MobKindSettings.KickSeconds"/>), rolling on
    /// as <see cref="Predict"/> says. Two rounds: the run is measured to the first guess. A resting
    /// pumpkin is where it lies.
    /// </summary>
    public static Vector2 Lead(Vector2 mob, in KickablePumpkin pumpkin, MobKindSettings kind, float rollDeceleration)
    {
        if (pumpkin.Velocity == Vector2.Zero)
            return pumpkin.Position;
        float run = MathF.Max(0.1f, kind.KickRunSpeed), windup = MobRig.KickContactShare * MathF.Max(0.1f, kind.KickSeconds);
        Vector2 spot = pumpkin.Position;
        for (int round = 0; round < 2; round++)
            spot = Predict(pumpkin.Position, pumpkin.Velocity, rollDeceleration, mob.DistanceTo(spot) / run + windup);
        return spot;
    }

    /// <summary>
    /// Where a ball at <paramref name="position"/> moving at <paramref name="velocity"/> (XZ) is after
    /// <paramref name="seconds"/>, slowing by <paramref name="deceleration"/> (m/s²) until it stops.
    /// </summary>
    public static Vector2 Predict(Vector2 position, Vector2 velocity, float deceleration, float seconds)
    {
        float speed = velocity.Length();
        if (!(speed > 0f) || !(seconds > 0f))
            return position;
        float travelled = deceleration > 0f
            ? (seconds < speed / deceleration ? speed * seconds - 0.5f * deceleration * seconds * seconds : 0.5f * speed * speed / deceleration)
            : speed * seconds;
        return position + velocity / speed * travelled;
    }

    /// <summary>How often (s) a loose pumpkin someone chases picks its chaser again (<see cref="KickablePumpkin.Repick"/>).</summary>
    public const float RepickSeconds = 1f;

    /// <summary>
    /// The way the player's hit sends a ball (a unit vector): <paramref name="look"/> (the camera's view,
    /// pitch included) tilted <paramref name="upDegrees"/> further up, at most 85° above level. A view
    /// straight up or down (or none) takes the level direction of <paramref name="heading"/>
    /// (<see cref="MobBrain.Forward"/>).
    /// </summary>
    public static Vector3 HitDirection(Vector3 look, float heading, float upDegrees)
    {
        var level = new Vector2(look.X, look.Z);
        float pitch;
        if (level.LengthSquared() > 1e-6f)
        {
            pitch = MathF.Atan2(look.Y, level.Length());
            level = level.Normalized();
        }
        else
        {
            pitch = 0f;
            level = MobBrain.Forward(heading);
        }
        float up = MathF.Min(pitch + Mathf.DegToRad(upDegrees), Mathf.DegToRad(85f));
        (float sin, float cos) = MathF.SinCos(up);
        return new Vector3(level.X * cos, sin, level.Y * cos);
    }

    /// <summary>
    /// The velocity (m/s) that throws a body from <paramref name="from"/> to <paramref name="to"/> under
    /// <paramref name="gravity"/> (m/s², down), no drag, in <see cref="FlightSeconds"/> of the
    /// horizontal distance: a ballistic arc, higher the farther it goes.
    /// </summary>
    public static Vector3 Launch(Vector3 from, Vector3 to, float gravity, float baseSeconds, float secondsPerMetre)
    {
        Vector3 d = to - from;
        float t = FlightSeconds(new Vector2(d.X, d.Z).Length(), baseSeconds, secondsPerMetre);
        return new Vector3(d.X / t, d.Y / t + 0.5f * gravity * t, d.Z / t);
    }

    /// <summary>How long (s) an arc over <paramref name="metres"/> flies: <paramref name="baseSeconds"/> plus <paramref name="secondsPerMetre"/> a metre, at least 0.1 s.</summary>
    public static float FlightSeconds(float metres, float baseSeconds, float secondsPerMetre) =>
        MathF.Max(0.1f, baseSeconds + secondsPerMetre * metres);
}
