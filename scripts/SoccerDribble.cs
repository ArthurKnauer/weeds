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
/// spring lets go) beyond <see cref="SoccerSettings.LoseMeters"/>, in the air, kicked, tackled or hit by someone else, touched
/// by an opposing goalie who may take it (a team-mate's or own goalie's touch never ends it), or to an opponent whose feet are nearer the ball than its own (<see cref="Stealer"/>),
/// and can't take it again for <see cref="SoccerSettings.RegainSeconds"/>. In a jump the spring pulls the ball nearer (<see cref="Ahead"/>)
/// and <see cref="Pumpkins"/> lifts it with the feet (<see cref="LiftSpeed"/>), so it jumps with its dribbler. Plain
/// static functions over the store; the physics are the <see cref="Pumpkins"/> node's.
/// </summary>
public static class SoccerDribble
{
    /// <summary>An NPC dribbler runs this much faster (m/s) per metre the ball lies beyond its spot in front, slower when it lags.</summary>
    public const float CatchUp = 3f;
    /// <summary>Winding up a kick it turns its run toward the target at this rate (°/s), at this share of its dribbling speed.</summary>
    public const float KickTurnDegrees = 120f, KickPaceShare = 0.85f;
    /// <summary>A chaser makes for a point this share of the control reach short of the ball.</summary>
    public const float ChaseShort = 0.6f;
    /// <summary>
    /// How near (m, feet to the ball's centre) a skeleton's body comes to the ball, and a margin: the ball's radius, the body's
    /// (<see cref="MobKindSettings.Defaults"/>: 0.3 m times the mesh's 1.5; a test keeps them matched) and 0.15 m. A chaser
    /// against an opponent's dribble makes for the ball's side this near (<see cref="Chase"/>), and an opponent this near
    /// counts as near as the dribbler holding the ball nearer than a body can come (<see cref="Stealer"/>).
    /// </summary>
    public const float StealContact = PumpkinKicks.Radius + 0.45f + 0.15f;
    /// <summary>A dribbler whose kick played out runs on at this share of its speed until it is back to play.</summary>
    public const float CoastShare = 0.8f;

    /// <summary>
    /// Whether field player <paramref name="i"/> controls <paramref name="ball"/> (scene): its centre within
    /// <see cref="SoccerSettings.ControlReach"/> (times the player's size) of the feet (<see cref="FeetDistanceSquared"/>), its bottom at most
    /// <see cref="SoccerSettings.DribbleHeight"/> up and done bouncing (<see cref="Settled"/>), not behind it, no faster
    /// against it than <see cref="SoccerSettings.ControlSpeed"/>.
    /// </summary>
    public static bool Controls(MobStore store, int i, in KickablePumpkin ball, SoccerSettings s)
    {
        if (SoccerPassing.CanReceive(store, i, ball)) return true;
        Vector2 off = ball.Position - store.Position[i];
        float reach = s.ControlReach * store.Scale[i];
        return FeetDistanceSquared(store, i, ball) <= reach * reach && ball.Height <= s.DribbleHeight && Settled(ball, s)
            && off.Dot(MobBrain.Forward(store.Heading[i])) >= 0f
            && (ball.Velocity - store.Velocity[i]).LengthSquared() <= s.ControlSpeed * s.ControlSpeed;
    }

    /// <summary>
    /// Whether <paramref name="ball"/> moves up or down slower than <see cref="SoccerSettings.SettleShare"/> ×
    /// √(g · <see cref="SoccerSettings.DribbleHeight"/>), so that at share 1 even a bounce keeping all its speed lifts it
    /// to only half the dribble height. A ball dropping from a chest
    /// (Pumpkins.Catches) passed the dribble height falling at 4–5 m/s: taken then, its next bounce carried it out of the
    /// dribble again and the catcher couldn't take it back for <see cref="SoccerSettings.RegainSeconds"/>
    /// (docs/soccer-polish.md, task 6).
    /// </summary>
    public static bool Settled(in KickablePumpkin ball, SoccerSettings s) =>
        ball.RiseSpeed * ball.RiseSpeed <= s.SettleShare * s.SettleShare * SoccerHeader.Gravity * MathF.Max(0f, s.DribbleHeight);

    /// <summary>
    /// Whether a ball bouncing up off the ground at <paramref name="ball"/> (scene XZ) moving at <paramref name="velocity"/>
    /// meets a field player's first touch: a playing one that may take it has it within its
    /// <see cref="SoccerSettings.ControlReach"/> (times its size) in front, no faster against it than
    /// <see cref="SoccerSettings.ControlSpeed"/>. Its bounce is then cut (<see cref="Pumpkins"/>' trap) and it settles into
    /// that player's dribble: a lob dropping in front of the feet bounced off out of reach before it was done bouncing
    /// (<see cref="Settled"/>), even a slow one.
    /// </summary>
    public static bool Cushions(MobStore store, Vector2 ball, Vector3 velocity, SoccerSettings s)
    {
        if (store.Soccer.Phase == SoccerPhase.Restart)
            return false;
        var flat = new Vector2(velocity.X, velocity.Z);
        for (int i = 0; i < store.Count; i++)
        {
            if (store.Role[i] < 0 || store.Goal[i] >= 0 || store.Action[i] is not (MobAction.Chase or MobAction.Play or MobAction.Dribble) || !MayTake(store, i))
                continue;
            Vector2 off = ball - store.Position[i];
            float reach = s.ControlReach * store.Scale[i];
            if (off.LengthSquared() <= reach * reach && off.Dot(MobBrain.Forward(store.Heading[i])) >= 0f
                && (flat - store.Velocity[i]).LengthSquared() <= s.ControlSpeed * s.ControlSpeed)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The spring's force (N, horizontal) on a ball of <paramref name="mass"/> (kg) at <paramref name="ball"/> (its centre)
    /// moving at <paramref name="velocity"/>, its bottom <paramref name="height"/> m above the ground, for a dribbler at
    /// <paramref name="feet"/> (XZ) running along <paramref name="dir"/> (unit) at <paramref name="feetVelocity"/>: toward
    /// <see cref="SoccerSettings.DribbleAhead"/> in front of the feet (<see cref="SoccerSettings.AssistStiffness"/>), damped toward the
    /// dribbler's velocity (<see cref="SoccerSettings.AssistDamping"/>), capped at <see cref="SoccerSettings.AssistShare"/> ×
    /// <paramref name="gravity"/> × the mass. A ball beside or behind the feet is pulled round to the front. None in the air
    /// (above <see cref="SoccerSettings.DribbleHeight"/> over the feet, which a jump lifts <paramref name="lift"/> m) or beyond
    /// <see cref="SoccerSettings.AssistReach"/> (<see cref="Holds"/>). A dribbler in a jump (<paramref name="airborne"/>) pulls it
    /// nearer and tighter (<see cref="Ahead"/>, <see cref="SoccerSettings.AirAssistStiffness"/>).
    /// </summary>
    public static Vector3 Assist(Vector3 ball, Vector3 velocity, float height, Vector2 feet, Vector2 dir, Vector2 feetVelocity, float mass,
        float gravity, SoccerSettings s, bool airborne = false, float lift = 0f)
    {
        var at = new Vector2(ball.X, ball.Z);
        if (!Holds(at, height, feet, lift, s))
            return Vector3.Zero;
        Vector2 target = feet + dir * Ahead(s, airborne);
        float stiffness = MathF.Max(0f, s.AssistStiffness), damping = s.AssistDamping;
        if (airborne)
        {
            // Tighter in the air, as damped: the damping goes with the square root of the stiffness.
            float air = MathF.Max(0f, s.AirAssistStiffness);
            damping *= stiffness > 0f ? MathF.Sqrt(air / stiffness) : 1f;
            stiffness = air;
        }
        Vector2 pull = stiffness * (target - at) + damping * (feetVelocity - new Vector2(velocity.X, velocity.Z));
        pull = pull.LimitLength(MathF.Max(0f, s.AssistShare) * gravity) * mass;
        return new Vector3(pull.X, 0f, pull.Y);
    }

    /// <summary>
    /// Whether the dribble's spring holds a ball at <paramref name="ball"/> (scene XZ), its bottom <paramref name="height"/> m
    /// above the ground, for a dribbler's feet at <paramref name="feet"/> lifted <paramref name="lift"/> m by a jump: its bottom
    /// at most <see cref="SoccerSettings.DribbleHeight"/> above the feet, within <see cref="SoccerSettings.AssistReach"/>.
    /// </summary>
    public static bool Holds(Vector2 ball, float height, Vector2 feet, float lift, SoccerSettings s) =>
        height - MathF.Max(0f, lift) <= s.DribbleHeight && ball.DistanceSquaredTo(feet) <= s.AssistReach * s.AssistReach;

    /// <summary>
    /// The vertical velocity (m/s, up positive) to give a held ball (<see cref="Holds"/>) of a dribbler in a jump, its bottom
    /// <paramref name="height"/> m above the ground, so that the physics step of <paramref name="dt"/> s under
    /// <paramref name="gravity"/> (m/s²) ends with its bottom at the feet's <paramref name="lift"/> (m): the ball rises and falls
    /// with the feet. Not a spring but where the feet are, set every step (the step adds gravity, then moves the ball by the
    /// velocity, so it lands on the spot); it holds whatever the stiffness, and a bump off a body is undone the next step.
    /// </summary>
    public static float LiftSpeed(float height, float lift, float gravity, float dt) =>
        dt > 0f ? (MathF.Max(0f, lift) - height) / dt + gravity * dt : 0f;

    /// <summary>
    /// Whether <paramref name="ball"/> is up in the air with its jumping dribbler: the dribbled ball, its dribbler in a jump
    /// (<see cref="SoccerHeader.Jumping"/>) and the ball's bottom risen at least half as high as the feet (lifted with them,
    /// <see cref="LiftSpeed"/>). A slide doesn't win it (<see cref="SoccerSlide.Hits"/>); a ball the jump left on the ground it does.
    /// </summary>
    public static bool Hopped(MobStore store, in KickablePumpkin ball)
    {
        int d = IndexOf(store, store.Soccer.Dribbler);
        if (d < 0 || ball.Id != store.Soccer.DribbleBall || !SoccerHeader.Jumping(store, d))
            return false;
        float lift = SoccerHeader.Lift(store, d);
        return lift > 0f && ball.Height >= 0.5f * lift;
    }

    /// <summary>
    /// The squared distance (m²) from mob <paramref name="i"/>'s real feet to <paramref name="ball"/>: across the ground, and
    /// up from the feet (lifted by a jump, <see cref="SoccerHeader.Lift"/>) to the ball's bottom. A ball lying at the feet of a
    /// player on the ground has no height to add (the distance is to its centre, measured where it would lie); one lifted
    /// with a jumping dribbler's feet is as near those feet as on the ground, and far from the feet of anyone below.
    /// </summary>
    public static float FeetDistanceSquared(MobStore store, int i, in KickablePumpkin ball)
    {
        float up = ball.Height - SoccerHeader.Lift(store, i);
        return ball.Position.DistanceSquaredTo(store.Position[i]) + up * up;
    }

    /// <summary>How far (m) in front of the dribbler's feet the spring holds the ball: <see cref="SoccerSettings.DribbleAhead"/>,
    /// in a jump (<paramref name="airborne"/>) <see cref="SoccerSettings.AirDribbleAhead"/> (never farther).</summary>
    public static float Ahead(SoccerSettings s, bool airborne) =>
        airborne ? MathF.Max(0f, MathF.Min(s.AirDribbleAhead, s.DribbleAhead)) : MathF.Max(0f, s.DribbleAhead);

    /// <summary>
    /// The opponent field player that takes the dribble off dribbler <paramref name="d"/> (an index), or −1: of those free to
    /// take the ball (<see cref="MobAction.Chase"/>, <see cref="MobAction.Play"/> or <see cref="MobAction.Dribble"/>, not stunned,
    /// sliding, in the air or just robbed) with their feet within <see cref="SoccerSettings.ControlReach"/> (times their size) of
    /// <paramref name="ball"/>'s centre, the nearest, if nearer than the dribbler's feet. Feet are the real feet
    /// (<see cref="FeetDistanceSquared"/>): a jumping dribbler's are up in the air, with the ball it lifts with them, so an
    /// opponent on the ground below is far from it; a ball its jump left on the ground is any nearer opponent's. No body has to touch the ball.
    /// A dribbler holding the ball nearer than a body can come (<see cref="StealContact"/>) counts as that far off: an opponent
    /// with its body against the ball takes it, where no feet could ever be nearer.
    /// </summary>
    public static int Stealer(MobStore store, int d, in KickablePumpkin ball, SoccerSettings s)
    {
        int team = SoccerTeams.TeamOf(store.Kind[d]), best = -1;
        float nearest = MathF.Max(FeetDistanceSquared(store, d, ball), StealContact * StealContact * store.Scale[d] * store.Scale[d]);
        for (int j = 0; j < store.Count; j++)
        {
            int other = SoccerTeams.TeamOf(store.Kind[j]);
            if (j == d || other < 0 || other == team || store.Role[j] < 0 || store.Goal[j] >= 0
                || store.Action[j] is not (MobAction.Chase or MobAction.Play or MobAction.Dribble) || !MayTake(store, j))
                continue;
            float squared = FeetDistanceSquared(store, j, ball), reach = s.ControlReach * store.Scale[j];
            if (squared <= reach * reach && squared < nearest)
            {
                nearest = squared;
                best = j;
            }
        }
        return best;
    }

    /// <summary>
    /// Once per step before the team brain picks its chasers (<see cref="SoccerTeams.Step"/>): the dribbler of
    /// <paramref name="ball"/> (scene; none without <paramref name="hasBall"/>) loses it (<see cref="SoccerTeams"/> sends it
    /// back to play, unable to take it again for <see cref="SoccerSettings.RegainSeconds"/>) when it is gone or
    /// stunned, the ball is farther than <see cref="SoccerSettings.LoseMeters"/> or in the air (its bottom above
    /// <see cref="SoccerSettings.DribbleHeight"/> over the feet: a ball lifted with a jumping dribbler's feet is not), someone else kicked or hit it,
    /// or a team-mate's or goalie's body that may take it touched it; an opponent whose feet are nearer the ball
    /// (<see cref="Stealer"/>) takes the dribble at once; else, after a loss, with nobody dribbling, the human, the field player the ball came to
    /// (its toucher: a caught ball) or the chaser, the first per team that controls the ball (<see cref="Controls"/>; the
    /// nearer, if both teams') becomes the dribbler (of a pass kicked less than <see cref="SoccerPlay.PassGuardSeconds"/>
    /// ago, an opponent of the kicker only if its body touched the ball), the goal it attacks in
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
                || ball.Position.DistanceSquaredTo(store.Position[d]) > lose * lose || ball.Height - SoccerHeader.Lift(store, d) > s.DribbleHeight
                || (ball.LastHitter != match.Dribbler && ball.LastHitter != match.DribbleHitter)
                || (touched && ball.Toucher != match.Dribbler && !Opponents(store, d, IndexOf(store, ball.Toucher))
                    && !Mates(store, d, IndexOf(store, ball.Toucher)) && MayTake(store, IndexOf(store, ball.Toucher)));
            // An opponent's feet nearer the ball than the dribbler's take the dribble (a touch alone no longer does).
            int thief = lost ? -1 : Stealer(store, d, ball, s);
            if (!lost && thief < 0)
                return;
            if (d >= 0)
                store.Cooldown[d] = MathF.Max(store.Cooldown[d], s.RegainSeconds);
            match.EndDribble();
            if (thief >= 0)
            {
                match.Steals++;
                match.StealAt = new Vector3(ball.Position.X, store.GroundHeight[thief] + 0.3f, ball.Position.Y);
                Take(store, thief, ball, field, offset);
                return;
            }
        }
        if (!hasBall)
            return;
        int taker = -1;
        float nearest = float.PositiveInfinity;
        int human = IndexOf(store, match.HumanId), toucher = IndexOf(store, ball.Toucher);
        // A pass just kicked is no opponent's by its feet near it, only by its body in the way (its touch).
        int passing = ball.Receiver != PumpkinKicks.NoHitter && ball.SinceLaunch < SoccerPlay.PassGuardSeconds
            && IndexOf(store, ball.LastHitter) is int kicker && kicker >= 0 ? SoccerTeams.TeamOf(store.Kind[kicker]) : -1;
        for (int team = 0; team < SoccerTeams.Count; team++)
        {
            // The human, else the field player the ball came to (it caught it), else the team's chaser: the first that controls it.
            int c = -1;
            foreach (int candidate in (ReadOnlySpan<int>)[IndexOf(store, ball.Receiver), human, toucher, IndexOf(store, match.Chaser[team])])
                if (candidate >= 0 && store.Role[candidate] >= 0 && store.Goal[candidate] < 0 && SoccerTeams.TeamOf(store.Kind[candidate]) == team
                    && store.Action[candidate] is MobAction.Chase or MobAction.Play or MobAction.Dribble
                    && (MayTake(store, candidate) || SoccerPassing.CanReceive(store, candidate, ball)) && Controls(store, candidate, ball, s)
                    && (passing < 0 || team == passing || candidate == toucher))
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

    // Whether mob j (an index, -1 none) is an opposing field player of dribbler d: its steal goes by the feet (Stealer), not a touch.
    private static bool Opponents(MobStore store, int d, int j) => d >= 0 && j >= 0 && store.Role[j] >= 0 && store.Goal[j] < 0
        && SoccerTeams.TeamOf(store.Kind[j]) is int team && team >= 0 && team != SoccerTeams.TeamOf(store.Kind[d]);

    /// <summary>Whether mob <paramref name="j"/> (an index, -1 none) is on dribbler <paramref name="d"/>'s team, field player or goalie: it never takes the dribble.</summary>
    public static bool Mates(MobStore store, int d, int j) => d >= 0 && j >= 0 && j != d
        && SoccerTeams.TeamOf(store.Kind[j]) is int team && team >= 0 && team == SoccerTeams.TeamOf(store.Kind[d]);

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
    /// stopping <see cref="ChaseShort"/> of its reach short of it, facing the ball. Against an opponent's dribble it goes for
    /// the ball itself (<see cref="StealSpot"/>), to get its feet nearer it than the dribbler's (<see cref="Stealer"/>):
    /// stopping short behind the dribbler it never could. False without a field or a ball.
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
        int d = IndexOf(store, store.Soccer.Dribbler);
        Vector2 to;
        float gap;
        if (d >= 0 && d != i && Opponents(store, i, d) && ball.Id == store.Soccer.DribbleBall)
        {
            to = StealSpot(at, speed, ball.Position, ball.Velocity, MobBrain.Forward(store.Heading[d]), StealContact * store.Scale[i]) - at;
            gap = 0f;
        }
        else
        {
            to = SoccerPlay.Intercept(at, speed, ball, senses.BallDeceleration, senses.BallGravity, ChaseShort * reach, out _) - at;
            gap = ChaseShort * reach;
        }
        float distance = to.Length();
        store.Desired[i] = distance > gap ? to / distance * MathF.Min(speed * dt, distance - gap) : Vector2.Zero;
        Turn(store, i, ball.Position - at, s, dt);
        return true;
    }

    /// <summary>
    /// Where a chaser at <paramref name="at"/> running at <paramref name="speed"/> goes for a ball dribbled by an opponent
    /// (scene XZ: the ball at <paramref name="ball"/> moving at <paramref name="velocity"/>, the dribbler facing
    /// <paramref name="facing"/>): where the ball will be when it gets there, <paramref name="contact"/> m off it on the
    /// chaser's side, square to the dribbler's way, from behind the ball (the dribbler is in the way there); from in front of
    /// it, straight at it to that distance.
    /// </summary>
    public static Vector2 StealSpot(Vector2 at, float speed, Vector2 ball, Vector2 velocity, Vector2 facing, float contact)
    {
        Vector2 ahead = ball + velocity * (at.DistanceTo(ball) / MathF.Max(0.1f, speed));
        Vector2 off = at - ahead;
        if (off.Dot(facing) > 0f && off.LengthSquared() > 1e-6f)
            return ahead + off.Normalized() * contact;
        Vector2 side = new(-facing.Y, facing.X);
        return ahead + side * (off.Dot(side) >= 0f ? contact : -contact);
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
        SoccerPassing.Requested(store, i, senses, ball);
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
                SoccerKickPlan plan = decision.Kick;
                bool humanPass = receiver >= 0 && receiver == match.HumanId && match.HumanInput.Assisted;
                if (!humanPass || SoccerPassing.TryReceiver(situation, s, decision.Kick.Receiver, out plan))
                    SoccerKick.Plan(store, i, plan, receiver, ball.Position, senses.WorldOffset, s, safePass: humanPass);
            }
        }

        // The kick on the run.
        if (store.KickKind[i] != SoccerKickKind.None || MobBrain.Swinging(store, i))
        {
            if (SoccerKick.ContactNext(store, i, dt)) SoccerPassing.Refresh(store, i, senses, ball);
            if (s.LateAim && SoccerKick.ContactNext(store, i, dt))
            {
                // The contact is next: the corner is picked against where the goalie is now and where it is heading.
                Span<SoccerPlayer> late = stackalloc SoccerPlayer[store.Count], lateOpponents = stackalloc SoccerPlayer[store.Count];
                Span<int> lateIds = stackalloc int[store.Count];
                SoccerSituation now = Gather(store, i, senses, field, ball.Position, match.DribbleDir, SoccerTeams.TeamOf(store.Kind[i]), false,
                    late, lateIds, lateOpponents);
                SoccerKick.ReAim(store, i, now, ball.Position, senses.WorldOffset);
            }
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
        bool backs, Span<SoccerPlayer> mates, Span<int> ids, Span<SoccerPlayer> opponents, bool physicalOpponents = false)
    {
        SoccerSettings s = store.Soccer.Settings;
        Vector2 offset = senses.WorldOffset;
        int nm = 0, no = 0;
        bool hasKeeper = false;
        SoccerPlayer keeper = default;
        for (int j = 0; j < store.Count; j++)
        {
            int other = SoccerTeams.TeamOf(store.Kind[j]);
            bool free = MobBrain.Overridable(store, j);
            if (j == i || other < 0 || (store.Role[j] < 0 && store.Goal[j] < 0)
                || (!free && (!physicalOpponents || other == team)))
                continue;
            float speed = free ? MathF.Max(0.1f, s.RunSpeed) * SoccerHuman.Pace(store, j) : 0f;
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
