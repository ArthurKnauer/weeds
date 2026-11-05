using System;
using Godot;

namespace Meadow;

/// <summary>Where a match is (<see cref="SoccerMatch"/>): lining up for a kick-off, or playing.</summary>
public enum SoccerPhase : byte
{
    /// <summary>Both teams go to their kick-off spots (<see cref="SoccerFormation.KickOff"/>); once they stand there
    /// (or after <see cref="SoccerSettings.KickOffTimeout"/>) the kicking team's chaser takes the ball, the other
    /// team staying out of the circle until the ball is touched.</summary>
    KickOff,
    /// <summary>Open play: home spots, chasers, pressure.</summary>
    Play,
}

/// <summary>
/// Which team has the ball (docs/soccer.md, task 2): the team whose player touched it last (a kick, the
/// goalie's included), once that touch has stood for <see cref="SoccerSettings.PossessionGrace"/>; the player's
/// hit (Death, in no team until task 5) makes it nobody's the same way. A ball nobody touched for
/// <see cref="SoccerSettings.LooseSeconds"/>, and a new ball (after a goal), are nobody's. Updated every step by
/// <see cref="Update"/>, so it is fixed-step safe: a touch is a new <see cref="KickablePumpkin.LastHitter"/>, or the
/// same hitter sending the ball flying again.
/// </summary>
public struct SoccerPossession
{
    /// <summary>The team that has the ball (−1 nobody), and the team of the last touch, which takes it after the grace (−1: nobody's).</summary>
    public int Team, Toucher;
    /// <summary>The ball last seen (its id), its last hitter and state, and the seconds since the last touch (<see cref="Held"/>; <see cref="Since"/> too, until the ball goes loose).</summary>
    public int Ball, Hitter;
    public PumpkinState State;
    public float Held, Since;

    /// <summary>Nobody's, no ball seen.</summary>
    public static SoccerPossession None => new()
    {
        Team = -1, Toucher = -1, Ball = int.MinValue, Hitter = PumpkinKicks.NoHitter, State = PumpkinState.Resting,
    };

    /// <summary>
    /// One step of <paramref name="dt"/> s with <paramref name="ball"/> as it is now, whose last hitter is of team
    /// <paramref name="hitterTeam"/> (−1: the player, nobody, or no team).
    /// </summary>
    public void Update(in KickablePumpkin ball, int hitterTeam, float dt, float grace, float loose)
    {
        bool touched = ball.LastHitter != Hitter
            || (ball.State == PumpkinState.Flying && State != PumpkinState.Flying && ball.LastHitter != PumpkinKicks.NoHitter);
        if (ball.Id != Ball)
        {
            this = None;
            Ball = ball.Id;
            touched = ball.LastHitter != PumpkinKicks.NoHitter;
        }
        Hitter = ball.LastHitter;
        State = ball.State;
        if (touched)
        {
            Toucher = ball.LastHitter == PumpkinKicks.NoHitter ? -1 : hitterTeam;
            Held = Since = 0f;
        }
        else
        {
            Held += dt;
            Since += dt;
        }
        if (Since >= MathF.Max(0f, loose))
            Team = Toucher = -1;
        else if (Toucher != Team && Held >= MathF.Max(0f, grace))
            Team = Toucher;
    }

    /// <summary>How team <paramref name="team"/> stands: attacking with the ball, defending against it, or neither.</summary>
    public readonly SoccerStance StanceOf(int team) =>
        Team < 0 ? SoccerStance.Loose : Team == team ? SoccerStance.Attacking : SoccerStance.Defending;
}

/// <summary>
/// The match the field players play (<see cref="MobStore.Soccer"/>, restarted by <see cref="MobStore.Clear"/>):
/// the phase, who kicks off, possession, each team's chaser and presser, the ball as last seen. Written by
/// <see cref="SoccerTeams.Step"/>, read by the players' moves (<see cref="SoccerTeams.Move"/>).
/// </summary>
public sealed class SoccerMatch
{
    /// <summary>The team that kicks off the match: the skeletons (team 0, <see cref="SoccerTeams.TeamOf"/>).</summary>
    public const int FirstKickOff = 0;

    /// <summary>The tunables, read every step (<see cref="Mobs.Soccer"/> sets the node's).</summary>
    public SoccerSettings Settings { get; set; } = new();
    public SoccerPhase Phase;
    /// <summary>The team taking the kick-off, the seconds since it was called, and whether it may be taken (everyone in place, or the timeout).</summary>
    public int KickingTeam;
    public float KickOffClock;
    public bool KickOffReady;
    public SoccerPossession Possession = SoccerPossession.None;
    /// <summary>Per team, the field player going for the ball and the one pressing it (mob <see cref="MobStore.Id"/>s; <see cref="PumpkinKicks.NoHitter"/>: none).</summary>
    public readonly int[] Chaser = new int[SoccerTeams.Count], Presser = new int[SoccerTeams.Count];
    /// <summary>The ball as last seen (world XZ) and its id (<see cref="int.MinValue"/>: none yet); a ball that scored (it glows, then lies anew as a new ball) doesn't count for the kick-off.</summary>
    public Vector2 Ball;
    public int BallId = int.MinValue, ScoredBall = int.MinValue;
    /// <summary>Seconds until the team brain picks the chasers and spots anew (<see cref="SoccerSettings.ThinkSeconds"/>).</summary>
    public float Thinking;

    public SoccerMatch() => Reset();

    /// <summary>A new match: the first kick-off, nobody's ball.</summary>
    public void Reset()
    {
        Possession = SoccerPossession.None;
        Ball = Vector2.Zero;
        BallId = ScoredBall = int.MinValue;
        KickOff(FirstKickOff);
    }

    /// <summary>Calls a kick-off for <paramref name="team"/>: everyone lines up, nobody chases until it may be taken.</summary>
    public void KickOff(int team)
    {
        Phase = SoccerPhase.KickOff;
        KickingTeam = team;
        KickOffClock = 0f;
        KickOffReady = false;
        Chaser.AsSpan().Fill(PumpkinKicks.NoHitter);
        Presser.AsSpan().Fill(PumpkinKicks.NoHitter);
        Thinking = 0f;
    }

    /// <summary>A goal into goal <paramref name="goal"/>: the team defending it (<see cref="SoccerTeams.Defends"/>) kicks off.</summary>
    public void Scored(int goal)
    {
        ScoredBall = BallId;
        KickOff(goal);
    }
}

/// <summary>
/// The team brain (docs/soccer.md, task 2): the skeletons and the zombies play as two teams of ten field players
/// (each with its <see cref="SoccerRole"/>, <see cref="MobStore.Role"/>) and a goalie (<see cref="MobGoalie"/>,
/// unchanged). Team <c>t</c> is the kind keeping goal <c>t</c> (<see cref="MobGoalie.Keepers"/>): it defends that
/// goal and attacks the other. Each step (<see cref="Step"/>, after the brain's and the utility's): possession
/// (<see cref="SoccerPossession"/>), the kick-off; every <see cref="SoccerSettings.ThinkSeconds"/> the home spots
/// (<see cref="SoccerFormation.Home"/>, or the kick-off spots) and per team one chaser, the one that reaches the
/// ball first (<see cref="ChooseChaser"/>, with hysteresis), and defending a presser; then each field player is
/// set to its job: the chaser kicks the ball (<see cref="MobAction.Kick"/>, aimed by <see cref="Aim"/>; a goalie
/// kicking it in its zone keeps it from its team's chaser), the others go to their spots (<see cref="MobAction.Play"/>,
/// <see cref="Move"/>), facing the ball. Plain static functions over the store; nothing allocated per step.
/// Task 3 replaces the kick with dribbling and passing.
/// </summary>
public static class SoccerTeams
{
    /// <summary>How many teams there are: one per goal.</summary>
    public const int Count = 2;
    /// <summary>A pass goes to a team-mate at least this far (m) nearer the goal attacked than the ball.</summary>
    public const float AheadMeters = 2f;
    /// <summary>A shot aims this far (m) behind the goal line's middle, so the ball crosses the line low but before it lands.</summary>
    public const float ShotBehind = 2f;
    /// <summary>A presser's spot stays this far (m) inside the lines: only the chaser leaves the field (home spots keep <see cref="SoccerSettings.FieldMarginMeters"/>).</summary>
    public const float InsideMargin = 1f;
    /// <summary>A punt upfield lands at least this far (m) inside the lines.</summary>
    public const float PuntMargin = 2f;

    /// <summary>The team of <paramref name="kind"/>: the goal its goalie keeps (<see cref="MobGoalie.Keepers"/>), or −1 (the mummy).</summary>
    public static int TeamOf(MobKind kind)
    {
        for (int t = 0; t < MobGoalie.Keepers.Length; t++)
            if (MobGoalie.Keepers[t] == kind)
                return t;
        return -1;
    }

    /// <summary>The goal team <paramref name="team"/> defends (its goalie's), and the one it attacks (the other).</summary>
    public static int Defends(int team) => team;
    public static int Attacks(int team) => MobGoalie.Keepers.Length - 1 - team;

    /// <summary>The team of the mob with id <paramref name="id"/> (−1: the player, nobody, or a mob in no team).</summary>
    public static int TeamOfMob(MobStore store, int id)
    {
        if (id < 0)
            return -1;
        for (int j = 0; j < store.Count; j++)
            if (store.Id[j] == id)
                return TeamOf(store.Kind[j]);
        return -1;
    }

    /// <summary>The goal nearer <paramref name="world"/> (XZ): the one a ball there went into.</summary>
    public static int GoalAt(PlayingField field, Vector2 world) =>
        MathF.Abs(MobGoalie.Local(field, 0, world).Depth) <= MathF.Abs(MobGoalie.Local(field, 1, world).Depth) ? 0 : 1;

    /// <summary>
    /// Who chases: the index of the least of <paramref name="seconds"/> (each player's time to the ball; infinity:
    /// can't), unless <paramref name="current"/> (−1 none) can still go and that one is not sooner by both
    /// <paramref name="share"/> of the current's time and <paramref name="margin"/> seconds (hysteresis, so it
    /// doesn't flicker). −1 when nobody can.
    /// </summary>
    public static int ChooseChaser(ReadOnlySpan<float> seconds, int current, float share, float margin)
    {
        int best = -1;
        for (int i = 0; i < seconds.Length; i++)
            if (float.IsFinite(seconds[i]) && (best < 0 || seconds[i] < seconds[best]))
                best = i;
        if (best < 0 || current < 0 || current >= seconds.Length || !float.IsFinite(seconds[current]) || best == current)
            return best;
        float now = seconds[current], gain = now - seconds[best];
        return gain > MathF.Max(0f, share) * now && gain > MathF.Max(0f, margin) ? best : current;
    }

    /// <summary>
    /// Where a ball comes down (scene XZ): a flying one where it lands (from its height and rise under
    /// <paramref name="gravity"/>, no drag), any other where it is.
    /// </summary>
    public static Vector2 Landing(in KickablePumpkin ball, float gravity)
    {
        if (ball.State != PumpkinState.Flying || !(gravity > 0f))
            return ball.Position;
        float rise = ball.RiseSpeed, t = (rise + MathF.Sqrt(rise * rise + 2f * gravity * MathF.Max(0f, ball.Height))) / gravity;
        return ball.Position + ball.Velocity * t;
    }

    /// <summary>
    /// Once per step, after the brain's actions and the utility (<see cref="MobBrain.Decide(MobStore, MobKindSettings[], in MobSenses, float)"/>):
    /// the team brain over <paramref name="store"/>'s field players (<see cref="MobStore.Role"/>), on the field and
    /// the first ball of <paramref name="senses"/>. Nothing without a field or with time stopped.
    /// </summary>
    public static void Step(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt)
    {
        if (senses.Field is not PlayingField field || !(dt > 0f))
            return;
        SoccerMatch match = store.Soccer;
        SoccerSettings settings = match.Settings;
        Vector2 offset = senses.WorldOffset;
        ReadOnlySpan<KickablePumpkin> balls = senses.BallSpan;
        bool hasBall = balls.Length > 0;
        KickablePumpkin ball = hasBall ? balls[0] : default;
        if (hasBall)
        {
            match.Ball = ball.Position + offset;
            match.BallId = ball.Id;
            match.Possession.Update(ball, TeamOfMob(store, ball.LastHitter), dt, settings.PossessionGrace, settings.LooseSeconds);
        }
        // The kick-off ends with the first touch of the new ball (whoever's: the player too); the ball that
        // scored glows a moment before it lies anew as a new ball.
        bool fresh = hasBall && ball.Id != match.ScoredBall;
        if (match.Phase == SoccerPhase.KickOff)
        {
            match.KickOffClock += dt;
            if (fresh && ball.LastHitter != PumpkinKicks.NoHitter)
                match.Phase = SoccerPhase.Play;
        }

        match.Thinking -= dt;
        if (match.Thinking <= 0f)
        {
            match.Thinking = MathF.Max(0.02f, settings.ThinkSeconds);
            Think(store, kinds, field, offset, match, hasBall, ball, senses.BallDeceleration, senses.BallGravity);
        }
        if (match.Phase == SoccerPhase.KickOff && !match.KickOffReady && fresh && ball.State != PumpkinState.Flying
            && (match.KickOffClock >= settings.KickOffTimeout || InPlace(store, offset, settings.KickOffArrive)))
        {
            match.KickOffReady = true;
            match.Thinking = 0f; // the kicker is picked next step
        }

        for (int i = 0; i < store.Count; i++)
        {
            int team = store.Role[i] >= 0 ? TeamOf(store.Kind[i]) : -1;
            if (team < 0 || !MobUtility.Overridable(store, i))
                continue; // stunned, in the air, back to the field, or swinging at the ball
            MobKindSettings kind = kinds[(int)store.Kind[i]];
            bool chaser = store.Id[i] == match.Chaser[team];
            if (chaser && hasBall && ball.State != PumpkinState.Flying)
            {
                if (store.Action[i] != MobAction.Kick || store.KickPumpkin[i] != ball.Id)
                    MobBrain.BeginKick(store, i, kind, ball.Id, ball.Position);
                Aim(store, i, kind, ball, field, offset, team, settings);
                MobUtility.Follow(store, i, kind, ball, senses.BallDeceleration, senses.BallGravity);
                continue;
            }
            if (store.Action[i] != MobAction.Play)
                MobBrain.BeginPlay(store, i);
            if (chaser && hasBall)
                store.Spot[i] = Landing(ball, senses.BallGravity) + offset; // to where the ball comes down
            else if (store.Id[i] == match.Presser[team] && hasBall)
                store.Spot[i] = field.Nearest(match.Ball + match.Ball.DirectionTo(MobGoalie.GoalOf(field, Defends(team)).Line)
                    * MathF.Max(0f, settings.PressureGap), -InsideMargin);
        }
    }

    // Every field player in place for the kick-off: within `arrive` m of its spot (or stunned, in the air).
    private static bool InPlace(MobStore store, Vector2 offset, float arrive)
    {
        for (int i = 0; i < store.Count; i++)
            if (store.Role[i] >= 0 && MobUtility.Overridable(store, i) && (store.Position[i] + offset).DistanceSquaredTo(store.Spot[i]) > arrive * arrive)
                return false;
        return true;
    }

    // The home (or kick-off) spots, and per team its chaser and presser.
    private static void Think(MobStore store, MobKindSettings[] kinds, PlayingField field, Vector2 offset, SoccerMatch match,
        bool hasBall, in KickablePumpkin ball, float rollDeceleration, float gravity)
    {
        SoccerSettings settings = match.Settings;
        Vector2 ballAt = hasBall ? ball.Position + offset : field.Centre;
        if (!hasBall && match.BallId != int.MinValue)
            ballAt = match.Ball; // carried off by the ghost: where it was last
        for (int i = 0; i < store.Count; i++)
        {
            int team = store.Role[i] >= 0 ? TeamOf(store.Kind[i]) : -1;
            if (team < 0)
                continue;
            var role = (SoccerRole)(store.Role[i] % SoccerFormation.Roles);
            store.Spot[i] = match.Phase == SoccerPhase.KickOff
                ? KickOffSpot(field, team, store.Role[i], team == match.KickingTeam)
                : SoccerFormation.Home(field, Attacks(team), role, ballAt, match.Possession.StanceOf(team), settings);
        }
        Span<float> seconds = stackalloc float[store.Count];
        for (int team = 0; team < Count; team++)
        {
            match.Presser[team] = PumpkinKicks.NoHitter;
            bool open = hasBall && (match.Phase == SoccerPhase.Play || (match.KickOffReady && team == match.KickingTeam))
                && !GoalieHas(store, team, ball.Id);
            if (!open)
            {
                match.Chaser[team] = PumpkinKicks.NoHitter;
                continue;
            }
            int current = -1, swinging = -1;
            for (int i = 0; i < store.Count; i++)
            {
                seconds[i] = float.PositiveInfinity;
                if (store.Role[i] < 0 || TeamOf(store.Kind[i]) != team)
                    continue;
                if (store.Id[i] == match.Chaser[team])
                    current = i;
                if (store.Action[i] == MobAction.Kick && store.KickPumpkin[i] == ball.Id && MobBrain.Swinging(store, i))
                    swinging = i;
                if (!MobUtility.Overridable(store, i) && i != swinging)
                    continue;
                MobKindSettings kind = kinds[(int)store.Kind[i]];
                Vector2 target = ball.State == PumpkinState.Flying ? Landing(ball, gravity) : PumpkinKicks.Lead(store.Position[i], ball, kind, rollDeceleration);
                seconds[i] = store.Position[i].DistanceTo(target) / MathF.Max(0.1f, kind.KickRunSpeed);
            }
            float run = MathF.Max(0.1f, kinds[(int)MobGoalie.Keepers[team]].KickRunSpeed);
            int chaser = swinging >= 0 ? swinging : ChooseChaser(seconds, current, settings.ChaserShare, settings.ChaserMeters / run);
            match.Chaser[team] = chaser >= 0 ? store.Id[chaser] : PumpkinKicks.NoHitter;
            // Defending: the next sooner one closes in on the ball, when near enough.
            if (!settings.Pressure || match.Phase != SoccerPhase.Play || match.Possession.Team != 1 - team)
                continue;
            int presser = -1;
            for (int i = 0; i < store.Count; i++)
                if (i != chaser && float.IsFinite(seconds[i]) && (presser < 0 || seconds[i] < seconds[presser]))
                    presser = i;
            if (presser >= 0 && store.Position[presser].DistanceTo(ball.Position) <= settings.PressureReach)
                match.Presser[team] = store.Id[presser];
        }
    }

    /// <summary>
    /// The kick-off spot (world XZ) of a field player of <paramref name="team"/> with <paramref name="role"/>
    /// (<see cref="MobStore.Role"/>; beyond the ten, a second player of a role stands 2 m behind the first, a
    /// third 4 m, …), the team <paramref name="kicking"/> off or not (<see cref="SoccerFormation.KickOff"/>).
    /// </summary>
    public static Vector2 KickOffSpot(PlayingField field, int team, int role, bool kicking)
    {
        int attacks = Attacks(team);
        Vector2 spot = SoccerFormation.KickOff(field, attacks, (SoccerRole)(role % SoccerFormation.Roles), kicking);
        int layer = role / SoccerFormation.Roles;
        return layer == 0 ? spot : spot + MobGoalie.GoalOf(field, attacks).Inward * (2f * layer);
    }

    // Whether team's goalie is kicking the ball (it took it in its zone, MobUtility): its chaser holds off.
    private static bool GoalieHas(MobStore store, int team, int ball)
    {
        for (int g = 0; g < store.Count; g++)
            if (store.Goal[g] == Defends(team) && store.Action[g] == MobAction.Kick && store.KickPumpkin[g] == ball)
                return true;
        return false;
    }

    /// <summary>
    /// Where team <paramref name="team"/>'s chaser <paramref name="i"/> kicks <paramref name="ball"/>
    /// (<see cref="MobStore.KickAim"/>, scene XZ; <see cref="MobStore.KickAimMob"/> whom): at the goal it attacks when the
    /// ball is within <see cref="SoccerSettings.ShootRange"/> of its line's middle (<see cref="ShotBehind"/> behind it);
    /// else to the nearest team-mate at least <see cref="AheadMeters"/> nearer that goal and
    /// <see cref="MobKindSettings.KickOpponentMinMeters"/> … <see cref="MobKindSettings.KickOpponentMaxMeters"/> from
    /// the ball, landing <see cref="MobKindSettings.KickPassShort"/> in front of it; else upfield,
    /// <see cref="MobKindSettings.KickPuntMeters"/> toward that goal, inside the lines. (Task 3 replaces this.)
    /// </summary>
    public static void Aim(MobStore store, int i, MobKindSettings kind, in KickablePumpkin ball, PlayingField field, Vector2 offset,
        int team, SoccerSettings settings)
    {
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(field, Attacks(team));
        Vector2 at = ball.Position + offset, forward = -inward;
        store.KickAimMob[i] = PumpkinKicks.NoHitter;
        store.KickAimIndex[i] = -1;
        if (at.DistanceTo(line) <= settings.ShootRange)
        {
            store.KickAim[i] = line + forward * ShotBehind - offset;
            return;
        }
        float near = MathF.Min(kind.KickOpponentMinMeters, kind.KickOpponentMaxMeters), far = MathF.Max(kind.KickOpponentMinMeters, kind.KickOpponentMaxMeters);
        int mate = -1;
        float best = float.PositiveInfinity;
        for (int j = 0; j < store.Count; j++)
        {
            if (j == i || store.Role[j] < 0 || TeamOf(store.Kind[j]) != team)
                continue;
            Vector2 to = store.Position[j] - ball.Position;
            float squared = to.LengthSquared();
            if (to.Dot(forward) >= AheadMeters && squared >= near * near && squared <= far * far && squared < best)
            {
                best = squared;
                mate = j;
            }
        }
        if (mate >= 0)
        {
            Vector2 to = store.Position[mate] - ball.Position;
            float distance = MathF.Sqrt(best);
            store.KickAimMob[i] = store.Id[mate];
            store.KickAimIndex[i] = mate;
            store.KickAim[i] = ball.Position + to * (MathF.Max(0f, distance - MathF.Max(0f, kind.KickPassShort)) / MathF.Max(distance, 1e-4f));
            return;
        }
        store.KickAim[i] = field.Nearest(at + forward * MathF.Max(0f, kind.KickPuntMeters), -PuntMargin) - offset;
    }

    /// <summary>
    /// One step of field player <paramref name="i"/> going to its spot (<see cref="MobAction.Play"/>,
    /// <see cref="MobStore.Spot"/>): at a jog, at a run when farther than <see cref="SoccerSettings.FarMeters"/> (or
    /// chasing a ball in the air, or pressing), slowing near it, stopping within <see cref="SoccerSettings.StopMeters"/>
    /// and starting again only beyond <see cref="SoccerSettings.StartMeters"/> (<see cref="MobStore.Left"/> 1 while it
    /// stands settled); pushed off team-mates within <see cref="SoccerSettings.SeparationMeters"/>. Only its team's chaser
    /// (after a ball in the air) may step out of the field: anyone else's step is cut at the lines, and one already
    /// outside walks straight back to its spot (inside). Its heading turns at
    /// <see cref="SoccerSettings.TurnRateDegrees"/> toward the ball (so it steps sideways and backwards), or, running
    /// far, toward where it runs. False without a field: it has nowhere to go.
    /// </summary>
    public static bool Move(MobStore store, int i, in MobSenses senses, float dt)
    {
        if (senses.Field is not PlayingField field)
            return false;
        SoccerMatch match = store.Soccer;
        SoccerSettings settings = match.Settings;
        Vector2 offset = senses.WorldOffset, at = store.Position[i] + offset;
        Vector2 to = store.Spot[i] - at;
        float distance = to.Length();
        int team = TeamOf(store.Kind[i]);
        bool hurry = team >= 0 && (store.Id[i] == match.Chaser[team] || store.Id[i] == match.Presser[team]);
        if (store.Left[i] > 0f ? distance > settings.StartMeters : distance < settings.StopMeters)
            store.Left[i] = store.Left[i] > 0f ? 0f : 1f;
        Vector2 step = Vector2.Zero;
        bool far = false;
        if (store.Left[i] == 0f && distance > 1e-4f)
        {
            far = distance > settings.FarMeters;
            float speed = MathF.Max(0f, hurry || far ? settings.RunSpeed : settings.JogSpeed);
            float slow = settings.SlowMeters > 0f ? Math.Clamp(distance / settings.SlowMeters, MinSlowShare, 1f) : 1f;
            step = to / distance * MathF.Min(speed * slow * dt, distance);
        }
        bool chasing = team >= 0 && store.Id[i] == match.Chaser[team];
        bool inside = field.Contains(at);
        if (inside || chasing)
            step += Separation(store, i, settings) * dt;
        // Only the chaser may leave the field after the ball: anyone else's step is cut at the lines (sliding
        // along them), and one outside (knocked out, or no longer chasing) walks straight back to its spot.
        if (inside && !chasing && !field.Contains(at + step))
            step = field.Nearest(at + step) - at;
        store.Desired[i] = step;

        Vector2 look = far && step != Vector2.Zero ? step
            : match.BallId != int.MinValue ? match.Ball - at
            : -MobGoalie.GoalOf(field, team >= 0 ? Attacks(team) : 0).Inward;
        store.TargetHeading[i] = MobBrain.HeadingTo(look, store.Heading[i]);
        store.Heading[i] = MobBrain.TurnToward(store.Heading[i], store.TargetHeading[i], Mathf.DegToRad(MathF.Max(0f, settings.TurnRateDegrees)) * dt);
        return true;
    }

    /// <summary>Near its spot a player slows to no less than this share of its speed, so it gets there.</summary>
    public const float MinSlowShare = 0.25f;

    // The push (m/s) off the team-mates within SeparationMeters: each away from it by how near it is, at most SeparationSpeed in all.
    private static Vector2 Separation(MobStore store, int i, SoccerSettings settings)
    {
        float reach = settings.SeparationMeters;
        if (!(reach > 0f) || !(settings.SeparationSpeed > 0f))
            return Vector2.Zero;
        Vector2 push = Vector2.Zero;
        for (int j = 0; j < store.Count; j++)
        {
            if (j == i || store.Role[j] < 0 || store.Kind[j] != store.Kind[i])
                continue;
            Vector2 off = store.Position[i] - store.Position[j];
            float squared = off.LengthSquared();
            if (squared >= reach * reach)
                continue;
            float distance = MathF.Sqrt(squared);
            // Two on the very same spot: apart by their ids, so they don't stay stuck.
            Vector2 away = distance > 1e-4f ? off / distance : MobBrain.Forward(store.Id[i] * 2.39996f);
            push += away * (1f - distance / reach);
        }
        return push.LimitLength(1f) * settings.SeparationSpeed;
    }
}
