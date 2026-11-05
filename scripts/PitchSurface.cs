using System;
using Godot;

namespace Meadow;

/// <summary>A level pitch and 5 m apron, joined smoothly to the meadow over 8 m. Shared by ground physics and baked rendering.</summary>
public static class PitchSurface
{
    public sealed record Surface(PlayingField Field, float Level);
    public static Surface? Current { get; private set; }
    public static int Version { get; private set; }
    public static void Configure(PlayingField field)
    {
        Current = new Surface(field, WorldNoise.Height(field.Centre.X, field.Centre.Y));
        Version++;
    }
    public static void Reset() { Current = null; Version++; }
    public static float Height(float x, float z) => Height(x, z, Current);
    public static float Height(float x, float z, Surface? surface)
    {
        float natural = WorldNoise.Height(x, z);
        if (surface == null) return natural;
        Vector2 at = new(x, z);
        float distance = at.DistanceTo(surface.Field.Nearest(at, 5f));
        float t = Math.Clamp(distance / 8f, 0f, 1f);
        float blend = 1f - t * t * (3f - 2f * t);
        return Mathf.Lerp(natural, surface.Level, blend);
    }
    public static Vector2 Slope(float x, float z, Surface? surface)
    {
        if (surface == null) return WorldNoise.Slope(x, z);
        const float d = 0.05f;
        return new((Height(x + d, z, surface) - Height(x - d, z, surface)) / (2f * d),
            (Height(x, z + d, surface) - Height(x, z - d, surface)) / (2f * d));
    }
}
