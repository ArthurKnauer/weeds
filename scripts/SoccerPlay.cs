using System;
using Godot;

namespace Meadow;

/// <summary>How a kick sends the ball (<see cref="SoccerKick"/>): none planned, low (fast along or just over the ground), or a lob (a high arc).</summary>
public enum SoccerKickKind : byte { None, Low, Lob }

/// <summary>What a dribbler decided (<see cref="SoccerPlay.Decide"/>): dribble on, pass, or shoot.</summary>
public enum SoccerChoice : byte { Dribble, Pass, Shoot }

/// <summary>
/// A field player's own ways (docs/soccer.md, *Randomness*), each drawn once in −1 … 1 when the mob is added
/// (<see cref="MobStore.Stats"/>) from a copy of its own stream, so its other draws stay as they were: its
/// accuracy (a smaller aim error), pace (its speeds), vision (its weight on passes forward) and aggression (its will to
/// shoot and dribble on). What each is worth is tunable (<see cref="SoccerSettings.AccuracySpread"/> …), so a
/// change acts at once.
/// </summary>
public readonly record struct SoccerStats(float Accuracy, float Pace, float Vision, float Aggression)
{
    /// <summary>Mixed into the mob's random state for the copy the stats are drawn from (the shock's seed uses another).</summary>
    public const uint Salt = 0x85ebca6bu;

    /// <summary>The stats drawn from a copy of random state <paramref name="state"/> (<see cref="MobStore.Rng"/> as the mob starts).</summary>
    public static SoccerStats Draw(uint state)
    {
        uint s = state ^ Salt;
        float accuracy = MobRandom.Range(ref s, -1f, 1f), pace = MobRandom.Range(ref s, -1f, 1f);
        float vision = MobRandom.Range(ref s, -1f, 1f), aggression = MobRandom.Range(ref s, -1f, 1f);
        return new SoccerStats(accuracy, pace, vision, aggression);
    }

    /// <summary>Its kicks' aim error (σ, degrees): <see cref="SoccerSettings.AimErrorDegrees"/>, less for an accurate one.</summary>
    public float AimSigmaDegrees(SoccerSettings s) => MathF.Max(0f, s.AimErrorDegrees) * MathF.Max(0f, 1f - s.AccuracySpread * Accuracy);
    /// <summary>The factor on its running and dribbling speeds.</summary>
    public float PaceFactor(SoccerSettings s) => MathF.Max(0.1f, 1f + s.PaceSpread * Pace);
    /// <summary>The factor on its weight for getting the ball forward with a pass.</summary>
    public float VisionFactor(SoccerSettings s) => MathF.Max(0f, 1f + s.VisionSpread * Vision);
    /// <summary>What it adds to dribbling on and takes off the open share it needs to shoot.</summary>
    public float AggressionShift(SoccerSettings s) => s.AggressionSpread * Aggression;
}

/// <summary>
/// A player as a decision sees it (world XZ): where it is, how fast it moves, how fast it can run (m/s) and how far
/// (m) beyond where it stands it reaches a ball (its body, its leg and the ball's radius).
/// </summary>
public readonly record struct SoccerPlayer(Vector2 At, Vector2 Velocity, float Speed, float Reach);

/// <summary>
/// What a decision weighs (world XZ): the ball and the kicker, the way it runs (<see cref="Facing"/>, unit), its
/// team-mates it may pass to and the opponents (field players), the opponents' goalie (<see cref="HasKeeper"/>),
/// the field and the goal attacked, and how the ball rolls (m/s²) and falls (m/s²).
/// </summary>
public readonly ref struct SoccerSituation
{
    public Vector2 Ball { get; init; }
    public Vector2 Kicker { get; init; }
    public Vector2 Facing { get; init; }
    public ReadOnlySpan<SoccerPlayer> Mates { get; init; }
    public ReadOnlySpan<SoccerPlayer> Opponents { get; init; }
    public bool HasKeeper { get; init; }
    public SoccerPlayer Keeper { get; init; }
    public PlayingField Field { get; init; }
    public int Attacks { get; init; }
    public float RollDeceleration { get; init; }
    public float Gravity { get; init; }
}

/// <summary>
/// A kick to make (<see cref="SoccerKick"/>): how (<paramref name="Kind"/>), to where (<paramref name="Aim"/>, world XZ: a
/// low kick's direction and where it arrives, a lob's landing), at what launch speed (<paramref name="Speed"/>, m/s,
/// which sets its strength, <see cref="SoccerPlay.StrengthFor"/>), to whom (<paramref name="Receiver"/>: an index into the
/// situation's <see cref="SoccerSituation.Mates"/>, −1 nobody), and whether it is a shot.
/// </summary>
public readonly record struct SoccerKickPlan(SoccerKickKind Kind, Vector2 Aim, float Speed, int Receiver = -1, bool Shot = false);

/// <summary>A dribbler's decision: dribble on toward <paramref name="Heading"/> (unit, world XZ), or kick (<paramref name="Kick"/>: a pass or a shot).</summary>
public readonly record struct SoccerDecision(SoccerChoice Choice, SoccerKickPlan Kick, Vector2 Heading);

/// <summary>
/// The dribbler's decisions (docs/soccer.md, task 3): shoot, pass or dribble on (<see cref="Decide"/>), the goalie's
/// clearance (<see cref="Clearance"/>), and the ball maths they rest on: how fast a low pass must leave to arrive with
/// a little speed left (<see cref="LowSpeed"/>), when it gets somewhere (<see cref="RollTime"/>), whether an opponent
/// can cut a line before the ball (<see cref="LineMargin"/>), where a receiver will be (<see cref="Lead"/>), where a
/// runner meets a rolling ball (<see cref="Intercept"/>), and the kick's charge (<see cref="StrengthOf"/>,
/// <see cref="KickSpeed"/>) and cone (<see cref="MayKick"/>). Pure functions on world positions: no nodes, no store;
/// the randomness (score jitter) comes from the caller's random state.
/// </summary>
public static class SoccerPlay
{
    /// <summary>How many points across the goal mouth a shot weighs.</summary>
    public const int MouthSamples = 8;
    /// <summary>Shots aim this far (m) inside the posts.</summary>
    public const float MouthInset = PumpkinKicks.Radius + 0.4f;
    /// <summary>An opponent (field player) reaches a ball this far (m) from where it stands, and starts this late (s); the goalie likewise.</summary>
    public const float OpponentReach = 1.2f, OpponentReaction = 0.35f, KeeperReach = 1.5f, KeeperReaction = 0.3f;
    /// <summary>A line is tested at points this far (m) apart, from this far (m) on (the kicker's own feet are its).</summary>
    public const float LineStep = 2f, LineStart = 1.5f;
    /// <summary>Where a pass arrives or a clearance lands stays this far (m) inside the lines.</summary>
    public const float FieldInset = 2f;
    /// <summary>A lob lands this far (m) short of its receiver, bouncing on to it.</summary>
    public const float LobShort = 2f;
    /// <summary>A dribbler passes only within this angle (degrees) of the way it runs: it turns there while it winds up.</summary>
    public const float PassTurnDegrees = 110f;
    /// <summary>The dribble's room is weighed up to this (m) from an opponent; the field's edge and the goal's way add to it.</summary>
    public const float RoomCap = 6f, EdgeWeight = 3f, GoalWeight = 1.5f;
    /// <summary>A pass's gain forward is counted per this many metres.</summary>
    public const float GainMeters = 30f;
    /// <summary>A clearance with nobody to pass to lands up to this far (m) to either side of straight upfield.</summary>
    public const float ClearanceSpread = 15f;
    /// <summary>A chip is only tried from this far (m) out.</summary>
    public const float ChipMinMeters = 10f;
    /// <summary>
    /// A pass is fresh this long (s) after its kick: an opponent takes it then only by touching it, not by its feet being
    /// near (<see cref="SoccerDribble.Update"/>); along that first stretch of its path only a body in the way meets it
    /// (<see cref="LaneClear"/>).
    /// </summary>
    public const float PassGuardSeconds = 0.4f;

    /// <summary>The strength (0 … 1) a charge held <paramref name="seconds"/> long gives: linear up to <see cref="SoccerSettings.ChargeSeconds"/>, then the strongest.</summary>
    public static float StrengthOf(float seconds, SoccerSettings s) =>
        s.ChargeSeconds > 0f ? Math.Clamp(seconds / s.ChargeSeconds, 0f, 1f) : 1f;

    /// <summary>How long (s) a kick of <paramref name="strength"/> winds up: the charge that gives it.</summary>
    public static float ChargeFor(float strength, SoccerSettings s) => Math.Clamp(strength, 0f, 1f) * MathF.Max(0f, s.ChargeSeconds);

    /// <summary>The launch speed (m/s) of a kick of <paramref name="strength"/>: <see cref="SoccerSettings.MinKickSpeed"/> … <see cref="SoccerSettings.MaxKickSpeed"/>.</summary>
    public static float KickSpeed(float strength, SoccerSettings s) =>
        MathF.Max(0f, s.MinKickSpeed) + (MathF.Max(s.MinKickSpeed, s.MaxKickSpeed) - MathF.Max(0f, s.MinKickSpeed)) * Math.Clamp(strength, 0f, 1f);

    /// <summary>
    /// The launch speed (m/s) of the human's charged kick held <paramref name="seconds"/>: <see cref="SoccerSettings.QuickKickSpeed"/>
    /// at the tap's end (<see cref="SoccerSettings.TapPassSeconds"/>, the shortest charged kick), linear to
    /// <see cref="SoccerSettings.MaxKickSpeed"/> at <see cref="SoccerSettings.ChargeSeconds"/>, then the strongest.
    /// </summary>
    public static float ChargedSpeed(float seconds, SoccerSettings s)
    {
        float max = MathF.Max(0f, s.MaxKickSpeed), quick = Math.Clamp(s.QuickKickSpeed, 0f, max);
        float from = MathF.Max(0f, s.TapPassSeconds), span = s.ChargeSeconds - from;
        float t = span > 1e-4f ? Math.Clamp((seconds - from) / span, 0f, 1f) : 1f;
        return quick + (max - quick) * t;
    }

    /// <summary>The strength (0 … 1) that launches the ball at <paramref name="speed"/> (m/s): the inverse of <see cref="KickSpeed"/>, clamped.</summary>
    public static float StrengthFor(float speed, SoccerSettings s)
    {
        float min = MathF.Max(0f, s.MinKickSpeed), max = MathF.Max(min, s.MaxKickSpeed);
        return max > min ? Math.Clamp((speed - min) / (max - min), 0f, 1f) : 1f;
    }

    /// <summary>
    /// The speed (m/s) a ball rolling to a stop by <paramref name="deceleration"/> (m/s²) leaves with to arrive
    /// <paramref name="distance"/> (m) away still at <paramref name="arrive"/> (m/s): v₀² = v² + 2·a·d.
    /// </summary>
    public static float LowSpeed(float distance, float arrive, float deceleration) =>
        MathF.Sqrt(MathF.Max(0f, arrive) * MathF.Max(0f, arrive) + 2f * MathF.Max(0f, deceleration) * MathF.Max(0f, distance));

    /// <summary>How long (s) a ball leaving at <paramref name="speed"/> (m/s), slowing by <paramref name="deceleration"/>, takes to roll <paramref name="distance"/> (m); infinity if it stops short.</summary>
    public static float RollTime(float distance, float speed, float deceleration)
    {
        if (!(distance > 0f))
            return 0f;
        if (!(speed > 0f))
            return float.PositiveInfinity;
        if (!(deceleration > 0f))
            return distance / speed;
        float disc = speed * speed - 2f * deceleration * distance;
        return disc < 0f ? float.PositiveInfinity : (speed - MathF.Sqrt(disc)) / deceleration;
    }

    /// <summary>How long (s) a lob over <paramref name="metres"/> flies (<see cref="PumpkinKicks.FlightSeconds"/> with the lob's timing).</summary>
    public static float LobSeconds(float metres, SoccerSettings s) => PumpkinKicks.FlightSeconds(metres, s.LobBaseSeconds, s.LobSecondsPerMetre);

    /// <summary>The launch speed (m/s) of a lob landing <paramref name="metres"/> away on level ground, under <paramref name="gravity"/>.</summary>
    public static float LobSpeed(float metres, float gravity, SoccerSettings s)
    {
        float t = LobSeconds(metres, s);
        float along = metres / t, up = 0.5f * gravity * t;
        return MathF.Sqrt(along * along + up * up);
    }

    /// <summary>
    /// Whether a player at <paramref name="at"/> facing <paramref name="heading"/> may kick the ball at
    /// <paramref name="ball"/> toward <paramref name="target"/> now (docs/soccer.md, *Kicks without stopping*): the ball
    /// within <paramref name="reach"/> (m, centre to feet) and not behind it, the target within
    /// ±<paramref name="coneDegrees"/> of its facing.
    /// </summary>
    public static bool MayKick(Vector2 at, float heading, Vector2 ball, Vector2 target, float reach, float coneDegrees)
    {
        Vector2 facing = MobBrain.Forward(heading), toBall = ball - at, toTarget = target - at;
        if (toBall.LengthSquared() > reach * reach || (toBall.LengthSquared() > 1e-8f
            && MathF.Abs(facing.AngleTo(toBall)) > Mathf.DegToRad(MathF.Max(0f, coneDegrees))))
            return false;
        if (toTarget.LengthSquared() < 1e-8f)
            return true;
        return MathF.Abs(facing.AngleTo(toTarget)) <= Mathf.DegToRad(MathF.Max(0f, coneDegrees));
    }

    /// <summary>
    /// How many seconds a ball from <paramref name="from"/> to <paramref name="to"/>, leaving at <paramref name="speed"/>
    /// and slowing by <paramref name="deceleration"/>, beats the soonest of <paramref name="opponents"/> to any point of
    /// its line (sampled every <see cref="LineStep"/> m from <see cref="LineStart"/> on): an opponent gets to a point in
    /// its distance less its reach at its speed, <paramref name="reaction"/> s late. Negative: someone cuts the line;
    /// infinity: nobody near. A ball that stops short is cut wherever it stops.
    /// </summary>
    public static float LineMargin(Vector2 from, Vector2 to, float speed, float deceleration, ReadOnlySpan<SoccerPlayer> opponents, float reaction)
    {
        float distance = from.DistanceTo(to);
        float margin = float.PositiveInfinity;
        if (distance < 1e-3f || opponents.Length == 0)
            return margin;
        int steps = Math.Max(2, (int)MathF.Ceiling(distance / LineStep));
        for (int k = 1; k <= steps; k++)
        {
            float s = distance * k / steps;
            if (s < LineStart)
                continue;
            Vector2 p = from + (to - from) * ((float)k / steps);
            float ball = RollTime(s, speed, deceleration);
            foreach (SoccerPlayer o in opponents)
            {
                float run = MathF.Max(0f, o.At.DistanceTo(p) - o.Reach) / MathF.Max(0.1f, o.Speed) + reaction;
                margin = MathF.Min(margin, run - ball);
            }
        }
        return margin;
    }

    /// <summary>How many seconds a ball landing at <paramref name="at"/> after <paramref name="seconds"/> beats the soonest of <paramref name="opponents"/> there (as <see cref="LineMargin"/>).</summary>
    public static float LandingMargin(Vector2 at, float seconds, ReadOnlySpan<SoccerPlayer> opponents, float reaction)
    {
        float margin = float.PositiveInfinity;
        foreach (SoccerPlayer o in opponents)
            margin = MathF.Min(margin, MathF.Max(0f, o.At.DistanceTo(at) - o.Reach) / MathF.Max(0.1f, o.Speed) + reaction - seconds);
        return margin;
    }

    /// <summary>
    /// Whether a low ball from <paramref name="from"/> to <paramref name="to"/>, leaving at <paramref name="speed"/> and slowing
    /// by <paramref name="deceleration"/>, rolls clear of every one of <paramref name="opponents"/> standing where it is
    /// (<see cref="LineMargin"/> weighs them running): none in front of the ball's start within <see cref="OpponentReach"/>
    /// of its path while the pass is fresh (<see cref="PassGuardSeconds"/>: only a touch takes it then), nor within
    /// <paramref name="controlReach"/> (<see cref="SoccerSettings.ControlReach"/>, where its feet take a ball without a
    /// touch, <see cref="SoccerDribble.Controls"/>) of the path beyond, where the ball rolls no faster than
    /// <paramref name="controlSpeed"/> (<see cref="SoccerSettings.ControlSpeed"/>). Opponents behind the start are left out.
    /// </summary>
    public static bool LaneClear(Vector2 from, Vector2 to, float speed, float deceleration, ReadOnlySpan<SoccerPlayer> opponents,
        float controlReach, float controlSpeed)
    {
        float distance = from.DistanceTo(to);
        if (distance < 1e-3f || opponents.Length == 0)
            return true;
        Vector2 dir = (to - from) / distance;
        float a = MathF.Max(0f, deceleration), v = MathF.Max(0f, speed);
        // How far the ball rolls while fresh, and from where it is slow enough to control.
        float guard = MathF.Min(PassGuardSeconds, a > 0f ? v / a : PassGuardSeconds);
        float fresh = Math.Clamp(v * guard - 0.5f * a * guard * guard, 0f, distance);
        float slow = v <= controlSpeed ? 0f : a > 0f ? (v * v - controlSpeed * controlSpeed) / (2f * a) : float.PositiveInfinity;
        float control = MathF.Max(fresh, slow);
        foreach (SoccerPlayer o in opponents)
        {
            Vector2 off = o.At - from;
            float along = off.Dot(dir);
            if (along < 0f)
                continue; // behind the ball: it rolls away
            if (off.DistanceTo(dir * MathF.Min(along, fresh)) <= OpponentReach)
                return false; // in the way while fresh
            if (control < distance && off.DistanceTo(dir * Math.Clamp(along, control, distance)) <= controlReach)
                return false; // its feet take the slow ball
        }
        return true;
    }

    /// <summary>Whether an opponent stands within <paramref name="meters"/> of <paramref name="at"/>: a receiver there is marked.</summary>
    public static bool Marked(Vector2 at, ReadOnlySpan<SoccerPlayer> opponents, float meters)
    {
        foreach (SoccerPlayer o in opponents)
            if (o.At.DistanceSquaredTo(at) < meters * meters)
                return true;
        return false;
    }

    /// <summary>
    /// Where a pass from <paramref name="from"/> meets <paramref name="receiver"/> running on as it runs (world XZ, kept
    /// <see cref="FieldInset"/> inside <paramref name="field"/> when given): a low one arriving with
    /// <see cref="SoccerSettings.PassArriveSpeed"/> left, a lob landing there after its flight (three rounds: the time
    /// is measured to the last guess). Also the launch speed and the seconds to get there.
    /// </summary>
    public static Vector2 Lead(Vector2 from, in SoccerPlayer receiver, SoccerKickKind kind, SoccerSettings s, float deceleration, float gravity,
        PlayingField? field, out float speed, out float seconds)
    {
        Vector2 at = receiver.At;
        speed = 0f;
        seconds = 0f;
        for (int round = 0; round < 3; round++)
        {
            float d = from.DistanceTo(at);
            if (kind == SoccerKickKind.Lob)
            {
                seconds = LobSeconds(d, s);
                speed = LobSpeed(d, gravity, s);
            }
            else
            {
                speed = LowSpeed(d, s.PassArriveSpeed, deceleration);
                seconds = RollTime(d, speed, deceleration);
            }
            at = receiver.At + receiver.Velocity * seconds;
            if (field != null)
                at = field.Nearest(at, -FieldInset);
        }
        return at;
    }

    /// <summary>Whether an opponent within <see cref="SoccerSettings.PressureMeters"/> stands in front of the kicker (the way it runs).</summary>
    public static bool UnderPressure(in SoccerSituation s, SoccerSettings settings)
    {
        float reach = MathF.Max(0f, settings.PressureMeters);
        foreach (SoccerPlayer o in s.Opponents)
        {
            Vector2 off = o.At - s.Kicker;
            if (off.LengthSquared() < reach * reach && off.Dot(s.Facing) > 0f)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The best pass of <paramref name="s"/> (<paramref name="plan"/>) and its score, or −infinity when there is none:
    /// to each team-mate <see cref="SoccerSettings.PassMinMeters"/> … <see cref="SoccerSettings.PassMaxMeters"/> away,
    /// led to where it will be (<see cref="Lead"/>), not marked there (<see cref="SoccerSettings.MarkedMeters"/>), not
    /// more than <paramref name="turnDegrees"/> (<see cref="PassTurnDegrees"/>, the human's tap its cone) off the way the
    /// kicker runs (<see cref="SoccerSituation.Facing"/>); low when no opponent can cut the line
    /// (<see cref="LineMargin"/>) nor stands in its lane (<see cref="LaneClear"/>), else a lob when the landing is free,
    /// else none. Only team-mates are ever chosen (the situation's <see cref="SoccerSituation.Mates"/>). Scored by the gain toward the goal
    /// attacked (<see cref="SoccerSettings.PassForwardWeight"/> per <see cref="GainMeters"/>, times
    /// <paramref name="vision"/>), <see cref="SoccerSettings.PassLowBonus"/> for a low pass, less
    /// <see cref="SoccerSettings.PassDistanceWeight"/> at the farthest, plus a jitter of up to
    /// ±<see cref="SoccerSettings.ScoreJitter"/> from <paramref name="rng"/>.
    /// </summary>
    public static float ChoosePass(in SoccerSituation s, SoccerSettings settings, float vision, ref uint rng, out SoccerKickPlan plan,
        float turnDegrees = PassTurnDegrees)
    {
        plan = default;
        float best = float.NegativeInfinity;
        Vector2 forward = -MobGoalie.GoalOf(s.Field, s.Attacks).Inward;
        float near = MathF.Min(settings.PassMinMeters, settings.PassMaxMeters), far = MathF.Max(settings.PassMinMeters, settings.PassMaxMeters);
        float turn = Mathf.DegToRad(Math.Clamp(turnDegrees, 0f, 180f));
        for (int m = 0; m < s.Mates.Length; m++)
        {
            SoccerPlayer mate = s.Mates[m];
            float jitter = Jitter(ref rng, settings.ScoreJitter);
            Vector2 lead = Lead(s.Ball, mate, SoccerKickKind.Low, settings, s.RollDeceleration, s.Gravity, s.Field, out float speed, out _);
            float distance = s.Ball.DistanceTo(lead);
            if (distance < near || distance > far || Marked(lead, s.Opponents, settings.MarkedMeters))
                continue;
            if (s.Facing != Vector2.Zero && MathF.Abs(s.Facing.AngleTo(lead - s.Ball)) > turn)
                continue;
            SoccerKickKind kind = SoccerKickKind.Low;
            Vector2 aim = lead;
            if (LineMargin(s.Ball, lead, speed, s.RollDeceleration, s.Opponents, OpponentReaction) < 0f
                || !LaneClear(s.Ball, lead, speed, s.RollDeceleration, s.Opponents, settings.ControlReach, settings.ControlSpeed))
            {
                Vector2 landing = Lead(s.Ball, mate, SoccerKickKind.Lob, settings, s.RollDeceleration, s.Gravity, s.Field, out speed, out float flight);
                landing -= (landing - s.Ball).Normalized() * MathF.Min(LobShort, 0.5f * s.Ball.DistanceTo(landing));
                if (Marked(landing, s.Opponents, settings.MarkedMeters) || LandingMargin(landing, flight, s.Opponents, OpponentReaction) < 0f)
                    continue;
                kind = SoccerKickKind.Lob;
                aim = landing;
                distance = s.Ball.DistanceTo(aim);
            }
            float gain = (aim - s.Ball).Dot(forward) / GainMeters;
            float score = settings.PassForwardWeight * vision * gain + (kind == SoccerKickKind.Low ? settings.PassLowBonus : 0f)
                - settings.PassDistanceWeight * distance / MathF.Max(1f, far) + jitter;
            if (score > best)
            {
                best = score;
                plan = new SoccerKickPlan(kind, aim, speed, m);
            }
        }
        return best;
    }

    /// <summary>
    /// Whether to shoot from <paramref name="s"/> (<paramref name="plan"/>: where): within
    /// <see cref="SoccerSettings.ShootRange"/> of the goal attacked, the line to each of <see cref="MouthSamples"/> points
    /// across the mouth (<see cref="MouthInset"/> inside the posts) is tested against the opponents and the goalie
    /// (<see cref="KeeperReach"/>, <see cref="KeeperReaction"/>) for a low, hard shot
    /// (<see cref="SoccerSettings.ShotStrength"/>). With at least <see cref="SoccerSettings.ShootOpenShare"/> (less
    /// <paramref name="aggression"/>) of them open, it shoots at the most open (its margin jittered); else, with the goalie
    /// more than <see cref="SoccerSettings.ChipDepth"/> off its line and the kicker <see cref="ChipMinMeters"/> or more
    /// out, it chips it over the goalie at the open side; else no shot.
    /// </summary>
    public static bool ChooseShot(in SoccerSituation s, SoccerSettings settings, float aggression, ref uint rng, out SoccerKickPlan plan)
    {
        plan = default;
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(s.Field, s.Attacks);
        float distance = s.Ball.DistanceTo(line);
        if (distance > settings.ShootRange || (s.Ball - line).Dot(inward) <= 0f)
            return false;
        Vector2 side = new(-inward.Y, inward.X);
        float half = 0.5f * GoalLayout.Width - MouthInset;
        float speed = KickSpeed(settings.ShotStrength, settings);
        Span<SoccerPlayer> keeper = [s.Keeper];
        ReadOnlySpan<SoccerPlayer> keepers = s.HasKeeper ? keeper : [];
        int open = 0;
        float best = float.NegativeInfinity;
        Vector2 aim = line;
        for (int k = 0; k < MouthSamples; k++)
        {
            Vector2 p = line + side * (-half + 2f * half * (k + 0.5f) / MouthSamples);
            float margin = MathF.Min(LineMargin(s.Ball, p, speed, s.RollDeceleration, s.Opponents, OpponentReaction),
                LineMargin(s.Ball, p, speed, s.RollDeceleration, keepers, KeeperReaction));
            float jittered = MathF.Min(margin, 2f) + Jitter(ref rng, settings.ScoreJitter);
            if (margin > 0f)
                open++;
            if (margin > 0f && jittered > best)
            {
                best = jittered;
                aim = p;
            }
        }
        float needed = Math.Clamp(settings.ShootOpenShare - aggression, 0f, 1f);
        if (open > 0 && open >= needed * MouthSamples)
        {
            plan = new SoccerKickPlan(SoccerKickKind.Low, aim, speed, -1, true);
            return true;
        }
        if (!s.HasKeeper || distance < ChipMinMeters)
            return false;
        (float depth, float across) = MobGoalie.Local(s.Field, s.Attacks, s.Keeper.At);
        if (depth <= settings.ChipDepth)
            return false;
        // Over the goalie, at the side it leaves open, landing just behind the line.
        Vector2 chip = line + side * (across >= 0f ? -0.5f * half : 0.5f * half) - inward;
        float metres = s.Ball.DistanceTo(chip);
        plan = new SoccerKickPlan(SoccerKickKind.Lob, chip, LobSpeed(metres, s.Gravity, settings), -1, true);
        return true;
    }

    /// <summary>A late aim switches only from an aim the goalie or an opponent would reach within this margin (s)...</summary>
    public const float LateKeepMargin = 0.4f;
    /// <summary>... and weighs this many points across the mouth, the posts' inner ends included.</summary>
    public const int LateSamples = 2 * MouthSamples + 1;

    // A shot's margin (s, up to 2) at point p against the opponents and the goalie.
    private static float ShotMargin(in SoccerSituation s, Vector2 p, float speed, ReadOnlySpan<SoccerPlayer> keeper) =>
        MathF.Min(MathF.Min(LineMargin(s.Ball, p, speed, s.RollDeceleration, s.Opponents, OpponentReaction),
            LineMargin(s.Ball, p, speed, s.RollDeceleration, keeper, KeeperReaction)), 2f);

    /// <summary>
    /// The aim (world XZ) a shot at <paramref name="speed"/> from the ball takes at its contact, having been aimed at
    /// <paramref name="current"/>: of <see cref="LateSamples"/> points across the mouth (<see cref="MouthInset"/> inside the
    /// posts), the one with the largest margin against the opponents and the goalie (<see cref="LineMargin"/>), the goalie
    /// taken where it will be when it has reacted (its position plus its velocity times <see cref="KeeperReaction"/>);
    /// ties (margins count up to 2 s) go to the nearest to <paramref name="current"/>. Keeps <paramref name="current"/>
    /// when it still beats everyone by <see cref="LateKeepMargin"/>, when no point is open, or without a goalie.
    /// </summary>
    public static Vector2 LateAim(in SoccerSituation s, Vector2 current, float speed)
    {
        if (!s.HasKeeper)
            return current;
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(s.Field, s.Attacks);
        Vector2 side = new(-inward.Y, inward.X);
        float half = 0.5f * GoalLayout.Width - MouthInset;
        SoccerPlayer heading = s.Keeper with { At = s.Keeper.At + s.Keeper.Velocity * KeeperReaction };
        Span<SoccerPlayer> keeper = [heading];
        float now = ShotMargin(s, current, speed, keeper);
        if (now >= LateKeepMargin)
            return current;
        float best = 0f;
        Vector2 aim = current;
        for (int k = 0; k < LateSamples; k++)
        {
            Vector2 p = line + side * (-half + 2f * half * k / (LateSamples - 1));
            float margin = ShotMargin(s, p, speed, keeper);
            if (margin > best + 1e-4f || (margin > 0f && MathF.Abs(margin - best) <= 1e-4f && p.DistanceSquaredTo(current) < aim.DistanceSquaredTo(current)))
            {
                best = MathF.Max(best, margin);
                aim = p;
            }
        }
        return best > now ? aim : current;
    }

    /// <summary>
    /// The way to dribble on (unit, world XZ): of <see cref="SoccerSettings.DribbleHeadings"/> headings within
    /// ±<see cref="SoccerSettings.DribbleSpreadDegrees"/> of the goal attacked, the one with the most room: the
    /// nearest opponent's distance from its first <see cref="SoccerSettings.DribbleLookMeters"/> (up to
    /// <see cref="RoomCap"/>), how far it stays inside the field (<see cref="EdgeWeight"/>) and how straight it goes at
    /// the goal (<see cref="GoalWeight"/>), plus a jitter of up to ±<see cref="SoccerSettings.DribbleNoise"/> of the look.
    /// </summary>
    public static Vector2 DribbleHeading(in SoccerSituation s, SoccerSettings settings, ref uint rng)
    {
        Vector2 toGoal = MobGoalie.GoalOf(s.Field, s.Attacks).Line - s.Ball;
        toGoal = toGoal.LengthSquared() > 1e-6f ? toGoal.Normalized() : -MobGoalie.GoalOf(s.Field, s.Attacks).Inward;
        int n = Math.Max(1, settings.DribbleHeadings);
        float spread = Mathf.DegToRad(Math.Clamp(settings.DribbleSpreadDegrees, 0f, 180f)), look = MathF.Max(1f, settings.DribbleLookMeters);
        float best = float.NegativeInfinity;
        Vector2 heading = toGoal;
        for (int k = 0; k < n; k++)
        {
            float angle = n == 1 ? 0f : -spread + 2f * spread * k / (n - 1);
            Vector2 dir = toGoal.Rotated(angle);
            float room = RoomCap;
            foreach (SoccerPlayer o in s.Opponents)
            {
                Vector2 off = o.At - s.Ball;
                float along = Math.Clamp(off.Dot(dir), 0f, look);
                if (off.Dot(dir) < -1f)
                    continue; // behind it
                room = MathF.Min(room, off.DistanceTo(dir * along));
            }
            float inside = look;
            for (int step = 1; step <= 4; step++)
                if (!s.Field.Contains(s.Ball + dir * (look * step / 4f), FieldInset))
                {
                    inside = look * (step - 1) / 4f;
                    break;
                }
            float score = room + EdgeWeight * inside / look + GoalWeight * MathF.Cos(angle) + Jitter(ref rng, settings.DribbleNoise * look);
            if (score > best)
            {
                best = score;
                heading = dir;
            }
        }
        return heading;
    }

    /// <summary>
    /// The dribbler's decision (docs/soccer.md, *Decisions*): a shot when <see cref="ChooseShot"/> finds one; else a pass
    /// when <see cref="ChoosePass"/>'s best scores above dribbling on (<see cref="SoccerSettings.DribbleScore"/> plus its
    /// aggression, jittered, less <see cref="SoccerSettings.PressurePenalty"/> under pressure,
    /// <see cref="UnderPressure"/>); else dribble on, the way <see cref="DribbleHeading"/> picks.
    /// </summary>
    public static SoccerDecision Decide(in SoccerSituation s, SoccerSettings settings, in SoccerStats stats, ref uint rng)
    {
        float aggression = stats.AggressionShift(settings);
        if (ChooseShot(s, settings, aggression, ref rng, out SoccerKickPlan shot))
            return new SoccerDecision(SoccerChoice.Shoot, shot, s.Facing);
        float pass = ChoosePass(s, settings, stats.VisionFactor(settings), ref rng, out SoccerKickPlan plan);
        float dribble = settings.DribbleScore + aggression + Jitter(ref rng, settings.ScoreJitter)
            - (UnderPressure(s, settings) ? settings.PressurePenalty : 0f);
        if (pass > dribble)
            return new SoccerDecision(SoccerChoice.Pass, plan, s.Facing);
        return new SoccerDecision(SoccerChoice.Dribble, default, DribbleHeading(s, settings, ref rng));
    }

    /// <summary>
    /// A goalie's clearance (docs/soccer.md, task 3): the best pass to <paramref name="s"/>'s team-mates (the caller gives
    /// the defenders and midfielders) when there is one; else a long lob <see cref="SoccerSettings.ClearanceMeters"/>
    /// upfield, up to <see cref="ClearanceSpread"/> to either side (drawn), inside the field.
    /// </summary>
    public static SoccerKickPlan Clearance(in SoccerSituation s, SoccerSettings settings, ref uint rng)
    {
        if (ChoosePass(s, settings, 1f, ref rng, out SoccerKickPlan pass) > float.NegativeInfinity)
            return pass;
        (_, Vector2 inward) = MobGoalie.GoalOf(s.Field, s.Attacks);
        Vector2 forward = -inward, side = new(-forward.Y, forward.X);
        Vector2 aim = s.Field.Nearest(s.Ball + forward * MathF.Max(0f, settings.ClearanceMeters)
            + side * MobRandom.Range(ref rng, -ClearanceSpread, ClearanceSpread), -FieldInset);
        return new SoccerKickPlan(SoccerKickKind.Lob, aim, LobSpeed(s.Ball.DistanceTo(aim), s.Gravity, settings));
    }

    /// <summary>
    /// Where a runner at <paramref name="from"/> (scene XZ, as the ball) running at <paramref name="speed"/> meets
    /// <paramref name="ball"/>, its feet within <paramref name="reach"/> of the ball: a flying ball where it comes down
    /// (<see cref="SoccerTeams.Landing"/>), a rolling one at the first moment (in tenths of a second, up to
    /// <see cref="InterceptSeconds"/>) it can be there, slowing by <paramref name="deceleration"/>; else where it stops.
    /// Also the seconds to get there.
    /// </summary>
    public static Vector2 Intercept(Vector2 from, float speed, in KickablePumpkin ball, float deceleration, float gravity, float reach, out float seconds)
    {
        speed = MathF.Max(0.1f, speed);
        if (ball.State == PumpkinState.Flying)
        {
            Vector2 land = SoccerTeams.Landing(ball, gravity);
            seconds = MathF.Max(0f, from.DistanceTo(land) - reach) / speed;
            return land;
        }
        Vector2 p = ball.Position;
        for (int n = 0; n <= InterceptSteps; n++)
        {
            float t = n * InterceptSeconds / InterceptSteps;
            p = PumpkinKicks.Predict(ball.Position, ball.Velocity, deceleration, t);
            if (MathF.Max(0f, from.DistanceTo(p) - reach) <= speed * t)
            {
                seconds = t;
                return p;
            }
        }
        seconds = MathF.Max(InterceptSeconds, MathF.Max(0f, from.DistanceTo(p) - reach) / speed);
        return p;
    }

    /// <summary>How far ahead (s) <see cref="Intercept"/> looks, in how many steps.</summary>
    public const float InterceptSeconds = 4f;
    public const int InterceptSteps = 40;

    /// <summary>A normal sample (Box–Muller) of σ <paramref name="sigma"/>, two draws from <paramref name="rng"/>.</summary>
    public static float Normal(ref uint rng, float sigma)
    {
        float u = 1f - MobRandom.Next01(ref rng), v = MobRandom.Next01(ref rng);
        return sigma * MathF.Sqrt(-2f * MathF.Log(u)) * MathF.Cos(MathF.Tau * v);
    }

    // Uniform in ±amount, one draw.
    private static float Jitter(ref uint rng, float amount) => MathF.Max(0f, amount) * (2f * MobRandom.Next01(ref rng) - 1f);
}
