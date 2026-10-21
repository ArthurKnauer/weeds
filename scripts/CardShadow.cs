using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>A viewer-facing cloud card as a shadow caster and receiver.</summary>
/// <param name="Direction">Unit direction from the eye to the card's centre; the card's plane is perpendicular to it.</param>
/// <param name="HalfSize">Half extents as tangents, as the sky shader's <c>cloud_size</c> (x &lt; 0: mirrored).</param>
/// <param name="Range">Distance from the eye to the card's centre in metres.</param>
public readonly record struct ShadowCard(Vector3 Direction, Vector2 HalfSize, float Range);

/// <summary>
/// Cloud-on-cloud shadows between relit cloud cards: a point on one card is
/// shaded by another card when the ray from it towards the sun crosses that
/// card's plane inside its silhouette. The sky shader follows the ray per
/// pixel (<c>six_way_shadow_hit</c> in <c>shaders/six_way.gdshaderinc</c>,
/// mirrored by <see cref="Hit"/>; parity test) and samples the occluder's
/// alpha there; <see cref="Occluders"/> lists, once per frame, which cards
/// can shade which, so each pixel only follows the ray to those.
/// </summary>
public static class CardShadow
{
    /// <summary>Occluders per card the sky shader follows (one vec4 of indices).</summary>
    public const int MaxOccluders = 4;

    /// <summary><see cref="Hit"/>'s answer when the sun ray never reaches the card's plane.</summary>
    public static readonly Vector2 NoHit = new(2f, 2f);

    private static (Vector3 Right, Vector3 Up) Frame(Vector3 direction)
    {
        Vector3 right = direction.Cross(Vector3.Up).Normalized();
        return (right, right.Cross(direction));
    }

    /// <summary>The point (metres from the eye) at card-local <paramref name="local"/> (-1..1) on <paramref name="card"/>.</summary>
    public static Vector3 PointOn(ShadowCard card, Vector2 local)
    {
        var (right, up) = Frame(card.Direction);
        return card.Range * (card.Direction + right * (local.X * card.HalfSize.X) + up * (local.Y * card.HalfSize.Y));
    }

    /// <summary>Where the ray from <paramref name="point"/> towards the sun (<paramref name="sun"/>, unit)
    /// meets <paramref name="card"/>'s plane, in its card-local coordinates (inside: both within ±1);
    /// <see cref="NoHit"/> if the ray runs parallel to the plane or away from it.</summary>
    public static Vector2 Hit(Vector3 point, Vector3 sun, ShadowCard card)
    {
        float along = sun.Dot(card.Direction);
        if (Mathf.Abs(along) < 1e-6f)
            return NoHit;
        float t = (card.Range - point.Dot(card.Direction)) / along;
        if (t <= 0f)
            return NoHit;
        return Local(point + sun * t, card);
    }

    public static bool Inside(Vector2 local) => Mathf.Abs(local.X) < 1f && Mathf.Abs(local.Y) < 1f;

    private static Vector2 Local(Vector3 onPlane, ShadowCard card)
    {
        var (right, up) = Frame(card.Direction);
        Vector3 q = onPlane / card.Range;
        return new Vector2(q.Dot(right) / card.HalfSize.X, q.Dot(up) / card.HalfSize.Y);
    }

    /// <summary>Whether any point of <paramref name="receiver"/> can be shaded by <paramref name="occluder"/>:
    /// the receiver's rectangle moved along the sun onto the occluder's plane (a parallelogram,
    /// spanned by the moved corners) overlaps the occluder. Conservative: never misses a <see cref="Hit"/>.</summary>
    public static bool MayShadow(ShadowCard receiver, ShadowCard occluder, Vector3 sun)
    {
        Span<Vector3> corners = stackalloc Vector3[4];
        Corners(receiver, corners);
        return MayShadow(corners, occluder, Frame(occluder.Direction), sun);
    }

    private static void Corners(ShadowCard card, Span<Vector3> corners)
    {
        for (int corner = 0; corner < 4; corner++)
            corners[corner] = PointOn(card, new Vector2(corner % 2 == 0 ? -1f : 1f, corner < 2 ? -1f : 1f));
    }

    private static bool MayShadow(ReadOnlySpan<Vector3> corners, ShadowCard occluder, (Vector3 Right, Vector3 Up) frame, Vector3 sun)
    {
        float along = sun.Dot(occluder.Direction);
        if (Mathf.Abs(along) < 1e-6f)
            return false;
        Vector2 lo = new(float.MaxValue, float.MaxValue), hi = new(float.MinValue, float.MinValue);
        bool towards = false;
        foreach (Vector3 p in corners)
        {
            float t = (occluder.Range - p.Dot(occluder.Direction)) / along;
            towards |= t > 0f;
            Vector3 q = (p + sun * t) / occluder.Range;
            var local = new Vector2(q.Dot(frame.Right) / occluder.HalfSize.X, q.Dot(frame.Up) / occluder.HalfSize.Y);
            lo = new Vector2(Mathf.Min(lo.X, local.X), Mathf.Min(lo.Y, local.Y));
            hi = new Vector2(Mathf.Max(hi.X, local.X), Mathf.Max(hi.Y, local.Y));
        }
        return towards && lo.X < 1f && hi.X > -1f && lo.Y < 1f && hi.Y > -1f;
    }

    /// <summary>For each card, the indices of up to <see cref="MaxOccluders"/> other cards that may
    /// shade it, padded with -1 (the sky shader's <c>cloud_occluders</c>). Returns how many
    /// occluders did not fit: those cast no shadow. Each card's corners and frame are
    /// worked out once, so the n² pair tests are a few dot products each.</summary>
    public static int Occluders(IReadOnlyList<ShadowCard> cards, Vector3 sun, Span<Vector4> lists)
    {
        int dropped = 0;
        int count = cards.Count;
        Span<Vector3> corners = count <= 64 ? stackalloc Vector3[4 * count] : new Vector3[4 * count];
        Span<(Vector3 Right, Vector3 Up)> frames = count <= 64 ? stackalloc (Vector3, Vector3)[count] : new (Vector3, Vector3)[count];
        for (int i = 0; i < count; i++)
        {
            Corners(cards[i], corners.Slice(4 * i, 4));
            frames[i] = Frame(cards[i].Direction);
        }
        Span<float> found = stackalloc float[MaxOccluders];
        for (int i = 0; i < count; i++)
        {
            int n = 0;
            found.Fill(-1f);
            for (int j = 0; j < count; j++)
            {
                if (j == i || !MayShadow(corners.Slice(4 * i, 4), cards[j], frames[j], sun))
                    continue;
                if (n < MaxOccluders)
                    found[n++] = j;
                else
                    dropped++;
            }
            lists[i] = new Vector4(found[0], found[1], found[2], found[3]);
        }
        return dropped;
    }
}
