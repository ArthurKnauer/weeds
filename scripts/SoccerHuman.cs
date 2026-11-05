using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

public readonly record struct SoccerHumanInput(Vector2 Move, float Heading, float LoftDegrees, bool KickHeld, bool SlidePressed);

/// <summary>Input drives a normal formation slot; the rig, ball, tackle, stun and restart rules are shared with NPCs.</summary>
public static class SoccerHuman
{
    public static int Select(MobStore store, int team)
    {
        int old = SoccerDribble.IndexOf(store, store.Soccer.HumanId);
        if (old >= 0)
        {
            SoccerKick.Cancel(store, old);
            if (store.Action[old] is not (MobAction.Stunned or MobAction.Slide)) MobBrain.BeginPlay(store, old);
        }
        store.Soccer.HumanId = PumpkinKicks.NoHitter;
        for (int i = 0; i < store.Count; i++)
            if (store.Role[i] == (int)SoccerRole.LeftCentreMid && SoccerTeams.TeamOf(store.Kind[i]) == team)
            {
                store.Soccer.HumanId = store.Id[i];
                store.Soccer.HumanInput = new(Vector2.Zero, store.Heading[i], 3f, false, false);
                return i;
            }
        return -1;
    }
    public static void Step(MobStore store, int i, in MobSenses senses, float dt, List<MobEvent>? events)
    {
        SoccerMatch match = store.Soccer;
        SoccerSettings s = match.Settings;
        SoccerHumanInput input = match.HumanInput;
        if (match.Restart.Active && SoccerRestart.IsTaker(store, i) && !match.Restart.Delivered)
        {
            SoccerRestart.DriveTaker(store, i, senses, dt, events);
            return;
        }
        store.Action[i] = match.Dribbler == store.Id[i] ? MobAction.Dribble : MobAction.Play;
        store.Heading[i] = MobBrain.TurnToward(store.Heading[i], input.Heading, Mathf.DegToRad(s.TurnRateDegrees) * dt);
        store.Desired[i] = input.Move.LimitLength(1f) * (s.RunSpeed * store.Stats[i].PaceFactor(s) * dt);
        bool mayKick = SoccerRestart.MayPlay(match, store.Id[i])
            && (match.Phase != SoccerPhase.KickOff || (match.KickOffReady && SoccerTeams.TeamOf(store.Kind[i]) == match.KickingTeam));
        if (input.SlidePressed && !match.Restart.Active && SoccerSlide.Begin(store, i,
                input.Move.LengthSquared() > 0.01f ? input.Move : MobBrain.Forward(input.Heading)))
            return;
        if (senses.Field is PlayingField field)
        {
            Vector2 at = store.Position[i] + senses.WorldOffset;
            Vector2 end = at + store.Desired[i];
            if (match.Phase == SoccerPhase.KickOff)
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
            }
            if (!SoccerRestart.IsTaker(store, i))
                store.Desired[i] = field.Nearest(end, -0.5f) - at;
            else if (match.Restart.Delivered)
                store.Desired[i] = (end - match.Restart.Waiting).LimitLength(0.5f) + match.Restart.Waiting - at;
        }
        if (!mayKick) { SoccerKick.Cancel(store, i); return; }
        KickablePumpkin? found = senses.BallSpan.Length > 0 ? senses.BallSpan[0] : null;
        if (match.Dribbler == store.Id[i] && found is KickablePumpkin dribbled && !input.KickHeld && !MobBrain.Swinging(store, i))
        {
            match.DribbleDir = MobBrain.Forward(store.Heading[i]);
            match.DribbleHeading = input.Move.LengthSquared() > 0.01f ? input.Move.Normalized() : match.DribbleDir;
            SoccerDribble.Touch(store, i, dribbled, dt, events);
        }
        if (input.KickHeld && !MobBrain.Swinging(store, i))
        {
            store.KickKind[i] = SoccerKickKind.Low;
            store.ChargeLength[i] = MathF.Max(0.01f, s.ChargeSeconds);
            store.Charge[i] = MathF.Min(store.ChargeLength[i], store.Charge[i] + dt);
            store.KickAim[i] = store.Position[i] + MobBrain.Forward(input.Heading) * 40f;
            store.KickAngle[i] = input.LoftDegrees;
        }
        else if (!input.KickHeld && store.KickKind[i] != SoccerKickKind.None && !MobBrain.Swinging(store, i))
        {
            float charge = store.Charge[i];
            float speed = SoccerPlay.KickSpeed(SoccerPlay.StrengthOf(charge, s), s);
            Vector2 ballAt = found?.Position ?? store.Position[i] + MobBrain.Forward(input.Heading);
            Vector2 aim = store.Position[i] + MobBrain.Forward(input.Heading) * 40f + senses.WorldOffset;
            SoccerKick.Plan(store, i, new SoccerKickPlan(SoccerKickKind.Low, aim, speed), PumpkinKicks.NoHitter,
                ballAt, senses.WorldOffset, s);
            store.Charge[i] = store.ChargeLength[i] = charge;
            store.KickAngle[i] = input.LoftDegrees;
            store.SwingLength[i] = MathF.Max(0.1f, s.SwingSeconds);
            store.SwingLeft[i] = store.SwingLength[i];
        }
        if (MobBrain.Swinging(store, i))
        {
            KickablePumpkin ball = found ?? new KickablePumpkin(-1, store.Position[i] + Vector2.One * 50f, PumpkinState.Flying);
            SoccerKickStep step = SoccerKick.Step(store, i, ball.Id, ball.Position, ball.Height <= PumpkinKicks.KickHeight, s.ControlReach * store.Scale[i], s, dt, events);
            if (step == SoccerKickStep.Struck && match.Dribbler == store.Id[i])
            {
                match.EndDribble(); store.Cooldown[i] = s.RegainSeconds;
            }
        }
    }
}
