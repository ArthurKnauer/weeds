// The aerial-perspective haze for scene shaders: end fragment() (VERTEX in view space there) with
//   SCENE_HAZE_OUTPUT;
// It writes FOG (one amount, the mean transmittance) and scales ALBEDO and EMISSION by the
// per-channel transmittance over that mean, so the lit surface ends up times the transmittance per
// channel (far hills redden and lose blue, not only grey out). Specular light keeps the mean. It is the physical sky's aerial
// perspective (aerial.gdshaderinc, hillaire-sky-plan step 7); off
// (atmo_aerial_params.w 0: `--aerial=off`, the bench step `aerial`) there is
// no haze. Writing FOG replaces Godot's fog for the material.
#ifndef HAZE_GDSHADERINC
#define HAZE_GDSHADERINC

#include "res://shaders/sky_common.gdshaderinc"
#include "res://shaders/atmosphere_maths.gdshaderinc"

global uniform sampler2D atmo_skyview : filter_linear, repeat_disable;
global uniform float atmo_view_radius_km;
// The camera's exposure multiplier for what writes scene radiance itself: Godot applies it to lights, sky and emission,
// not to FOG (SceneSettings.OwnRadianceExposure; the clouds' resolve takes the same).
global uniform float own_radiance_exposure;
#include "res://shaders/aerial.gdshaderinc"

// The aerial perspective as Godot FOG (a = 1 - mean T, rgb = in-scatter / a) and the surface's per-channel tint: multiply ALBEDO and EMISSION by tint.
vec4 scene_haze_tinted(vec3 view_vertex, mat4 inv_view, out vec3 tint) {
	tint = vec3(1.0);
	if (atmo_aerial_params.w > 0.0) {
		vec3 t_rgb;
		vec4 ap = aerial_perspective_rgb(mat3(inv_view) * view_vertex, t_rgb);
		tint = t_rgb / max(ap.a, 1e-4);
		float a = 1.0 - ap.a;
		return vec4(ap.rgb * own_radiance_exposure / max(a, 1e-5), a);
	}
	return vec4(0.0);
}

#define SCENE_HAZE_OUTPUT { vec3 haze_tint; FOG = scene_haze_tinted(VERTEX, INV_VIEW_MATRIX, haze_tint); ALBEDO *= haze_tint; EMISSION *= haze_tint; }

#endif
