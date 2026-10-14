using Godot;

namespace Meadow;

/// <summary>
/// CPU mirror of the world functions in <c>shaders/world.gdshaderinc</c>.
/// The terrain is displaced on the GPU; this lets gameplay code (player
/// grounding, chunk bounds) sample the exact same surface, and
/// <see cref="WorldData"/> bake what the plants need. Keep both in sync; the
/// GPU parity tests (tests/TestRunner.Terrain.cs) fail when they drift.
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

    /// <summary><see cref="ValueNoise"/> and its gradient (<c>world_value_noise_d</c>).</summary>
    public static float ValueNoise(float px, float py, out float dx, out float dy)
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
        float dux = 30f * fx * fx * (fx * (fx - 2f) + 1f);
        float duy = 30f * fy * fy * (fy * (fy - 2f) + 1f);
        float k = a - b - c + d;
        dx = dux * (b - a + k * uy);
        dy = duy * (c - a + k * ux);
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

    /// <summary>Slope of <see cref="Height"/> (dh/dx, dh/dz), analytic like <c>world_height_d</c>.</summary>
    public static Vector2 Slope(float x, float z)
    {
        float px = x * 0.0045f, py = z * 0.0045f;
        float amp = 0.5f, scale = 1f, hx = 0f, hy = 0f;
        for (int i = 0; i < 4; i++)
        {
            ValueNoise(px, py, out float dx, out float dy);
            hx += dx * scale * amp;
            hy += dy * scale * amp;
            px = px * 2.03f + 17.13f;
            py = py * 2.03f + 9.71f;
            amp *= 0.5f;
            scale *= 2.03f;
        }
        ValueNoise(x * 0.025f + 31.7f, z * 0.025f + 7.3f, out float sx, out float sy);
        return new Vector2(hx / 0.9375f * (0.0045f * 34f) + sx * (0.025f * 1.6f),
            hy / 0.9375f * (0.0045f * 34f) + sy * (0.025f * 1.6f));
    }

    /// <summary>Meadow dryness before its curve (<c>world_dryness_noise</c>).</summary>
    public static float DrynessNoise(float x, float z) =>
        ValueNoise(x * 0.018f - 53.1f, z * 0.018f + 11.9f) * 0.7f
        + ValueNoise(x * 0.07f + 5.3f, z * 0.07f - 21.7f) * 0.3f;

    /// <summary>Tip colour clumps (<c>world_clump</c>).</summary>
    public static float Clump(float x, float z) => ValueNoise(x * 0.13f + 3.1f, z * 0.13f + 8.7f);
}
