// The aerial-perspective haze for scene shaders: write
//   FOG = scene_haze(VERTEX, INV_VIEW_MATRIX, CAMERA_POSITION_WORLD.y);
// in fragment() (VERTEX in view space there). It is the physical sky's aerial
// perspective (aerial.gdshaderinc, hillaire-sky-plan step 7); off
// (atmo_aerial_params.w 0: `--aerial=off`, the bench step `aerial`) there is
// no haze. Writing FOG replaces Godot's fog for the material.
#ifndef HAZE_GDSHADERINC
#define HAZE_GDSHADERINC

#include "res://shaders/sky_common.gdshaderinc"
#include "res://shaders/atmosphere_maths.gdshaderinc"

global uniform sampler2D atmo_skyview : filter_linear, repeat_disable;
global uniform float atmo_view_radius_km;
#include "res://shaders/aerial.gdshaderinc"

vec4 scene_haze(vec3 view_vertex, mat4 inv_view, float camera_height) {
	if (atmo_aerial_params.w > 0.0) {
		return aerial_fog(mat3(inv_view) * view_vertex);
	}
	return vec4(0.0);
}

#endif
