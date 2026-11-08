using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// Jumps and headers (user revision 6, 2026-11-05). Any field player may jump (<see cref="Begin"/>: the human on its
/// jump key, an NPC when a ball in the air will pass its head at the jump's top, <see cref="WantsJump"/>): a parabola
/// <see cref="SoccerSettings.JumpHeight"/> high (the human's <see cref="SoccerSettings.PlayerJumpHeight"/>; times its size), a layer on top of whatever it does, so it runs and
/// jumps (<see cref="Lift"/>, read by <see cref="MobPose.Of"/>: the figure, its rig and its body rise). A jumping player
/// whose head meets a ball in the air heads it, once a jump (<see cref="MobEventKind.Headed"/>), and the header cheats:
/// <see cref="Pumpkins"/> sends the ball on an arc to where <see cref="Aim"/> says, at the goal it attacks with a random
/// spread when within <see cref="SoccerSettings.HeaderShotMeters"/>, else to the freest team-mate
/// <see cref="SoccerSettings.HeaderPassMin"/> … <see cref="SoccerSettings.HeaderPassMax"/> away, else upfield.
/// An NPC for whom the ball also comes down to chest height near it receives it instead
/// <see cref="SoccerSettings.ReceiveShare"/> of the time (<see cref="CanReceive"/>): it stays down, <see cref="Pumpkins"/>
/// traps the ball and it goes into the dribble.
/// </summary>
public static class SoccerHeader
{
    /// <summary>Gravity of the jump (m/s²).</summary>
    public const float Gravity = 9.8f;
    /// <summary>A header meets the ball this far (m) below the top of the head, and a ball counts as in the air above this (m, its bottom).</summary>
    public const float HeadBelowTop = 0.2f, AirHeight = 0.5f;
    /// <summary>How far upfield (m) a header goes with nobody to head it to.</summary>
    public const float UpfieldMeters = 20f;

    /// <summary>
    /// Mob <paramref name="i"/>'s jump: its height (m, <see cref="SoccerSettings.PlayerJumpHeight"/> for the human, else
    /// <see cref="SoccerSettings.JumpHeight"/>, times its size), take-off speed (m/s) and length (s).
    /// </summary>
    public static float Height(MobStore store, int i)
    {
        SoccerSettings s = store.Soccer.Settings;
        return MathF.Max(0f, store.Id[i] == store.Soccer.HumanId ? s.PlayerJumpHeight : s.JumpHeight) * store.Scale[i];
    }
    public static float Speed(MobStore store, int i) => MathF.Sqrt(2f * Gravity * Height(store, i));
    public static float Seconds(MobStore store, int i) => 2f * Speed(store, i) / Gravity;

    /// <summary>Whether mob <paramref name="i"/> is in the air in a jump.</summary>
    public static bool Jumping(MobStore store, int i) => store.Jump[i] > 0f;

    /// <summary>How high (m) mob <paramref name="i"/>'s jump lifts its feet now: 0 on the ground.</summary>
    public static float Lift(MobStore store, int i)
    {
        float t = store.Jump[i];
        if (!(t > 0f))
            return 0f;
        float v = Speed(store, i);
        return MathF.Max(0f, v * t - 0.5f * Gravity * t * t);
    }

    /// <summary>
    /// Starts a jump for field player <paramref name="i"/> (not a goalie): on the ground, not sliding or stunned, its jump
    /// cooldown over. A dribbler keeps the ball on its spring, pulled nearer its feet (<see cref="SoccerDribble.Ahead"/>) and
    /// lifted with them (<see cref="SoccerDribble.LiftSpeed"/>); in the air it can't be tackled, nor its ball
    /// (<see cref="SoccerDribble.Hopped"/>, <see cref="SoccerSlide.Hits"/>).
    /// False when it can't.
    /// </summary>
    public static bool Begin(MobStore store, int i)
    {
        if (store.Role[i] < 0 || store.Goal[i] >= 0 || store.Jump[i] > 0f || store.JumpCooldown[i] > 0f || store.Lift[i] > 0f
            || store.Flight[i] != Vector3.Zero || store.Action[i] is MobAction.Stunned or MobAction.Slide)
            return false;
        SoccerSettings s = store.Soccer.Settings;
        store.Jump[i] = 1e-4f;
        store.JumpHeaded[i] = false;
        store.JumpCooldown[i] = Seconds(store, i) + MathF.Max(0f, s.JumpCooldownSeconds);
        return true;
    }

    /// <summary>
    /// One step, after the movement (<see cref="MobMotion"/>): the jumps go on and land, the NPCs decide to jump, and a
    /// jumping head meeting the first ball of <paramref name="senses"/> in the air heads it (into <paramref name="events"/>).
    /// </summary>
    public static void Step(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        if (!(dt > 0f))
            return;
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        for (int i = 0; i < store.Count; i++)
        {
            store.JumpCooldown[i] = MathF.Max(0f, store.JumpCooldown[i] - dt);
            if (store.Jump[i] > 0f)
            {
                store.Jump[i] += dt;
                if (store.Jump[i] >= Seconds(store, i) || store.Action[i] is MobAction.Stunned)
                    store.Jump[i] = 0f;
            }
        }
        ReadOnlySpan<KickablePumpkin> balls = senses.BallSpan;
        if (balls.Length == 0 || senses.Field is not PlayingField field)
            return;
        KickablePumpkin ball = balls[0];
        bool live = !match.Restart.Active && match.Phase == SoccerPhase.Play;
        Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
        Span<int> ids = stackalloc int[store.Count];
        for (int i = 0; i < store.Count; i++)
        {
            if (store.Role[i] < 0 || store.Goal[i] >= 0 || !MobKinds.IsSkeletal(store.Kind[i]))
                continue;
            if (live && store.Id[i] != match.HumanId && WantsJump(store, i, kinds[(int)store.Kind[i]], ball))
            {
                // One draw per ball coming at a head: receive it (stay down, the ball trapped into a dribble) or head it.
                if (CanReceive(store, i, kinds[(int)store.Kind[i]], ball) && MobRandom.Range(ref store.Rng[i], 0f, 1f) < s.ReceiveShare)
                    store.JumpCooldown[i] = MathF.Max(store.JumpCooldown[i], ReceiveHoldSeconds); // no new draw for this ball
                else
                    Begin(store, i);
            }
            if (!Jumping(store, i) || store.JumpHeaded[i] || !Meets(store, i, kinds[(int)store.Kind[i]], ball, s))
                continue;
            store.JumpHeaded[i] = true;
            match.Headers++;
            int team = SoccerTeams.TeamOf(store.Kind[i]);
            Vector2 facing = MobBrain.Forward(store.Heading[i]);
            SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, ball.Position, facing, team, false, mates, ids, opponents);
            Vector2 aim = Aim(situation, s, ref store.Rng[i], out int mate);
            events?.Add(MobEvent.Of(store, i, MobEventKind.Headed) with
            {
                Pumpkin = ball.Id, Mob = store.Id[i], Target = mate >= 0 ? ids[mate] : PumpkinKicks.NoHitter, Aim = aim - senses.WorldOffset,
            });
        }
    }

    // Whether mob i's head meets `ball` (scene) now: the ball in the air, its centre within the reach plus its radius of the
    // point just below the top of the head.
    private static bool Meets(MobStore store, int i, MobKindSettings kind, in KickablePumpkin ball, SoccerSettings s)
    {
        if (ball.Height < AirHeight || (ball.LastHitter == store.Id[i] && ball.State == PumpkinState.Flying))
            return false;
        float head = MobBody.Of(store, i, kind, store.Position[i]).Top - HeadBelowTop * store.Scale[i];
        float centre = store.GroundHeight[i] + ball.Height + PumpkinKicks.Radius;
        float reach = MathF.Max(0f, s.HeaderReach) * store.Scale[i] + PumpkinKicks.Radius;
        Vector2 off = ball.Position - store.Position[i];
        float up = centre - head;
        return off.LengthSquared() + up * up <= reach * reach;
    }

    /// <summary>
    /// Whether NPC <paramref name="i"/> jumps now for <paramref name="ball"/> (scene): it could (<see cref="Begin"/>'s
    /// conditions, free of a job it can't leave), and the ball, in the air, will be within the head's reach of where its
    /// head will be at the jump's top (both moving on as they do).
    /// </summary>
    public static bool WantsJump(MobStore store, int i, MobKindSettings kind, in KickablePumpkin ball)
    {
        SoccerSettings s = store.Soccer.Settings;
        // An intended team-mate's pass is for a first touch into dribble. Do not randomly turn it into a header.
        if (ball.Receiver == store.Id[i] && SoccerTeams.TeamOfMob(store, ball.LastHitter) == SoccerTeams.TeamOf(store.Kind[i]))
            return false;
        if (store.JumpCooldown[i] > 0f || store.Jump[i] > 0f || ball.Height < AirHeight || ball.LastHitter == store.Id[i]
            || !MobBrain.Overridable(store, i))
            return false;
        float t = Speed(store, i) / Gravity;
        Vector2 ballAt = ball.Position + ball.Velocity * t, headAt = store.Position[i] + store.Velocity[i] * t;
        float centre = store.GroundHeight[i] + ball.Height + PumpkinKicks.Radius + ball.RiseSpeed * t - 0.5f * Gravity * t * t;
        float head = MobBody.Of(store, i, kind, store.Position[i]).Top - HeadBelowTop * store.Scale[i] + Height(store, i);
        float reach = MathF.Max(0f, s.HeaderReach) * store.Scale[i] + PumpkinKicks.Radius;
        float up = centre - head;
        return ballAt.DistanceSquaredTo(headAt) + up * up <= reach * reach;
    }

    /// <summary>Chest height as a share of the standing height, how near (m) the ball must come down to the player to be received, and how long (s) a player that chose to receive does not jump.</summary>
    public const float ChestShare = 0.75f, ReceiveReachMeters = 2f, ReceiveHoldSeconds = 1f;

    /// <summary>
    /// Whether NPC <paramref name="i"/> could take <paramref name="ball"/> (scene) down instead of heading it: the ball,
    /// moving on as it does, comes down to chest height (<see cref="ChestShare"/> of the standing height) within
    /// <see cref="ReceiveReachMeters"/> of where the player will be, no faster against it than
    /// <see cref="SoccerSettings.ControlSpeed"/> (what <see cref="Pumpkins"/> counts as a catch, which traps it). A ball that
    /// stays above the chest is too high: only a header meets it.
    /// </summary>
    public static bool CanReceive(MobStore store, int i, MobKindSettings kind, in KickablePumpkin ball)
    {
        SoccerSettings s = store.Soccer.Settings;
        float ground = store.GroundHeight[i];
        float chest = ground + (MobBody.Of(store, i, kind, store.Position[i]).Top - ground) * ChestShare;
        float centre = ground + ball.Height + PumpkinKicks.Radius;
        float t = centre <= chest ? 0f : (ball.RiseSpeed + MathF.Sqrt(ball.RiseSpeed * ball.RiseSpeed + 2f * Gravity * (centre - chest))) / Gravity;
        Vector2 relative = ball.Velocity - store.Velocity[i];
        Vector2 off = ball.Position + ball.Velocity * t - (store.Position[i] + store.Velocity[i] * t);
        float fall = ball.RiseSpeed - Gravity * t;
        return off.LengthSquared() <= ReceiveReachMeters * ReceiveReachMeters
            && relative.LengthSquared() + fall * fall <= s.ControlSpeed * s.ControlSpeed;
    }

    /// <summary>
    /// Where a header from <paramref name="situation"/>'s ball goes (world XZ): within <see cref="SoccerSettings.HeaderShotMeters"/>
    /// of the goal attacked, a random point across its mouth turned by up to ±<see cref="SoccerSettings.HeaderSpreadDegrees"/>;
    /// else the freest team-mate (farthest from its nearest opponent) <see cref="SoccerSettings.HeaderPassMin"/> …
    /// <see cref="SoccerSettings.HeaderPassMax"/> from the ball, where it is (<paramref name="mate"/> its index, else −1);
    /// with none, <see cref="UpfieldMeters"/> toward the goal attacked.
    /// </summary>
    public static Vector2 Aim(in SoccerSituation situation, SoccerSettings s, ref uint rng, out int mate)
    {
        mate = -1;
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(situation.Field, situation.Attacks);
        Vector2 across = new(-inward.Y, inward.X);
        Vector2 ball = situation.Ball;
        float spread = Mathf.DegToRad(MobRandom.Range(ref rng, -1f, 1f) * MathF.Max(0f, s.HeaderSpreadDegrees));
        if (ball.DistanceTo(line) <= s.HeaderShotMeters)
        {
            Vector2 target = line + across * (MobRandom.Range(ref rng, -0.4f, 0.4f) * GoalLayout.Width);
            return ball + (target - ball).Rotated(spread);
        }
        float best = float.NegativeInfinity;
        float min = MathF.Min(s.HeaderPassMin, s.HeaderPassMax), max = MathF.Max(s.HeaderPassMin, s.HeaderPassMax);
        for (int m = 0; m < situation.Mates.Length; m++)
        {
            Vector2 at = situation.Mates[m].At;
            float distance = at.DistanceTo(ball);
            if (distance < min || distance > max)
                continue;
            float free = float.PositiveInfinity;
            foreach (SoccerPlayer o in situation.Opponents)
                free = MathF.Min(free, o.At.DistanceTo(at));
            if (free > best)
            {
                best = free;
                mate = m;
            }
        }
        if (mate >= 0)
            return ball + (situation.Mates[mate].At - ball).Rotated(spread);
        Vector2 toGoal = (line - ball).LengthSquared() > 1e-6f ? (line - ball).Normalized() : -inward;
        return situation.Field.Nearest(ball + toGoal.Rotated(spread) * UpfieldMeters, -2f);
    }
}
