// The physical sky's aerial perspective for Godot shaders (docs/hillaire-sky-plan.md step 7):
// the froxels AtmosphereLuts builds each frame (atmosphere_luts.glsl.gdshaderinc pass 5), looked
// up by a point's offset from the camera through the view-projection they were built with
// (atmo_aerial_view_proj), so the lookup matches the build even when the frame's camera differs
// (no lag). Past their end and off the view the air goes on analytically: the extinction at the camera
// thinning with height toward the sky behind the point. The maths is aerial_lookup.gdshaderinc's, which
// the clouds' resolve shares.
// The includer declares atmo_skyview and atmo_view_radius_km and includes atmosphere_maths and
// sky_haze (haze_optical_depth) first.
#ifndef AERIAL_GDSHADERINC
#define AERIAL_GDSHADERINC

global uniform sampler3D atmo_aerial : filter_linear, repeat_disable;
global uniform mat4 atmo_aerial_view_proj;  // world offset from the camera to the froxels' clip space
global uniform vec4 atmo_aerial_params;     // x farthest slice (km), y 1 / margin, z far ring's half size (m), w on
global uniform vec4 atmo_aerial_fallback;   // rgb extinction at the camera (km⁻¹), w its scale height (km)
global uniform sampler3D atmo_aerial_shadow_loss : filter_linear, repeat_disable; // beside atmo_aerial: the sun light the clouds' shadows took out (rgb)
global uniform vec4 atmo_aerial_shadow_params; // x the clouds' floor (km, world height), w on
// Also declared in sky_common.gdshaderinc, under the same guard.
#ifndef ATMO_SUN_DIRECTION_DECLARED
#define ATMO_SUN_DIRECTION_DECLARED
global uniform vec3 atmo_sun_direction;     // toward the sun (the sky view's)
#endif
global uniform sampler2D atmo_skyview_moon : filter_linear, repeat_disable; // the sky lit by the moon
global uniform vec3 moon_direction; // toward the moon (NightSky.cs)
#include "res://shaders/aerial_lookup.gdshaderinc"

// The air between the camera and a point to_point (m, world axes) away: rgb the light it scatters
// toward the camera, a the mean transmittance (the point's share that shows through); t_rgb the
// transmittance per channel (the froxels store the mean: aerial_channel_transmittance spreads it).
vec4 aerial_perspective_rgb(vec3 to_point, out vec3 t_rgb) {
	return aerial_lookup(atmo_aerial, atmo_aerial_shadow_loss, atmo_skyview, atmo_skyview_moon, atmo_aerial_view_proj, atmo_aerial_params,
			atmo_aerial_fallback, atmo_sun_direction, moon_direction, atmo_view_radius_km, to_point, t_rgb);
}

vec4 aerial_perspective(vec3 to_point) {
	vec3 t_rgb;
	return aerial_perspective_rgb(to_point, t_rgb);
}

// The single-scattered sun light the clouds' shadows took out of the air between the camera and a
// point to_point (m) away (AtmosphereLutKernels.AerialShadowLoss: unshadowed minus shadowed in-scatter,
// exactly 0 without clouds); 0 off the froxels. The sky above the horizon subtracts it from the sky
// view (which has no cloud shadows) up to the clouds' floor: in-world sun shafts (sky-todo 1b item 8).
vec3 aerial_shadow_loss(vec3 to_point) {
	vec3 uvw;
	if (atmo_aerial_shadow_params.w <= 0.0 || !aerial_froxel_uvw(to_point, atmo_aerial_view_proj, atmo_aerial_params, uvw)) {
		return vec3(0.0);
	}
	return textureLod(atmo_aerial_shadow_loss, uvw, 0.0).rgb;
}

#endif
