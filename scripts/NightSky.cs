using System.Collections.Generic;
using Godot;

namespace Meadow;

/// <summary>
/// How far night has fallen, from the sun's height, and what it does to the
/// sky: the linear copies of the sky colours (<see cref="ShaderGlobals"/>)
/// blend towards <see cref="Colors"/> by it, so the sky, the ambient light it
/// gives and everything lit by it analytically (the grass fuzz) darken
/// together, while the day colours (a lighting preset's, or tuned) stay as
/// set. The sky shader gets it as <c>sky_night</c> for the stars, and the
/// full moon's direction (opposite the sun) as <c>moon_direction</c>.
/// <see cref="SceneSettings"/> sets it with the sun.
/// </summary>
public static class NightSky
{
    /// <summary>
    /// The night sky (sRGB), by the day colour global it replaces: a moonlit blue, made 1.5 times as bright
    /// (each sRGB value, 2026-11-05, the user's call; was (0.05, 0.075, 0.16), (0.11, 0.14, 0.21), (0.13, 0.13, 0.18)).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, Vector3> Colors = new Dictionary<string, Vector3>
    {
        ["sky_zenith_color"] = new Vector3(0.05f, 0.075f, 0.16f) * Brightness,
        ["sky_horizon_color"] = new Vector3(0.11f, 0.14f, 0.21f) * Brightness,
        ["sky_sunset_color"] = new Vector3(0.13f, 0.13f, 0.18f) * Brightness,
    };

    /// <summary>The night sky's brightness factor on its sRGB colours.</summary>
    public const float Brightness = 1.5f;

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
        ShaderGlobals.RefreshLinearCopies();
    }

    /// <summary>Back to day (when the scene leaves, so the next one doesn't start at night).</summary>
    public static void Reset()
    {
        Amount = 0f;
        ShaderGlobals.Publish(NightGlobal, 0f);
        ShaderGlobals.RefreshLinearCopies();
    }
}
