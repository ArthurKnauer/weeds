using System;
using Godot;

namespace Meadow;

/// <summary>Assisted passes share one trajectory check, from selection through contact and the receiver's first touch.</summary>
public static class SoccerPassing
{
    public const float CallSeconds = 4f;
    public const float InterceptHeight = 2.8f;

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
        float range = situation.Ball.DistanceTo(mate.At);
        if (range < settings.PassMinMeters || range > settings.PassMaxMeters) return false;
        Vector2 low = SoccerPlay.Lead(situation.Ball, mate, SoccerKickKind.Low, settings,
            situation.RollDeceleration, situation.Gravity, situation.Field, out _, out _);
        float speed = SoccerPlay.LowSpeed(situation.Ball.DistanceTo(low), settings.PassArriveSpeed, situation.RollDeceleration);
        if (!SoccerPlay.Marked(low, opponents, settings.MarkedMeters)
            && SoccerPlay.LineMargin(situation.Ball, low, speed, situation.RollDeceleration, opponents, SoccerPlay.OpponentReaction) >= 0.15f
            && SoccerPlay.LaneClear(situation.Ball, low, speed, situation.RollDeceleration, opponents, settings.ControlReach, settings.ControlSpeed))
        {
            plan = new(SoccerKickKind.Low, low, speed, receiver);
            return true;
        }
        Vector2 landing = SoccerPlay.Lead(situation.Ball, mate, SoccerKickKind.Lob, settings,
            situation.RollDeceleration, situation.Gravity, situation.Field, out _, out _);
        float distance = situation.Ball.DistanceTo(landing);
        float seconds = SoccerPlay.LobSeconds(distance, settings);
        if (SoccerPlay.Marked(landing, opponents, settings.MarkedMeters)
            || !ArcClear(situation.Ball, landing, seconds, situation.Gravity, opponents))
            return false;
        plan = new(SoccerKickKind.Lob, landing, SoccerPlay.LobSpeed(distance, situation.Gravity, settings), receiver);
        return true;
    }

    /// <summary>Samples height AND interception time along the parabola, including its take-off and descent.</summary>
    public static bool ArcClear(Vector2 from, Vector2 to, float seconds, float gravity, ReadOnlySpan<SoccerPlayer> opponents)
    {
        if (seconds <= 0f) return false;
        int samples = Math.Max(16, (int)MathF.Ceiling(seconds / 0.04f));
        for (int k = 1; k <= samples; k++)
        {
            float t = seconds * k / samples;
            float height = 0.5f * gravity * t * (seconds - t);
            if (height > InterceptHeight) continue;
            Vector2 point = from.Lerp(to, (float)k / samples);
            foreach (SoccerPlayer opponent in opponents)
            {
                Vector2 anticipated = opponent.At + opponent.Velocity * MathF.Min(t, SoccerPlay.OpponentReaction);
                float reach = opponent.Reach + MathF.Max(0f, t + 0.12f - SoccerPlay.OpponentReaction) * opponent.Speed;
                if (point.DistanceSquaredTo(anticipated) <= reach * reach) return false;
            }
        }
        return true;
    }

    /// <summary>Honour a call only from the human's team-mate with the ball, and only along a safe low or lobbed path.</summary>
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
        store.KickAngle[i] = -1f;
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
