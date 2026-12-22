using Godot;

namespace Meadow;

/// <summary>
/// How far night has fallen, from the sun's height. The sky shader gets it as
/// <c>sky_night</c> for the stars, and the full moon's direction (opposite the
/// sun) as <c>moon_direction</c>.
/// <see cref="SceneSettings"/> sets it with the sun.
/// </summary>
public static class NightSky
{
    /// <summary>The haze's colour at night (the day's is the lighting preset's).</summary>
    public static readonly Color Fog = new(0.07f, 0.085f, 0.13f);

    /// <summary>0 by day, 1 at night.</summary>
    public static float Amount { get; private set; }

    /// <summary>Night by the sun's height (the y of its unit direction): day until just
    /// after sunset, full night once the sun is about 12° down (nautical dusk).</summary>
    public static float AmountAt(float sunHeight) => 1f - Mathf.SmoothStep(-0.21f, 0.03f, sunHeight);

    private static readonly StringName NightGlobal = "sky_night", MoonGlobal = "moon_direction";

    public static void Set(float amount, Vector3 sunDirection)
    {
        ShaderGlobals.Publish(MoonGlobal, -sunDirection);
        if (amount == Amount)
            return;
        Amount = amount;
        ShaderGlobals.Publish(NightGlobal, amount);
    }

    /// <summary>Back to day (when the scene leaves, so the next one doesn't start at night).</summary>
    public static void Reset()
    {
        Amount = 0f;
        ShaderGlobals.Publish(NightGlobal, 0f);
    }
}
