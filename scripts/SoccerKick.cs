using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>Where a kick on the run is (<see cref="SoccerKick.Step"/>): winding up or waiting, struck this step, played out, or given up.</summary>
public enum SoccerKickStep : byte { Going, Struck, Over, GaveUp }

/// <summary>
/// The kick on the run (docs/soccer.md, *Kicks without stopping* and *The kick*), the same for a dribbler's pass or
/// shot and a goalie's clearance (and, from task 5, the player's): <see cref="Plan"/> sets it up in the store
/// (<see cref="MobStore.KickKind"/>, <see cref="MobStore.KickAim"/>, <see cref="MobStore.KickSpeed"/>, the wind-up
/// <see cref="MobStore.ChargeLength"/>) with the kicker's aim error and strength error; <see cref="Step"/> runs it: the
/// kicker turns its facing to the target and charges (the arms rising, <see cref="Level"/>) for strength ×
/// <see cref="SoccerSettings.ChargeSeconds"/>, then swings its leg (<see cref="MobStore.SwingLeft"/>) as soon as the
/// ball is within reach and the target within the cone (<see cref="SoccerPlay.MayKick"/>), never stopping; at the
/// swing's contact share it tells the kick (<see cref="MobEventKind.Kicked"/>), which <see cref="Pumpkins"/> turns into
/// the ball's flight (<see cref="Velocity"/>) if the foot still reaches the ball. Plain static functions over the store.
/// </summary>
public static class SoccerKick
{
    /// <summary>How fast (degrees per second) a kicker turns its facing to the target.</summary>
    public const float TurnRateDegrees = 540f;
    /// <summary>A charged kick whose ball doesn't come within reach and cone this long (s) after the wind-up is given up.</summary>
    public const float GiveUpSeconds = 1.5f;

    /// <summary>Explicit launch direction and speed, without a target-height or range correction.
    /// Shared by the manual kick and its initial-velocity guide.</summary>
    public static Vector3 ManualVelocity(Vector2 direction, float loftDegrees, float speed)
    {
        direction = direction.Normalized();
        float angle = Mathf.DegToRad(Math.Clamp(loftDegrees, 0f, 50f));
        return new Vector3(direction.X * Mathf.Cos(angle), Mathf.Sin(angle), direction.Y * Mathf.Cos(angle)) * speed;
    }

    /// <summary>
    /// Plans <paramref name="plan"/> (world XZ) for mob <paramref name="i"/>, the ball at <paramref name="ball"/> (scene XZ),
    /// for receiver <paramref name="receiver"/> (a mob id, or <see cref="PumpkinKicks.NoHitter"/>): its aim turned about the
    /// ball by a normal angle of its <see cref="SoccerStats.AimSigmaDegrees"/>, its speed off by up to
    /// ±<see cref="SoccerSettings.StrengthError"/>, both from its own stream (none for the human, whose kick goes where
    /// it aims); its wind-up from the strength meant. Any swing ends.
    /// </summary>
    public static void Plan(MobStore store, int i, in SoccerKickPlan plan, int receiver, Vector2 ball, Vector2 worldOffset, SoccerSettings s, bool safePass = false)
    {
        ref uint rng = ref store.Rng[i];
        Vector2 off = plan.Aim - worldOffset - ball;
        float error = 0f, strength = 0f;
        if (store.Id[i] != store.Soccer.HumanId && !safePass)
        {
            error = Mathf.DegToRad(SoccerPlay.Normal(ref rng, store.Stats[i].AimSigmaDegrees(s)));
            strength = MobRandom.Range(ref rng, -1f, 1f) * MathF.Max(0f, s.StrengthError);
        }
        store.KickAngle[i] = -1f;
        store.KickTargetHeight[i] = null;
        store.KickKind[i] = plan.Kind;
        store.KickAim[i] = ball + off.Rotated(error);
        store.KickAimMob[i] = receiver;
        store.KickError[i] = error;
        store.KickShot[i] = plan.Shot && plan.Kind == SoccerKickKind.Low && store.Id[i] != store.Soccer.HumanId;
        store.KickSafePass[i] = safePass && receiver >= 0;
        store.KickSpeed[i] = MathF.Max(0f, plan.Speed * (1f + strength));
        store.Charge[i] = 0f;
        store.ChargeLength[i] = SoccerPlay.ChargeFor(SoccerPlay.StrengthFor(plan.Speed, s), s);
        store.SwingLeft[i] = 0f;
    }

    /// <summary>Whether mob <paramref name="i"/>'s swing reaches its contact in the next <paramref name="dt"/> seconds (the step that tells it).</summary>
    public static bool ContactNext(MobStore store, int i, float dt)
    {
        if (!MobBrain.Swinging(store, i) || store.KickKind[i] == SoccerKickKind.None)
            return false;
        float contact = MobRig.KickContactShare * store.SwingLength[i], time = MobBrain.SwingTime(store, i);
        return time < contact && time + dt >= contact;
    }

    /// <summary>
    /// Re-aims mob <paramref name="i"/>'s planned shot at its contact (docs/soccer.md, *Late aim*) in <paramref name="situation"/>
    /// (world XZ; the ball at <paramref name="ball"/>, scene, <paramref name="worldOffset"/> the scene's offset): the aim
    /// <see cref="SoccerPlay.LateAim"/> picks, turned about the ball by the aim error the kick was planned with. Not for the
    /// human's shot, a pass or a chip.
    /// </summary>
    public static void ReAim(MobStore store, int i, in SoccerSituation situation, Vector2 ball, Vector2 worldOffset)
    {
        if (!store.KickShot[i])
            return;
        Vector2 current = store.KickAim[i] + worldOffset;
        Vector2 aim = SoccerPlay.LateAim(situation, current, store.KickSpeed[i]);
        if (aim == current)
            return;
        store.KickAim[i] = ball + (aim - worldOffset - ball).Rotated(store.KickError[i]);
    }

    /// <summary>Drops mob <paramref name="i"/>'s planned kick (the arms drop; a swing under way plays on).</summary>
    public static void Cancel(MobStore store, int i)
    {
        store.KickKind[i] = SoccerKickKind.None;
        store.KickTargetHeight[i] = null;
        store.KickSafePass[i] = false;
        store.Charge[i] = 0f;
        store.ChargeLength[i] = 0f;
    }

    /// <summary>
    /// How far mob <paramref name="i"/>'s arms are raised by its charge (0 hanging … 1 the strongest kick,
    /// <see cref="MobRig"/>'s snow angel): the strength charged so far, up to the one planned; 0 with no kick, and from
    /// the contact on (they drop).
    /// </summary>
    public static float Level(MobStore store, int i, SoccerSettings s)
    {
        if (store.KickKind[i] == SoccerKickKind.None)
            return 0f;
        if (MobBrain.Swinging(store, i) && MobBrain.SwingTime(store, i) >= MobRig.KickContactShare * store.SwingLength[i])
            return 0f;
        return SoccerPlay.StrengthOf(MathF.Min(store.Charge[i], store.ChargeLength[i]), s);
    }

    /// <summary>
    /// One step of mob <paramref name="i"/>'s planned kick of ball <paramref name="ballId"/> at <paramref name="ball"/>
    /// (scene XZ; <paramref name="low"/>: low enough for the foot): it turns to the target, charges, swings once the
    /// wind-up is done and <see cref="SoccerPlay.MayKick"/> allows (the ball within <paramref name="reach"/>), tells the
    /// contact into <paramref name="events"/> (when given) and ends when the swing has played out. A swing under way
    /// with no kick planned (cancelled after the wind-up) plays out too.
    /// </summary>
    public static SoccerKickStep Step(MobStore store, int i, int ballId, Vector2 ball, bool low, float reach, SoccerSettings s, float dt,
        List<MobEvent>? events)
    {
        bool swinging = MobBrain.Swinging(store, i);
        if (store.KickKind[i] == SoccerKickKind.None && !swinging)
            return SoccerKickStep.Over;
        Vector2 at = store.Position[i];
        store.TargetHeading[i] = MobBrain.HeadingTo(store.KickAim[i] - at, store.Heading[i]);
        store.Heading[i] = MobBrain.TurnToward(store.Heading[i], store.TargetHeading[i], Mathf.DegToRad(TurnRateDegrees) * dt);
        if (swinging)
        {
            float contact = MobRig.KickContactShare * store.SwingLength[i];
            bool before = MobBrain.SwingTime(store, i) < contact;
            store.SwingLeft[i] = MathF.Max(0f, store.SwingLeft[i] - dt);
            SoccerKickStep result = SoccerKickStep.Going;
            if (before && MobBrain.SwingTime(store, i) >= contact && store.KickKind[i] != SoccerKickKind.None)
            {
                events?.Add(MobEvent.Of(store, i, MobEventKind.Kicked) with
                {
                    Pumpkin = ballId, Mob = store.Id[i], Target = store.KickAimMob[i], Aim = store.KickAim[i],
                    Kick = store.KickKind[i], Speed = store.KickSpeed[i], LoftDegrees = store.KickAngle[i], TargetHeight = store.KickTargetHeight[i],
                });
                result = SoccerKickStep.Struck;
            }
            if (store.SwingLeft[i] <= 0f)
            {
                Cancel(store, i);
                return SoccerKickStep.Over;
            }
            return result;
        }
        store.Charge[i] += dt;
        if (store.Charge[i] >= store.ChargeLength[i] && low
            && SoccerPlay.MayKick(at, store.Heading[i], ball, store.KickAim[i], reach, s.ConeDegrees))
        {
            store.SwingLength[i] = MathF.Max(0.1f, s.SwingSeconds);
            store.SwingLeft[i] = store.SwingLength[i];
            return SoccerKickStep.Going;
        }
        if (store.Charge[i] > store.ChargeLength[i] + GiveUpSeconds)
        {
            Cancel(store, i);
            return SoccerKickStep.GaveUp;
        }
        return SoccerKickStep.Going;
    }

    /// <summary>The kicking foot at the contact: this far ahead of the kicker's feet, reaching this far round (m, times its size).</summary>
    public const float HitAhead = 0.9f, HitRadius = 0.45f;

    /// <summary>
    /// After the step's movement: a kick whose swing reached its contact this step (<see cref="MobRig.KickContactShare"/>)
    /// stuns the kicker's opponents its foot meets (<see cref="MobBrain.StunFrom"/>: not the goalies, the human, the
    /// airborne, the stunned or immune), as a slide does (<see cref="SoccerSlide.Hits"/>); team-mates are spared.
    /// </summary>
    public static void Hits(MobStore store, MobKindSettings[] kinds, float dt, List<MobEvent>? events)
    {
        if (!(dt > 0f))
            return;
        for (int i = 0; i < store.Count; i++)
        {
            if (!MobBrain.Swinging(store, i))
                continue;
            float contact = MobRig.KickContactShare * store.SwingLength[i], time = MobBrain.SwingTime(store, i);
            if (time < contact || time - dt >= contact)
                continue;
            Vector2 forward = MobBrain.Forward(store.Heading[i]);
            Vector2 foot = store.Position[i] + forward * (HitAhead * store.Scale[i]);
            int team = SoccerTeams.TeamOf(store.Kind[i]);
            for (int j = 0; j < store.Count; j++)
            {
                if (j == i || !MobKinds.IsSkeletal(store.Kind[j]) || store.Lift[j] > 0f || SoccerTeams.TeamOf(store.Kind[j]) == team)
                    continue;
                MobKindSettings kind = kinds[(int)store.Kind[j]];
                float reach = HitRadius * store.Scale[i] + MobBody.Of(store, j, kind, store.Position[j]).Radius;
                if (store.Position[j].DistanceSquaredTo(foot) > reach * reach)
                    continue;
                if (MobBrain.StunFrom(store, j, kind, store.Position[i], forward * 2f))
                {
                    store.Soccer.KickBodyHits++;
                    events?.Add(MobEvent.Of(store, j, MobEventKind.Stunned) with { Mob = store.Id[i], Target = store.Id[j] });
                }
            }
        }
    }

    /// <summary>
    /// The ball's velocity (m/s) for a kick from <paramref name="from"/> (the ball's centre, scene) of
    /// <paramref name="kind"/> at <paramref name="speed"/> toward <paramref name="to"/> (where it aims, the ball's centre
    /// there): a low kick straight at it, <see cref="SoccerSettings.LowKickDegrees"/> up; a lob on the arc that lands
    /// there (<see cref="PumpkinKicks.Launch"/> with the lob's timing), scaled to <paramref name="speed"/> (its strength error).
    /// </summary>
    public static Vector3 Velocity(Vector3 from, Vector3 to, SoccerKickKind kind, float speed, float gravity, SoccerSettings s)
    {
        if (kind == SoccerKickKind.Lob)
        {
            Vector3 arc = PumpkinKicks.Launch(from, to, gravity, s.LobBaseSeconds, s.LobSecondsPerMetre);
            float length = arc.Length();
            return length > 1e-4f ? arc * (speed / length) : arc;
        }
        var level = new Vector2(to.X - from.X, to.Z - from.Z);
        level = level.LengthSquared() > 1e-8f ? level.Normalized() : Vector2.Zero;
        (float sin, float cos) = MathF.SinCos(Mathf.DegToRad(Math.Clamp(s.LowKickDegrees, 0f, 89f)));
        return new Vector3(level.X * cos, sin, level.Y * cos) * speed;
    }
}
