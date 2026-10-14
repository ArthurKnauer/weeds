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
        const float a1 = 0.7548776662f;
        const float a2 = 0.5698402910f;
        var rng = new RandomNumberGenerator { Seed = (ulong)seed };
        float jitter = 0.35f / Mathf.Sqrt(count);

        var buffer = new float[count * FloatsPerInstance];
        for (int i = 0; i < count; i++)
        {
            float u = Mathf.PosMod(0.5f + a1 * i + rng.RandfRange(-jitter, jitter), 1f);
            float v = Mathf.PosMod(0.5f + a2 * i + rng.RandfRange(-jitter, jitter), 1f);

            int o = i * FloatsPerInstance;
            // Row-major 3x4 transform: identity basis, origin in the last column.
            buffer[o + 0] = 1f;
            buffer[o + 3] = (u - 0.5f) * chunkSize;
            buffer[o + 5] = 1f;
            buffer[o + 10] = 1f;
            buffer[o + 11] = (v - 0.5f) * chunkSize;
            // Custom data: r = density rank.
            buffer[o + 12] = (float)i / count;
        }
        return buffer;
    }
}
