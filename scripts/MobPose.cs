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
    /// what its <see cref="MobStore.Left"/> holds (the crouch it copies), a collapsed one
    /// lies flat and rattles (<see cref="CollapsedAt"/>). A confused zombie wobbles
    /// (<see cref="ConfusedAt"/>; its spin turns the heading itself), a hugging one bumps
    /// forward (<see cref="HugAt"/>). The other actions stand upright.
    /// </summary>
    public static MobPose Of(MobStore store, int i, MobKindSettings kind) => store.Action[i] switch
    {
        MobAction.Startled => new MobPose(Hop: HopAt(store.Left[i], kind.HopSeconds, kind.HopHeight)),
        MobAction.Mimic => new MobPose(Squash: store.Left[i]),
        MobAction.Collapsed => CollapsedAt(store.Left[i], kind),
        MobAction.Confused => ConfusedAt(kind.IgnoreSeconds - store.Cooldown[i], store.Left[i], kind),
        MobAction.Hug => HugAt(store.Left[i], kind),
        _ => default,
    };

    /// <summary>How long (s) a collapsing skeleton takes to drop flat, and to pop back up at the end.</summary>
    public const float CollapseDropSeconds = 0.08f, CollapsePopSeconds = 0.15f;

    /// <summary>
    /// A collapsed skeleton with <paramref name="left"/> seconds to go: it drops to
    /// <see cref="MobKindSettings.CollapseSquash"/> over <see cref="CollapseDropSeconds"/>,
    /// rattles (a roll of ±<see cref="MobKindSettings.RattleDegrees"/> at <see cref="MobKindSettings.RattleHz"/>)
    /// and pops back up over the last <see cref="CollapsePopSeconds"/>; the rattle fades with the squash.
    /// </summary>
    public static MobPose CollapsedAt(float left, MobKindSettings kind)
    {
        float elapsed = MathF.Max(0f, kind.CollapseSeconds - left);
        float flat = Math.Clamp(MathF.Min(elapsed / CollapseDropSeconds, left / CollapsePopSeconds), 0f, 1f);
        float rattle = kind.RattleDegrees * (MathF.PI / 180f) * MathF.Sin(2f * MathF.PI * kind.RattleHz * elapsed);
        return new MobPose(Roll: rattle * flat, Squash: kind.CollapseSquash * flat);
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
