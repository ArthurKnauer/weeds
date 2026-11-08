using System;
using Godot;

namespace Meadow;

/// <summary>
/// The goalies (<see cref="MobStore.Goal"/>): one skeleton and one zombie, each keeping the box in front of
/// its goal (<see cref="Box"/>: <see cref="DepthMin"/> … <see cref="DepthMax"/> m out from the goal line,
/// <see cref="BoxHalfWidth"/> m to either side of its middle), <see cref="Scale"/> times a field player's
/// size and running as fast as they do (<see cref="SpeedFactor"/>, <see cref="MobKindSettings.KickRunSpeed"/>).
/// Guarding (<see cref="MobAction.Guard"/>), it stands where the ball coming at the goal will cross its
/// line (<see cref="Target"/>: a ball's flight or roll predicted on), else between the nearest ball and
/// the goal's middle, else at the middle; it jumps at a ball that will come by too high to block
/// standing (<see cref="ShouldJump"/>), diving sideways toward where it crosses. A ball not in the air
/// within its zone (the box and <see cref="ZoneMargin"/> m round it) it takes before any field player
/// (<see cref="ChooseClearances"/>; its team's chaser holds off) and clears (<see cref="Clear"/>): a led pass to a
/// free defender or midfielder, else a long lob upfield (<see cref="SoccerPlay.Clearance"/>), its run kept in the
/// zone. A slow enough ball reaching its hands in its zone it catches (<see cref="Pumpkins"/>' keeper catch,
/// <see cref="CatchChance"/>), holds (<see cref="Hold"/>) and then punts upfield (<see cref="Punt"/>). Plain static
/// functions over the store and the senses.
/// </summary>
public static class MobGoalie
{
    /// <summary>A goalie's size against a field player's, and its run speed against theirs (<see cref="MobKindSettings.KickRunSpeed"/>; 1.5 was too fast).</summary>
    public const float Scale = 1.125f, SpeedFactor = 1f; // 0.75 times the 1.5 it was (the user's call, 2026-11-05)
    /// <summary>The box (m): from the goal line out, and across from its middle (the goal's half-width and 1 m).</summary>
    public const float DepthMin = 1f, DepthMax = 5f, BoxHalfWidth = 0.5f * GoalLayout.Width + 1f;
    /// <summary>Where it stands to block (m out from the goal line).</summary>
    public const float GuardDepth = 2f;
    /// <summary>A ball this far (m) round the box is the goalie's to kick.</summary>
    public const float ZoneMargin = 2f;
    /// <summary>A ball nearer the goal than this (m) draws the goalie between it and the goal.</summary>
    public const float WatchRadius = 30f;
    /// <summary>A ball counts as coming at the goal faster than this (m/s) toward it, crossing within this of the mouth's sides (m).</summary>
    public const float ThreatSpeed = 1f, ThreatMargin = 3f;
    /// <summary>The jump: how early it jumps (s before the ball reaches it).</summary>
    public const float JumpLead = 0.4f;
    /// <summary>
    /// The hesitation: with a shot more than <see cref="SwayFull"/> s away the goalie sways about where it will cross
    /// (<see cref="SwayOffset"/>) by up to <see cref="SwayWidth"/> m (each shot draws its own phase, rate and width);
    /// the sway shrinks smoothly to none by <see cref="SwaySettle"/> s, so it stands on the true spot well before the jump
    /// (<see cref="JumpLead"/>), and it never uses more than <see cref="SwayShare"/> of its slack time to run.
    /// </summary>
    public const float SwayFull = 2.5f, SwaySettle = 1f, SwayShare = 0.4f;
    /// <summary>The sway's widest swing (m) and the least width of a shot's draw (a share of it).</summary>
    public const float SwayWidth = 1.2f, SwayLeast = 0.5f;
    /// <summary>The sway's range of rates: cycles per second of the shot's time left.</summary>
    public static readonly (float Min, float Max) SwayRate = (0.3f, 0.5f);

    /// <summary>
    /// How far (m, across the goal) a goalie hesitating for a shot <paramref name="seconds"/> away stands off the true spot:
    /// <c>sin(phase + 2π · rate · seconds)</c> times the width (<paramref name="sway"/>: phase, rate, width) and an envelope
    /// that is 1 from <see cref="SwayFull"/> s on and 0 by <see cref="SwaySettle"/> s. Never more than <see cref="SwayShare"/>
    /// of the slack: the metres it could still run (at <paramref name="speed"/>, up to <see cref="JumpLead"/> before the
    /// ball) beyond the <paramref name="distance"/> it has to the true spot, so a goalie that needs its time to get there
    /// doesn't sway, and one that sways can always still make it.
    /// </summary>
    public static float SwayOffset(Vector3 sway, float seconds, float speed, float distance)
    {
        if (!float.IsFinite(seconds) || seconds <= SwaySettle)
            return 0f;
        float x = Math.Clamp((seconds - SwaySettle) / (SwayFull - SwaySettle), 0f, 1f);
        float width = MathF.Min(sway.Z * x * x * (3f - 2f * x), SwayShare * (speed * (seconds - JumpLead) - distance));
        return width <= 0f ? 0f : width * MathF.Sin(sway.X + MathF.Tau * sway.Y * seconds);
    }

    /// <summary>The hesitation's draw for a new shot: phase, rate and width, from the goalie's own stream.</summary>
    public static Vector3 DrawSway(ref uint rng) => new(MobRandom.Range(ref rng, 0f, MathF.Tau),
        MobRandom.Range(ref rng, SwayRate.Min, SwayRate.Max), MobRandom.Range(ref rng, SwayLeast, 1f) * SwayWidth);

    /// <summary>How far (m) under the crossbar the hands' highest reach ends; zero reaches the top of the goal.</summary>
    public const float ReachBelowBar = 0f;

    /// <summary>
    /// The highest the goalie's hands reach (m over its feet, at the jump's top): its body (<paramref name="top"/>
    /// m, size <paramref name="scale"/>), the hands' reach above its head (<see cref="HandsReach"/>) and the jump's
    /// height, which is the part that makes it <see cref="ReachBelowBar"/> under the crossbar (<see cref="GoalLayout.Height"/>).
    /// </summary>
    public static float MaxReach(float top, float scale) => top + HandsReach * scale + JumpHeight(top, scale);

    /// <summary>The jump's height (m): what is left of the way up to <see cref="ReachBelowBar"/> under the crossbar above the standing hands.</summary>
    public static float JumpHeight(float top, float scale) => MathF.Max(0f, GoalLayout.Height - ReachBelowBar - top - HandsReach * scale);

    /// <summary>The take-off speed up (m/s) that jumps <see cref="JumpHeight"/> under the mobs' gravity.</summary>
    public static float JumpSpeed(float top, float scale, float dt = 0f)
    {
        float height = JumpHeight(top, scale);
        // Fly applies gravity before moving: compensate its step so the actual apex also reaches the bar.
        return height > 0f ? MathF.Sqrt(2f * MobBrain.Gravity * height) + 0.5f * MobBrain.Gravity * dt : 0f;
    }
    /// <summary>Which kind keeps which goal (0 the one ahead, 1 behind).</summary>
    public static readonly MobKind[] Keepers = [MobKind.Skeleton, MobKind.Zombie];

    /// <summary>Goal <paramref name="goal"/>'s line middle (world XZ) and the way into the field from it (unit): 0 the goal ahead, 1 behind (<see cref="GoalLayout.Field"/>).</summary>
    public static (Vector2 Line, Vector2 Inward) GoalOf(PlayingField field, int goal)
    {
        Vector2 along = field.Along;
        return goal == 0 ? (field.Centre + along * (0.5f * field.Length), -along) : (field.Centre - along * (0.5f * field.Length), along);
    }

    /// <summary>The unit vector along goal <paramref name="goal"/>'s line (world XZ), the direction <see cref="At"/>'s <c>across</c> grows in.</summary>
    public static Vector2 GoalSide(PlayingField field, int goal)
    {
        Vector2 inward = GoalOf(field, goal).Inward;
        return new Vector2(-inward.Y, inward.X);
    }

    /// <summary>A point given by <paramref name="depth"/> out from goal <paramref name="goal"/>'s line and <paramref name="across"/> along it (world XZ).</summary>
    public static Vector2 At(PlayingField field, int goal, float depth, float across)
    {
        (Vector2 line, Vector2 inward) = GoalOf(field, goal);
        return line + inward * depth + new Vector2(-inward.Y, inward.X) * across;
    }

    /// <summary>Where <paramref name="world"/> (XZ) lies from goal <paramref name="goal"/>: its depth out from the line and across from its middle.</summary>
    public static (float Depth, float Across) Local(PlayingField field, int goal, Vector2 world)
    {
        (Vector2 line, Vector2 inward) = GoalOf(field, goal);
        Vector2 d = world - line;
        return (d.Dot(inward), d.Dot(new Vector2(-inward.Y, inward.X)));
    }

    /// <summary>Its home: the middle of the box's guarding line (world XZ).</summary>
    public static Vector2 Home(PlayingField field, int goal) => At(field, goal, GuardDepth, 0f);

    /// <summary><paramref name="world"/> (XZ) kept in goal <paramref name="goal"/>'s box widened by <paramref name="margin"/> m.</summary>
    public static Vector2 Box(PlayingField field, int goal, Vector2 world, float margin = 0f)
    {
        (float depth, float across) = Local(field, goal, world);
        return At(field, goal, Math.Clamp(depth, DepthMin - margin, DepthMax + margin),
            Math.Clamp(across, -BoxHalfWidth - margin, BoxHalfWidth + margin));
    }

    /// <summary>Whether a ball at <paramref name="world"/> (XZ) is in goal <paramref name="goal"/>'s zone: the box and <see cref="ZoneMargin"/> round it.</summary>
    public static bool InZone(PlayingField field, int goal, Vector2 world)
    {
        (float depth, float across) = Local(field, goal, world);
        return depth >= DepthMin - ZoneMargin && depth <= DepthMax + ZoneMargin && MathF.Abs(across) <= BoxHalfWidth + ZoneMargin;
    }

    /// <summary>
    /// Where the goalie of goal <paramref name="goal"/> stands (world XZ) for <paramref name="balls"/> (scene
    /// XZ, plus <paramref name="worldOffset"/>): the soonest ball coming at the goal (<see cref="ThreatSpeed"/>,
    /// its line within <see cref="ThreatMargin"/> of the mouth) where it crosses the guarding line; else on the
    /// line from the goal's middle to the nearest ball within <see cref="WatchRadius"/>; else home. Also that
    /// ball's index (−1 none) and, for a ball coming at it, the seconds until it gets there (else infinity).
    /// </summary>
    public static Vector2 Target(PlayingField field, int goal, ReadOnlySpan<KickablePumpkin> balls, Vector2 worldOffset,
        out int ball, out float seconds)
    {
        ball = -1;
        seconds = float.PositiveInfinity;
        float acrossAt = 0f;
        (Vector2 line, Vector2 inward) = GoalOf(field, goal);
        Vector2 side = new(-inward.Y, inward.X);
        for (int p = 0; p < balls.Length; p++)
        {
            Vector2 d = balls[p].Position + worldOffset - line;
            float depth = d.Dot(inward), closing = -balls[p].Velocity.Dot(inward);
            if (closing <= ThreatSpeed || depth < 0f)
                continue;
            float t = MathF.Max(0f, depth - GuardDepth) / closing;
            float across = d.Dot(side) + balls[p].Velocity.Dot(side) * t;
            if (MathF.Abs(across) > 0.5f * GoalLayout.Width + ThreatMargin || t >= seconds)
                continue;
            ball = p;
            seconds = t;
            acrossAt = across;
        }
        if (ball >= 0)
            return At(field, goal, GuardDepth, Math.Clamp(acrossAt, -BoxHalfWidth, BoxHalfWidth));
        float nearest = WatchRadius * WatchRadius;
        for (int p = 0; p < balls.Length; p++)
        {
            float squared = (balls[p].Position + worldOffset - line).LengthSquared();
            if (squared < nearest)
            {
                nearest = squared;
                ball = p;
            }
        }
        if (ball < 0)
            return Home(field, goal);
        (float ballDepth, float ballAcross) = Local(field, goal, balls[ball].Position + worldOffset);
        // On the line from the goal's middle to the ball, at the guarding depth (or the ball's, if nearer).
        float share = GuardDepth / MathF.Max(ballDepth, GuardDepth);
        return At(field, goal, GuardDepth, Math.Clamp(ballAcross * share, -BoxHalfWidth, BoxHalfWidth));
    }

    /// <summary>
    /// Whether a goalie standing (top <paramref name="top"/> m over its feet, size <paramref name="scale"/>) should
    /// jump now for <paramref name="ball"/>, which reaches it in <paramref name="seconds"/>: soon
    /// (<see cref="JumpLead"/>), and its bottom then above the goalie's middle but under the crossbar (falling
    /// under <paramref name="gravity"/> m/s²). It tries even for a ball beyond <see cref="MaxReach"/> or far to the
    /// side, diving as near as it gets: a goalie never stands by.
    /// </summary>
    public static bool ShouldJump(in KickablePumpkin ball, float seconds, float top, float gravity)
    {
        if (!(seconds <= JumpLead)) return false;
        float height = ball.Height + ball.RiseSpeed * seconds - 0.5f * gravity * seconds * seconds;
        return height > 0.5f * top && height < GoalLayout.Height + PumpkinKicks.Radius;
    }

    /// <summary>
    /// One step of goalie <paramref name="i"/> guarding (<see cref="MobAction.Guard"/>): to its
    /// <see cref="Target"/> at its run speed, facing the ball it watches (else the field centre), jumping
    /// when <see cref="ShouldJump"/> says so, or flying on with its jump (<paramref name="lifted"/>: last
    /// step's lift). Its step stays in the box.
    /// </summary>
    public static void Guard(MobStore store, int i, MobKindSettings kind, in MobSenses senses, float lifted, float dt)
    {
        if (senses.Field is not PlayingField field)
            return;
        int goal = store.Goal[i];
        Vector2 offset = senses.WorldOffset, at = store.Position[i];
        ReadOnlySpan<KickablePumpkin> balls = senses.BallSpan;
        Vector2 target = Target(field, goal, balls, offset, out int ball, out float seconds) - offset;
        float speed = MathF.Max(0f, kind.KickRunSpeed) * SpeedFactor;
        if (ball >= 0 && float.IsFinite(seconds))
        {
            // Hesitate while the shot is far off: sway across the true spot (stateless in the ball's time left).
            if (store.SwayBall[i] != balls[ball].Id)
            {
                store.SwayBall[i] = balls[ball].Id;
                store.Sway[i] = DrawSway(ref store.Rng[i]);
            }
            Vector2 side = GoalSide(field, goal);
            float sway = SwayOffset(store.Sway[i], seconds, speed, target.DistanceTo(at));
            if (sway != 0f)
                target = Box(field, goal, target + offset + side * sway) - offset;
        }
        else
            store.SwayBall[i] = -1;
        Vector2 look = ball >= 0 ? balls[ball].Position - at : field.Centre - offset - at;
        store.TargetHeading[i] = MobBrain.HeadingTo(look, store.Heading[i]);
        store.Heading[i] = MobBrain.TurnToward(store.Heading[i], store.TargetHeading[i], Mathf.DegToRad(SoccerKick.TurnRateDegrees) * dt);
        if (store.Flight[i] != Vector3.Zero)
        {
            MobBrain.Fly(store, i, lifted, dt);
            Keep(store, i, field, offset, 0f);
            return;
        }
        Vector2 to = target - at;
        float distance = to.Length();
        if (ball >= 0 && float.IsFinite(seconds) && lifted == 0f
            && ShouldJump(balls[ball], seconds, kind.Height * store.Scale[i], senses.BallGravity > 0f ? senses.BallGravity : 9.8f))
        {
            // A dive: up, and sideways toward where the ball crosses, as far as it gets there in the air.
            float jump = JumpSpeed(kind.Height * store.Scale[i], store.Scale[i], dt);
            float airtime = 2f * jump / MobBrain.Gravity;
            Vector2 dive = distance > 1e-4f ? to / distance * MathF.Min(speed, distance / airtime) : Vector2.Zero;
            store.Flight[i] = new Vector3(dive.X, jump, dive.Y);
            store.Desired[i] = dive * dt;
            Keep(store, i, field, offset, 0f);
            return;
        }
        if (distance > 1e-3f)
            store.Desired[i] = to / distance * MathF.Min(speed * dt, distance);
        Keep(store, i, field, offset, 0f);
    }

    /// <summary>
    /// Cuts goalie <paramref name="i"/>'s step (<see cref="MobStore.Desired"/>) so it stays in its box widened
    /// by <paramref name="margin"/> m: a step that would leave it ends on the box's edge, and one outside it (a
    /// knock-back) heads for the edge no faster than it stepped.
    /// </summary>
    public static void Keep(MobStore store, int i, PlayingField field, Vector2 worldOffset, float margin)
    {
        Vector2 at = store.Position[i] + worldOffset, step = store.Desired[i];
        Vector2 kept = Box(field, store.Goal[i], at + step, margin);
        if (kept == at + step)
            return;
        Vector2 to = kept - at;
        float length = MathF.Max(step.Length(), 1e-3f), distance = to.Length();
        store.Desired[i] = distance > length ? to / distance * length : to;
    }

    /// <summary>Goalies take a low ball in their own zone; nobody clears outside it.</summary>
    public static void ChooseClearances(MobStore store, in MobSenses senses)
    {
        if (senses.Field is not PlayingField field || store.Soccer.Restart.Active)
            return;
        for (int i = 0; i < store.Count; i++)
        {
            if (store.Goal[i] < 0 || !MobBrain.Overridable(store, i))
                continue;
            KickablePumpkin? nearest = null;
            float best = float.PositiveInfinity;
            int dribbler = SoccerDribble.IndexOf(store, store.Soccer.Dribbler);
            foreach (KickablePumpkin ball in senses.BallSpan)
            {
                // A ball its own side dribbles is not the goalie's to clear: the dribbler keeps it.
                if (ball.Id == store.Soccer.DribbleBall && SoccerDribble.Mates(store, dribbler, i))
                    continue;
                float distance = ball.Position.DistanceSquaredTo(store.Position[i]);
                if (ball.State != PumpkinState.Flying && InZone(field, store.Goal[i], ball.Position + senses.WorldOffset) && distance < best)
                {
                    nearest = ball;
                    best = distance;
                }
            }
            if (nearest is KickablePumpkin take)
            {
                if (store.Action[i] != MobAction.Clear || store.KickPumpkin[i] != take.Id)
                {
                    SoccerKick.Cancel(store, i);
                    store.Action[i] = MobAction.Clear;
                    store.KickPumpkin[i] = take.Id;
                }
            }
            else if (store.Action[i] == MobAction.Clear)
            {
                SoccerKick.Cancel(store, i);
                store.Action[i] = MobAction.Guard;
            }
        }
    }

    /// <summary>A clearance on the run: approach, charge a led pass or lob upfield, swing and resume guarding.</summary>
    public static bool Clear(MobStore store, int i, MobKindSettings kind, in MobSenses senses, float dt,
        System.Collections.Generic.List<MobEvent>? events)
    {
        if (senses.Field is not PlayingField field)
            return false;
        KickablePumpkin? found = null;
        foreach (KickablePumpkin b in senses.BallSpan)
            if (b.Id == store.KickPumpkin[i])
                found = b;
        if (found is not KickablePumpkin ball)
            return false;
        SoccerSettings s = store.Soccer.Settings;
        if (!MobBrain.Swinging(store, i) && (ball.State == PumpkinState.Flying || !InZone(field, store.Goal[i], ball.Position + senses.WorldOffset)))
            return false;
        Vector2 look = ball.Position - store.Position[i];
        float distance = look.Length();
        float reach = s.ControlReach * store.Scale[i];
        store.Desired[i] = distance > 0.65f * reach ? look.Normalized() * MathF.Min(kind.KickRunSpeed * SpeedFactor * dt, distance - 0.65f * reach) : Vector2.Zero;
        if (store.KickKind[i] == SoccerKickKind.None && !MobBrain.Swinging(store, i))
        {
            store.Heading[i] = MobBrain.TurnToward(store.Heading[i], MobBrain.HeadingTo(look, store.Heading[i]), Mathf.DegToRad(SoccerKick.TurnRateDegrees) * dt);
            if (distance <= reach)
            {
                Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
                Span<int> ids = stackalloc int[store.Count];
                SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, ball.Position,
                    -GoalOf(field, SoccerTeams.Attacks(store.Goal[i])).Inward, store.Goal[i], true, mates, ids, opponents);
                SoccerKickPlan plan = SoccerPlay.Clearance(situation, s, ref store.Rng[i]);
                SoccerKick.Plan(store, i, plan, plan.Receiver >= 0 ? ids[plan.Receiver] : PumpkinKicks.NoHitter, ball.Position, senses.WorldOffset, s);
            }
        }
        SoccerKickStep step = SoccerKick.Step(store, i, ball.Id, ball.Position, ball.Height <= PumpkinKicks.KickHeight, reach, s, dt, events);
        Keep(store, i, field, senses.WorldOffset, ZoneMargin);
        return step != SoccerKickStep.GaveUp && !(step == SoccerKickStep.Over && distance <= reach);
    }

    /// <summary>How far (m, times its size) the goalie's hands reach round its body and above its head.</summary>
    public const float HandsReach = 0.8f;
    /// <summary>A goalie that hasn't punted this long (s) after its hold ends drops the ball (a safety net: the punt always lands).</summary>
    public const float PuntGiveUpSeconds = 4f;

    /// <summary>
    /// The chance (0 … 1) a goalie catches a ball reaching its hands at <paramref name="speed"/> (m/s): sure up to
    /// <see cref="SoccerSettings.KeeperCatchSure"/>, falling linearly to none at <see cref="SoccerSettings.KeeperCatchMax"/>.
    /// </summary>
    public static float CatchChance(float speed, SoccerSettings s)
    {
        float sure = MathF.Max(0f, s.KeeperCatchSure), max = MathF.Max(sure, s.KeeperCatchMax);
        if (speed <= sure)
            return 1f;
        return speed >= max ? 0f : (max - speed) / (max - sure);
    }

    /// <summary>
    /// The goalie's hands' zone round <paramref name="body"/> (its size <paramref name="scale"/>): an upright capsule
    /// <see cref="HandsReach"/> wider than the body and reaching that far above its head, from its feet. Its radius, and
    /// the bottom and top of the capsule's axis (scene heights).
    /// </summary>
    public static (float Radius, float AxisBottom, float AxisTop) Hands(in MobBody body, float scale)
    {
        float radius = body.Radius + HandsReach * scale, top = body.Top + HandsReach * scale;
        float axisBottom = body.Bottom + radius;
        return (radius, axisBottom, MathF.Max(axisBottom, top - radius));
    }

    /// <summary>Whether a ball (its centre <paramref name="ball"/>, scene) touches the hands' zone round <paramref name="body"/> (<see cref="Hands"/>).</summary>
    public static bool Reaches(in MobBody body, float scale, Vector3 ball)
    {
        (float radius, float bottom, float top) = Hands(body, scale);
        float dy = ball.Y < bottom ? ball.Y - bottom : ball.Y > top ? ball.Y - top : 0f;
        float reach = radius + PumpkinKicks.Radius;
        return new Vector2(ball.X, ball.Z).DistanceSquaredTo(body.Centre) + dy * dy <= reach * reach;
    }

    /// <summary>
    /// Whether goalie <paramref name="i"/> may catch now: in open play (no restart, not a kick-off), no goalie holding a
    /// ball, and it not stunned or swinging its leg.
    /// </summary>
    public static bool MayCatch(MobStore store, int i)
    {
        SoccerMatch match = store.Soccer;
        return store.Goal[i] >= 0 && match.Phase == SoccerPhase.Play && !match.Restart.Active && match.Keeper == PumpkinKicks.NoHitter
            && store.Action[i] != MobAction.Stunned && !MobBrain.Swinging(store, i);
    }

    /// <summary>Whether goalie <paramref name="i"/> holds the ball (<see cref="SoccerMatch.Keeper"/>).</summary>
    public static bool Holds(MobStore store, int i) => store.Soccer.Keeper != PumpkinKicks.NoHitter && store.Id[i] == store.Soccer.Keeper;

    /// <summary>Where goalie <paramref name="i"/> holds the ball (scene XZ): <see cref="Pumpkins.HoldAhead"/> in front of its feet, as a restart taker carries it.</summary>
    public static Vector2 HoldPoint(MobStore store, int i) => store.Position[i] + MobBrain.Forward(store.Heading[i]) * Pumpkins.HoldAhead;

    /// <summary>
    /// How high (m above the ground) goalie <paramref name="i"/> holds the ball's centre: at its chest
    /// (<see cref="Pumpkins.HoldHeight"/>, times its size), lowered onto its foot as its punt's swing comes to the contact.
    /// </summary>
    public static float HoldHeight(MobStore store, int i)
    {
        float chest = Pumpkins.HoldHeight * store.Scale[i];
        if (!MobBrain.Swinging(store, i))
            return chest;
        float share = Math.Clamp(MobBrain.SwingTime(store, i) / MathF.Max(1e-3f, MobRig.KickContactShare * store.SwingLength[i]), 0f, 1f);
        return Mathf.Lerp(chest, PumpkinKicks.Radius, share);
    }

    /// <summary>
    /// The punt of goalie <paramref name="i"/>'s held ball at <paramref name="ball"/> (world XZ): a lob
    /// <see cref="SoccerSettings.ClearanceMeters"/> straight upfield, up to <see cref="SoccerPlay.ClearanceSpread"/> to either
    /// side (drawn from its stream), landing <see cref="SoccerPlay.FieldInset"/> inside the field.
    /// </summary>
    public static SoccerKickPlan Punt(MobStore store, int i, PlayingField field, Vector2 ball, float gravity)
    {
        SoccerSettings s = store.Soccer.Settings;
        Vector2 forward = GoalOf(field, store.Goal[i]).Inward, side = new(-forward.Y, forward.X);
        float spread = MobRandom.Range(ref store.Rng[i], -SoccerPlay.ClearanceSpread, SoccerPlay.ClearanceSpread);
        Vector2 aim = field.Nearest(ball + forward * MathF.Max(0f, s.ClearanceMeters) + side * spread, -SoccerPlay.FieldInset);
        return new SoccerKickPlan(SoccerKickKind.Lob, aim, SoccerPlay.LobSpeed(ball.DistanceTo(aim), gravity, s));
    }

    /// <summary>
    /// One step of goalie <paramref name="i"/> holding the ball (<see cref="Holds"/>): it stands (landing first from a
    /// jump it caught the ball in), turning upfield; after <see cref="SoccerSettings.KeeperHoldSeconds"/> it plans its
    /// punt (<see cref="Punt"/>) and kicks it as every kick goes (<see cref="SoccerKick.Step"/>: the wind-up, the swing,
    /// the contact's <see cref="MobEventKind.Kicked"/>, which <see cref="Pumpkins"/> turns into the ball's flight).
    /// </summary>
    public static void Hold(MobStore store, int i, in MobSenses senses, float lifted, float dt, System.Collections.Generic.List<MobEvent>? events)
    {
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        match.KeeperHeld += dt;
        if (senses.Field is not PlayingField field)
            return;
        if (store.Flight[i] != Vector3.Zero)
            MobBrain.Fly(store, i, lifted, dt);
        Keep(store, i, field, senses.WorldOffset, ZoneMargin);
        Vector2 ball = HoldPoint(store, i);
        if (match.KeeperHeld < MathF.Max(0f, s.KeeperHoldSeconds))
        {
            Vector2 upfield = GoalOf(field, store.Goal[i]).Inward;
            store.TargetHeading[i] = MobBrain.HeadingTo(upfield, store.Heading[i]);
            store.Heading[i] = MobBrain.TurnToward(store.Heading[i], store.TargetHeading[i], Mathf.DegToRad(SoccerKick.TurnRateDegrees) * dt);
            return;
        }
        var heldBall = new KickablePumpkin(match.KeeperBall, ball, PumpkinState.Loose);
        SoccerPassing.Requested(store, i, senses, heldBall);
        if (store.KickKind[i] == SoccerKickKind.None && !MobBrain.Swinging(store, i))
        {
            SoccerKickPlan plan = Punt(store, i, field, ball + senses.WorldOffset, senses.BallGravity > 0f ? senses.BallGravity : 9.8f);
            SoccerKick.Plan(store, i, plan, PumpkinKicks.NoHitter, ball, senses.WorldOffset, s);
        }
        if (SoccerKick.ContactNext(store, i, dt)) SoccerPassing.Refresh(store, i, senses, heldBall);
        SoccerKick.Step(store, i, match.KeeperBall, ball, true, s.ControlReach * store.Scale[i], s, dt, events);
    }

    /// <summary>Makes mob <paramref name="i"/> the goalie of goal <paramref name="goal"/>: larger, guarding.</summary>
    public static void Appoint(MobStore store, int i, int goal)
    {
        store.Goal[i] = goal;
        store.Scale[i] = Scale;
        store.Action[i] = MobAction.Guard;
        store.Left[i] = 0f;
    }
}
