// The far meadow's light on level ground: what terrain.gdshader's far ground gets from the directional light (sun or
// moon), the grass's fuzz and the sky, for the ground plane the sky draws past the far ring (sky.gdshader). One light
// model, or the ring's edge shows: the ring's canopy shades itself, a bare plane does not.
// Include after far_meadow.gdshaderinc and world.gdshaderinc.
#ifndef FAR_MEADOW_LIGHT_GDSHADERINC
#define FAR_MEADOW_LIGHT_GDSHADERINC

#include "res://shaders/grass_canopy.gdshaderinc"
#include "res://shaders/canopy_light.gdshaderinc"

// The directional light (colour x energy; along sun_direction, sun or moon) and the sky's light per unit albedo
// (irradiance / PI), from AtmosphereLuts.cs.
global uniform vec3 atmo_ground_light;
global uniform vec3 atmo_ground_sky;
// The terrain material's ground_fuzz (x) and far_translucency (y), mirrored by Terrain.cs as far_meadow_tone.
global uniform vec2 far_meadow_sheen;

// Standard deviation of the ground's slope along an axis, of the 24 m the ring draws (tested: "The far ground plane").
const float FAR_MEADOW_SLOPE = 0.067;

// The mean normal of the rolling ground as seen from view: slopes that face the eye show more of themselves, those
// turned away hide. Weighted by the area seen, a Gaussian slope leans toward the eye by its variance x the view's
// cotangent, up to sqrt(pi / 2) standard deviations at a grazing view.
vec3 far_meadow_seen_normal(vec3 view) {
	float across = length(view.xz);
	float lean = FAR_MEADOW_SLOPE * across / max(view.y, 1e-4);
	lean = FAR_MEADOW_SLOPE * lean / (1.0 + lean / 1.2533);
	return normalize(vec3(view.xz / max(across, 1e-4) * lean, 1.0).xzy);
}

// Radiance toward view (unit, to the eye) of far ground, level on the whole; cloud_light: the light's share through the clouds.
vec3 far_meadow_radiance(vec3 albedo, vec3 view, float cloud_light) {
	vec3 n = far_meadow_seen_normal(view);
	float f0 = 0.16 * FAR_MEADOW_SPECULAR * FAR_MEADOW_SPECULAR;
	float canopy_sky = grass_mean_sky_visibility();
	float canopy = blade_height * (1.0 + dry_growth * FAR_MEADOW_MEAN_DRYNESS * meadow_dryness);
	vec3 diffuse = vec3(0.0);
	vec3 specular = vec3(0.0);
	canopy_light(n, sun_direction, view, PI * atmo_ground_light, canopy_sun(canopy_mean_sun_through(canopy)) * cloud_light, true,
			FAR_MEADOW_ROUGHNESS, albedo, vec3(far_meadow_sheen.y) * canopy_forward_scatter(view, sun_direction),
			fuzz_sun * canopy_sky * far_meadow_sheen.x, 0.5, f0, 1.0, vec3(0.0), vec3(0.0), 0.0, diffuse, specular);
	return albedo * (diffuse + atmo_ground_sky) + specular + grass_fuzz(n, view, canopy_sky) * far_meadow_sheen.x;
}

#endif
