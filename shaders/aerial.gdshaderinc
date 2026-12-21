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
global uniform vec3 atmo_sun_direction;     // toward the sun (the sky view's)

// The air between the camera and a point to_point (m, world axes) away: rgb the light it scatters
// toward the camera, a the mean transmittance (the point's share that shows through).
vec4 aerial_perspective(vec3 to_point) {
	float len = length(to_point);
	float d = len * 0.001;
	if (len <= 0.0) {
		return vec4(0.0, 0.0, 0.0, 1.0);
	}
	vec4 clip = atmo_aerial_view_proj * vec4(to_point, 0.0);
	float w = sqrt(d / atmo_aerial_params.x);
	if (clip.w > 0.0 && w <= 1.0) {
		vec2 uv = clip.xy / clip.w * atmo_aerial_params.y * 0.5 + 0.5;
		if (all(greaterThanEqual(uv, vec2(0.0))) && all(lessThanEqual(uv, vec2(1.0)))) {
			vec4 s = textureLod(atmo_aerial, vec3(uv, max(w, 0.5 / 32.0)), 0.0);
			// Nearer than the first slice's centre: fade with the distance.
			float fade = min(w * 64.0 * w * 64.0, 1.0);
			return vec4(s.rgb * fade, 1.0 - (1.0 - s.a) * fade);
		}
	}
	vec3 dir = to_point / len;
	float h = atmo_aerial_fallback.w;
	vec3 t = vec3(exp(-haze_optical_depth(d, 0.0, dir.y, atmo_aerial_fallback.r, h)),
			exp(-haze_optical_depth(d, 0.0, dir.y, atmo_aerial_fallback.g, h)),
			exp(-haze_optical_depth(d, 0.0, dir.y, atmo_aerial_fallback.b, h)));
	vec3 behind = normalize(vec3(dir.x, max(dir.y, 0.01), dir.z));
	vec3 sky = textureLod(atmo_skyview, atmo_skyview_uv_of(behind, atmo_sun_direction, atmo_view_radius_km), 0.0).rgb;
	return vec4(sky * (1.0 - t), dot(t, vec3(1.0 / 3.0)));
}

// aerial_perspective() as Godot's FOG (mix(colour, rgb, a)): a = 1 - T, rgb = in-scatter / a.
vec4 aerial_fog(vec3 to_point) {
	vec4 ap = aerial_perspective(to_point);
	float a = 1.0 - ap.a;
	return vec4(ap.rgb / max(a, 1e-5), a);
}

#endif
