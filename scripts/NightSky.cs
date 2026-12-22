using Godot;

namespace Meadow;

/// <summary>
/// The night sky's shader globals (sky.gdshader): the moon's direction (<c>moon_direction</c>,
/// <see cref="SkyEphemeris.MoonDirection"/>), the rotation from scene directions to the stars' equatorial
/// frame (<c>star_basis</c>) and the star catalogue (<c>star_cells</c>, <see cref="StarCatalogue"/>) with the <see cref="MilkyWay"/>;
/// and how far night has fallen, for the haze's colour. <see cref="SceneSettings"/> sets it with the sun.
/// </summary>
public static class NightSky
{
    /// <summary>The haze's colour at night (the day's is the lighting preset's).</summary>
    public static readonly Color Fog = new(0.07f, 0.085f, 0.13f);

    /// <summary>The moonless night sky's light on open ground (lux): airglow, zodiacal light and the stars, no moon and no
    /// town. 0.8 mlux is the US National Park Service's natural reference (Night Skies metrics guide); clear
    /// nights measure 0.6 to 0.9 (Jechow et al. 2018, arXiv 1807.10593). The full moon gives 50 to 300 times that.</summary>
    public const float StarlightLux = 0.0008f;

    /// <summary>The starlight as the mean radiance of the sky, in scene units before any exposure: what a white ground
    /// under it shows, in the units of <see cref="Purkinje.CdPerUnit"/>.</summary>
    public const float StarlightRadiance = StarlightLux / Purkinje.SunIlluminanceLux * Atmosphere.ReferenceSunEnergy;

    /// <summary>0 by day, 1 at night.</summary>
    public static float Amount { get; private set; }

    /// <summary>Toward the sun (the haze's glow follows it, Haze.cs).</summary>
    public static Vector3 SunDirection { get; private set; } = Vector3.Up;

    /// <summary>Night by the sun's height (the y of its unit direction): day until just
    /// after sunset, full night once the sun is about 12° down (nautical dusk).</summary>
    public static float AmountAt(float sunHeight) => 1f - Mathf.SmoothStep(-0.21f, 0.03f, sunHeight);

    private static readonly StringName MoonGlobal = "moon_direction", BasisGlobal = "star_basis", CellsGlobal = "star_cells",
        DiskScaleGlobal = "moon_disk_scale";
    private static bool _starsPublished;

    /// <param name="equatorialToScene"><see cref="SkyEphemeris.EquatorialToScene"/> for the scene's time.</param>
    /// <param name="phaseAngleDeg">The moon's phase angle (<see cref="SkyEphemeris.PhaseAngleDeg"/>).</param>
    public static void Set(float amount, Vector3 sun, Vector3 moon, Basis equatorialToScene, float phaseAngleDeg)
    {
        if (!_starsPublished)
        {
            RenderingServer.GlobalShaderParameterSet(CellsGlobal, StarCatalogue.Texture());
            MilkyWay.Publish();
            _starsPublished = true;
        }
        SunDirection = sun;
        ShaderGlobals.Publish(MoonGlobal, moon);
        // As a mat4 (as atmo_aerial_view_proj): the shader takes its mat3.
        ShaderGlobals.Publish(BasisGlobal, new Projection(new Transform3D(equatorialToScene.Transposed(), Vector3.Zero)));
        ShaderGlobals.Publish(DiskScaleGlobal, 1f / Mathf.Max(SkyEphemeris.LommelSeeligerDiskMean(phaseAngleDeg), 1e-3f));
        Amount = amount;
    }

    /// <summary>Back to day (when the scene leaves, so the next one doesn't start at night).</summary>
    public static void Reset()
    {
        Amount = 0f;
        SunDirection = Vector3.Up;
    }
}
