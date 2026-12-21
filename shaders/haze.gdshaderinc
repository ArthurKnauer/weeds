// The aerial-perspective haze for scene shaders: write
//   FOG = scene_haze(VERTEX, INV_VIEW_MATRIX, CAMERA_POSITION_WORLD.y);
// in fragment() (VERTEX in view space there). The maths is haze_of() in
// sky_haze.gdshaderinc, shared with the clouds' resolve; its parameters are
// the global shader parameters Haze.cs publishes each frame (one source for
// the ground, the plants and the clouds). Writing FOG replaces Godot's fog
// for the material. It reads the hand-tuned sky colours in both sky models:
// the physical sky's haze is the aerial perspective (hillaire-sky-plan step 7).
#ifndef HAZE_GDSHADERINC
#define HAZE_GDSHADERINC

#include "res://shaders/sky_common.gdshaderinc"

global uniform vec4 haze_params; // density (1/m), scale height (m), base height (scene y), on
global uniform vec2 haze_mist;   // valley mist: height (scene y), thickening per metre below it
global uniform vec3 haze_glow;   // the sun's colour × sky_glow_warm × sun_glow; 0 by moonlight
global uniform vec3 haze_sun;    // towards the light that warms the sky (the sun, or the moon at night)

vec4 scene_haze(vec3 view_vertex, mat4 inv_view, float camera_height) {
	return haze_of(mat3(inv_view) * view_vertex, camera_height, haze_params, haze_mist,
			sky_zenith_linear, sky_horizon_linear, sky_sunset_linear, sky_horizon_falloff, haze_sun, haze_glow);
}

#endif
