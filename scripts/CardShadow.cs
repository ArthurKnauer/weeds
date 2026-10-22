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
/// shaded by another card when the ray from it towards the sun passes through
/// that card's silhouette. For its shadow, the occluder stands as a billboard
/// turned towards the sun (the shortest rotation from facing the viewer):
/// the sun sees it face-on, so its silhouette is never smeared, as on a card
/// seen edge-on in side light. The silhouette is still the one the viewer
/// sees, so the shadow's shape is right in back and front light and
/// plausible in between. The sky shader follows the ray per
/// pixel (<c>six_way_shadow_hit</c> in <c>shaders/six_way.gdshaderinc</c>,
/// mirrored by <see cref="Hit"/>; parity test) and samples the occluder's
/// alpha there; <see cref="Occluders"/> lists, once per frame, which cards
/// can shade which, so each pixel only follows the ray to those.
/// </summary>
public static class CardShadow
{
    /// <summary>Occluder indices of all cards together: <c>occluder_indices</c> in
    /// <c>shaders/sky.gdshader</c> holds them four to a vec4.</summary>
    public const int MaxOccluderIndices = 1024;

    /// <summary><see cref="Hit"/>'s answer when the occluder is not towards the sun from the point.</summary>
    public static readonly Vector2 NoHit = new(2f, 2f);

    /// <summary><paramref name="card"/> as it casts its shadow: its outline scaled by
    /// <paramref name="scale"/> about its centre (the sky shader scales <c>cloud_size</c> by
    /// <c>six_way_shadow_scale</c> the same way).</summary>
    public static ShadowCard Occluder(ShadowCard card, float scale) => card with { HalfSize = card.HalfSize * scale };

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
    /// passes <paramref name="card"/> turned towards the sun, in its card-local coordinates (inside: both
    /// within ±1); <see cref="NoHit"/> if the card's centre is not towards the sun from the point.</summary>
    public static Vector2 Hit(Vector3 point, Vector3 sun, ShadowCard card)
    {
        Vector3 centre = card.Direction * card.Range;
        float t = (centre - point).Dot(sun);
        if (t <= 0f)
            return NoHit;
        return Local(point + sun * t - centre, sun, card, Frame(card.Direction));
    }

    public static bool Inside(Vector2 local) => Mathf.Abs(local.X) < 1f && Mathf.Abs(local.Y) < 1f;

    /// <summary>Card-local coordinates of <paramref name="offset"/> (metres from the card's centre, in the
    /// plane facing the sun): turned back onto the card's own plane by the shortest rotation from ±sun
    /// to the card's direction, then measured along its right and up.</summary>
    private static Vector2 Local(Vector3 offset, Vector3 sun, ShadowCard card, (Vector3 Right, Vector3 Up) frame)
    {
        Vector3 facing = sun.Dot(card.Direction) >= 0f ? sun : -sun;
        float c = facing.Dot(card.Direction);
        Vector3 v = facing.Cross(card.Direction);
        Vector3 onCard = offset * c + v.Cross(offset) + v * (v.Dot(offset) / (1f + c));
        return new Vector2(onCard.Dot(frame.Right) / (card.HalfSize.X * card.Range),
            onCard.Dot(frame.Up) / (card.HalfSize.Y * card.Range));
    }

    /// <summary>Whether any point of <paramref name="receiver"/> can be shaded by <paramref name="occluder"/>:
    /// the receiver's rectangle moved along the sun onto the occluder's sun-facing plane (a
    /// parallelogram, spanned by the moved corners) overlaps the occluder. Conservative: never
    /// misses a <see cref="Hit"/>.</summary>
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
        Vector3 centre = occluder.Direction * occluder.Range;
        Vector2 lo = new(float.MaxValue, float.MaxValue), hi = new(float.MinValue, float.MinValue);
        bool towards = false;
        foreach (Vector3 p in corners)
        {
            float t = (centre - p).Dot(sun);
            towards |= t > 0f;
            Vector2 local = Local(p + sun * t - centre, sun, occluder, frame);
            lo = new Vector2(Mathf.Min(lo.X, local.X), Mathf.Min(lo.Y, local.Y));
            hi = new Vector2(Mathf.Max(hi.X, local.X), Mathf.Max(hi.Y, local.Y));
        }
        return towards && lo.X < 1f && hi.X > -1f && lo.Y < 1f && hi.Y > -1f;
    }

    /// <summary>For each card, the indices of the other cards that may shade it: card i's run in
    /// <paramref name="indices"/> starts at <c>spans[i].X</c> and holds <c>spans[i].Y</c> of them (the sky
    /// shader's <c>cloud_occluders</c> and <c>occluder_indices</c>), each casting a shadow
    /// <paramref name="shadowScale"/> times its size (<see cref="Occluder"/>). Returns how many occluders did not
    /// fit: those cast no shadow. Each card's corners and frame are worked out once, so the n² pair
    /// tests are a few dot products each.</summary>
    public static int Occluders(IReadOnlyList<ShadowCard> cards, Vector3 sun, Span<Vector2> spans, Span<float> indices,
        float shadowScale = 1f)
    {
        int dropped = 0, used = 0;
        int count = cards.Count;
        Span<Vector3> corners = count <= 64 ? stackalloc Vector3[4 * count] : new Vector3[4 * count];
        Span<(Vector3 Right, Vector3 Up)> frames = count <= 64 ? stackalloc (Vector3, Vector3)[count] : new (Vector3, Vector3)[count];
        for (int i = 0; i < count; i++)
        {
            Corners(cards[i], corners.Slice(4 * i, 4));
            frames[i] = Frame(cards[i].Direction);
        }
        for (int i = 0; i < count; i++)
        {
            int start = used;
            for (int j = 0; j < count; j++)
            {
                if (j == i || !MayShadow(corners.Slice(4 * i, 4), Occluder(cards[j], shadowScale), frames[j], sun))
                    continue;
                if (used < indices.Length)
                    indices[used++] = j;
                else
                    dropped++;
            }
            spans[i] = new Vector2(start, used - start);
        }
        return dropped;
    }
}
