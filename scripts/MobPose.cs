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
    /// distance the action has left. No action poses the body yet (the
    /// behaviour tasks add theirs here), so every mob stands upright.
    /// </summary>
    public static MobPose Of(MobStore store, int i) => store.Action[i] switch
    {
        _ => default,
    };
}
