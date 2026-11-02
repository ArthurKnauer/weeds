using System;

namespace Meadow;

/// <summary>
/// How a mob holds its whole body this frame (docs/spooky-mobs.md, *Poses*):
/// the models aren't rigged, so a hop, a tilt, lying down, a spin or a squash
/// moves the whole mesh, through the instance's basis
/// (<see cref="Mobs.PackInstance"/>). All zero (<c>default</c>) is standing
/// upright, and packs exactly as the yaw-only transform did before poses.
///
/// The basis is <c>yaw(heading + Yaw) · pitch · roll · squash</c>, about the
/// feet (the mesh origin), then lifted by <see cref="Hop"/>: the pitch and roll
/// turn the figure about its own (yawed) axes, and the squash scales it last,
/// along the figure's own up.
/// </summary>
public readonly record struct MobPose(float Hop = 0f, float Pitch = 0f, float Roll = 0f, float Yaw = 0f, float Squash = 0f)
{
    /// <summary>The most <see cref="Squash"/> takes: flatter would blow up the width that keeps the volume.</summary>
    public const float MaxSquash = 0.9f;

    // Hop: lift of the feet above the ground (m).
    // Pitch: forward lean (rad) about the figure's right (+X): +π/2 lies it on its front, the head along the heading.
    // Roll: sideways lean (rad) about the figure's front (+Z): positive tips the head to −X, its right.
    // Yaw: turn (rad) on top of the heading, about +Y (a spin), without changing the heading itself.
    // Squash: the height lost, as a fraction: 0.4 leaves 0.6 of the height and widens x and z by
    // 1/√0.6 so the volume stays; negative stretches. Clamped to MaxSquash.

    /// <summary>True for the upright pose, which packs as the plain yaw.</summary>
    public bool IsZero => Hop == 0f && Pitch == 0f && Roll == 0f && Yaw == 0f && Squash == 0f;

    /// <summary>The scale along the figure's up (y) and across it (x and z), keeping the volume.</summary>
    public (float Up, float Across) Scale()
    {
        float up = 1f - MathF.Min(Squash, MaxSquash);
        return (up, 1f / MathF.Sqrt(up));
    }

    /// <summary>
    /// The pose of mob <paramref name="i"/>, from its action and the time or
    /// distance the action has left, by its kind's settings (<paramref name="kind"/>).
    /// A startled mob hops: a parabola up to <see cref="MobKindSettings.HopHeight"/>
    /// over <see cref="MobKindSettings.HopSeconds"/>. A mimicking skeleton squashes by
    /// what its <see cref="MobStore.Left"/> holds (the crouch it copies) and lifts by its
    /// <see cref="MobStore.Lift"/> (the jump it copies). A confused zombie wobbles
    /// (<see cref="ConfusedAt"/>; its spin turns the heading itself), a hugging one bumps
    /// forward (<see cref="HugAt"/>). A dizzy mummy tilts back (the bonk), then wobbles
    /// (<see cref="DizzyAt"/>); a napping one lies flat on its back (<see cref="NapAt"/>), a woken
    /// one jumps up from there (<see cref="WokenAt"/>). A stunned skeleton stands, shaking on its feet
    /// (<see cref="ShockAt"/>; its rig shakes too); a squashed one lies flat, wobbling (<see cref="SquashedAt"/>).
    /// The other actions stand upright.
    /// </summary>
    public static MobPose Of(MobStore store, int i, MobKindSettings kind) => store.Action[i] switch
    {
        MobAction.Startled => new MobPose(Hop: HopAt(store.Left[i], kind.HopSeconds, kind.HopHeight)),
        MobAction.Mimic => new MobPose(Hop: store.Lift[i], Squash: store.Left[i]),
        MobAction.Confused => ConfusedAt(kind.IgnoreSeconds - store.Cooldown[i], store.Left[i], kind),
        MobAction.Hug => HugAt(store.Left[i], kind),
        MobAction.Dizzy => DizzyAt(store.Left[i], store.Cooldown[i], kind),
        MobAction.Nap => NapAt(store.Left[i], store.Cooldown[i], kind),
        MobAction.Woken => WokenAt(store.Left[i], kind),
        MobAction.Stunned => ShockAt(store.Left[i], kind),
        MobAction.Squashed => SquashedAt(kind.SquashedSeconds - store.Left[i], kind),
        _ => default,
    };

    /// <summary>
    /// A figure pitched by <paramref name="pitch"/> (rad; negative leans it back), lifted so its back
    /// stays on the ground: the poses turn about the feet, so a figure tilted back by a would sink
    /// <see cref="MobKindSettings.BackDepth"/> · |sin a| into it (its back, behind the feet; the
    /// figure's height only ever lifts the rest).
    /// </summary>
    public static MobPose BackTilt(float pitch, MobKindSettings kind) =>
        new(Hop: MathF.Max(0f, kind.BackDepth) * MathF.Abs(MathF.Sin(MathF.Min(0f, pitch))), Pitch: pitch);

    /// <summary>
    /// A napping mummy <paramref name="elapsed"/> seconds into its nap with <paramref name="left"/> to
    /// go: it lies down to <see cref="MobKindSettings.NapPitchDegrees"/> (flat on its back) over
    /// <see cref="MobKindSettings.NapTipSeconds"/>, eased, and gets up over the last as long, its
    /// back on the ground throughout (<see cref="BackTilt"/>).
    /// </summary>
    public static MobPose NapAt(float elapsed, float left, MobKindSettings kind)
    {
        float lie = kind.NapTipSeconds > 0f ? Math.Clamp(MathF.Min(elapsed, left) / kind.NapTipSeconds, 0f, 1f) : 1f;
        return BackTilt(kind.NapPitchDegrees * (MathF.PI / 180f) * Smooth(lie), kind);
    }

    /// <summary>
    /// A mummy woken from its nap with <paramref name="left"/> seconds of its
    /// <see cref="MobKindSettings.WakeSeconds"/> to go: it stands up from lying flat over the first half,
    /// eased, while it hops (<see cref="HopAt"/>, <see cref="MobKindSettings.HopHeight"/>) over the whole.
    /// </summary>
    public static MobPose WokenAt(float left, MobKindSettings kind)
    {
        float t = kind.WakeSeconds > 0f ? Math.Clamp(1f - left / kind.WakeSeconds, 0f, 1f) : 1f;
        MobPose tilt = BackTilt(kind.NapPitchDegrees * (MathF.PI / 180f) * (1f - Smooth(MathF.Min(1f, 2f * t))), kind);
        return tilt with { Hop = tilt.Hop + HopAt(left, kind.WakeSeconds, kind.HopHeight) };
    }

    /// <summary>
    /// A dizzy mummy <paramref name="elapsed"/> seconds after its bonk with <paramref name="left"/> to
    /// go: first the bonk, a backward tilt to <see cref="MobKindSettings.BonkPitchDegrees"/> and back
    /// (half a sine) over <see cref="MobKindSettings.BonkSeconds"/>, then a roll wobble of
    /// ±<see cref="MobKindSettings.WobbleDegrees"/> at <see cref="MobKindSettings.WobbleHz"/>, faded in and
    /// out over <see cref="WobbleFadeSeconds"/> (its spin turns the heading itself).
    /// </summary>
    public static MobPose DizzyAt(float elapsed, float left, MobKindSettings kind)
    {
        elapsed = MathF.Max(0f, elapsed);
        if (elapsed < kind.BonkSeconds)
            return BackTilt(-MathF.Max(0f, kind.BonkPitchDegrees) * (MathF.PI / 180f) * MathF.Sin(MathF.PI * elapsed / kind.BonkSeconds), kind);
        float spinning = elapsed - MathF.Max(0f, kind.BonkSeconds);
        float fade = Math.Clamp(MathF.Min(spinning, left) / WobbleFadeSeconds, 0f, 1f);
        float wobble = kind.WobbleDegrees * (MathF.PI / 180f) * MathF.Sin(2f * MathF.PI * kind.WobbleHz * spinning);
        return new MobPose(Roll: wobble * fade);
    }

    // Smoothstep on [0, 1]: eases a lying down or getting up in and out.
    private static float Smooth(float t) => t * t * (3f - 2f * t);

    /// <summary>
    /// How strong a stunned mob's shock is with <paramref name="left"/> seconds of its
    /// <see cref="MobKindSettings.StunSeconds"/> to go: 1 at the hit, easing out to 0 at the end,
    /// (left / seconds)² (fast at first, then slower, ending smoothly). 0 for a kind that isn't stunned.
    /// </summary>
    public static float ShockStrength(float left, MobKindSettings kind)
    {
        if (!(kind.StunSeconds > 0f))
            return 0f;
        float t = Math.Clamp(left / kind.StunSeconds, 0f, 1f);
        return t * t;
    }

    /// <summary>Mob <paramref name="i"/>'s shock strength (<see cref="ShockStrength"/>) while it is stunned, else 0: drives the rig's shock layer (<see cref="RigDrive.Shock"/>).</summary>
    public static float ShockOf(MobStore store, int i, MobKindSettings kind) =>
        store.Action[i] == MobAction.Stunned ? ShockStrength(store.Left[i], kind) : 0f;

    /// <summary>
    /// A stunned mob with <paramref name="left"/> seconds to go shaking on its feet: a roll of
    /// ±<see cref="MobKindSettings.ShockRollDegrees"/> at <see cref="MobKindSettings.ShockHz"/>,
    /// scaled by <see cref="ShockStrength"/> (strongest at the hit), from 0 at the hit's moment.
    /// Was the collapse's rattle (spooky-mobs tasks 5 and 19).
    /// </summary>
    public static MobPose ShockAt(float left, MobKindSettings kind)
    {
        float elapsed = MathF.Max(0f, kind.StunSeconds - left);
        float shake = kind.ShockRollDegrees * (MathF.PI / 180f) * MathF.Sin(2f * MathF.PI * kind.ShockHz * elapsed);
        return new MobPose(Roll: shake * ShockStrength(left, kind));
    }

    /// <summary>
    /// A mob squashed by the player's landing <paramref name="elapsed"/> seconds ago: flat at once
    /// (<see cref="MaxSquash"/>, as wide as keeps its volume, the feet on the ground), springing back up
    /// like jelly by up to <see cref="MobKindSettings.SquashedWobble"/> of its height, sin² at
    /// <see cref="MobKindSettings.SquashedWobbleHz"/> (a bounce up and back per period), dying away as
    /// (1 − t / <see cref="MobKindSettings.SquashedWobbleSeconds"/>)²; flat and still afterwards.
    /// </summary>
    public static MobPose SquashedAt(float elapsed, MobKindSettings kind)
    {
        float t = MathF.Max(0f, elapsed), seconds = kind.SquashedWobbleSeconds;
        if (!(t < seconds))
            return new MobPose(Squash: MaxSquash);
        float fade = 1f - t / seconds, wave = MathF.Sin(MathF.PI * kind.SquashedWobbleHz * t);
        float wobble = Math.Clamp(kind.SquashedWobble, 0f, MaxSquash) * fade * fade * wave * wave;
        return new MobPose(Squash: MaxSquash - wobble);
    }

    /// <summary>How long (s) a confused zombie's wobble takes to fade in at the start and out at the end.</summary>
    public const float WobbleFadeSeconds = 0.15f;

    /// <summary>
    /// A confused zombie <paramref name="elapsed"/> seconds after it gave up, with
    /// <paramref name="left"/> to go: a roll of ±<see cref="MobKindSettings.WobbleDegrees"/> at
    /// <see cref="MobKindSettings.WobbleHz"/>, faded in and out over <see cref="WobbleFadeSeconds"/>.
    /// </summary>
    public static MobPose ConfusedAt(float elapsed, float left, MobKindSettings kind)
    {
        elapsed = MathF.Max(0f, elapsed);
        float fade = Math.Clamp(MathF.Min(elapsed, left) / WobbleFadeSeconds, 0f, 1f);
        float wobble = kind.WobbleDegrees * (MathF.PI / 180f) * MathF.Sin(2f * MathF.PI * kind.WobbleHz * elapsed);
        return new MobPose(Roll: wobble * fade);
    }

    /// <summary>
    /// A hugging zombie <paramref name="time"/> seconds into a bump: it pitches forward to
    /// <see cref="MobKindSettings.HugPitchDegrees"/> and back, (1 − cos) / 2, at <see cref="MobKindSettings.HugBumpHz"/>.
    /// </summary>
    public static MobPose HugAt(float time, MobKindSettings kind)
    {
        float bump = 0.5f * (1f - MathF.Cos(2f * MathF.PI * kind.HugBumpHz * time));
        return new MobPose(Pitch: MathF.Max(0f, kind.HugPitchDegrees) * (MathF.PI / 180f) * bump);
    }

    /// <summary>
    /// The lift (m) of a hop of <paramref name="height"/> over <paramref name="seconds"/>
    /// with <paramref name="left"/> seconds to go: 4h · t(1 − t), t the fraction gone,
    /// 0 at both ends and <paramref name="height"/> in the middle (a thrown body's arc).
    /// </summary>
    public static float HopAt(float left, float seconds, float height)
    {
        if (seconds <= 0f)
            return 0f;
        float t = Math.Clamp(1f - left / seconds, 0f, 1f);
        return 4f * MathF.Max(0f, height) * t * (1f - t);
    }
}
