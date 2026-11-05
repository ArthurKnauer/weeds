using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

public enum SoccerRestartKind : byte { None, KickIn, Corner, GoalKick, Centre }

/// <summary>
/// The ball and taker retain their identities throughout a delivery. The ball rolls on out of play until it is
/// collected: by the taker (<see cref="ByTaker"/>, carrying it, <see cref="Held"/>) when it gets it there first, else by
/// the ghost; either sets it down at <see cref="Spot"/> (<see cref="Delivered"/>).
/// </summary>
public sealed class SoccerRestartState
{
    public SoccerRestartKind Kind;
    public int Team, Taker = PumpkinKicks.NoHitter, Ball;
    public Vector2 Spot, Waiting, Inward;
    public bool Delivered, ByTaker, Held;
    public bool Active => Kind != SoccerRestartKind.None;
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
            {
                spot = MobGoalie.At(field, defender, 5.5f, 0f);
                inward = MobGoalie.GoalOf(field, defender).Inward;
            }
        }
        return new() { Kind = kind, Team = team, Ball = ball, Spot = spot, Inward = inward, Waiting = spot - inward * 1.55f };
    }

    public static void Start(MobStore store, SoccerRestartState restart, Vector2 offset)
    {
        store.Soccer.Restart = restart;
        store.Soccer.EndDribble();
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
        store.Soccer.Thinking = 0f;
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

    /// <summary>The ghost's lead before it flies (the dive and pick-up) and its climb with the ball, for <see cref="TakerCollects"/>.</summary>
    public const float GhostOverheadSeconds = 1.5f;

    /// <summary>
    /// Whether the taker (at <paramref name="taker"/>, running at <paramref name="runSpeed"/>) has the ball at
    /// <paramref name="ball"/> back at its waiting spot <paramref name="waiting"/> no later than the ghost at
    /// <paramref name="ghost"/> (null: none) would set it down at <paramref name="spot"/> while the taker walks there. World XZ.
    /// </summary>
    public static bool TakerCollects(Vector2 taker, Vector2 waiting, Vector2 spot, Vector2 ball, Vector2? ghost, float runSpeed)
    {
        if (ghost is not Vector2 g)
            return true;
        float run = MathF.Max(0.1f, runSpeed);
        float byTaker = (taker.DistanceTo(ball) + ball.DistanceTo(waiting)) / run;
        // At its arc speed, plus the time lost speeding up from the patrol to it.
        float v = GhostFlight.ArcSpeed, v0 = MathF.Min(GhostFlight.PatrolSpeed, v);
        float speedUp = (v - v0) / GhostFlight.ArcAcceleration - (v * v - v0 * v0) / (2f * GhostFlight.ArcAcceleration * v);
        float flight = (g.DistanceTo(ball) + ball.DistanceTo(spot) + 2f * GhostFlight.BallClimb) / v + speedUp + GhostOverheadSeconds;
        return byTaker <= MathF.Max(flight, taker.DistanceTo(waiting) / run);
    }

    /// <summary>Whether mob <paramref name="id"/> may restart play: always in play; in a restart only its taker, once the ball lies on the spot.</summary>
    public static bool MayPlay(SoccerMatch match, int id) => !match.Restart.Active || (match.Restart.Delivered && match.Restart.Taker == id);
    public static bool IsTaker(MobStore store, int i) => store.Soccer.Restart.Active && store.Soccer.Restart.Taker == store.Id[i];

    /// <summary>Whether the restart's taker is the human: it is never driven, the ghost fetches the ball for it and sets it down without waiting.</summary>
    public static bool HumanTakes(MobStore store) =>
        store.Soccer.Restart.Active && store.Soccer.HumanId != PumpkinKicks.NoHitter && store.Soccer.Restart.Taker == store.Soccer.HumanId;

    /// <summary>Whether the restart's taker may collect the ball itself (when sooner than the ghost): an NPC taker, never the human.</summary>
    public static bool TakerMayCollect(MobStore store) => store.Soccer.Restart.Active && !HumanTakes(store);

    /// <summary>Whether the ball may be set down on the spot: after a goal, for the human taker (it walks there itself) or once an NPC taker waits behind the spot.</summary>
    public static bool Ready(MobStore store, Vector2 offset)
    {
        SoccerRestartState r = store.Soccer.Restart;
        if (r.Kind == SoccerRestartKind.Centre || HumanTakes(store)) return true;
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

    /// <summary>The NPC taker collects the ball or waits outside for it, then kicks in (the human taker moves under its input instead).</summary>
    public static void DriveTaker(MobStore store, int i, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        SoccerRestartState r = store.Soccer.Restart;
        SoccerSettings s = store.Soccer.Settings;
        Vector2 goal = r.Waiting;
        if (r.ByTaker && !r.Held && !r.Delivered)
            foreach (KickablePumpkin b in senses.BallSpan)
                if (b.Id == r.Ball) goal = b.Position + senses.WorldOffset; // run to the ball to pick it up
        Vector2 to = goal - (store.Position[i] + senses.WorldOffset);
        float distance = to.Length();
        store.Desired[i] = distance > 0.15f ? to.Normalized() * MathF.Min(s.RunSpeed * SoccerHuman.Pace(store, i) * dt, distance) : Vector2.Zero;
        Vector2 look = distance > 2f || goal != r.Waiting ? to : r.Inward;
        store.Heading[i] = MobBrain.TurnToward(store.Heading[i], MobBrain.HeadingTo(look, store.Heading[i]), Mathf.DegToRad(s.TurnRateDegrees) * dt);
        if (!r.Delivered || distance > 0.65f || store.Id[i] == store.Soccer.HumanId) return;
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
