using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Dribbling (docs/soccer.md, *Dribbling*, task 3): touches plus a weak assist. A team's chaser runs to meet the ball
/// (<see cref="Chase"/>, <see cref="MobAction.Chase"/>); reaching it (<see cref="Controls"/>: within
/// <see cref="SoccerSettings.ControlReach"/>, low, in front, not too fast against it) it becomes the dribbler
/// (<see cref="Update"/>, <see cref="SoccerMatch.Dribbler"/>), which runs with the ball (<see cref="Dribble"/>,
/// <see cref="MobAction.Dribble"/>): every <see cref="SoccerSettings.TouchMinSeconds"/> …
/// <see cref="SoccerSettings.TouchMaxSeconds"/> it touches the ball on (<see cref="MobEventKind.Touched"/>, a little
/// faster than it runs), and between touches <see cref="Pumpkins"/> pulls the ball toward the point in front of its feet
/// with a capped force (<see cref="Assist"/>), so any body or kick meeting the ball takes it. Every
/// <see cref="SoccerSettings.DecideSeconds"/> it decides (<see cref="SoccerPlay.Decide"/>): dribble on, pass or shoot,
/// the kicks on the run (<see cref="SoccerKick"/>). It loses the ball beyond <see cref="SoccerSettings.LoseMeters"/>, in
/// the air, kicked or hit by someone else, or touched by anyone who may take it, and can't take it again for
/// <see cref="SoccerSettings.RegainSeconds"/>. Plain static functions over the store; the physics are the
/// <see cref="Pumpkins"/> node's.
/// </summary>
public static class SoccerDribble
{
    /// <summary>The assist: a spring toward the point in front of the feet (1/s²) and a damping of the ball's velocity against the dribbler's (1/s), capped.</summary>
    public const float AssistStiffness = 12f, AssistDamping = 5f;
    /// <summary>The dribbler runs to stand behind where the ball will be this soon (s), closing the gap at this rate (1/s) on top of the ball's speed.</summary>
    public const float StandLead = 0.1f, CatchUp = 3f;
    /// <summary>Winding up a kick it turns its run toward the target at this rate (°/s), at this share of its dribbling speed.</summary>
    public const float KickTurnDegrees = 120f, KickPaceShare = 0.85f;
    /// <summary>A chaser makes for a point this share of the control reach short of the ball.</summary>
    public const float ChaseShort = 0.6f;
    /// <summary>A dribbler whose kick played out runs on at this share of its speed until it is back to play.</summary>
    public const float CoastShare = 0.8f;

    /// <summary>
    /// Whether field player <paramref name="i"/> controls <paramref name="ball"/> (scene): its centre within
    /// <see cref="SoccerSettings.ControlReach"/> (times the player's size) of the feet, its bottom at most
    /// <see cref="SoccerSettings.DribbleHeight"/> up, not behind it, no faster against it than <see cref="SoccerSettings.ControlSpeed"/>.
    /// </summary>
    public static bool Controls(MobStore store, int i, in KickablePumpkin ball, SoccerSettings s)
    {
        Vector2 off = ball.Position - store.Position[i];
        float reach = s.ControlReach * store.Scale[i];
        return off.LengthSquared() <= reach * reach && ball.Height <= s.DribbleHeight
            && off.Dot(MobBrain.Forward(store.Heading[i])) >= 0f
            && (ball.Velocity - store.Velocity[i]).LengthSquared() <= s.ControlSpeed * s.ControlSpeed;
    }

    /// <summary>
    /// The assist's force (N, horizontal) on a ball of <paramref name="mass"/> (kg) at <paramref name="ball"/> (its centre)
    /// moving at <paramref name="velocity"/>, its bottom <paramref name="height"/> m above the ground, for a dribbler at
    /// <paramref name="feet"/> (XZ) running along <paramref name="dir"/> (unit) at <paramref name="feetVelocity"/>: a spring
    /// toward <see cref="SoccerSettings.DribbleAhead"/> in front of the feet with a damping against the dribbler's
    /// velocity, capped at <see cref="SoccerSettings.AssistShare"/> × <paramref name="gravity"/> × the mass. None in the
    /// air (above <see cref="SoccerSettings.DribbleHeight"/>), behind the feet, or beyond <see cref="SoccerSettings.AssistReach"/>.
    /// </summary>
    public static Vector3 Assist(Vector3 ball, Vector3 velocity, float height, Vector2 feet, Vector2 dir, Vector2 feetVelocity, float mass,
        float gravity, SoccerSettings s)
    {
        var at = new Vector2(ball.X, ball.Z);
        Vector2 off = at - feet;
        if (height > s.DribbleHeight || off.LengthSquared() > s.AssistReach * s.AssistReach || off.Dot(dir) <= 0f)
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
    /// or a body that may take it touched it; then, with nobody dribbling, a chaser that controls the ball
    /// (<see cref="Controls"/>; the nearer, if both teams') becomes the dribbler, the goal it attacks in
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
        for (int team = 0; team < SoccerTeams.Count; team++)
        {
            int human = IndexOf(store, match.HumanId);
            int c = human >= 0 && SoccerTeams.TeamOf(store.Kind[human]) == team && Controls(store, human, ball, s)
                ? human : IndexOf(store, match.Chaser[team]);
            if (c < 0 || store.Action[c] is not (MobAction.Chase or MobAction.Play or MobAction.Dribble) || !MayTake(store, c) || !Controls(store, c, ball, s))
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
        match.TouchClock = 0f;
        match.DecideClock = MathF.Max(0f, s.ReactionSeconds) * MobRandom.Range(ref store.Rng[i], 2f / 3f, 4f / 3f);
        SoccerKick.Cancel(store, i);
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
        float speed = MathF.Max(0f, s.RunSpeed) * store.Stats[i].PaceFactor(s);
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
    /// <paramref name="senses"/>: it runs to stand behind the ball along <see cref="SoccerMatch.DribbleDir"/> at up to
    /// <see cref="SoccerSettings.DribbleSpeed"/> times its pace (faster only to keep up with the ball), facing that way;
    /// touches the ball on when its touch is due and it controls it (the way it wants to go, at most
    /// <see cref="SoccerSettings.TouchTurnDegrees"/> off where the ball lies from it); decides every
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
        float pace = store.Stats[i].PaceFactor(s);
        bool kicking = store.KickKind[i] != SoccerKickKind.None || MobBrain.Swinging(store, i);
        Vector2 dir = match.DribbleDir;
        if (kicking && store.KickKind[i] != SoccerKickKind.None)
        {
            // Winding up: the run turns toward the target, so the ball comes into the cone.
            Vector2 toTarget = store.KickAim[i] - at;
            if (toTarget.LengthSquared() > 1e-6f)
                dir = TurnToward(dir, toTarget.Normalized(), Mathf.DegToRad(KickTurnDegrees) * dt);
            match.DribbleDir = dir;
        }
        // Onto the ball: behind it along the run, as fast as needed to keep up, no slower than the ball rolls on.
        Vector2 stand = ball.Position + ball.Velocity * StandLead - dir * s.DribbleAhead;
        Vector2 to = stand - at;
        float distance = to.Length();
        float top = MathF.Max(0f, s.DribbleSpeed) * pace * (kicking ? KickPaceShare : 1f);
        float ahead = MathF.Max(0f, ball.Velocity.Dot(dir));
        float speed = MathF.Min(MathF.Max(top, ahead), MathF.Max(0f, s.RunSpeed) * pace);
        speed = MathF.Min(speed, CatchUp * distance + ahead);
        store.Desired[i] = distance > 1e-4f ? to / distance * MathF.Min(speed * dt, distance) : Vector2.Zero;
        if (!kicking)
            Turn(store, i, dir, s, dt);

        if (!kicking) Touch(store, i, ball, dt, events);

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

    /// <summary>A shared dribble touch for input and NPC players.</summary>
    public static void Touch(MobStore store, int i, in KickablePumpkin ball, float dt, List<MobEvent>? events)
    {
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        Vector2 at = store.Position[i];
        match.TouchClock -= dt;
        if (match.TouchClock <= 0f && Controls(store, i, ball, s))
        {
            Vector2 lies = ball.Position - at;
            lies = lies.LengthSquared() > 1e-6f ? lies.Normalized() : match.DribbleDir;
            Vector2 touch = TurnToward(lies, match.DribbleHeading, Mathf.DegToRad(MathF.Max(0f, s.TouchTurnDegrees)));
            match.DribbleDir = touch;
            events?.Add(MobEvent.Of(store, i, MobEventKind.Touched) with
            {
                Pumpkin = ball.Id, Mob = store.Id[i], Velocity = touch * (MathF.Max(0f, s.DribbleSpeed) * store.Stats[i].PaceFactor(s) + MathF.Max(0f, s.TouchExtraSpeed)),
            });
            float from = MathF.Min(s.TouchMinSeconds, s.TouchMaxSeconds), until = MathF.Max(s.TouchMinSeconds, s.TouchMaxSeconds);
            match.TouchClock = MobRandom.Range(ref store.Rng[i], MathF.Max(0.05f, from), MathF.Max(0.05f, until));
        }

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
            float speed = MathF.Max(0.1f, s.RunSpeed) * store.Stats[j].PaceFactor(s);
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
