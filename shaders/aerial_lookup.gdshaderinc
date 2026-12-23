// The air between the camera and a point, from the physical sky's textures: the one copy of the
// lookup and its maths, for the scene shaders and the sky (aerial.gdshaderinc) and SunshineClouds3's
// resolve (GLSL), which pass their own bindings of the same textures. Plain GLSL valid in Godot's
// shading language too; include sky_haze and atmosphere_maths first.
// Parity test: tests/TestRunner.Haze.cs.
#ifndef AERIAL_LOOKUP_GDSHADERINC
#define AERIAL_LOOKUP_GDSHADERINC

// Where the froxels end (m): their last slice's centre (AtmosphereLutKernels.AerialSlices = 32).
float aerial_end_m(float max_km) {
	const float w = 1.0 - 0.5 / 32.0;
	return max_km * 1000.0 * w * w;
}

// How much of all the air on a ray, from height_km above the camera on, its first dist_km hold,
// weighed by what shows through (0 at none, 1 at the ray's end); t: their transmittance.
// fallback: rgb the extinction at the camera (km⁻¹), a its scale height (km).
vec3 aerial_tail_share(float dist_km, float height_km, float dir_y, vec4 fallback, out vec3 t) {
	vec3 depth = fallback.rgb * haze_optical_depth(dist_km, height_km, dir_y, 1.0, fallback.a);
	t = exp(-depth);
	if (dir_y <= 0.0) {
		return vec3(1.0) - t; // no end: the air only thickens
	}
	vec3 all = fallback.rgb * (exp(-height_km / fallback.a) * fallback.a / max(dir_y, 1e-6));
	return clamp((vec3(1.0) - t) / max(vec3(1.0) - exp(-all), vec3(1e-6)), vec3(0.0), vec3(1.0));
}

// rgb the light the air scatters toward the camera, a its mean transmittance, t_rgb per channel, for a
// point to_point (m, world axes) from the camera. Up to their end the froxels. Past it their last
// slice plus the air beyond, whose light is what the sky behind (sun's and moon's, less what the
// clouds' shadows took out) has over the slice, by the share of that air in front of the point: so
// there is no step at the froxels' end, and the farthest things fade into the sky drawn behind them.
// Off the view the same from the camera on.
// params, view_proj: aerial.gdshaderinc's; sun, moon: toward them; radius_km: atmo_view_radius_km.
vec4 aerial_lookup(sampler3D froxels, sampler3D shadow_loss, sampler2D sky_sun, sampler2D sky_moon, mat4 view_proj, vec4 params,
		vec4 fallback, vec3 sun, vec3 moon, float radius_km, vec3 to_point, out vec3 t_rgb) {
	float len = length(to_point);
	t_rgb = vec3(1.0);
	if (len <= 0.0) {
		return vec4(0.0, 0.0, 0.0, 1.0);
	}
	vec4 near = vec4(0.0, 0.0, 0.0, 1.0);
	vec3 loss = vec3(0.0);
	float start = 0.0;
	vec3 uvw;
	if (aerial_froxel_in_view(to_point, view_proj, params, uvw)) {
		near = aerial_froxel_near_fade(textureLod(froxels, uvw, 0.0), len, params.x);
		t_rgb = aerial_channel_transmittance(near.a, fallback.rgb);
		start = aerial_end_m(params.x);
		if (len <= start) {
			return near;
		}
		loss = textureLod(shadow_loss, uvw, 0.0).rgb;
	}
	vec3 dir = to_point / len;
	// The sky behind; for a point below the horizon the lowest sky (the planet's edge, which dips under
	// level as the camera rises), so the ground plane meets the sky drawn above it.
	float edge = -sqrt(max((radius_km - ATMO_BOTTOM_KM) * (radius_km + ATMO_BOTTOM_KM), 0.0)) / radius_km;
	vec3 behind = normalize(vec3(dir.x, max(dir.y, edge + 0.001), dir.z));
	vec3 sky = textureLod(sky_sun, atmo_skyview_uv_of(behind, sun, radius_km), 0.0).rgb
			+ textureLod(sky_moon, atmo_skyview_uv_of(behind, moon, radius_km), 0.0).rgb;
	vec3 t_tail;
	vec3 share = aerial_tail_share((len - start) * 0.001, start * 0.001 * dir.y, dir.y, fallback, t_tail);
	t_rgb *= t_tail;
	return vec4(near.rgb + max(sky - loss - near.rgb, vec3(0.0)) * share, dot(t_rgb, vec3(1.0 / 3.0)));
}

#endif
