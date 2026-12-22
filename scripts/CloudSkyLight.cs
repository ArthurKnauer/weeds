using Godot;

namespace Meadow;

/// <summary>
/// The light our sky sheds on a cloud, for SunshineClouds3's ambient
/// (<see cref="VolumetricClouds3"/>). Scene units, linear: the radiance a white diffuse
/// surface lit by it would have, as Godot's ambient light from the sky.
/// </summary>
/// <param name="Above">The sky seen by a surface facing up: the cosine-weighted average of the
/// upper hemisphere: the sky light on a cloud.</param>
/// <param name="Ground">The meadow's radiance seen from above: the light from below.</param>
public readonly record struct CloudSkyLight(Vector3 Above, Vector3 Ground)
{
    /// <summary>sky_horizon_of() (sky_haze.gdshaderinc): how far the horizon turns to the sunset colour on the
    /// sun's side (guarded by a unit test against its source).</summary>
    internal const float SunsetShare = 0.85f;

    /// <summary>The physical sky's light on a cloud (docs/hillaire-sky-plan.md step 6): above, the sky's
    /// irradiance at the clouds' height / π (the radiance a white surface there has); below, the meadow
    /// lit by the sun (as a Godot light, colour × energy) and the sky at the ground.</summary>
    public static CloudSkyLight FromModel(AtmosphereSkyLight sky, Vector3 toLight, Vector3 lightRadiance, Vector3 groundAlbedo) =>
        new(sky.CloudIrradiance / Mathf.Pi, sky.GroundRadiance(groundAlbedo, lightRadiance, toLight.Y));
}
