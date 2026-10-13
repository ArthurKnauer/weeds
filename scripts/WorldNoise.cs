using Godot;

namespace Meadow;

/// <summary>
/// CPU mirror of the height function in <c>shaders/world.gdshaderinc</c>.
/// The terrain is displaced on the GPU; this lets gameplay code (player
/// grounding, chunk bounds) sample the exact same surface. Keep both in sync;
/// the height parity test in <c>tests/TestRunner.cs</c> fails when they drift.
/// </summary>
public static class WorldNoise
{
    public static float Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)x * 2376512323u ^ (uint)y * 3625107521u;
            h ^= h >> 13;
            h *= 1274126177u;
            h ^= h >> 16;
            return (h >> 8) * (1.0f / 16777216.0f);
        }
    }

    public static float ValueNoise(float px, float py)
    {
        float ix = Mathf.Floor(px);
        float iy = Mathf.Floor(py);
        float fx = px - ix;
        float fy = py - iy;
        int cx = (int)ix;
        int cy = (int)iy;

        float a = Hash(cx, cy);
        float b = Hash(cx + 1, cy);
        float c = Hash(cx, cy + 1);
        float d = Hash(cx + 1, cy + 1);

        float ux = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
        float uy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
        return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
    }

    public static float Fbm(float px, float py)
    {
        float sum = 0f;
        float amp = 0.5f;
        for (int i = 0; i < 4; i++)
        {
            sum += ValueNoise(px, py) * amp;
            px = px * 2.03f + 17.13f;
            py = py * 2.03f + 9.71f;
            amp *= 0.5f;
        }
        return sum / 0.9375f;
    }

    /// <summary>Terrain elevation in metres at a world-space XZ position.</summary>
    public static float Height(float x, float z)
    {
        float hills = Fbm(x * 0.0045f, z * 0.0045f) - 0.5f;
        float swell = ValueNoise(x * 0.025f + 31.7f, z * 0.025f + 7.3f) - 0.5f;
        return hills * 34f + swell * 1.6f;
    }
}
