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
    Restart,
}

/// <summary>
/// Which team has the ball (docs/soccer.md, task 2): the team whose player touched it last (a kick, the
/// goalie's included), once that touch has stood for <see cref="SoccerSettings.PossessionGrace"/>; the player's
/// hit (Death in <c>--spectator</c>, in no team) makes it nobody's the same way. A ball nobody touched for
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
    public SoccerRestartState Restart = new();
    public int HumanId = PumpkinKicks.NoHitter;
    public SoccerHumanInput HumanInput;
    // Assisted previews use world XZ, like SoccerKickPlan, so floating-origin shifts cannot move them.
    public int HumanPassReceiver = PumpkinKicks.NoHitter;
    public SoccerKickPlan HumanPassPlan;
    /// <summary>Timed shot target in world XYZ, locked on release.</summary>
    public Vector3? HumanShotAim;
    /// <summary>Goal-plane half-span, updated while aiming and locked from the ball's release position.</summary>
    public float HumanShotRadius;
    public float HumanCallLeft;
    public bool HumanCallPending;
    /// <summary>How long (s) the human has held LMB for the kick it charges: let go within <see cref="SoccerSettings.TapPassSeconds"/>, it passes.</summary>
    public float HumanHeld;
    /// <summary>Match diagnostics: slide attempts and contacts, reset with the match.</summary>
    public int Slides, SlideBodyHits, SlideBallHits, KickBodyHits, Headers, KeeperCatches, Steals;
    /// <summary>Where (scene space, at the ball) the last steal happened (<see cref="Steals"/> counts them: <see cref="Mobs"/> tells the new ones to the sounds).</summary>
    public Vector3 StealAt;
    /// <summary>Match diagnostics: passes and completed passes per team (<see cref="SoccerPassCount"/>), reset with the match.</summary>
    public readonly SoccerPassCount Passes = new();
    /// <summary>Goals scored by each team (index <see cref="SoccerTeams.TeamOf"/>), own goals counting for the other.</summary>
    public readonly int[] Score = new int[SoccerTeams.Count];
    /// <summary>The team taking the kick-off, the seconds since it was called, and whether it may be taken (everyone in place, or the timeout).</summary>
    public int KickingTeam;
    public float KickOffClock;
    public bool KickOffReady;
    /// <summary>Seconds since the last goal (<see cref="SoccerCelebration"/>: the players' celebrations run on it); infinity: none this match.</summary>
    public float SinceGoal = float.PositiveInfinity;
    public SoccerPossession Possession = SoccerPossession.None;
    /// <summary>Per team, the field player going for the ball and the one pressing it (mob <see cref="MobStore.Id"/>s; <see cref="PumpkinKicks.NoHitter"/>: none).</summary>
    public readonly int[] Chaser = new int[SoccerTeams.Count], Presser = new int[SoccerTeams.Count];
    /// <summary>The ball as last seen (world XZ) and its id (<see cref="int.MinValue"/>: none yet); the ball that scored (<see cref="ScoredBall"/>: it glows while the ghost brings the same ball back) doesn't count for the kick-off until it is set down.</summary>
    public Vector2 Ball;
    public int BallId = int.MinValue, ScoredBall = int.MinValue;
    /// <summary>Seconds until the team brain picks the chasers and spots anew (<see cref="SoccerSettings.ThinkSeconds"/>).</summary>
    public float Thinking;
    /// <summary>
    /// The dribbler (<see cref="SoccerDribble"/>; a mob id, <see cref="PumpkinKicks.NoHitter"/>: nobody), the ball it
    /// dribbles (id), the ball's last hitter when it took it, the way it runs with the ball (<see cref="DribbleDir"/>, unit
    /// XZ: its touches go that way and the assist pulls the ball in front of it that way), the way it wants to go
    /// (<see cref="DribbleHeading"/>, its last decision), the seconds to its next touch and decision, and the ball's
    /// body contacts seen (<see cref="KickablePumpkin.Touches"/>): a new one by someone else takes the ball off it.
    /// </summary>
    public int Dribbler = PumpkinKicks.NoHitter, DribbleBall = int.MinValue, DribbleHitter = PumpkinKicks.NoHitter, SeenTouches;
    public Vector2 DribbleDir, DribbleHeading;
    public float DecideClock;

    /// <summary>
    /// The goalie holding the ball in its hands (<see cref="MobGoalie"/>, a mob id; <see cref="PumpkinKicks.NoHitter"/>:
    /// nobody), the ball it holds (id) and the seconds it has held it. While held the ball is carried (<see cref="Pumpkins"/>):
    /// no body, unseen by the players, so nobody can kick, tackle, head or dribble it, and it can't go out or score.
    /// </summary>
    public int Keeper = PumpkinKicks.NoHitter, KeeperBall = int.MinValue;
    public float KeeperHeld;

    /// <summary>Nobody dribbles any more.</summary>
    public void EndDribble() => Dribbler = PumpkinKicks.NoHitter;

    /// <summary>
    /// Nobody dribbles, and nothing of the last dribble is left (its ball, the hitter it was taken from): a restart, a
    /// kick-off or a new match starts from a free ball (<see cref="SoccerRestart.Start"/>, <see cref="KickOff"/>).
    /// </summary>
    public void ForgetDribble()
    {
        EndDribble();
        DribbleBall = int.MinValue;
        DribbleHitter = PumpkinKicks.NoHitter;
    }

    /// <summary>Goalie <paramref name="keeper"/> (a mob id) caught ball <paramref name="ball"/>: it holds it from now; nobody chases or dribbles it.</summary>
    public void Hold(int keeper, int ball)
    {
        Keeper = keeper;
        KeeperBall = ball;
        KeeperHeld = 0f;
        KeeperCatches++;
        EndDribble();
        Chaser.AsSpan().Fill(PumpkinKicks.NoHitter);
        Presser.AsSpan().Fill(PumpkinKicks.NoHitter);
        Thinking = 0f; // the shape moves up at once
    }

    /// <summary>No goalie holds the ball any more (punted or dropped).</summary>
    public void EndHold()
    {
        Keeper = PumpkinKicks.NoHitter;
        KeeperBall = int.MinValue;
        KeeperHeld = 0f;
    }

    /// <summary>
    /// The game's first kick-off (a launch or a restart from the kids' menu) is the human's team's: its figure stands on
    /// the ball (<see cref="SoccerTeams.HumanKickOffSpot"/>) and the match waits for its kick. Cleared by any
    /// <see cref="KickOff"/> call (so a kick-off after a goal keeps the usual rule); <see cref="Mobs"/> sets it after the fill.
    /// </summary>
    public bool HumanStart;

    public SoccerMatch() => Reset();

    /// <summary>A new match: the first kick-off, nobody's ball.</summary>
    public void Reset()
    {
        Restart.Clear(); // all of it: a poof, a walk or a taker left over from the last match is no part of this one
        SeenTouches = 0; // the balls' touches start from 0 too (Pumpkins.ResetMatch)
        HumanId = PumpkinKicks.NoHitter;
        HumanPassReceiver = PumpkinKicks.NoHitter;
        HumanShotAim = null;
        HumanInput = default;
        HumanHeld = 0f;
        HumanCallLeft = 0f;
        HumanCallPending = false;
        Slides = SlideBodyHits = SlideBallHits = KickBodyHits = Headers = KeeperCatches = Steals = 0;
        Passes.Reset();
        EndHold();
        Array.Clear(Score);
        Possession = SoccerPossession.None;
        Ball = Vector2.Zero;
        BallId = ScoredBall = int.MinValue;
        SinceGoal = float.PositiveInfinity;
        KickOff(FirstKickOff);
    }

    /// <summary>Calls a kick-off for <paramref name="team"/>: everyone lines up, nobody chases until it may be taken.</summary>
    public void KickOff(int team)
    {
        Phase = SoccerPhase.KickOff;
        HumanStart = false;
        KickingTeam = team;
        KickOffClock = 0f;
        KickOffReady = false;
        Chaser.AsSpan().Fill(PumpkinKicks.NoHitter);
        Presser.AsSpan().Fill(PumpkinKicks.NoHitter);
        Thinking = 0f;
        ForgetDribble();
    }

    /// <summary>
    /// A goal into goal <paramref name="goal"/>: the team defending it (<see cref="SoccerTeams.Defends"/>) kicks off. Everyone
    /// runs to its kick-off spot while the ghost brings the ball; play starts once it is down (<see cref="BallDropped"/>).
    /// </summary>
    public void Scored(int goal)
    {
        Score[1 - goal]++; // team t defends goal t: the other team scored
        ScoredBall = BallId;
        KickOff(goal);
    }

    /// <summary>The ghost set the scored ball down on the centre spot: play on at once, whoever gets there.</summary>
    public void BallDropped()
    {
        if (Phase != SoccerPhase.KickOff)
            return;
        Phase = SoccerPhase.Play;
        KickOffReady = true;
        Thinking = 0f;
    }
}

/// <summary>
/// The team brain (docs/soccer.md, task 2): the skeletons and the zombies play as two teams of ten field players
/// (each with its <see cref="SoccerRole"/>, <see cref="MobStore.Role"/>) and a goalie (<see cref="MobGoalie"/>,
/// unchanged). Team <c>t</c> is the kind keeping goal <c>t</c> (<see cref="MobGoalie.Keepers"/>): it defends that
/// goal and attacks the other. Each step (<see cref="Step"/>, after the brain's): possession
/// (<see cref="SoccerPossession"/>), the kick-off; every <see cref="SoccerSettings.ThinkSeconds"/> the home spots
/// (<see cref="SoccerFormation.Home"/>, or the kick-off spots) and per team one chaser, the one that reaches the
/// ball first (<see cref="ChooseChaser"/>, with hysteresis), and defending a presser; then each field player is
/// set to its job: the chaser dribbles, passes or shoots (<see cref="SoccerPlay.Decide"/>; a goalie
/// clearing it in its zone keeps it from its team's chaser), the others go to their spots (<see cref="MobAction.Play"/>,
/// <see cref="Move"/>), facing the ball: home spots, but with the ball its midfielders and forwards go to support spots
/// offering a pass (<see cref="SoccerSupport"/>). Plain static functions over the store; nothing allocated per step.
/// The ball remains a rigid body; a dribbler keeps it in front with a spring (<see cref="SoccerDribble.Assist"/>).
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
    /// <summary>A kick-off ends once the ball moves faster than this (m/s), touched or not: dribbled off it, it isn't hit.</summary>
    public const float KickOffMoveSpeed = 0.3f;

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
        match.HumanCallLeft = MathF.Max(0f, match.HumanCallLeft - dt);
        if (match.HumanCallLeft <= 0f || match.Dribbler == match.HumanId)
        {
            match.HumanCallLeft = 0f;
            match.HumanCallPending = false;
        }
        Vector2 offset = senses.WorldOffset;
        ReadOnlySpan<KickablePumpkin> balls = senses.BallSpan;
        // A ball a goalie holds is out of the players' reach (also as last seen, before the catch hid it).
        bool hasBall = balls.Length > 0 && (!match.Restart.Active || match.Restart.Delivered) && balls[0].Id != match.KeeperBall;
        KickablePumpkin ball = hasBall ? balls[0] : default;
        if (hasBall)
        {
            match.Ball = ball.Position + offset;
            match.BallId = ball.Id;
            match.Possession.Update(ball, TeamOfMob(store, ball.LastHitter), dt, settings.PossessionGrace, settings.LooseSeconds);
        }
        // The kick-off ends with the first touch of the ball (whoever's: the player too) or once it moves (a dribble
        // pushes it without a hit); the ball that scored doesn't count while it glows and the ghost brings it back
        // (ScoredBall, cleared once it is set down).
        bool fresh = hasBall && ball.Id != match.ScoredBall;
        if (match.Phase == SoccerPhase.KickOff)
        {
            match.KickOffClock += dt;
            if (fresh && (ball.LastHitter != PumpkinKicks.NoHitter || ball.Velocity.LengthSquared() > KickOffMoveSpeed * KickOffMoveSpeed))
                match.Phase = SoccerPhase.Play;
        }

        // Out of play nobody dribbles: a restart ends any dribble (SoccerRestart.Start), and none survives one, as with no
        // loss check while the restart lasts nothing would ever take the ball off its spring.
        if (!match.Restart.Active) SoccerDribble.Update(store, hasBall, ball, field, offset);
        else if (match.Dribbler != PumpkinKicks.NoHitter) match.ForgetDribble();
        int dribbler = SoccerDribble.IndexOf(store, match.Dribbler);
        // Diagnostics: is the pass under way completed (a goalie holding the ball is unseen: it took it)?
        if (match.Passes.Pending)
        {
            int holder = SoccerDribble.IndexOf(store, match.Keeper);
            if (holder >= 0)
                match.Passes.Took(match.Keeper, TeamOf(store.Kind[holder]));
            else if (balls.Length > 0)
                match.Passes.Watch(balls[0], TeamOfMob(store, balls[0].Toucher), match.Dribbler,
                    dribbler >= 0 ? TeamOf(store.Kind[dribbler]) : -1, match.Restart.Active);
        }
        if (dribbler >= 0)
        {
            match.Possession.Team = match.Possession.Toucher = TeamOf(store.Kind[dribbler]);
            match.Possession.Since = match.Possession.Held = 0f;
        }
        // A goalie holding the ball (it is unseen, so nobody chases it): its team has it, and the shape follows it there.
        int keeper = SoccerDribble.IndexOf(store, match.Keeper);
        if (keeper >= 0)
        {
            match.Ball = MobGoalie.HoldPoint(store, keeper) + offset;
            match.Possession.Team = match.Possession.Toucher = TeamOf(store.Kind[keeper]);
            match.Possession.Since = match.Possession.Held = 0f;
        }
        match.Thinking -= dt;
        if (match.Thinking <= 0f)
        {
            match.Thinking = MathF.Max(0.02f, settings.ThinkSeconds);
            Think(store, kinds, field, offset, match, hasBall, ball, senses.BallDeceleration, senses.BallGravity);
            SoccerSlide.Choose(store, senses);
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
            if (team < 0 || store.Id[i] == match.HumanId || !MobBrain.Overridable(store, i))
                continue; // stunned, in the air, back to the field, or swinging at the ball
            if (match.Restart.Active && match.Restart.Kind != SoccerRestartKind.Centre)
            {
                if (store.Action[i] != MobAction.Play) MobBrain.BeginPlay(store, i);
                if (SoccerRestart.IsTaker(store, i)) store.Spot[i] = match.Restart.Waiting;
                else if (match.Restart.Kind != SoccerRestartKind.Centre) // nobody crowds the taker
                    store.Spot[i] = SoccerRestart.KeepAway(store.Spot[i], match.Restart.Spot, SoccerRestart.Distance(match, team), match.Restart.Inward);
                continue;
            }
            bool chaser = store.Id[i] == match.Chaser[team];
            if (store.Id[i] == match.Dribbler)
            {
                store.Action[i] = MobAction.Dribble;
                continue;
            }
            if (store.Action[i] == MobAction.Dribble)
                SoccerKick.Cancel(store, i);
            if (chaser && hasBall)
            {
                store.Action[i] = MobAction.Chase;
                continue;
            }
            if (store.Action[i] != MobAction.Play)
                MobBrain.BeginPlay(store, i);
            if (store.Id[i] == match.Presser[team] && hasBall)
                store.Spot[i] = field.Nearest(match.Ball + match.Ball.DirectionTo(MobGoalie.GoalOf(field, Defends(team)).Line)
                    * MathF.Max(0f, settings.PressureGap), -InsideMargin);
        }
    }

    // Every field player in place for the kick-off: within `arrive` m of its spot (or stunned, in the air).
    private static bool InPlace(MobStore store, Vector2 offset, float arrive)
    {
        for (int i = 0; i < store.Count; i++)
            if (store.Role[i] >= 0 && MobBrain.Overridable(store, i) && (store.Position[i] + offset).DistanceSquaredTo(store.Spot[i]) > arrive * arrive)
                return false;
        return true;
    }

    // The home (or kick-off) spots, per team its chaser and presser, and the support spots of the team with the ball.
    private static void Think(MobStore store, MobKindSettings[] kinds, PlayingField field, Vector2 offset, SoccerMatch match,
        bool hasBall, in KickablePumpkin ball, float rollDeceleration, float gravity)
    {
        SoccerSettings settings = match.Settings;
        Vector2 ballAt = hasBall ? ball.Position + offset : field.Centre;
        if (!hasBall && match.BallId != int.MinValue)
            ballAt = match.Ball; // carried off by the ghost: where it was last
        if (match.Restart.Active && match.Restart.Kind != SoccerRestartKind.Centre)
            ballAt = match.Restart.Spot; // out of play: everyone takes up its place for the restart
        Span<Vector2> previous = stackalloc Vector2[store.Count];
        store.Spot.AsSpan(0, store.Count).CopyTo(previous);
        for (int i = 0; i < store.Count; i++)
        {
            int team = store.Role[i] >= 0 ? TeamOf(store.Kind[i]) : -1;
            if (team < 0)
                continue;
            var role = (SoccerRole)(store.Role[i] % SoccerFormation.Roles);
            store.Spot[i] = match.Phase == SoccerPhase.KickOff
                ? KickOffSpot(field, team, store.Role[i], team == match.KickingTeam)
                : SoccerFormation.Home(field, Attacks(team), role, ballAt, match.Possession.StanceOf(team), settings);
            if (match.HumanStart && match.Phase == SoccerPhase.KickOff && store.Id[i] == match.HumanId && team == match.KickingTeam)
                store.Spot[i] = HumanKickOffSpot(field, team);
        }
        Span<float> seconds = stackalloc float[store.Count];
        for (int team = 0; team < Count; team++)
        {
            match.Presser[team] = PumpkinKicks.NoHitter;
            // The game's first kick-off with a human playing (HumanStart): it is the human's alone. No NPC takes it,
            // whoever is soonest to the ball and however long the wait (the timeout only lets the human kick):
            // nobody chases until the human touches the ball and play starts.
            bool humanKicksOff = match.HumanStart && match.Phase == SoccerPhase.KickOff
                && SoccerDribble.IndexOf(store, match.HumanId) is int h && h >= 0 && TeamOf(store.Kind[h]) == match.KickingTeam;
            bool open = hasBall && !humanKicksOff && (match.Phase == SoccerPhase.Play || (match.KickOffReady && team == match.KickingTeam))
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
                if (store.Id[i] == match.Dribbler || (store.Action[i] == MobAction.Dribble && MobBrain.Swinging(store, i))
                    || (store.Id[i] == match.Chaser[team] && store.Action[i] == MobAction.Slide))
                    swinging = i;
                // The human counts too: when it is the soonest, its team-mates leave the ball to it.
                if (!MobBrain.Overridable(store, i) && i != swinging)
                    continue;
                MobKindSettings kind = kinds[(int)store.Kind[i]];
                SoccerPlay.Intercept(store.Position[i], MathF.Max(0.1f, settings.RunSpeed) * SoccerHuman.Pace(store, i),
                    ball, rollDeceleration, gravity, settings.ControlReach * store.Scale[i], out seconds[i]);
            }
            float run = MathF.Max(0.1f, kinds[(int)MobGoalie.Keepers[team]].KickRunSpeed);
            int chaser = swinging >= 0 ? swinging : ChooseChaser(seconds, current, settings.ChaserShare, settings.ChaserMeters / run);
            int receiver = SoccerDribble.IndexOf(store, ball.Receiver);
            if (match.Dribbler == PumpkinKicks.NoHitter && receiver >= 0 && TeamOf(store.Kind[receiver]) == team
                && store.Role[receiver] >= 0 && store.Goal[receiver] < 0 && MobBrain.Overridable(store, receiver))
                chaser = receiver;
            match.Chaser[team] = chaser >= 0 ? store.Id[chaser] : PumpkinKicks.NoHitter;
            // The human dribbling: always one opponent attacks it, the one nearest the ball, free to (one down from a slide
            // hands the job on at once, so the dribbler is never left alone); nobody presses.
            if (HumanDribbles(store, out int human) && TeamOf(store.Kind[human]) != team)
            {
                int attacker = AttackerOf(store, ball.Position, team, match.Chaser[team], settings.ChaserMeters);
                match.Chaser[team] = attacker != PumpkinKicks.NoHitter ? attacker : swinging >= 0 ? store.Id[swinging] : PumpkinKicks.NoHitter;
                continue;
            }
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
        // The team with the ball (in play, held by its goalie, or its restart): its midfielders and forwards offer passes.
        int attacking = match.Possession.Team;
        if (settings.SupportSpots && match.Phase != SoccerPhase.KickOff && attacking >= 0
            && (hasBall || match.Keeper != PumpkinKicks.NoHitter || match.Restart.Active))
            Support(store, field, offset, match, attacking, ballAt, previous, rollDeceleration);
    }

    // Team `team`'s support spots (SoccerSupport) round the ball at `ball` (world XZ): forwards first, then midfielders, each
    // kept apart from the spots taken before it (the defenders' home spots, the human where it stands); not the chaser, the
    // dribbler or the human.
    private static void Support(MobStore store, PlayingField field, Vector2 offset, SoccerMatch match, int team, Vector2 ball,
        ReadOnlySpan<Vector2> previous, float rollDeceleration)
    {
        int attacks = Attacks(team);
        Span<Vector2> opponents = stackalloc Vector2[store.Count], defenders = stackalloc Vector2[store.Count], taken = stackalloc Vector2[store.Count];
        int o = 0, d = 0, n = 0;
        for (int i = 0; i < store.Count; i++)
        {
            int t = TeamOf(store.Kind[i]);
            if (t < 0 || (store.Role[i] < 0 && store.Goal[i] < 0))
                continue;
            Vector2 at = store.Position[i] + offset;
            if (t != team)
            {
                opponents[o++] = at;
                if (store.Role[i] >= 0)
                    defenders[d++] = at;
            }
            else if (store.Id[i] == match.HumanId)
                taken[n++] = at;
            else if (store.Role[i] >= 0 && !SoccerSupport.Supports((SoccerRole)(store.Role[i] % SoccerFormation.Roles)))
                taken[n++] = store.Spot[i];
        }
        float last = SoccerSupport.LastDefender(field, attacks, defenders[..d]);
        int human = SoccerDribble.IndexOf(store, match.HumanId);
        bool humanAttack = human >= 0 && match.Dribbler == match.HumanId && TeamOf(store.Kind[human]) == team
            && SoccerFormation.ToTeam(field, attacks, ball).X >= 0.5f;
        foreach (SoccerLine line in (ReadOnlySpan<SoccerLine>)[SoccerLine.Attack, SoccerLine.Midfield])
            for (int i = 0; i < store.Count; i++)
            {
                if (store.Role[i] < 0 || TeamOf(store.Kind[i]) != team || store.Id[i] == match.HumanId
                    || store.Id[i] == match.Chaser[team] || store.Id[i] == match.Dribbler)
                    continue;
                var role = (SoccerRole)(store.Role[i] % SoccerFormation.Roles);
                if (SoccerFormation.LineOf(role) != line)
                    continue;
                if (humanAttack && SoccerSupport.ForwardRun(field, attacks, role, ball, previous[i], opponents[..o], taken[..n],
                    match.Settings, rollDeceleration, out Vector2 run))
                    store.Spot[i] = run;
                else
                    store.Spot[i] = SoccerSupport.Spot(field, attacks, role, ball, store.Spot[i], previous[i], opponents[..o], last,
                        taken[..n], match.Settings, rollDeceleration, out _);
                taken[n++] = store.Spot[i];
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

    /// <summary>Where the human kicking off the game stands (world XZ): by the ball on the centre spot, <see cref="HumanKickOffGap"/> m
    /// toward its own goal.</summary>
    public static Vector2 HumanKickOffSpot(PlayingField field, int team)
        => field.Centre + MobGoalie.GoalOf(field, Attacks(team)).Inward * HumanKickOffGap;

    /// <summary>Clear of the ball (its radius and a figure's, 0.45 m at most): a body overlapping it would shove it off the
    /// spot, which starts play (<see cref="KickOffMoveSpeed"/>). Well within <see cref="SoccerSettings.KickReach"/>.</summary>
    public const float HumanKickOffGap = 1.3f;

    // Whether the human dribbles the ball, and its index.
    private static bool HumanDribbles(MobStore store, out int human)
    {
        human = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
        return human >= 0 && store.Soccer.Dribbler == store.Soccer.HumanId;
    }

    /// <summary>
    /// The one field player of <paramref name="team"/> that attacks the dribbling human, its ball at <paramref name="ball"/>
    /// (scene XZ): of those free to take a job (not stunned, sliding or in the air), the one whose feet are nearest the ball,
    /// from any side; the <paramref name="current"/> attacker (an id) keeps the job unless another is nearer by
    /// <paramref name="keep"/> m. None (<see cref="PumpkinKicks.NoHitter"/>) only with no opposing field player free.
    /// </summary>
    public static int AttackerOf(MobStore store, Vector2 ball, int team, int current = PumpkinKicks.NoHitter, float keep = 0f)
    {
        int best = -1;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < store.Count; i++)
        {
            if (store.Role[i] < 0 || store.Goal[i] >= 0 || TeamOf(store.Kind[i]) != team || !MobBrain.Overridable(store, i))
                continue;
            float distance = store.Position[i].DistanceTo(ball) - (store.Id[i] == current ? MathF.Max(0f, keep) : 0f);
            if (distance < nearest)
            {
                nearest = distance;
                best = i;
            }
        }
        return best >= 0 ? store.Id[best] : PumpkinKicks.NoHitter;
    }

    /// <summary>
    /// Where field player <paramref name="i"/> heads instead of <paramref name="target"/> (world XZ) to leave the human
    /// <paramref name="human"/> room: out of the ring of <see cref="SoccerSettings.HumanRoomMates"/> (team-mates) or
    /// <see cref="SoccerSettings.HumanRoomOpponents"/> (opponents) round it, and a team-mate out of the lane
    /// <see cref="SoccerSettings.HumanLaneMeters"/> long and twice <see cref="SoccerSettings.HumanLaneHalfWidth"/> wide
    /// ahead of its run, sideways. Its own team's chaser, and the opponents' chaser (the one attacking it), keep their way.
    /// </summary>
    public static Vector2 MakeRoom(MobStore store, int i, int human, Vector2 at, Vector2 target, Vector2 offset, out bool moved)
    {
        moved = false;
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        int team = TeamOf(store.Kind[i]);
        if (i == human || team < 0 || store.Id[i] == match.Chaser[team])
            return target;
        bool mate = TeamOf(store.Kind[human]) == team;
        Vector2 h = store.Position[human] + offset;
        float room = MathF.Max(0f, mate ? s.HumanRoomMates : s.HumanRoomOpponents);
        Vector2 away = at - h;
        Vector2 fallback = away.LengthSquared() > 1e-8f ? away.Normalized() : MobBrain.Forward(store.Id[i] * 2.39996f);
        if (away.LengthSquared() < room * room)
        {
            moved = true;
            return SoccerRestart.KeepAway(at, h, room + 0.5f, fallback);
        }
        target = SoccerRestart.KeepAway(target, h, room, fallback);
        Vector2 run = store.Velocity[human];
        if (!mate || run.LengthSquared() < 1f)
            return target;
        Vector2 dir = run.Normalized(), side = new(-dir.Y, dir.X);
        float along = away.Dot(dir), across = away.Dot(side), half = MathF.Max(0f, s.HumanLaneHalfWidth);
        if (along <= 0f || along > s.HumanLaneMeters || MathF.Abs(across) >= half)
            return target;
        moved = true;
        return at + side * ((across >= 0f ? 1f : -1f) * (half + 0.5f - MathF.Abs(across)));
    }

    // Whether team's goalie is clearing the ball (it took it in its zone, MobGoalie.ChooseClearances): its chaser holds off.
    private static bool GoalieHas(MobStore store, int team, int ball)
    {
        for (int g = 0; g < store.Count; g++)
            if (store.Goal[g] == Defends(team) && store.Action[g] == MobAction.Clear && store.KickPumpkin[g] == ball)
                return true;
        return false;
    }

    /// <summary>
    /// One step of field player <paramref name="i"/> going to its spot (<see cref="MobAction.Play"/>,
    /// <see cref="MobStore.Spot"/>): at a jog, at a run when farther than <see cref="SoccerSettings.FarMeters"/> (or
    /// chasing a ball in the air, or pressing), slowing near it, stopping within <see cref="SoccerSettings.StopMeters"/>
    /// and starting again only beyond <see cref="SoccerSettings.StartMeters"/> (<see cref="MobStore.Left"/> 1 while it
    /// stands settled); pushed off team-mates within <see cref="SoccerSettings.SeparationMeters"/>. No wall at the lines: its spots are
    /// inside the field, and one outside it (knocked, pushed, a chase that ended) walks straight back to its spot. Its heading turns at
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
        int team = TeamOf(store.Kind[i]);
        bool hurry = team >= 0 && (store.Id[i] == match.Chaser[team] || store.Id[i] == match.Presser[team]);
        Vector2 target = store.Spot[i];
        // Room for the human: out of its ring, team-mates out of the lane ahead of its run.
        int human = SoccerDribble.IndexOf(store, match.HumanId);
        // The human has a 1.5× pace advantage. Supporting forwards need enough pace to overtake it,
        // rather than perpetually chasing a useful spot that moves away faster than they can run.
        bool supportingRun = settings.SupportSpots && human >= 0 && human != i && match.Phase == SoccerPhase.Play && !match.Restart.Active
            && match.Dribbler == match.HumanId && team == TeamOf(store.Kind[human]) && store.Role[i] >= 0
            && SoccerFormation.LineOf((SoccerRole)(store.Role[i] % SoccerFormation.Roles)) == SoccerLine.Attack
            && SoccerFormation.ToTeam(field, Attacks(team), match.Ball).X >= 0.5f;
        hurry |= supportingRun;
        if (human >= 0 && human != i)
        {
            target = MakeRoom(store, i, human, at, target, offset, out bool clearing);
            hurry |= clearing;
        }
        // At a restart one goes round the ring round the ball's spot to its spot, hurrying out of it when inside.
        if (team >= 0 && match.Restart.Active && match.Restart.Kind != SoccerRestartKind.Centre && !SoccerRestart.IsTaker(store, i))
        {
            target = SoccerRestart.Detour(at, target, match.Restart.Spot, SoccerRestart.Distance(match, team), match.Restart.Inward, out bool inRing);
            hurry |= inRing;
        }
        Vector2 to = target - at;
        float distance = to.Length();
        if (store.Left[i] > 0f ? distance > settings.StartMeters : distance < settings.StopMeters)
            store.Left[i] = store.Left[i] > 0f ? 0f : 1f;
        Vector2 step = Vector2.Zero;
        bool far = false;
        if (store.Left[i] == 0f && distance > 1e-4f)
        {
            far = distance > settings.FarMeters;
            float speed = MathF.Max(0f, hurry || far ? settings.RunSpeed : settings.JogSpeed) * SoccerHuman.Pace(store, i);
            if (supportingRun)
            {
                float ahead = (at - (store.Position[human] + offset)).Dot(-MobGoalie.GoalOf(field, Attacks(team)).Inward);
                float catchUp = ahead < 4f ? 1.5f : 1.15f;
                speed = MathF.Max(speed, settings.RunSpeed * SoccerHuman.Pace(store, human) * catchUp);
            }
            float slow = settings.SlowMeters > 0f ? Math.Clamp(distance / settings.SlowMeters, MinSlowShare, 1f) : 1f;
            step = to / distance * MathF.Min(speed * slow * dt, distance);
        }
        bool chasing = (team >= 0 && store.Id[i] == match.Chaser[team]) || SoccerRestart.IsTaker(store, i);
        bool inside = field.Contains(at);
        if (inside || chasing)
            step += Separation(store, i, settings) * dt;
        // No wall at the lines: every spot lies inside the field, so a player goes there by itself; one outside (knocked
        // out, pushed, or no longer chasing) walks straight back to its spot, without the separation push.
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
