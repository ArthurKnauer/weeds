// The physical sky's aerial perspective for Godot shaders (docs/hillaire-sky-plan.md step 7):
// the froxels AtmosphereLuts builds each frame (atmosphere_luts.glsl.gdshaderinc pass 5), looked
// up by a point's offset from the camera through the view-projection they were built with
// (atmo_aerial_view_proj), so the lookup matches the build even when the frame's camera differs
// (no lag; other cameras and directions off the view fall back). Off the froxels (behind or
// beside the view, past atmo_aerial_params.x km) an analytic fallback: the extinction at the camera
// thinning with height (haze_optical_depth per channel) toward the sky-view colour behind the point.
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

// The air between the camera and a point to_point (m, world axes) away: rgb the light it scatters
// toward the camera, a the mean transmittance (the point's share that shows through); t_rgb the
// transmittance per channel (the froxels store the mean: aerial_channel_transmittance spreads it).
vec4 aerial_perspective_rgb(vec3 to_point, out vec3 t_rgb) {
	float len = length(to_point);
	t_rgb = vec3(1.0);
	if (len <= 0.0) {
		return vec4(0.0, 0.0, 0.0, 1.0);
	}
	vec3 uvw;
	if (aerial_froxel_uvw(to_point, atmo_aerial_view_proj, atmo_aerial_params, uvw)) {
		vec4 s = aerial_froxel_near_fade(textureLod(atmo_aerial, uvw, 0.0), len, atmo_aerial_params.x);
		t_rgb = aerial_channel_transmittance(s.a, atmo_aerial_fallback.rgb);
		return s;
	}
	float d = len * 0.001;
	vec3 dir = to_point / len;
	float h = atmo_aerial_fallback.w;
	t_rgb = vec3(exp(-haze_optical_depth(d, 0.0, dir.y, atmo_aerial_fallback.r, h)),
			exp(-haze_optical_depth(d, 0.0, dir.y, atmo_aerial_fallback.g, h)),
			exp(-haze_optical_depth(d, 0.0, dir.y, atmo_aerial_fallback.b, h)));
	vec3 behind = normalize(vec3(dir.x, max(dir.y, 0.01), dir.z));
	vec3 sky = textureLod(atmo_skyview, atmo_skyview_uv_of(behind, atmo_sun_direction, atmo_view_radius_km), 0.0).rgb;
	return vec4(sky * (1.0 - t_rgb), dot(t_rgb, vec3(1.0 / 3.0)));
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
