using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

public readonly record struct SoccerHumanInput(Vector2 Move, float Heading, float LoftDegrees, bool KickHeld, bool SlidePressed,
    bool JumpPressed = false, bool PassPressed = false, bool Assisted = false);

/// <summary>Input drives a normal formation slot; the rig, ball, tackle, stun and restart rules are shared with NPCs.</summary>
public static class SoccerHuman
{
    public static bool OwnsBall(MobStore store, int i)
    {
        SoccerMatch match = store.Soccer;
        return match.Dribbler == store.Id[i]
            || (match.Phase == SoccerPhase.KickOff && match.HumanStart)
            || (match.Restart.Active && match.Restart.Delivered && match.Restart.Taker == store.Id[i]);
    }
    /// <summary>Mob <paramref name="i"/>'s speed factor: its pace (<see cref="SoccerStats"/>), times <see cref="SoccerSettings.PlayerSpeedFactor"/> for the human.</summary>
    public static float Pace(MobStore store, int i)
    {
        SoccerSettings s = store.Soccer.Settings;
        float pace = store.Stats[i].PaceFactor(s);
        return store.Id[i] == store.Soccer.HumanId ? pace * MathF.Max(0.1f, s.PlayerSpeedFactor) : pace;
    }

    public static int Select(MobStore store, int team)
    {
        int old = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
        if (old >= 0)
        {
            SoccerKick.Cancel(store, old);
            if (store.Action[old] is not (MobAction.Stunned or MobAction.Slide)) MobBrain.BeginPlay(store, old);
        }
        store.Soccer.HumanId = PumpkinKicks.NoHitter;
        store.Soccer.HumanStart = false; // a switch of team gives the kick-off back to the NPCs (the caller sets it for a game's start)
        for (int i = 0; i < store.Count; i++)
            if (store.Role[i] == (int)SoccerRole.LeftCentreMid && SoccerTeams.TeamOf(store.Kind[i]) == team)
            {
                store.Soccer.HumanId = store.Id[i];
                store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[i], 3f, false, false);
                store.Soccer.HumanHeld = 0f;
                store.Soccer.HumanPassReceiver = PumpkinKicks.NoHitter;
                store.Soccer.HumanShotAim = null;
                store.Soccer.HumanCallLeft = 0f;
                store.Soccer.HumanCallPending = false;
                return i;
            }
        return -1;
    }
    // Whether world point `at` is in mob i's own half and out of the centre circle (where a kick-off holds it).
    private static bool KickOffAllows(PlayingField field, MobStore store, int i, Vector2 at)
    {
        Vector2 own = SoccerFormation.ToTeam(field, SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[i])), at);
        float circle = SoccerFormation.CentreCircleRadius + 0.5f;
        return own.X <= 0.5f && at.DistanceSquaredTo(field.Centre) >= circle * circle - 1e-3f;
    }

    /// <summary>
    /// The human's tap pass (docs/soccer-polish.md, task 3): with ball <paramref name="ball"/> (scene) within its kick's
    /// reach, plans mob <paramref name="i"/>'s pass to the team-mate <see cref="SoccerPlay.ChoosePass"/> picks with
    /// <paramref name="forward"/> (the camera's way, unit) as the facing, within ±<see cref="SoccerSettings.TapPassConeDegrees"/>
    /// of it: led to where the mate runs, low or a lob as the NPCs choose, that mate the receiver (the ball doesn't stun
    /// it); a low pass gets the human's run along it on top, as its kicks do. False (nothing planned) with no ball in
    /// reach, no field or nobody in the cone.
    /// </summary>
    public static bool PlanPass(MobStore store, int i, in MobSenses senses, KickablePumpkin? ball, Vector2 forward)
    {
        SoccerSettings s = store.Soccer.Settings;
        if (ball is not KickablePumpkin b || senses.Field is not PlayingField field)
            return false;
        float reach = MathF.Max(s.ControlReach, s.KickReach) * store.Scale[i];
        if (b.Position.DistanceSquaredTo(store.Position[i]) > reach * reach)
            return false;
        int team = SoccerTeams.TeamOf(store.Kind[i]);
        Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
        Span<int> ids = stackalloc int[store.Count];
        SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, b.Position, forward, team, false, mates, ids, opponents);
        if (SoccerPlay.ChoosePass(situation, s, 1f, ref store.Rng[i], out SoccerKickPlan plan, s.TapPassConeDegrees) == float.NegativeInfinity)
            return false;
        if (plan.Kind == SoccerKickKind.Low)
            plan = plan with { Speed = plan.Speed + MathF.Max(0f, store.Velocity[i].Dot((plan.Aim - situation.Ball).Normalized())) };
        SoccerKick.Plan(store, i, plan, ids[plan.Receiver], b.Position, senses.WorldOffset, s);
        return true;
    }

    public static void Step(MobStore store, int i, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        SoccerHumanInput input = match.HumanInput;
        // As a restart's taker too it moves only under its input: it and the ball are teleported to the spot
        // (Pumpkins.TeleportForRestart), and it kicks the ball in when it likes.
        store.Action[i] = match.Dribbler == store.Id[i] ? MobAction.Dribble : MobAction.Play;
        bool passing = store.KickKind[i] != SoccerKickKind.None && store.KickAimMob[i] >= 0;
        if (!passing && !MobBrain.Swinging(store, i))
            store.Heading[i] = MobBrain.TurnToward(store.Heading[i], input.Heading, Mathf.DegToRad(s.TurnRateDegrees) * dt);
        store.Desired[i] = input.Move.LimitLength(1f) * (s.RunSpeed * SoccerHuman.Pace(store, i) * dt);
        // Out of play the human may still kick and slide (it moves the ball, it doesn't restart play: Pumpkins).
        bool mayKick = match.Phase != SoccerPhase.KickOff || (match.KickOffReady && SoccerTeams.TeamOf(store.Kind[i]) == match.KickingTeam);
        if (input.JumpPressed)
            SoccerHeader.Begin(store, i);
        if (input.SlidePressed && SoccerSlide.Begin(store, i,
                input.Move.LengthSquared() > 0.01f ? input.Move : MobBrain.Forward(input.Heading)))
            return;
        // No wall at the lines: the human walks off the pitch at will; only the kick-off keeps it in its half.
        if (senses.Field is PlayingField field)
        {
            Vector2 at = store.Position[i] + senses.WorldOffset;
            Vector2 end = at + store.Desired[i];
            // The kick-off keeps it in its half and out of the circle, but never moves it there in a jump: only a
            // step from where it may stand is held, and none while the ghost brings the ball after a goal.
            if (match.Phase == SoccerPhase.KickOff && !match.Restart.Active && KickOffAllows(field, store, i, at))
            {
                int attacks = SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[i]));
                Vector2 own = SoccerFormation.ToTeam(field, attacks, end);
                own.X = MathF.Min(own.X, 0.5f - 0.5f / field.Length);
                end = SoccerFormation.ToWorld(field, attacks, own);
                Vector2 away = end - field.Centre;
                float circle = SoccerFormation.CentreCircleRadius + 0.5f;
                if (away.LengthSquared() < circle * circle)
                {
                    if (away.LengthSquared() < 1e-6f) away = MobGoalie.GoalOf(field, SoccerTeams.Defends(SoccerTeams.TeamOf(store.Kind[i]))).Line - field.Centre;
                    end = field.Centre + away.Normalized() * circle;
                }
                store.Desired[i] = end - at;
            }
        }
        // J off the ball is a call, including when the opponents have possession; it never swings at their ball.
        if (input.Assisted && input.PassPressed && !OwnsBall(store, i))
        {
            if (!MobBrain.Swinging(store, i)) SoccerKick.Cancel(store, i);
            match.HumanHeld = 0f;
            match.HumanCallLeft = SoccerPassing.CallSeconds;
            match.HumanCallPending = true;
            match.DecideClock = 0f;
        }
        if (!mayKick)
        {
            SoccerKick.Cancel(store, i); match.HumanHeld = 0f;
            match.HumanPassReceiver = PumpkinKicks.NoHitter; match.HumanShotAim = null;
            return;
        }
        KickablePumpkin? found = senses.BallSpan.Length > 0 ? senses.BallSpan[0] : null;
        if (input.Assisted && !passing && !MobBrain.Swinging(store, i)) SoccerAssist.Preview(store, i, senses, found);
        else if (!input.Assisted)
        {
            match.HumanPassReceiver = PumpkinKicks.NoHitter;
            match.HumanShotAim = null;
        }
        // Dribbling, the spring holds the ball in front of where the human faces (Pumpkins.AssistDribbler), charging too.
        if (match.Dribbler == store.Id[i])
            match.DribbleDir = match.DribbleHeading = MobBrain.Forward(store.Heading[i]);
        if (input.Assisted && input.PassPressed && !input.KickHeld && !passing && !MobBrain.Swinging(store, i))
        {
            if (OwnsBall(store, i) && match.HumanPassReceiver != PumpkinKicks.NoHitter && found is KickablePumpkin b)
            {
                SoccerKick.Plan(store, i, match.HumanPassPlan, match.HumanPassReceiver, b.Position, senses.WorldOffset, s, safePass: true);
                store.ChargeLength[i] = 0f; // start as soon as the foot and ball face the selected target
            }
            match.HumanHeld = 0f;
        }
        else if (input.KickHeld && !passing && !MobBrain.Swinging(store, i))
        {
            match.HumanHeld += dt;
            store.KickKind[i] = SoccerKickKind.Low;
            store.KickAimMob[i] = PumpkinKicks.NoHitter;
            store.ChargeLength[i] = MathF.Max(0.01f, s.ChargeSeconds);
            store.Charge[i] = MathF.Min(store.ChargeLength[i], store.Charge[i] + dt);
            store.KickAim[i] = store.Position[i] + MobBrain.Forward(input.Heading) * 40f;
            store.KickAngle[i] = input.LoftDegrees;
        }
        else if (!input.KickHeld && !passing && store.KickKind[i] != SoccerKickKind.None && !MobBrain.Swinging(store, i))
        {
            float charge = store.Charge[i];
            // A tap passes (to the mate in the camera's cone, else the weakest kick that way); a hold kicks by its charge.
            bool tap = !input.Assisted && match.HumanHeld < s.TapPassSeconds;
            if (!(tap && PlanPass(store, i, senses, found, MobBrain.Forward(input.Heading))))
            {
                // The foot swings from the run: the ball leaves at the kick's speed plus the human's own along it.
                float speed = tap ? SoccerPlay.KickSpeed(0f, s) : SoccerPlay.ChargedSpeed(charge, s)
                    + MathF.Max(0f, store.Velocity[i].Dot(MobBrain.Forward(input.Heading)));
                Vector2 ballAt = found?.Position ?? store.Position[i] + MobBrain.Forward(input.Heading);
                Vector2 aim = store.Position[i] + MobBrain.Forward(input.Heading) * 40f + senses.WorldOffset;
                if (input.Assisted && SoccerAssist.ReleaseShot(store, i, senses, ballAt, out Vector2 helped)) aim = helped;
                SoccerKick.Plan(store, i, new SoccerKickPlan(SoccerKickKind.Low, aim, speed), PumpkinKicks.NoHitter,
                    ballAt, senses.WorldOffset, s);
                store.KickAngle[i] = input.LoftDegrees;
            }
            store.Charge[i] = store.ChargeLength[i] = charge;
            store.SwingLength[i] = MathF.Max(0.1f, s.SwingSeconds);
            store.SwingLeft[i] = store.SwingLength[i];
        }
        if (!input.KickHeld)
            match.HumanHeld = 0f;
        if (MobBrain.Swinging(store, i) || (store.KickKind[i] != SoccerKickKind.None && store.KickAimMob[i] >= 0))
        {
            KickablePumpkin ball = found ?? new KickablePumpkin(-1, store.Position[i] + Vector2.One * 50f, PumpkinState.Flying);
            if (SoccerKick.ContactNext(store, i, dt)) SoccerPassing.Refresh(store, i, senses, ball);
            SoccerKickStep step = SoccerKick.Step(store, i, ball.Id, ball.Position, ball.Height <= PumpkinKicks.KickHeight, s.ControlReach * store.Scale[i], s, dt, events);
            if (step == SoccerKickStep.Struck && match.Dribbler == store.Id[i])
            {
                match.EndDribble(); store.Cooldown[i] = s.RegainSeconds;
            }
        }
    }
}
