using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Dribbling (docs/soccer.md, *Dribbling*): the ball on a spring. A team's chaser runs to meet the ball
/// (<see cref="Chase"/>, <see cref="MobAction.Chase"/>); a chaser or the human reaching it (<see cref="Controls"/>: within
/// <see cref="SoccerSettings.ControlReach"/>, low, in front, not too fast against it) becomes the one dribbler
/// (<see cref="Update"/>, <see cref="SoccerMatch.Dribbler"/>). While it dribbles, <see cref="Pumpkins"/> pulls the ball
/// toward the point <see cref="SoccerSettings.DribbleAhead"/> in front of its feet along <see cref="SoccerMatch.DribbleDir"/>
/// and matches its velocity (<see cref="Assist"/>, a damped spring with a capped force), so it stays at its feet as it runs
/// and turns. An NPC dribbler runs on (<see cref="Dribble"/>, <see cref="MobAction.Dribble"/>), turning toward where it
/// wants to go, and decides every <see cref="SoccerSettings.DecideSeconds"/> (<see cref="SoccerPlay.Decide"/>): dribble on,
/// pass or shoot, the kicks on the run (<see cref="SoccerKick"/>); the human's facing is its run. It loses the ball (and the
/// spring lets go) beyond <see cref="SoccerSettings.LoseMeters"/>, in the air, kicked, tackled or hit by someone else, or
/// touched by anyone who may take it, and can't take it again for <see cref="SoccerSettings.RegainSeconds"/>. Plain
/// static functions over the store; the physics are the <see cref="Pumpkins"/> node's.
/// </summary>
public static class SoccerDribble
{
    /// <summary>The spring toward the point in front of the feet (1/s²) and its damping of the ball's velocity against the dribbler's (1/s): critically damped.</summary>
    public const float AssistStiffness = 80f, AssistDamping = 17.9f;
    /// <summary>An NPC dribbler runs this much faster (m/s) per metre the ball lies beyond its spot in front, slower when it lags.</summary>
    public const float CatchUp = 3f;
    /// <summary>Winding up a kick it turns its run toward the target at this rate (°/s), at this share of its dribbling speed.</summary>
    public const float KickTurnDegrees = 120f, KickPaceShare = 0.85f;
    /// <summary>A chaser makes for a point this share of the control reach short of the ball.</summary>
    public const float ChaseShort = 0.6f;
    /// <summary>A dribbler whose kick played out runs on at this share of its speed until it is back to play.</summary>
    public const float CoastShare = 0.8f;

    /// <summary>
    /// Whether field player <paramref name="i"/> controls <paramref name="ball"/> (scene): its centre within
    /// <see cref="SoccerSettings.ControlReach"/> (times the player's size) of the feet, its bottom at most
    /// <see cref="SoccerSettings.DribbleHeight"/> up and done bouncing (<see cref="Settled"/>), not behind it, no faster
    /// against it than <see cref="SoccerSettings.ControlSpeed"/>.
    /// </summary>
    public static bool Controls(MobStore store, int i, in KickablePumpkin ball, SoccerSettings s)
    {
        Vector2 off = ball.Position - store.Position[i];
        float reach = s.ControlReach * store.Scale[i];
        return off.LengthSquared() <= reach * reach && ball.Height <= s.DribbleHeight && Settled(ball, s)
            && off.Dot(MobBrain.Forward(store.Heading[i])) >= 0f
            && (ball.Velocity - store.Velocity[i]).LengthSquared() <= s.ControlSpeed * s.ControlSpeed;
    }

    /// <summary>
    /// Whether <paramref name="ball"/> moves up or down slower than √(g · <see cref="SoccerSettings.DribbleHeight"/>), so
    /// that even a bounce keeping all its speed lifts it to only half the dribble height. A ball dropping from a chest
    /// (Pumpkins.Catches) passed the dribble height falling at 4–5 m/s: taken then, its next bounce carried it out of the
    /// dribble again and the catcher couldn't take it back for <see cref="SoccerSettings.RegainSeconds"/>
    /// (docs/soccer-polish.md, task 6).
    /// </summary>
    public static bool Settled(in KickablePumpkin ball, SoccerSettings s) =>
        ball.RiseSpeed * ball.RiseSpeed <= SoccerHeader.Gravity * MathF.Max(0f, s.DribbleHeight);

    /// <summary>
    /// The spring's force (N, horizontal) on a ball of <paramref name="mass"/> (kg) at <paramref name="ball"/> (its centre)
    /// moving at <paramref name="velocity"/>, its bottom <paramref name="height"/> m above the ground, for a dribbler at
    /// <paramref name="feet"/> (XZ) running along <paramref name="dir"/> (unit) at <paramref name="feetVelocity"/>: toward
    /// <see cref="SoccerSettings.DribbleAhead"/> in front of the feet (<see cref="AssistStiffness"/>), damped toward the
    /// dribbler's velocity (<see cref="AssistDamping"/>), capped at <see cref="SoccerSettings.AssistShare"/> ×
    /// <paramref name="gravity"/> × the mass. A ball beside or behind the feet is pulled round to the front. None in the air
    /// (above <see cref="SoccerSettings.DribbleHeight"/>) or beyond <see cref="SoccerSettings.AssistReach"/>.
    /// </summary>
    public static Vector3 Assist(Vector3 ball, Vector3 velocity, float height, Vector2 feet, Vector2 dir, Vector2 feetVelocity, float mass,
        float gravity, SoccerSettings s)
    {
        var at = new Vector2(ball.X, ball.Z);
        if (height > s.DribbleHeight || at.DistanceSquaredTo(feet) > s.AssistReach * s.AssistReach)
            return Vector3.Zero;
        Vector2 target = feet + dir * s.DribbleAhead;
        Vector2 pull = AssistStiffness * (target - at) + AssistDamping * (feetVelocity - new Vector2(velocity.X, velocity.Z));
        pull = pull.LimitLength(MathF.Max(0f, s.AssistShare) * gravity) * mass;
        return new Vector3(pull.X, 0f, pull.Y);
    }

    /// <summary>
    /// Once per step before the team brain picks its chasers (<see cref="SoccerTeams.Step"/>): the dribbler of
    /// <paramref name="ball"/> (scene; none without <paramref name="hasBall"/>) loses it (<see cref="SoccerTeams"/> sends it
    /// back to play, unable to take it again for <see cref="SoccerSettings.RegainSeconds"/>) when it is gone or
    /// stunned, the ball is farther than <see cref="SoccerSettings.LoseMeters"/> or in the air, someone else kicked or hit it,
    /// or a body that may take it touched it; then, with nobody dribbling, the human, the field player the ball came to
    /// (its toucher: a caught ball) or the chaser, the first per team that controls the ball (<see cref="Controls"/>; the
    /// nearer, if both teams') becomes the dribbler, the goal it attacks in
    /// <paramref name="field"/> its first way.
    /// </summary>
    public static void Update(MobStore store, bool hasBall, in KickablePumpkin ball, PlayingField field, Vector2 offset)
    {
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        bool touched = hasBall && ball.Touches != match.SeenTouches;
        if (hasBall)
            match.SeenTouches = ball.Touches;
        if (match.Dribbler != PumpkinKicks.NoHitter)
        {
            int d = IndexOf(store, match.Dribbler);
            float lose = MathF.Max(0f, s.LoseMeters);
            bool lost = d < 0 || !hasBall || ball.Id != match.DribbleBall || store.Action[d] != MobAction.Dribble
                || ball.Position.DistanceSquaredTo(store.Position[d]) > lose * lose || ball.Height > s.DribbleHeight
                || (ball.LastHitter != match.Dribbler && ball.LastHitter != match.DribbleHitter)
                || (touched && ball.Toucher != match.Dribbler && MayTake(store, IndexOf(store, ball.Toucher)));
            if (!lost)
                return;
            if (d >= 0)
                store.Cooldown[d] = MathF.Max(store.Cooldown[d], s.RegainSeconds);
            match.EndDribble();
        }
        if (!hasBall)
            return;
        int taker = -1;
        float nearest = float.PositiveInfinity;
        int human = IndexOf(store, match.HumanId), toucher = IndexOf(store, ball.Toucher);
        for (int team = 0; team < SoccerTeams.Count; team++)
        {
            // The human, else the field player the ball came to (it caught it), else the team's chaser: the first that controls it.
            int c = -1;
            foreach (int candidate in (ReadOnlySpan<int>)[human, toucher, IndexOf(store, match.Chaser[team])])
                if (candidate >= 0 && store.Role[candidate] >= 0 && store.Goal[candidate] < 0 && SoccerTeams.TeamOf(store.Kind[candidate]) == team
                    && store.Action[candidate] is MobAction.Chase or MobAction.Play or MobAction.Dribble
                    && MayTake(store, candidate) && Controls(store, candidate, ball, s))
                {
                    c = candidate;
                    break;
                }
            if (c < 0)
                continue;
            float squared = store.Position[c].DistanceSquaredTo(ball.Position);
            if (squared < nearest)
            {
                nearest = squared;
                taker = c;
            }
        }
        if (taker >= 0)
            Take(store, taker, ball, field, offset);
    }

    // Mob i becomes the dribbler of `ball`: running the way the ball lies from it, wanting the goal it attacks; its
    // first touch at once, its first decision after its reaction time (drawn).
    private static void Take(MobStore store, int i, in KickablePumpkin ball, PlayingField field, Vector2 offset)
    {
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        Vector2 toBall = ball.Position - store.Position[i];
        match.Dribbler = store.Id[i];
        match.DribbleBall = ball.Id;
        match.DribbleHitter = ball.LastHitter;
        match.DribbleDir = toBall.LengthSquared() > 1e-6f ? toBall.Normalized() : MobBrain.Forward(store.Heading[i]);
        int team = SoccerTeams.TeamOf(store.Kind[i]);
        Vector2 toGoal = MobGoalie.GoalOf(field, SoccerTeams.Attacks(Math.Max(0, team))).Line - (ball.Position + offset);
        match.DribbleHeading = toGoal.LengthSquared() > 1e-6f ? toGoal.Normalized() : match.DribbleDir;
        match.DecideClock = MathF.Max(0f, s.ReactionSeconds) * MobRandom.Range(ref store.Rng[i], 2f / 3f, 4f / 3f);
        if (store.Id[i] != match.HumanId)
            SoccerKick.Cancel(store, i); // the human's charge held while running onto the ball goes on
    }

    // Whether mob j (an index, -1 none) may take the ball now: there, free (not stunned, in the air or swinging) and not
    // just robbed of it.
    private static bool MayTake(MobStore store, int j) => j >= 0 && store.Cooldown[j] <= 0f && MobBrain.Overridable(store, j);

    /// <summary>The index of the mob with <paramref name="id"/>, or −1 (gone, or no mob's id).</summary>
    public static int IndexOf(MobStore store, int id)
    {
        if (id < 0)
            return -1;
        for (int j = 0; j < store.Count; j++)
            if (store.Id[j] == id)
                return j;
        return -1;
    }

    /// <summary>
    /// One step of chaser <paramref name="i"/> (<see cref="MobAction.Chase"/>): to where it meets the first ball of
    /// <paramref name="senses"/> (<see cref="SoccerPlay.Intercept"/>) at <see cref="SoccerSettings.RunSpeed"/> times its pace,
    /// stopping <see cref="ChaseShort"/> of its reach short of it, facing the ball. False without a field or a ball.
    /// </summary>
    public static bool Chase(MobStore store, int i, in MobSenses senses, float dt)
    {
        ReadOnlySpan<KickablePumpkin> balls = senses.BallSpan;
        if (senses.Field == null || balls.Length == 0)
            return false;
        SoccerSettings s = store.Soccer.Settings;
        KickablePumpkin ball = balls[0];
        Vector2 at = store.Position[i];
        float speed = MathF.Max(0f, s.RunSpeed) * SoccerHuman.Pace(store, i);
        float reach = s.ControlReach * store.Scale[i];
        Vector2 meet = SoccerPlay.Intercept(at, speed, ball, senses.BallDeceleration, senses.BallGravity, ChaseShort * reach, out _);
        Vector2 to = meet - at;
        float distance = to.Length(), gap = ChaseShort * reach;
        store.Desired[i] = distance > gap ? to / distance * MathF.Min(speed * dt, distance - gap) : Vector2.Zero;
        Turn(store, i, ball.Position - at, s, dt);
        return true;
    }

    /// <summary>
    /// One step of dribbler <paramref name="i"/> (<see cref="MobAction.Dribble"/>) with the first ball of
    /// <paramref name="senses"/>: it runs along <see cref="SoccerMatch.DribbleDir"/>, turned toward
    /// <see cref="SoccerMatch.DribbleHeading"/> at <see cref="SoccerSettings.DribbleTurnDegrees"/>, at
    /// <see cref="SoccerSettings.DribbleSpeed"/> times its pace (faster while the ball on the spring lies beyond its spot in
    /// front, slower while it lags: <see cref="CatchUp"/>), facing that way; decides every
    /// <see cref="SoccerSettings.DecideSeconds"/> while no kick is planned; and runs a planned kick (<see cref="SoccerKick.Step"/>),
    /// turning its run toward the target while it winds up. A kick's contact ends the dribble; a dribbler whose
    /// dribble ended mid-swing plays the swing out, coasting. False when it is done (back to play).
    /// </summary>
    public static bool Dribble(MobStore store, int i, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        ReadOnlySpan<KickablePumpkin> balls = senses.BallSpan;
        if (senses.Field is not PlayingField field || balls.Length == 0)
            return false;
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        KickablePumpkin ball = balls[0];
        Vector2 at = store.Position[i];
        float reach = s.ControlReach * store.Scale[i];
        if (match.Dribbler != store.Id[i])
        {
            // Its dribble ended (a kick's contact, or lost) while it swung: the swing plays out as it runs on.
            if (!MobBrain.Swinging(store, i))
                return false;
            SoccerKick.Step(store, i, ball.Id, ball.Position, ball.Height <= PumpkinKicks.KickHeight, reach, s, dt, events);
            store.Desired[i] = store.Velocity[i] * (CoastShare * dt);
            return true;
        }
        float pace = SoccerHuman.Pace(store, i);
        bool kicking = store.KickKind[i] != SoccerKickKind.None || MobBrain.Swinging(store, i);
        Vector2 dir = match.DribbleDir;
        if (store.KickKind[i] != SoccerKickKind.None)
        {
            // Winding up: the run turns toward the target, so the ball comes into the cone.
            Vector2 toTarget = store.KickAim[i] - at;
            if (toTarget.LengthSquared() > 1e-6f)
                dir = TurnToward(dir, toTarget.Normalized(), Mathf.DegToRad(KickTurnDegrees) * dt);
            match.DribbleDir = dir;
        }
        else if (!kicking)
        {
            // Its run turns toward where it wants to go; the spring brings the ball round in front.
            dir = TurnToward(dir, match.DribbleHeading, Mathf.DegToRad(MathF.Max(0f, s.DribbleTurnDegrees)) * dt);
            match.DribbleDir = dir;
        }
        // It runs on with the ball on the spring: faster while the ball is beyond its spot in front, slower while it lags.
        float top = MathF.Max(0f, s.DribbleSpeed) * pace * (kicking ? KickPaceShare : 1f);
        float along = (ball.Position - at).Dot(dir) - s.DribbleAhead;
        float speed = Math.Clamp(top + CatchUp * along, 0f, MathF.Max(0f, s.RunSpeed) * pace);
        store.Desired[i] = dir * (speed * dt);
        if (!kicking)
            Turn(store, i, dir, s, dt);

        // The decision.
        match.DecideClock -= dt;
        if (!kicking && match.DecideClock <= 0f)
        {
            match.DecideClock = MathF.Max(0.02f, s.DecideSeconds);
            int team = SoccerTeams.TeamOf(store.Kind[i]);
            Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
            Span<int> ids = stackalloc int[store.Count];
            SoccerSituation situation = Gather(store, i, senses, field, ball.Position, match.DribbleDir, team, false, mates, ids, opponents);
            SoccerDecision decision = SoccerPlay.Decide(situation, s, store.Stats[i], ref store.Rng[i]);
            if (decision.Choice == SoccerChoice.Dribble)
                match.DribbleHeading = decision.Heading;
            else
            {
                int receiver = decision.Kick.Receiver >= 0 ? ids[decision.Kick.Receiver] : PumpkinKicks.NoHitter;
                SoccerKick.Plan(store, i, decision.Kick, receiver, ball.Position, senses.WorldOffset, s);
            }
        }

        // The kick on the run.
        if (store.KickKind[i] != SoccerKickKind.None || MobBrain.Swinging(store, i))
        {
            SoccerKickStep step = SoccerKick.Step(store, i, ball.Id, ball.Position, ball.Height <= s.DribbleHeight, reach, s, dt, events);
            if (step == SoccerKickStep.Struck)
            {
                match.EndDribble();
                store.Cooldown[i] = MathF.Max(store.Cooldown[i], s.RegainSeconds); // not straight onto its own pass
            }
        }
        return true;
    }

    /// <summary>
    /// The situation (world XZ) mob <paramref name="i"/> of <paramref name="team"/> weighs with the ball at
    /// <paramref name="ball"/> (scene) running along <paramref name="facing"/>: its free team-mates (field players; only the
    /// defenders and midfielders with <paramref name="backs"/>, the goalie's clearance), their ids in
    /// <paramref name="ids"/>, the free opponents and the opponents' goalie, written into the given spans (each at least the
    /// store's count long).
    /// </summary>
    public static SoccerSituation Gather(MobStore store, int i, in MobSenses senses, PlayingField field, Vector2 ball, Vector2 facing, int team,
        bool backs, Span<SoccerPlayer> mates, Span<int> ids, Span<SoccerPlayer> opponents)
    {
        SoccerSettings s = store.Soccer.Settings;
        Vector2 offset = senses.WorldOffset;
        int nm = 0, no = 0;
        bool hasKeeper = false;
        SoccerPlayer keeper = default;
        for (int j = 0; j < store.Count; j++)
        {
            int other = SoccerTeams.TeamOf(store.Kind[j]);
            if (j == i || other < 0 || (store.Role[j] < 0 && store.Goal[j] < 0) || !MobBrain.Overridable(store, j))
                continue;
            float speed = MathF.Max(0.1f, s.RunSpeed) * SoccerHuman.Pace(store, j);
            var player = new SoccerPlayer(store.Position[j] + offset, store.Velocity[j], speed, SoccerPlay.OpponentReach);
            if (store.Goal[j] >= 0)
            {
                if (other != team)
                {
                    hasKeeper = true;
                    keeper = player with { Speed = MathF.Max(0.1f, speed), Reach = SoccerPlay.KeeperReach };
                }
                continue;
            }
            if (other != team)
                opponents[no++] = player;
            else if (!backs || SoccerFormation.LineOf((SoccerRole)(store.Role[j] % SoccerFormation.Roles)) != SoccerLine.Attack)
            {
                ids[nm] = store.Id[j];
                mates[nm++] = player;
            }
        }
        return new SoccerSituation
        {
            Ball = ball + offset, Kicker = store.Position[i] + offset, Facing = facing, Mates = mates[..nm], Opponents = opponents[..no],
            HasKeeper = hasKeeper, Keeper = keeper, Field = field, Attacks = SoccerTeams.Attacks(Math.Max(0, team)),
            RollDeceleration = senses.BallDeceleration, Gravity = senses.BallGravity > 0f ? senses.BallGravity : 9.8f,
        };
    }

    // Turns mob i's facing toward `look` at the team's turn rate.
    private static void Turn(MobStore store, int i, Vector2 look, SoccerSettings s, float dt)
    {
        store.TargetHeading[i] = MobBrain.HeadingTo(look, store.Heading[i]);
        store.Heading[i] = MobBrain.TurnToward(store.Heading[i], store.TargetHeading[i], Mathf.DegToRad(MathF.Max(0f, s.TurnRateDegrees)) * dt);
    }

    /// <summary><paramref name="from"/> (unit) turned toward <paramref name="to"/> (unit) by at most <paramref name="maxTurn"/> (rad).</summary>
    public static Vector2 TurnToward(Vector2 from, Vector2 to, float maxTurn)
    {
        float angle = from.AngleTo(to);
        return MathF.Abs(angle) <= maxTurn ? to : from.Rotated(MathF.Sign(angle) * maxTurn);
    }
}
