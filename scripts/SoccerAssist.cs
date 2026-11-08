using System;
using Godot;

namespace Meadow;

/// <summary>Keyboard intentions: safe forward passes and a timed figure-eight shot target.</summary>
public static class SoccerAssist
{
    public const float ShotLoopSeconds = 2.4f, ShotOvershoot = 0.8f;

    /// <summary>A horizontal figure eight in the goal plane, just beyond both posts and the crossbar.
    /// World XYZ; independent of range, facing, possession and keeper. Starts outside a post so a tap can miss.</summary>
    public static Vector3 ShotTarget(PlayingField field, int attacks, float groundHeight, float seconds)
    {
        Vector2 goal = MobGoalie.GoalOf(field, attacks).Line;
        float phase = Mathf.Tau * (seconds % ShotLoopSeconds) / ShotLoopSeconds + Mathf.Pi * 0.5f;
        Vector2 at = goal + field.Across * ((GoalLayout.Width * 0.5f + ShotOvershoot) * Mathf.Sin(phase));
        float top = GoalLayout.Height + ShotOvershoot;
        float height = (top + PumpkinKicks.Radius) * 0.5f
            + (top - PumpkinKicks.Radius) * 0.5f * Mathf.Sin(2f * phase);
        return new Vector3(at.X, groundHeight + height, at.Y);
    }

    /// <summary>Arc to the locked target, choosing power automatically so release timing controls accuracy.
    /// Includes the rigid ball's air damping and the physics step's gravity integration.</summary>
    public static Vector3 ShotVelocity(Vector3 from, Vector3 to, float gravity, float speed, float damping, float dt)
    {
        Vector3 offset = to - from;
        float distance = new Vector2(offset.X, offset.Z).Length();
        int steps = Math.Max(1, (int)MathF.Ceiling(MathF.Max(0.25f, distance / MathF.Max(1f, speed)) / dt));
        float retention = MathF.Max(0f, 1f - damping * dt);
        float factor = 1f, travel = 0f, fallSpeed = 0f, fall = 0f;
        for (int n = 0; n < steps; n++)
        {
            factor *= retention;
            travel += factor * dt;
            fallSpeed = (fallSpeed + gravity * dt) * retention;
            fall += fallSpeed * dt;
        }
        return (offset + Vector3.Up * fall) / MathF.Max(travel, 1e-5f);
    }

    public static void UpdateShotTarget(MobStore store, int i, in MobSenses senses, float dt)
    {
        SoccerMatch match = store.Soccer;
        if (match.HumanInput.KickHeld)
        {
            match.HumanHeld += dt;
            if (senses.Field is PlayingField field)
                match.HumanShotAim = ShotTarget(field, SoccerTeams.Attacks(SoccerTeams.TeamOf(store.Kind[i])),
                    PitchSurface.Current?.Level ?? store.GroundHeight[i], match.HumanHeld);
        }
        else if (!MobBrain.Swinging(store, i) && store.KickKind[i] == SoccerKickKind.None)
            match.HumanShotAim = null;
    }

    /// <summary>Prefer the safe receiver closest to goal; an optional cone restricts restart passes to the aimed direction.</summary>
    public static bool Pass(in SoccerSituation situation, SoccerSettings settings, ReadOnlySpan<int> ids,
        int previous, out SoccerKickPlan plan, out int receiver, float coneDegrees = 180f)
    {
        plan = default;
        receiver = PumpkinKicks.NoHitter;
        float best = float.NegativeInfinity;
        Vector2 goal = MobGoalie.GoalOf(situation.Field, situation.Attacks).Line;
        for (int m = 0; m < situation.Mates.Length; m++)
        {
            if (coneDegrees < 180f
                && MathF.Abs(situation.Facing.AngleTo(situation.Mates[m].At - situation.Ball)) > Mathf.DegToRad(coneDegrees)) continue;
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

    public static void Preview(MobStore store, int i, in MobSenses senses, KickablePumpkin? ball)
    {
        SoccerMatch match = store.Soccer;
        int previous = match.HumanPassReceiver;
        match.HumanPassReceiver = PumpkinKicks.NoHitter;
        SoccerSettings settings = match.Settings;
        float reach = MathF.Max(settings.ControlReach, settings.KickReach) * store.Scale[i];
        if (!SoccerHuman.OwnsBall(store, i) || ball is not KickablePumpkin b || senses.Field is not PlayingField field
            || b.Position.DistanceSquaredTo(store.Position[i]) > reach * reach)
            return;
        Span<SoccerPlayer> mates = stackalloc SoccerPlayer[store.Count], opponents = stackalloc SoccerPlayer[store.Count];
        Span<int> ids = stackalloc int[store.Count];
        SoccerSituation situation = SoccerDribble.Gather(store, i, senses, field, b.Position,
            MobBrain.Forward(SoccerHuman.RestartAiming(store, i) ? store.Heading[i] : match.HumanInput.Heading),
            SoccerTeams.TeamOf(store.Kind[i]), false, mates, ids, opponents, physicalOpponents: true);
        float cone = SoccerHuman.RestartAiming(store, i) ? settings.TapPassConeDegrees : 180f;
        if (Pass(situation, settings, ids, previous, out SoccerKickPlan pass, out int receiver, cone))
        {
            match.HumanPassReceiver = receiver;
            match.HumanPassPlan = pass;
        }
    }
}
