// The fade ball (FadeBall.cs): a plain matte sphere, StandardMaterial3D's
// defaults with a colour, written as a shader so it follows the shading
// debug views (debug_view.gdshaderinc). Without a view it has no light() and
// Godot lights it as it would the StandardMaterial3D; a view adds a light()
// with the same lighting (canopy_light without the canopy) so the macros can
// pick its parts.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

// What canopy_light.gdshaderinc needs from grass_canopy.gdshaderinc (which
// needs the meadow noise and more): the ball sits outside the canopy.
global uniform vec3 sun_direction;
global uniform float occlusion_depth;
#include "res://shaders/canopy_light.gdshaderinc"
#include "res://shaders/debug_view.gdshaderinc"
#include "res://shaders/haze.gdshaderinc"

uniform vec4 albedo : source_color = vec4(1.0);

const float BALL_ROUGHNESS = 1.0;
const float BALL_SPECULAR = 0.5;

void fragment() {
	ALBEDO = albedo.rgb;
	ROUGHNESS = BALL_ROUGHNESS;
	SPECULAR = BALL_SPECULAR;
#ifndef DEBUG_VIEW
	// The scene's aerial perspective (and valley mist), as on the meadow around it.
	SCENE_HAZE_OUTPUT;
#endif
	DEBUG_VIEW_FRAGMENT((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

#ifdef DEBUG_VIEW
void light() {
	vec3 diffuse = DIFFUSE_LIGHT;
	vec3 specular = SPECULAR_LIGHT;
	canopy_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, ATTENUATION, LIGHT_IS_DIRECTIONAL, ROUGHNESS, ALBEDO,
			vec3(0.0), 0.0, 0.0, 0.16 * BALL_SPECULAR * BALL_SPECULAR, SPECULAR_AMOUNT,
			vec3(0.0), vec3(0.0), 0.0, diffuse, specular);
	DEBUG_VIEW_LIGHT(DIFFUSE_LIGHT, SPECULAR_LIGHT, vec3(0.0), diffuse, specular);
	DIFFUSE_LIGHT = diffuse;
	SPECULAR_LIGHT = specular;
}
#endif
