using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>Assisted passes share one fast ground trajectory, from selection through contact and the receiver's first touch.</summary>
public static class SoccerPassing
{
    public const float CallSeconds = 4f;
    /// <summary>Assisted passes arrive fast enough to beat a running player; their named receiver cushions the first touch.</summary>
    public const float ArriveSpeed = 18f;

    /// <summary>Choose in the direction requested now, before the avatar's turn animation catches up.</summary>
    public static Vector2 Intention(MobStore store, int i)
    {
        if (SoccerHuman.RestartAiming(store, i)) return MobBrain.Forward(store.Heading[i]);
        SoccerHumanInput input = store.Soccer.HumanInput;
        return input.Move.LengthSquared() > 0.01f ? input.Move.Normalized() : MobBrain.Forward(input.Heading);
    }

    /// <summary>J is an immediate command: validate the current ball and receiver, then emit its exact launch this step.</summary>
    public static bool PlayImmediate(MobStore store, int i, in MobSenses senses, in KickablePumpkin ball,
        in SoccerKickPlan proposed, int receiver, List<MobEvent>? events)
    {
        SoccerMatch match = store.Soccer;
        SoccerSettings settings = match.Settings;
        float reach = MathF.Max(settings.ControlReach, settings.KickReach) * store.Scale[i];
        if (store.Id[i] != match.HumanId || !SoccerHuman.OwnsBall(store, i)
            || ball.Height > PumpkinKicks.KickHeight || ball.Position.DistanceSquaredTo(store.Position[i]) > reach * reach
            || (match.Restart.Active && !SoccerRestart.MayPlay(match, store.Id[i]))) return false;
        SoccerKickPlan plan = proposed;
        if (receiver != PumpkinKicks.NoHitter)
        {
            if (senses.Field is not PlayingField field) return false;
            Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
            Span<int> ids = stackalloc int[store.Count];
            SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, ball.Position,
                Intention(store, i), SoccerTeams.TeamOf(store.Kind[i]), false, mates, ids, opponents,
                physicalOpponents: true);
            int target = ids[..situation.Mates.Length].IndexOf(receiver);
            if (!TryReceiver(situation, settings, target, out plan)) return false;
        }
        else if (!SoccerHuman.RestartAiming(store, i)) return false;
        events?.Add(MobEvent.Of(store, i, MobEventKind.Kicked) with
        {
            Pumpkin = ball.Id, Mob = store.Id[i], Target = receiver, Aim = plan.Aim - senses.WorldOffset,
            Kick = SoccerKickKind.Low, Speed = plan.Speed, LoftDegrees = 0f, AssistedPass = true,
        });
        SoccerKick.Cancel(store, i);
        match.HumanPassReceiver = PumpkinKicks.NoHitter;
        match.HumanHeld = 0f;
        if (match.Dribbler == store.Id[i]) match.EndDribble();
        store.Cooldown[i] = settings.RegainSeconds;
        return true;
    }

    public static bool TryReceiver(in SoccerSituation situation, SoccerSettings settings, int receiver, out SoccerKickPlan plan)
    {
        plan = default;
        if ((uint)receiver >= situation.Mates.Length) return false;
        SoccerPlayer mate = situation.Mates[receiver];
        Span<SoccerPlayer> blockers = stackalloc SoccerPlayer[situation.Opponents.Length + 1];
        situation.Opponents.CopyTo(blockers);
        int count = situation.Opponents.Length;
        if (situation.HasKeeper) blockers[count++] = situation.Keeper;
        ReadOnlySpan<SoccerPlayer> opponents = blockers[..count];
        float range = situation.Kicker.DistanceTo(mate.At);
        // The NPC's six-metre minimum excluded visible, open short options and sent J backwards.
        if (range < MathF.Min(2f, settings.PassMinMeters) || range > settings.PassMaxMeters) return false;
        Vector2 low = mate.At;
        float speed = 0f;
        for (int round = 0; round < 8; round++)
        {
            float distance = situation.Ball.DistanceTo(low);
            speed = SoccerPlay.LowSpeed(distance, MathF.Max(ArriveSpeed, settings.PassArriveSpeed), situation.RollDeceleration);
            float seconds = SoccerPlay.RollTime(distance, speed, situation.RollDeceleration);
            low = situation.Field.Nearest(mate.At + mate.Velocity * seconds, -SoccerPlay.FieldInset);
        }
        speed = SoccerPlay.LowSpeed(situation.Ball.DistanceTo(low), MathF.Max(ArriveSpeed, settings.PassArriveSpeed), situation.RollDeceleration);
        if (situation.Ball.DistanceSquaredTo(low) < 0.01f
            || SoccerPlay.Marked(low, opponents, settings.MarkedMeters)
            || SoccerPlay.LineMargin(situation.Ball, low, speed, situation.RollDeceleration, opponents, SoccerPlay.OpponentReaction) < 0.15f
            || !SoccerPlay.LaneClear(situation.Ball, low, speed, situation.RollDeceleration, opponents, settings.ControlReach, settings.ControlSpeed)) return false;
        plan = new(SoccerKickKind.Low, low, speed, receiver);
        return true;
    }

    /// <summary>Honour a call only from the human's team-mate with the ball, along a safe fast ground path.</summary>
    public static bool Requested(MobStore store, int i, in MobSenses senses, in KickablePumpkin ball)
    {
        SoccerMatch match = store.Soccer;
        int human = SoccerDribble.IndexOf(store, match.HumanId);
        if (!match.HumanCallPending || match.HumanCallLeft <= 0f || human < 0 || human == i
            || (match.Dribbler != store.Id[i] && !MobGoalie.Holds(store, i)) || MobBrain.Swinging(store, i)
            || SoccerTeams.TeamOf(store.Kind[i]) != SoccerTeams.TeamOf(store.Kind[human]) || senses.Field is not PlayingField field)
            return false;
        Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
        Span<int> ids = stackalloc int[store.Count];
        SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, ball.Position, match.DribbleDir,
            SoccerTeams.TeamOf(store.Kind[i]), false, mates, ids, opponents, physicalOpponents: true);
        int receiver = ids[..situation.Mates.Length].IndexOf(match.HumanId);
        if (!TryReceiver(situation, match.Settings, receiver, out SoccerKickPlan plan)) return false;
        SoccerKick.Plan(store, i, plan, match.HumanId, ball.Position, senses.WorldOffset, match.Settings, safePass: true);
        match.HumanCallPending = false;
        return true;
    }

    /// <summary>Keep the chosen receiver, but lead its latest run and refuse a newly blocked pass at foot contact.</summary>
    public static void Refresh(MobStore store, int i, in MobSenses senses, in KickablePumpkin ball)
    {
        if (!store.KickSafePass[i] || senses.Field is not PlayingField field) return;
        Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
        Span<int> ids = stackalloc int[store.Count];
        SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, ball.Position, MobBrain.Forward(store.Heading[i]),
            SoccerTeams.TeamOf(store.Kind[i]), false, mates, ids, opponents, physicalOpponents: true);
        int receiver = ids[..situation.Mates.Length].IndexOf(store.KickAimMob[i]);
        if (!TryReceiver(situation, store.Soccer.Settings, receiver, out SoccerKickPlan plan))
        {
            SoccerKick.Cancel(store, i);
            return;
        }
        store.KickAim[i] = plan.Aim - senses.WorldOffset;
        store.KickKind[i] = plan.Kind;
        store.KickSpeed[i] = plan.Speed;
        store.KickAngle[i] = 0f;
    }

    /// <summary>A named receiver cushions a team-mate's pass at its feet, from either side and at pass speed.</summary>
    public static bool CanReceive(MobStore store, int i, in KickablePumpkin ball)
    {
        int kicker = SoccerDribble.IndexOf(store, ball.LastHitter);
        SoccerMatch match = store.Soccer;
        if (i < 0 || ball.Receiver != store.Id[i] || kicker < 0 || kicker == i
            || SoccerTeams.TeamOf(store.Kind[kicker]) != SoccerTeams.TeamOf(store.Kind[i])
            || store.Role[i] < 0 || store.Goal[i] >= 0 || !MobBrain.Overridable(store, i)
            || SoccerHeader.Jumping(store, i) || ball.Height > match.Settings.DribbleHeight || ball.SinceLaunch > 6f
            || (match.Dribbler != PumpkinKicks.NoHitter && match.Dribbler != store.Id[i])) return false;
        int toucher = SoccerDribble.IndexOf(store, ball.Toucher);
        if (toucher >= 0 && SoccerTeams.TeamOf(store.Kind[toucher]) != SoccerTeams.TeamOf(store.Kind[i])) return false;
        float reach = match.Settings.ControlReach * store.Scale[i];
        return ball.Position.DistanceSquaredTo(store.Position[i]) <= reach * reach;
    }
}
