using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

public enum CloudKind { Horizon, Puff, Wisp }

/// <summary>One slice of the photo-cloud texture array (see <c>tools/build_clouds.py</c>).</summary>
/// <param name="Rect">Content rectangle in slice UV (v points down): x0, y0, x1, y1.</param>
/// <param name="BaseV">Slice v where the cloud body ends; rests on the cloud base altitude.</param>
/// <param name="Aspect">Content width / height.</param>
public readonly record struct CloudSprite(int Layer, CloudKind Kind, Vector4 Rect, float BaseV, float Aspect);

/// <summary>A population of clouds of one kind, in metres.</summary>
public readonly record struct CloudBand(
    CloudKind Kind, int Count, float MinDistance, float MaxDistance,
    float MinAltitude, float MaxAltitude, float MinWidth, float MaxWidth);

/// <summary>A cloud placed in a wrapping square tile of side <see cref="Tile"/> around the origin.</summary>
public readonly record struct CloudInstance(
    int Sprite, Vector2 Offset, float Altitude, float Width, bool Flip,
    float MinDistance, float MaxDistance, float Tile);

/// <summary>A cloud as seen from the viewer: a camera-facing card at infinity.</summary>
/// <param name="Direction">Unit direction from the eye to the card centre.</param>
/// <param name="HalfSize">Half extents of the card as tangents (width, height).</param>
/// <param name="Distance">Horizontal distance in metres.</param>
public readonly record struct CloudCard(Vector3 Direction, Vector2 HalfSize, float Distance);

/// <summary>
/// Physically based placement of photo clouds. Every cloud lives at a real
/// distance and altitude, so the familiar cues come out on their own: bases
/// of a cloud layer line up and sink towards the horizon with distance,
/// far clouds are small and the Earth's curvature hides the farthest ones.
/// </summary>
public static class CloudLayout
{
    public const float EarthRadius = 6_371_000f;

    /// <summary>Elevation angle (radians) of a point at <paramref name="altitude"/> seen
    /// <paramref name="distance"/> away, including the drop due to Earth's curvature.</summary>
    public static float Elevation(float distance, float altitude, float eyeHeight)
    {
        float drop = distance * distance / (2f * EarthRadius);
        return Mathf.Atan2(altitude - drop - eyeHeight, distance);
    }

    /// <summary>Angle (radians) by which the true horizon lies below eye level.
    /// Written as atan(sqrt(2Rh + h^2) / R), not acos(R / (R + h)), which loses
    /// all precision in float for eye heights of a few metres.</summary>
    public static float HorizonDip(float eyeHeight)
    {
        float h = Mathf.Max(eyeHeight, 0f);
        return Mathf.Atan(Mathf.Sqrt(2f * EarthRadius * h + h * h) / EarthRadius);
    }

    /// <summary>Deterministically scatters clouds for each band. Positions are
    /// jittered on a grid so clouds neither clump nor line up, and a band
    /// cycles through all its sprites before repeating one.</summary>
    public static List<CloudInstance> Scatter(IReadOnlyList<CloudSprite> sprites, IReadOnlyList<CloudBand> bands, int seed)
    {
        var rng = new Random(seed);
        var result = new List<CloudInstance>();
        foreach (CloudBand band in bands)
        {
            var pool = new List<int>();
            for (int i = 0; i < sprites.Count; i++)
                if (sprites[i].Kind == band.Kind)
                    pool.Add(i);
            if (pool.Count == 0 || band.Count == 0)
                continue;

            float tile = 2f * band.MaxDistance;
            int cells = (int)Mathf.Ceil(Mathf.Sqrt(band.Count));
            float cell = tile / cells;
            int[] order = Shuffled(cells * cells, rng);
            int[] sprite = Shuffled(pool.Count, rng);

            for (int i = 0; i < band.Count; i++)
            {
                int c = order[i];
                var offset = new Vector2(
                    (c % cells + (float)rng.NextDouble()) * cell - tile / 2f,
                    (c / cells + (float)rng.NextDouble()) * cell - tile / 2f);
                result.Add(new CloudInstance(
                    pool[sprite[i % pool.Count]], offset,
                    Lerp(band.MinAltitude, band.MaxAltitude, rng),
                    Lerp(band.MinWidth, band.MaxWidth, rng),
                    rng.Next(2) == 0, band.MinDistance, band.MaxDistance, tile));
            }
        }
        return result;
    }

    /// <summary>Horizontal offset from the viewer, wrapped into the instance's tile so the
    /// field is endless in every direction for any drift or viewer position.</summary>
    public static Vector2 Relative(CloudInstance cloud, Vector2 drift, Vector2 viewer)
    {
        Vector2 p = cloud.Offset + drift - viewer;
        return new Vector2(Wrap(p.X, cloud.Tile), Wrap(p.Y, cloud.Tile));
    }

    /// <summary>1 inside the band, fading to 0 over <paramref name="fade"/> metres at
    /// both ends, so clouds drifting through the tile dissolve instead of popping.</summary>
    public static float BandFade(CloudInstance cloud, float distance, float fade)
    {
        float near = Mathf.Clamp((distance - cloud.MinDistance) / fade, 0f, 1f);
        float far = Mathf.Clamp((cloud.MaxDistance - distance) / fade, 0f, 1f);
        return Smooth(near) * Smooth(far);
    }

    /// <summary>Card for a cloud whose body ends (sprite <see cref="CloudSprite.BaseV"/>)
    /// at its altitude, <paramref name="relative"/> metres away horizontally.</summary>
    public static CloudCard Project(CloudInstance cloud, CloudSprite sprite, Vector2 relative, float eyeHeight)
    {
        float distance = relative.Length();
        float height = cloud.Width / sprite.Aspect;
        float belowBase = (sprite.Rect.W - sprite.BaseV) / (sprite.Rect.W - sprite.Rect.Y);
        float baseY = cloud.Altitude - distance * distance / (2f * EarthRadius) - eyeHeight;
        var centre = new Vector3(relative.X, baseY + (0.5f - belowBase) * height, relative.Y);
        float range = centre.Length();
        return new CloudCard(centre / range, new Vector2(cloud.Width, height) / (2f * range), distance);
    }

    private static float Wrap(float value, float size) => value - size * Mathf.Floor(value / size + 0.5f);

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static float Lerp(float a, float b, Random rng) => a + (b - a) * (float)rng.NextDouble();

    private static int[] Shuffled(int count, Random rng)
    {
        int[] items = new int[count];
        for (int i = 0; i < count; i++)
            items[i] = i;
        rng.Shuffle(items);
        return items;
    }
}
