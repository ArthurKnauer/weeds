using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// A tackle is one straight, slowing ground burst, then a stationary recovery. Its extended foot sweeps
/// against the ball and moving bodies after the world resolves the movement, so it cannot tunnel at low FPS
/// or hit through a boulder. The ball stays physical; an accepted contact knocks it along the slide.
/// </summary>
public static class SoccerSlide
{
    /// <summary>Start a slide for a grounded field player (also the input entry point for task 5).</summary>
    public static bool Begin(MobStore store, int i, Vector2 direction)
    {
        if (!MobKinds.IsSkeletal(store.Kind[i]) || store.Goal[i] >= 0 || store.SlideCooldown[i] > 0f
            || !MobBrain.Overridable(store, i) || direction.LengthSquared() < 1e-8f)
            return false;
        SoccerSettings s = store.Soccer.Settings;
        store.Action[i] = MobAction.Slide;
        store.Left[i] = 0f;
        store.Heading[i] = store.TargetHeading[i] = MobBrain.HeadingTo(direction, store.Heading[i]);
        store.SwingLeft[i] = 0f;
        SoccerKick.Cancel(store, i);
        store.SlideBall[i] = int.MinValue;
        float cooldown = store.Id[i] == store.Soccer.HumanId ? s.PlayerSlideCooldownSeconds : s.SlideCooldownSeconds;
        store.SlideCooldown[i] = MathF.Max(Duration(s) + MathF.Max(0f, s.SlideGetUpSeconds), cooldown);
        if (store.Soccer.Dribbler == store.Id[i])
            store.Soccer.EndDribble();
        store.Soccer.Slides++;
        return true;
    }

    private static float Duration(SoccerSettings s) => MathF.Max(0.05f, s.SlideSeconds);

    /// <summary>Mob <paramref name="i"/>'s burst speed (m/s): <see cref="SoccerSettings.PlayerSlideSpeed"/> for the human, else <see cref="SoccerSettings.SlideSpeed"/>.</summary>
    public static float Speed(MobStore store, int i)
    {
        SoccerSettings s = store.Soccer.Settings;
        return MathF.Max(0f, store.Id[i] == store.Soccer.HumanId ? s.PlayerSlideSpeed : s.SlideSpeed);
    }

    /// <summary>Integrates the linear slowdown exactly, including a step crossing into recovery. Heading stays fixed.</summary>
    public static bool Move(MobStore store, int i, float dt, PlayingField? field = null, Vector2 worldOffset = default)
    {
        SoccerSettings s = store.Soccer.Settings;
        float duration = Duration(s), before = store.Left[i], after = before + MathF.Max(0f, dt);
        float a = Math.Clamp(before, 0f, duration), b = Math.Clamp(after, 0f, duration);
        float metres = Speed(store, i) * ((b - a) - (b * b - a * a) / (2f * duration));
        store.Desired[i] = MobBrain.Forward(store.Heading[i]) * MathF.Max(0f, metres);
        if (field != null)
        {
            int team = SoccerTeams.TeamOf(store.Kind[i]);
            Vector2 at = store.Position[i] + worldOffset;
            bool chaser = (team >= 0 && store.Id[i] == store.Soccer.Chaser[team]) || store.Id[i] == store.Soccer.HumanId;
            if (!chaser && field.Contains(at) && !field.Contains(at + store.Desired[i]))
                store.Desired[i] = field.Nearest(at + store.Desired[i]) - at;
        }
        store.Left[i] = after;
        return after < duration + MathF.Max(0f, s.SlideGetUpSeconds);
    }

    /// <summary>Slide layer: ease down over 0.1 s, hold through the burst, ease upright during recovery.</summary>
    public static float Pose(MobStore store, int i)
    {
        if (store.Action[i] != MobAction.Slide)
            return 0f;
        SoccerSettings s = store.Soccer.Settings;
        float time = store.Left[i], duration = Duration(s);
        float up = s.SlideGetUpSeconds > 0f ? Math.Clamp((time - duration) / s.SlideGetUpSeconds, 0f, 1f) : time >= duration ? 1f : 0f;
        float down = Math.Clamp(time / 0.1f, 0f, 1f);
        return down * down * (3f - 2f * down) * (1f - up * up * (3f - 2f * up));
    }

    /// <summary>Two moving circles touch if their relative segment reaches within their combined radius.</summary>
    public static bool SweptHit(Vector2 from, Vector2 to, Vector2 targetFrom, Vector2 targetTo, float radius)
    {
        Vector2 a = from - targetFrom, delta = (to - targetTo) - a;
        float squared = delta.LengthSquared();
        float t = squared > 1e-10f ? Math.Clamp(-a.Dot(delta) / squared, 0f, 1f) : 0f;
        return (a + delta * t).LengthSquared() <= radius * radius;
    }

    /// <summary>
    /// After actual movement: sweep the hips and extended foot over the active part of the slide. Each ball
    /// can be hit once; stunned or recently recovered bodies cannot be stunned again. High bodies/balls miss.
    /// </summary>
    public static void Hits(MobStore store, MobKindSettings[] kinds, in MobSenses senses, ReadOnlySpan<Vector2> previous, float dt,
        List<MobEvent>? events)
    {
        if (!(dt > 0f))
            return;
        SoccerSettings s = store.Soccer.Settings;
        for (int i = 0; i < store.Count; i++)
        {
            if (store.Action[i] != MobAction.Slide || store.Left[i] - dt >= Duration(s))
                continue;
            Vector2 dir = MobBrain.Forward(store.Heading[i]);
            float radius = MathF.Max(0f, s.SlideRadius) * store.Scale[i];
            Vector2 foot = dir * (MathF.Max(0f, s.SlideFootAhead) * store.Scale[i]);
            Vector2 from = previous[i] + foot, to = store.Position[i] + foot;
            float bottom = store.GroundHeight[i], top = bottom + MathF.Max(0f, s.SlideHeight) * store.Scale[i];
            // A dribbler in a jump takes its ball over the slide with it.
            int dribbler = SoccerDribble.IndexOf(store, store.Soccer.Dribbler);
            bool hopped = dribbler >= 0 && SoccerHeader.Jumping(store, dribbler);
            foreach (KickablePumpkin ball in senses.BallSpan)
            {
                if (ball.Id == store.SlideBall[i] || ball.Height > s.SlideHeight || (hopped && ball.Id == store.Soccer.DribbleBall))
                    continue;
                if (!SweptHit(from, to, ball.Position, ball.Position, radius + PumpkinKicks.Radius))
                    continue;
                Vector2 velocity = dir.Rotated(Mathf.DegToRad(MobRandom.Range(ref store.Rng[i], -s.SlideSpreadDegrees, s.SlideSpreadDegrees)))
                    * MathF.Max(0f, s.SlideBallSpeed);
                events?.Add(MobEvent.Of(store, i, MobEventKind.TackledBall) with
                {
                    Position = new Vector3(to.X, bottom, to.Y), Aim = from, Pumpkin = ball.Id, Mob = store.Id[i], Velocity = velocity,
                });
                store.SlideBall[i] = ball.Id;
            }
            for (int j = 0; j < store.Count; j++)
            {
                if (j == i || !MobKinds.IsSkeletal(store.Kind[j]) || store.Goal[j] >= 0 || SoccerHeader.Jumping(store, j)
                    || store.Action[j] == MobAction.Stunned || store.SlideImmune[j] > 0f || store.Lift[j] >= s.SlideHeight)
                    continue;
                MobBody body = MobBody.Of(store, j, kinds[(int)store.Kind[j]], store.Position[j]);
                if (body.Bottom >= top || body.Top <= bottom)
                    continue;
                float reach = radius + body.Radius;
                bool hit = SweptHit(from, to, previous[j], store.Position[j], reach)
                    || SweptHit(previous[i], store.Position[i], previous[j], store.Position[j], reach);
                if (!hit)
                    continue;
                // Use the burst velocity without its initial full-speed knockback: the victim flies a short
                // distance as with Death's hit, instead of being catapulted 12 m by the tackle speed.
                if (MobBrain.StunFrom(store, j, kinds[(int)store.Kind[j]], previous[i], dir * 2f))
                {
                    store.Soccer.SlideBodyHits++;
                    events?.Add(MobEvent.Of(store, j, MobEventKind.Stunned) with { Mob = store.Id[i], Target = store.Id[j] });
                }
            }
        }
    }

    /// <summary>One probabilistic attempt per team think, by the chaser/presser at an opposing dribbler 3–4 m ahead.</summary>
    public static void Choose(MobStore store, in MobSenses senses)
    {
        SoccerMatch match = store.Soccer;
        if (match.Phase != SoccerPhase.Play || match.Settings.SlideChance <= 0f || senses.BallSpan.Length == 0)
            return;
        int d = SoccerDribble.IndexOf(store, match.Dribbler);
        if (d < 0 || store.Action[d] == MobAction.Stunned)
            return;
        KickablePumpkin ball = senses.BallSpan[0];
        SoccerSettings s = match.Settings;
        if (ball.Height > s.SlideHeight)
            return;
        int opponent = SoccerTeams.TeamOf(store.Kind[d]);
        float min = MathF.Max(0f, MathF.Min(s.SlideMinMeters, s.SlideMaxMeters));
        float max = MathF.Max(min, MathF.Max(s.SlideMinMeters, s.SlideMaxMeters));
        for (int i = 0; i < store.Count; i++)
        {
            int team = SoccerTeams.TeamOf(store.Kind[i]);
            if (team < 0 || team == opponent || store.Role[i] < 0 || store.Goal[i] >= 0 || store.SlideCooldown[i] > 0f
                || !MobBrain.Overridable(store, i) || (store.Id[i] != match.Chaser[team] && store.Id[i] != match.Presser[team]))
                continue;
            Vector2 off = store.Position[d] - store.Position[i];
            float distance = off.Length();
            if (distance < min || distance > max)
                continue;
            Vector2 aim = ball.Position + ball.Velocity * 0.12f - store.Position[i];
            if (aim.LengthSquared() < 1e-6f || MathF.Abs(MobBrain.Forward(store.Heading[i]).AngleTo(aim)) > Mathf.DegToRad(Math.Clamp(s.SlideConeDegrees, 0f, 90f)))
                continue;
            Vector2 dir = aim.Normalized();
            // A runner pulling away faster than the slide's average burst is a poor tackle angle.
            if (store.Velocity[d].Dot(dir) > MathF.Max(0f, s.SlideSpeed) * 0.5f)
                continue;
            float reach = 0.5f * MathF.Max(0f, s.SlideSpeed) * Duration(s) + MathF.Max(0f, s.SlideFootAhead) + PumpkinKicks.Radius;
            if (aim.LengthSquared() > reach * reach || MobRandom.Next01(ref store.Rng[i]) >= Math.Clamp(s.SlideChance, 0f, 1f))
                continue;
            Begin(store, i, dir);
        }
    }
}
