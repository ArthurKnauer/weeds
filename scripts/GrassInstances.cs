using System;
using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// The MultiMesh instance buffer every grass chunk and LOD level shares.
/// </summary>
public static class GrassInstances
{
    public const int FloatsPerInstance = 16; // 3x4 transform + 4 custom floats

    /// <summary>
    /// Points from the R2 low-discrepancy sequence (every prefix is evenly
    /// spread) with a little jitter, centred on the chunk origin.
    /// </summary>
    public static float[] Generate(int count, float chunkSize, int seed)
    {
        // Double: in float, a * i leaves few bits for the fraction once i is
        // large, which snapped dense layouts to a grid (~5 cm at 50k blades).
        const double a1 = 0.7548776662;
        const double a2 = 0.5698402910;
        var rng = new RandomNumberGenerator { Seed = (ulong)seed };
        float jitter = 0.35f / Mathf.Sqrt(count);

        var buffer = new float[count * FloatsPerInstance];
        for (int i = 0; i < count; i++)
        {
            float u = Mathf.PosMod((float)((0.5 + a1 * i) % 1.0) + rng.RandfRange(-jitter, jitter), 1f);
            float v = Mathf.PosMod((float)((0.5 + a2 * i) % 1.0) + rng.RandfRange(-jitter, jitter), 1f);

            int o = i * FloatsPerInstance;
            // Row-major 3x4 transform: identity basis, origin in the last column.
            buffer[o + 0] = 1f;
            buffer[o + 3] = (u - 0.5f) * chunkSize;
            buffer[o + 5] = 1f;
            buffer[o + 10] = 1f;
            buffer[o + 11] = (v - 0.5f) * chunkSize;
            // Custom data: r = density rank, g = index in this sequence (the
            // blade's random seed, kept when SortWithinBands reorders it).
            buffer[o + 12] = (float)i / count;
            buffer[o + 13] = i;
        }
        return buffer;
    }

    /// <summary>
    /// Reorders the instances in Morton (Z-curve) order of their position
    /// within each band between consecutive <paramref name="prefixCounts"/>,
    /// so blades drawn together lie close together. Every prefix ending at
    /// one of those counts keeps the same set of instances, which the LODs
    /// rely on; rank and seed travel with each instance in its custom data.
    /// </summary>
    public static void SortWithinBands(float[] buffer, IEnumerable<int> prefixCounts, float chunkSize)
    {
        int count = buffer.Length / FloatsPerInstance;
        var ends = new SortedSet<int>(prefixCounts) { count };
        var keys = new uint[count];
        var order = new int[count];
        for (int i = 0; i < count; i++)
        {
            float u = buffer[i * FloatsPerInstance + 3] / chunkSize + 0.5f;
            float v = buffer[i * FloatsPerInstance + 11] / chunkSize + 0.5f;
            keys[i] = Interleave(Quantize(u)) | Interleave(Quantize(v)) << 1;
            order[i] = i;
        }

        int start = 0;
        foreach (int end in ends)
        {
            if (end <= start || end > count)
                continue;
            Array.Sort(keys, order, start, end - start);
            start = end;
        }

        var source = (float[])buffer.Clone();
        for (int i = 0; i < count; i++)
            Array.Copy(source, order[i] * FloatsPerInstance, buffer, i * FloatsPerInstance, FloatsPerInstance);
    }

    private static uint Quantize(float t) => (uint)Mathf.Clamp(t * 65536f, 0f, 65535f);

    // Spreads the low 16 bits of x to the even bits.
    private static uint Interleave(uint x)
    {
        x = (x | x << 8) & 0x00FF00FF;
        x = (x | x << 4) & 0x0F0F0F0F;
        x = (x | x << 2) & 0x33333333;
        x = (x | x << 1) & 0x55555555;
        return x;
    }
}
