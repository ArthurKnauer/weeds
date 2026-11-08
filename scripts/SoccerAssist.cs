using System;
using Godot;

namespace Meadow;

/// <summary>Keyboard intentions: safe forward passes and a limited nudge on shots toward goal.</summary>
public static class SoccerAssist
{
    public const float ShotConeDegrees = 65f, ShotCorrectionDegrees = 30f, ShotScatterDegrees = 3f;

    /// <summary>Prefer the safe receiver closest to goal. Facing is not a restriction; a small bonus prevents flicker.</summary>
    public static bool Pass(in SoccerSituation situation, SoccerSettings settings, ReadOnlySpan<int> ids,
        int previous, out SoccerKickPlan plan, out int receiver)
    {
        plan = default;
        receiver = PumpkinKicks.NoHitter;
        float best = float.NegativeInfinity;
        Vector2 goal = MobGoalie.GoalOf(situation.Field, situation.Attacks).Line;
        for (int m = 0; m < situation.Mates.Length; m++)
        {
            if (!SoccerPassing.TryReceiver(situation, settings, m, out SoccerKickPlan pass)) continue;
            float score = -situation.Mates[m].At.DistanceTo(goal);
            if (ids[m] == previous) score += 0.5f;
            if (score > best)
            {
                best = score;
                receiver = ids[m];
                plan = pass with { Receiver = m };
            }
        }
        return float.IsFinite(best);
    }

    /// <summary>Corrects half the error toward goal, capped at 30 degrees including scatter. Never picks a goal-mouth point.</summary>
    public static bool Shot(in SoccerSituation situation, SoccerSettings settings, float scatterDegrees, out Vector2 aim)
    {
        (Vector2 line, Vector2 inward) = MobGoalie.GoalOf(situation.Field, situation.Attacks);
        aim = line;
        Vector2 toward = line - situation.Ball;
        if (toward.Length() > settings.ShootRange || (situation.Ball - line).Dot(inward) <= 0f
            || situation.Facing == Vector2.Zero
            || MathF.Abs(situation.Facing.AngleTo(toward)) > Mathf.DegToRad(ShotConeDegrees))
            return false;
        float correction = 0.5f * situation.Facing.AngleTo(toward) + Mathf.DegToRad(Math.Clamp(scatterDegrees, -ShotScatterDegrees, ShotScatterDegrees));
        correction = Math.Clamp(correction, -Mathf.DegToRad(ShotCorrectionDegrees), Mathf.DegToRad(ShotCorrectionDegrees));
        Vector2 direction = situation.Facing.Normalized().Rotated(correction);
        float denominator = direction.Dot(-inward);
        float distance = denominator > 0.01f ? (situation.Ball - line).Dot(inward) / denominator : 40f;
        aim = situation.Ball + direction * distance;
        return true;
    }

    public static bool ReleaseShot(MobStore store, int i, in MobSenses senses, Vector2 ball, out Vector2 aim)
    {
        aim = default;
        if (senses.Field is not PlayingField field) return false;
        var situation = new SoccerSituation { Field = field, Attacks = SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[i])),
            Ball = ball + senses.WorldOffset, Facing = MobBrain.Forward(store.Soccer.HumanInput.Heading) };
        if (!Shot(situation, store.Soccer.Settings, 0f, out _)) return false;
        // Only the release draws randomness; the preview and the flight cannot keep changing the shot.
        float scatter = MobRandom.Range(ref store.Rng[i], -ShotScatterDegrees, ShotScatterDegrees);
        return Shot(situation, store.Soccer.Settings, scatter, out aim);
    }

    public static void Preview(MobStore store, int i, in MobSenses senses, KickablePumpkin? ball)
    {
        SoccerMatch match = store.Soccer;
        int previous = match.HumanPassReceiver;
        match.HumanPassReceiver = PumpkinKicks.NoHitter;
        match.HumanShotAim = null;
        SoccerSettings settings = match.Settings;
        float reach = MathF.Max(settings.ControlReach, settings.KickReach) * store.Scale[i];
        if (!SoccerHuman.OwnsBall(store, i) || ball is not KickablePumpkin b || senses.Field is not PlayingField field
            || b.Position.DistanceSquaredTo(store.Position[i]) > reach * reach)
            return;
        Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
        Span<int> ids = stackalloc int[store.Count];
        SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, b.Position,
            MobBrain.Forward(match.HumanInput.Heading), SoccerTeams.TeamOf(store.Kind[i]), false, mates, ids, opponents, physicalOpponents: true);
        if (Pass(situation, settings, ids, previous, out SoccerKickPlan pass, out int receiver))
        {
            match.HumanPassReceiver = receiver;
            match.HumanPassPlan = pass;
        }
        if (Shot(situation, settings, 0f, out Vector2 aim)) match.HumanShotAim = aim;
    }
}
