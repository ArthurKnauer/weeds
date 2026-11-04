using System;
using Godot;

namespace Meadow;

/// <summary>
/// A short procedural act a mirroring skeleton plays while it stands in front of the player
/// (docs/spooky-mobs.md, task 22): picked by the brain (<see cref="MobActs.Step"/>), played by the
/// rig as a layer (<see cref="MobRig"/>). Byte enum, dense from 0; nothing stores it by number.
/// </summary>
public enum MobAct : byte
{
    /// <summary>No act: <see cref="MobStore.ActLeft"/> is the gap before the next one.</summary>
    None,
    /// <summary>The head nods to a beat.</summary>
    HeadBob,
    /// <summary>It rolls left and right stepping on the spot, legs alternating, without moving.</summary>
    Waddle,
    /// <summary>The skull turns a full turn about its neck, eased in and out, the body still.</summary>
    HeadSpin,
    /// <summary>
    /// The right leg swings back, then through the pumpkin and up, then down (<see cref="MobAction.Kick"/>):
    /// the brain plays it, not <see cref="MobActs.Step"/>, and the foot meets the pumpkin at
    /// <see cref="MobActs.KickContactShare"/> of its length.
    /// </summary>
    Kick,
}

/// <summary>
/// The acts' rules (docs/spooky-mobs.md, task 22): a mob of a kind with act weights
/// (<see cref="MobKindSettings.HeadBobWeight"/> …, the skeleton) that mirrors the player
/// (<see cref="MobAction.Mimic"/>), stands in front of it (inside the camera's horizontal view,
/// <see cref="MobSenses.IsWatched(in MobSenses, Vector2, float, float)"/>) and stands still (no copied
/// step, crouch or jump) plays one act at a time after a random gap
/// (<see cref="MobKindSettings.ActGapMinSeconds"/> … <see cref="MobKindSettings.ActGapMaxSeconds"/>), each
/// act and length drawn from the mob's own stream (<see cref="MobStore.Rng"/>). Anything else (a copied
/// move, the player looking away, a stun, a stomp, a hop) cuts the act off at once and the gap starts
/// again once it may act; the rig fades the act out (<see cref="MobRig"/>), so the cut looks smooth.
/// Plain static functions over the store, no allocation.
/// </summary>
public static class MobActs
{
    /// <summary><see cref="MobStore.ActLeft"/> of a mob that may not act now: no gap drawn yet (one is when it may).</summary>
    public const float NoGap = -1f;

    /// <summary>The share of the kick (<see cref="MobAct.Kick"/>) at which the foot meets the pumpkin.</summary>
    public const float KickContactShare = 0.55f;

    /// <summary>A copied step slower than this (m/s) still counts as standing.</summary>
    public const float StillSpeed = 0.05f;

    /// <summary>The range (s) each act's length is drawn from (a head bob 1–2 s, as the plan says).</summary>
    public static (float Min, float Max) Length(MobAct act) => act switch
    {
        MobAct.HeadBob => (1f, 2f),
        MobAct.Waddle => (1.5f, 2.5f),
        MobAct.HeadSpin => (1.2f, 1.6f),
        _ => (0f, 0f),
    };

    /// <summary><paramref name="kind"/>'s weight for <paramref name="act"/> (negative counts as 0).</summary>
    public static float Weight(MobKindSettings kind, MobAct act) => MathF.Max(0f, act switch
    {
        MobAct.HeadBob => kind.HeadBobWeight,
        MobAct.Waddle => kind.WaddleWeight,
        MobAct.HeadSpin => kind.HeadSpinWeight,
        _ => 0f,
    });

    /// <summary>Seconds into mob <paramref name="i"/>'s act (meaningless without one).</summary>
    public static float TimeIn(MobStore store, int i) => store.ActLength[i] - store.ActLeft[i];

    /// <summary>Whether <paramref name="kind"/> acts at all: any act weight above 0 (the skeleton).</summary>
    public static bool Acts(MobKindSettings kind) =>
        Weight(kind, MobAct.HeadBob) + Weight(kind, MobAct.Waddle) + Weight(kind, MobAct.HeadSpin) > 0f;

    /// <summary>
    /// An act by <paramref name="kind"/>'s weights, consuming one random number; <see cref="MobAct.None"/>
    /// when every weight is 0.
    /// </summary>
    public static MobAct Pick(ref uint rng, MobKindSettings kind)
    {
        float bob = Weight(kind, MobAct.HeadBob), waddle = Weight(kind, MobAct.Waddle), spin = Weight(kind, MobAct.HeadSpin);
        float total = bob + waddle + spin;
        if (!(total > 0f))
            return MobAct.None;
        // The checks for zero keep a pick rounded up to the total off an act whose weight is 0.
        float pick = MobRandom.Next01(ref rng) * total;
        if (bob > 0f && (pick < bob || waddle + spin == 0f))
            return MobAct.HeadBob;
        if (waddle > 0f && (pick < bob + waddle || spin == 0f))
            return MobAct.Waddle;
        return MobAct.HeadSpin;
    }

    /// <summary>
    /// Whether mob <paramref name="i"/> may act now, after this step's decisions: it mirrors the player
    /// (<see cref="MobAction.Mimic"/>, so not while stunned, squashed or hopping), stands still (no copied
    /// step faster than <see cref="StillSpeed"/>, no lift, no crouch for a jump, no copied crouch's squash)
    /// and stands in the camera's horizontal view (widened by its <see cref="MobKindSettings.Radius"/>).
    /// </summary>
    public static bool CanAct(MobStore store, int i, MobKindSettings kind, in MobSenses senses, float dt)
    {
        if (store.Action[i] != MobAction.Mimic || store.Lift[i] != 0f || store.Anticipation[i] != 0f || store.Left[i] != 0f)
            return false;
        float still = StillSpeed * dt;
        if (store.Desired[i].LengthSquared() > still * still)
            return false;
        return MobSenses.IsWatched(senses, store.Position[i], kind.Radius, float.PositiveInfinity);
    }

    /// <summary>
    /// Advances every mob's act or gap by <paramref name="dt"/> (&gt; 0), after the brain's step
    /// (<see cref="MobBrain.Decide(MobStore, MobKindSettings[], in MobSenses, float)"/> calls it), by its kind's
    /// settings in <paramref name="kinds"/>. A mob that may not act (<see cref="CanAct"/>) drops its act
    /// and its gap (<see cref="MobActs.NoGap"/>). One that may draws a gap first, counts it down, then
    /// picks an act and its length (<see cref="Length"/>) and counts that down, then draws the next gap:
    /// one number for a gap, two for an act, all from the mob's own stream.
    /// </summary>
    public static void Step(MobStore store, MobKindSettings[] kinds, in MobSenses senses, float dt)
    {
        MobAct[] act = store.Act;
        float[] left = store.ActLeft, length = store.ActLength;
        for (int i = 0; i < store.Count; i++)
        {
            MobKindSettings kind = kinds[(int)store.Kind[i]];
            if (store.Action[i] == MobAction.Kick && act[i] == MobAct.Kick)
                continue; // the brain plays the kick (MobBrain.Kick)
            if (!Acts(kind) || !CanAct(store, i, kind, senses, dt))
            {
                // Cut off (the rig fades it out); the gap starts again once it may act.
                act[i] = MobAct.None;
                left[i] = NoGap;
                continue;
            }
            ref uint rng = ref store.Rng[i];
            if (act[i] != MobAct.None)
            {
                left[i] -= dt;
                if (left[i] <= 0f)
                {
                    act[i] = MobAct.None;
                    left[i] = Gap(ref rng, kind);
                }
                continue;
            }
            if (left[i] < 0f)
            {
                left[i] = Gap(ref rng, kind); // counts from the next step, like any new action
                continue;
            }
            left[i] -= dt;
            if (left[i] > 0f)
                continue;
            MobAct next = Pick(ref rng, kind);
            (float min, float max) = Length(next);
            act[i] = next;
            length[i] = MobRandom.Range(ref rng, min, max);
            left[i] = length[i];
        }
    }

    // A gap (s) uniform in the kind's range, given either way round, one random number.
    private static float Gap(ref uint rng, MobKindSettings kind)
    {
        float a = MathF.Max(0f, kind.ActGapMinSeconds), b = MathF.Max(0f, kind.ActGapMaxSeconds);
        return MobRandom.Range(ref rng, MathF.Min(a, b), MathF.Max(a, b));
    }
}
