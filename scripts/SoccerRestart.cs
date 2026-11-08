using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

public enum SoccerRestartKind : byte { None, KickIn, Corner, GoalKick, Centre }

/// <summary>How a restart's taker gets behind the spot when the ball is put there: on its own legs or in a puff of smoke.</summary>
public enum TakerArrival : byte { Walk, Poof }

/// <summary>
/// A restart: its ball rolls on out of play while everyone takes up its place, and after
/// <see cref="SoccerSettings.RestartTeleportSeconds"/> (<see cref="Waited"/>) the ball and its taker vanish in a puff of
/// smoke and appear on <see cref="Spot"/> and behind it at <see cref="Waiting"/> (<see cref="Pumpkins"/>,
/// <see cref="Delivered"/>). After a goal (<see cref="SoccerRestartKind.Centre"/>) the ghost carries the ball to the centre.
/// </summary>
public sealed class SoccerRestartState
{
    public SoccerRestartKind Kind;
    public int Team, Taker = PumpkinKicks.NoHitter, Ball;
    public Vector2 Spot, Waiting, Inward;
    public bool Delivered;
    /// <summary>The human taker's manual launch elevation; W raises it and S lowers it.</summary>
    public float AimLoftDegrees = SoccerHuman.RestartDefaultLoftDegrees;
    /// <summary>The taker was left to walk behind the spot (<see cref="SoccerRestart.ArrivalOf"/>), for <see cref="WalkWaited"/> s so far.</summary>
    public bool Walking;
    public float WalkWaited;
    /// <summary>
    /// A poof is under way (<see cref="Pumpkins"/>): the ball (<see cref="FlightBall"/>) and/or the taker (<see cref="FlightTaker"/>,
    /// drawn nowhere) have puffed out and fly along a trail, <see cref="FlightAge"/> of <see cref="FlightTotal"/> s so far;
    /// the poof-ins end it. The restart waits for that: nobody kicks while it flies.
    /// </summary>
    public bool Flying, FlightBall, FlightTaker;
    public float FlightAge, FlightTotal;
    /// <summary>Seconds the ball has been out of play, waiting to be teleported (from 0 again when knocked off its spot).</summary>
    public float Waited;
    public bool Active => Kind != SoccerRestartKind.None;

    /// <summary>No restart, nothing of the last one left: every field as a new state has it (a test keeps them matched), in place, so a new match allocates nothing.</summary>
    public void Clear()
    {
        Kind = SoccerRestartKind.None;
        Team = 0;
        Taker = PumpkinKicks.NoHitter;
        Ball = 0;
        Spot = Waiting = Inward = Vector2.Zero;
        Delivered = Walking = Flying = FlightBall = FlightTaker = false;
        WalkWaited = FlightAge = FlightTotal = Waited = 0f;
        AimLoftDegrees = SoccerHuman.RestartDefaultLoftDegrees;
    }
}

/// <summary>
/// Whether a ball over a line is out of play yet: only once it has stayed wholly outside for
/// <see cref="OutSeconds"/>, and after a restart kick not before it has been wholly inside the field or
/// <see cref="RestartGraceSeconds"/> have passed (a kick-in from outside starts outside). <see cref="From"/>/<see cref="To"/>
/// keep the step it crossed in, for <see cref="SoccerRestart.Plan"/>.
/// </summary>
public struct SoccerOutWatch
{
    public const float OutSeconds = 0.3f, RestartGraceSeconds = 2f;
    public float Outside, Grace;
    public Vector2 From, To;

    /// <summary>Starts the grace of a restart kick.</summary>
    public void Restarted()
    {
        Outside = 0f;
        Grace = RestartGraceSeconds;
    }

    /// <summary>One step of the ball (world XZ centre) from <paramref name="from"/> to <paramref name="to"/>: true once it is out of play.</summary>
    public bool Step(PlayingField field, Vector2 from, Vector2 to, float radius, float dt)
    {
        if (Grace > 0f)
            Grace = field.Contains(to, radius) ? 0f : MathF.Max(0f, Grace - dt);
        if (field.Contains(to, -radius))
        {
            Outside = 0f;
            return false;
        }
        if (!(Outside > 0f))
        {
            From = from;
            To = to;
        }
        Outside += MathF.Max(dt, 1e-6f);
        return !(Grace > 0f) && Outside >= OutSeconds;
    }
}

public static class SoccerRestart
{
    /// <summary>First line crossed, rather than whichever edge is nearest after a fast diagonal exit.</summary>
    public static (Vector2 Point, Vector2 Inward, bool EndLine, int Goal) Exit(PlayingField field, Vector2 from, Vector2 to)
    {
        Vector2 a = from - field.Centre, b = to - field.Centre;
        Vector2 p = new(a.Dot(field.Along), a.Dot(field.Across)), q = new(b.Dot(field.Along), b.Dot(field.Across));
        Vector2 half = new(field.Length * 0.5f, field.Width * 0.5f), delta = q - p;
        float best = float.PositiveInfinity;
        bool end = false;
        float sign = 1f;
        for (int axis = 0; axis < 2; axis++)
        {
            if (MathF.Abs(delta[axis]) < 1e-6f) continue;
            float s = MathF.Sign(delta[axis]);
            float t = (s * half[axis] - p[axis]) / delta[axis];
            if (t >= 0f && t <= 1f && t < best)
            {
                best = t; end = axis == 0; sign = s;
            }
        }
        if (!float.IsFinite(best))
        {
            end = MathF.Abs(q.X) / half.X > MathF.Abs(q.Y) / half.Y;
            sign = MathF.Sign(end ? q.X : q.Y);
        }
        Vector2 point = float.IsFinite(best) ? from.Lerp(to, best) : field.Nearest(to);
        return (point, -(end ? field.Along : field.Across) * sign, end, sign > 0f ? 0 : 1);
    }

    public static SoccerRestartState Plan(PlayingField field, Vector2 from, Vector2 to, int lastTeam, int ball)
    {
        var exit = Exit(field, from, to);
        int team = lastTeam >= 0 ? 1 - lastTeam : 0;
        SoccerRestartKind kind = SoccerRestartKind.KickIn;
        Vector2 spot = exit.Point, inward = exit.Inward;
        if (exit.EndLine)
        {
            int defender = exit.Goal;
            bool corner = lastTeam == defender;
            team = corner ? 1 - defender : defender;
            kind = corner ? SoccerRestartKind.Corner : SoccerRestartKind.GoalKick;
            if (corner)
            {
                float side = (to - field.Centre).Dot(field.Across) >= 0f ? 1f : -1f;
                spot = field.Centre + field.Along * ((exit.Goal == 0 ? 1f : -1f) * field.Length * 0.5f) + field.Across * (side * field.Width * 0.5f);
                inward = (field.Centre - spot).Normalized();
            }
            else
                return GoalKick(field, defender, ball);
        }
        return new() { Kind = kind, Team = team, Ball = ball, Spot = spot, Inward = inward, Waiting = spot - inward * WaitingBehind };
    }

    /// <summary>An illegal restart gives the other team the ball at the same restart spot.</summary>
    public static SoccerRestartState Forfeit(SoccerRestartState restart) => new()
    {
        Kind = restart.Kind, Team = 1 - restart.Team, Ball = restart.Ball,
        Spot = restart.Spot, Waiting = restart.Waiting, Inward = restart.Inward,
    };

    /// <summary>Goal <paramref name="defender"/>'s goal kick (team t keeps goal t): its goalie takes it from the box's front.</summary>
    public static SoccerRestartState GoalKick(PlayingField field, int defender, int ball)
    {
        Vector2 spot = MobGoalie.At(field, defender, 5.5f, 0f), inward = MobGoalie.GoalOf(field, defender).Inward;
        return new() { Kind = SoccerRestartKind.GoalKick, Team = defender, Ball = ball, Spot = spot, Inward = inward, Waiting = spot - inward * WaitingBehind };
    }

    /// <summary>
    /// The failsafe's restart for a ball that fell through the ground (<see cref="Pumpkins"/>) at <paramref name="at"/>
    /// (world XZ): outside the field the restart its line calls for, as if it had rolled out there (<see cref="Plan"/>,
    /// from the nearest point just inside); within it a goal kick for the team that didn't touch it last
    /// (<paramref name="lastTeam"/>, −1 nobody: the goal nearer the ball).
    /// </summary>
    public static SoccerRestartState Fallen(PlayingField field, Vector2 at, int lastTeam, int ball)
    {
        if (!field.Contains(at))
            return Plan(field, field.Nearest(at, -0.01f), at, lastTeam, ball);
        int defender = lastTeam >= 0 ? 1 - lastTeam : (at - field.Centre).Dot(field.Along) >= 0f ? 0 : 1;
        return GoalKick(field, defender, ball);
    }

    /// <summary>The taker waits this far (m) behind the ball's spot (<see cref="SoccerRestartState.Waiting"/>).</summary>
    public const float WaitingBehind = 1.55f;

    /// <summary>
    /// An NPC taker walking behind the spot keeps this far (m) from it (<see cref="DriveTaker"/>): the ball's radius, a
    /// skeleton's body and a margin, less than <see cref="WaitingBehind"/>. Walking straight through, it knocked the ball
    /// off the spot it had just been put on.
    /// </summary>
    public const float TakerRing = PumpkinKicks.Radius + 0.3f + 0.2f;

    /// <summary>A ball set down on its spot counts as knocked off it once its centre is this far (m) from it.</summary>
    public const float SpotSlack = 0.5f;

    /// <summary>
    /// Whether <paramref name="match"/>'s restart ball, set down on its spot (<see cref="SoccerRestartState.Delivered"/>), was
    /// knocked off it (by a body: a kick or a tackle tells <see cref="Pumpkins"/> itself) and is to be put back
    /// (<see cref="Pumpkins"/>): its centre <paramref name="ball"/> (world XZ) more than <see cref="SpotSlack"/> from the spot.
    /// Delivered balls are pinned without collisions; this also recovers an unexpected displacement for either taker.
    /// </summary>
    public static bool Knocked(SoccerMatch match, Vector2 ball)
    {
        SoccerRestartState r = match.Restart;
        return r.Active && r.Kind != SoccerRestartKind.Centre && r.Delivered && !r.Flying && !OnSpot(r, ball);
    }

    /// <summary>Whether a ball at <paramref name="ball"/> (world XZ) lies on <paramref name="restart"/>'s spot, within <see cref="SpotSlack"/>.</summary>
    public static bool OnSpot(SoccerRestartState restart, Vector2 ball) => ball.DistanceSquaredTo(restart.Spot) <= SpotSlack * SpotSlack;

    public static void Start(MobStore store, SoccerRestartState restart, Vector2 offset)
    {
        store.Soccer.Restart = restart;
        store.Soccer.ForgetDribble();
        store.Soccer.Possession = SoccerPossession.None;
        if (restart.Kind != SoccerRestartKind.Centre)
            store.Soccer.Possession.Team = restart.Team; // the restarting team pushes up, the other drops back
        store.Soccer.Chaser.AsSpan().Fill(PumpkinKicks.NoHitter);
        store.Soccer.Presser.AsSpan().Fill(PumpkinKicks.NoHitter);
        if (restart.Kind != SoccerRestartKind.Centre)
            store.Soccer.Phase = SoccerPhase.Restart;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < store.Count; i++)
        {
            // A goal kick is its goalie's (team t keeps goal t); everything else the nearest field player's.
            if (restart.Kind == SoccerRestartKind.GoalKick && store.Goal[i] == restart.Team && store.Action[i] != MobAction.Stunned)
            {
                SoccerKick.Cancel(store, i);
                store.SwingLeft[i] = 0f;
                restart.Taker = store.Id[i];
                nearest = float.NegativeInfinity;
                continue;
            }
            if (store.Role[i] < 0) continue;
            SoccerKick.Cancel(store, i);
            store.SwingLeft[i] = 0f;
            if (store.Action[i] is not (MobAction.Stunned or MobAction.Slide)) MobBrain.BeginPlay(store, i);
            float distance = (store.Position[i] + offset).DistanceSquaredTo(restart.Waiting);
            if (SoccerTeams.TeamOf(store.Kind[i]) == restart.Team && distance < nearest)
            {
                nearest = distance; restart.Taker = store.Id[i];
            }
        }
        // A team with nobody to take it (the test map has no zombies) hands the restart to the nearest player of the other.
        if (restart.Kind != SoccerRestartKind.Centre && SoccerDribble.IndexOf(store, restart.Taker) < 0)
            for (int i = 0; i < store.Count; i++)
            {
                float distance = (store.Position[i] + offset).DistanceSquaredTo(restart.Waiting);
                if (store.Role[i] >= 0 && distance < nearest)
                {
                    nearest = distance; restart.Taker = store.Id[i]; restart.Team = SoccerTeams.TeamOf(store.Kind[i]);
                    store.Soccer.Possession.Team = restart.Team;
                }
            }
        store.Soccer.Thinking = 0f;
    }

    /// <summary>A walking taker not there after <see cref="SoccerSettings.RestartWalkSeconds"/> plus this (s) is poofed after all.</summary>
    public const float WalkGraceSeconds = 1f;

    /// <summary>
    /// Walk or poof: a taker walks (runs) when it covers <paramref name="distance"/> (m) within <paramref name="walkSeconds"/>
    /// at <paramref name="speed"/> (m/s); a farther one, or the human (who moves under its input), poofs.
    /// </summary>
    public static TakerArrival Arrival(float distance, float speed, float walkSeconds, bool human) =>
        !human && walkSeconds > 0f && speed > 0f && distance <= speed * walkSeconds ? TakerArrival.Walk : TakerArrival.Poof;

    /// <summary>The decision for mob <paramref name="i"/>, the restart's taker, at its pace as <see cref="DriveTaker"/> runs it.</summary>
    public static TakerArrival ArrivalOf(MobStore store, int i, Vector2 offset)
    {
        SoccerSettings s = store.Soccer.Settings;
        float distance = (store.Position[i] + offset).DistanceTo(store.Soccer.Restart.Waiting);
        return Arrival(distance, s.RunSpeed * SoccerHuman.Pace(store, i), s.RestartWalkSeconds, store.Id[i] == store.Soccer.HumanId);
    }

    /// <summary>The restarting team's other players keep this far (m) from the ball's spot; the opponents <see cref="SoccerSettings.RestartDistance"/>.</summary>
    public const float MateDistance = 3f;

    /// <summary>How far (m) a player of <paramref name="team"/> keeps from the spot of <paramref name="match"/>'s restart (none for the taker).</summary>
    public static float Distance(SoccerMatch match, int team) =>
        team == match.Restart.Team ? MateDistance : MathF.Max(0f, match.Settings.RestartDistance);

    /// <summary>
    /// <paramref name="spot"/>, pushed straight out of the ring of <paramref name="radius"/> round the restart's
    /// <paramref name="centre"/> when inside it (along <paramref name="fallback"/> from the very centre). World XZ.
    /// </summary>
    public static Vector2 KeepAway(Vector2 spot, Vector2 centre, float radius, Vector2 fallback)
    {
        Vector2 off = spot - centre;
        if (off.LengthSquared() >= radius * radius)
            return spot;
        return centre + (off.LengthSquared() > 1e-8f ? off.Normalized() : fallback) * radius;
    }

    /// <summary>
    /// Where a player at <paramref name="at"/> heads for <paramref name="target"/> past the ring of <paramref name="radius"/>
    /// round the restart's <paramref name="centre"/> (world XZ): straight there when its way misses the ring, else round it,
    /// to the point <see cref="DetourArcDegrees"/> on along the ring toward the target, <see cref="DetourMargin"/> outside it
    /// (so out of it first when inside). Pushed straight out instead, it would come back in on its way and stand on the edge.
    /// <paramref name="inside"/>: it is in the ring now.
    /// </summary>
    public static Vector2 Detour(Vector2 at, Vector2 target, Vector2 centre, float radius, Vector2 fallback, out bool inside)
    {
        Vector2 off = at - centre;
        inside = off.LengthSquared() < radius * radius;
        Vector2 way = target - at;
        float along = way.LengthSquared() > 1e-8f ? Math.Clamp(-off.Dot(way) / way.LengthSquared(), 0f, 1f) : 0f;
        if (!inside && (off + way * along).LengthSquared() >= radius * radius)
            return target;
        float from = off.LengthSquared() > 1e-8f ? off.Angle() : fallback.Angle();
        float turn = Mathf.Wrap((target - centre).Angle() - from, -MathF.PI, MathF.PI);
        float arc = Mathf.DegToRad(DetourArcDegrees);
        return centre + Vector2.FromAngle(from + Math.Clamp(turn, -arc, arc)) * (radius + DetourMargin);
    }

    /// <summary>A <see cref="Detour"/> round the ring heads this far (degrees) on along it and this far (m) outside it: a step
    /// whose chord stays out of the ring.</summary>
    public const float DetourArcDegrees = 30f, DetourMargin = 0.5f;

    /// <summary>Whether mob <paramref name="id"/> may restart play: always in play; in a restart only its taker, once the ball lies on the spot.</summary>
    public static bool MayPlay(SoccerMatch match, int id) => !match.Restart.Active || (match.Restart.Delivered && !match.Restart.Flying && match.Restart.Taker == id);
    /// <summary>Whether mob <paramref name="i"/> is the taker flying its poof's trail: not drawn.</summary>
    public static bool Hidden(MobStore store, int i) => store.Soccer.Restart is { Flying: true, FlightTaker: true } r && r.Taker == store.Id[i];
    public static bool IsTaker(MobStore store, int i) => store.Soccer.Restart.Active && store.Soccer.Restart.Taker == store.Id[i];

    /// <summary>Whether the ball may be set down on the spot: after a goal at once, else once the taker stands behind the spot.</summary>
    public static bool Ready(MobStore store, Vector2 offset)
    {
        SoccerRestartState r = store.Soccer.Restart;
        if (r.Kind == SoccerRestartKind.Centre) return true;
        int i = SoccerDribble.IndexOf(store, r.Taker);
        return i >= 0 && store.Action[i] != MobAction.Stunned && (store.Position[i] + offset).DistanceTo(r.Waiting) < 0.65f;
    }
    public static void Delivered(MobStore store)
    {
        store.Soccer.Restart.Delivered = true;
        store.Soccer.ScoredBall = int.MinValue;
        store.Soccer.SeenTouches = 0;
    }
    public static void Played(MobStore store)
    {
        store.Soccer.Restart = new();
        store.Soccer.Phase = SoccerPhase.Play;
        store.Soccer.Thinking = 0f;
    }

    /// <summary>
    /// The NPC taker heads for its place behind the spot (the teleport may get there first), then kicks in once the ball
    /// lies there (the human taker moves under its input instead).
    /// </summary>
    public static void DriveTaker(MobStore store, int i, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        SoccerRestartState r = store.Soccer.Restart;
        SoccerSettings s = store.Soccer.Settings;
        Vector2 at = store.Position[i] + senses.WorldOffset, to = r.Waiting - at;
        float distance = to.Length();
        // Round the ball's spot (TakerRing), not through it.
        Vector2 way = Detour(at, r.Waiting, r.Spot, TakerRing, -r.Inward, out _) - at;
        float wayLength = way.Length();
        store.Desired[i] = distance > 0.15f && wayLength > 1e-4f
            ? way / wayLength * MathF.Min(s.RunSpeed * SoccerHuman.Pace(store, i) * dt, wayLength) : Vector2.Zero;
        Vector2 look = distance > 2f ? to : r.Inward;
        store.Heading[i] = MobBrain.TurnToward(store.Heading[i], MobBrain.HeadingTo(look, store.Heading[i]), Mathf.DegToRad(s.TurnRateDegrees) * dt);
        if (!r.Delivered || r.Flying || distance > 0.65f || store.Id[i] == store.Soccer.HumanId) return;
        KickablePumpkin? found = null;
        foreach (KickablePumpkin b in senses.BallSpan) if (b.Id == r.Ball) found = b;
        if (found is not KickablePumpkin ball || senses.Field is not PlayingField field) return;
        if (store.KickKind[i] == SoccerKickKind.None && !MobBrain.Swinging(store, i))
        {
            Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
            Span<int> ids = stackalloc int[store.Count];
            SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, ball.Position, r.Inward, r.Team, false, mates, ids, opponents);
            SoccerKickPlan plan;
            int receiver = PumpkinKicks.NoHitter;
            if (store.Goal[i] >= 0)
            {
                // The goalie's goal kick: its clearance (a led pass to a back, or a long ball upfield).
                situation = SoccerDribble.Gather(store, i, senses, field, ball.Position, r.Inward, r.Team, true, mates, ids, opponents);
                plan = SoccerPlay.Clearance(situation, s, ref store.Rng[i]);
                if (r.Inward.Dot((plan.Aim - r.Spot).Normalized()) >= Mathf.Cos(Mathf.DegToRad(35f)))
                {
                    if (plan.Receiver >= 0)
                        receiver = ids[plan.Receiver];
                }
                else
                {
                    // Out wide, the ball would leave its kick cone as it turned: a long ball straight upfield instead.
                    Vector2 upfield = field.Nearest(r.Spot + r.Inward * MathF.Max(10f, s.ClearanceMeters), -3f);
                    plan = new(SoccerKickKind.Lob, upfield, SoccerPlay.LobSpeed(r.Spot.DistanceTo(upfield), situation.Gravity, s));
                }
            }
            else if (float.IsFinite(SoccerPlay.ChoosePass(situation, s, 1f, ref store.Rng[i], out plan))
                && r.Inward.Dot((plan.Aim - r.Spot).Normalized()) >= Mathf.Cos(Mathf.DegToRad(35f)))
                receiver = ids[plan.Receiver];
            else
            {
                Vector2 aim = field.Nearest(r.Spot + r.Inward * 18f, -3f);
                plan = new(SoccerKickKind.Low, aim, SoccerPlay.LowSpeed(r.Spot.DistanceTo(aim), s.PassArriveSpeed, senses.BallDeceleration));
            }
            SoccerKick.Plan(store, i, plan, receiver, ball.Position, senses.WorldOffset, s);
        }
        SoccerKick.Step(store, i, ball.Id, ball.Position, true, s.ControlReach * store.Scale[i], s, dt, events);
    }
}
