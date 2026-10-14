// Lighting shared by every plant (grass.gdshader blades, grass_cards.gdshader
// cards and flowers), so they all respond to sun, sky and wind alike.
// Requires grass_common.gdshaderinc to be included first.
#ifndef GRASS_SHADING_GDSHADERINC
#define GRASS_SHADING_GDSHADERINC

#include "res://shaders/grass_canopy.gdshaderinc"

group_uniforms shading;
uniform vec3 translucency : source_color = vec3(0.55, 0.65, 0.25);
uniform float wind_sheen = 0.45;
uniform float ground_normal_blend : hint_range(0.0, 1.0) = 0.45;
// Waxy blades: glossier than a diffuse leaf, so sky and sun reflect in sheets.
uniform float blade_roughness : hint_range(0.0, 1.0) = 0.46;
uniform float blade_specular : hint_range(0.0, 1.0) = 0.0;
// Specular fades out between these distances: up close it gives the blades
// their sheen, far away it only adds glitter on sub-pixel plants.
uniform float specular_fade_start = 10.0;
uniform float specular_fade_end = 60.0;
// How far gusts tilt the field normal (travelling waves of shine).
uniform float field_tilt = 0.8;

group_uniforms root_fade;
// Between these distances the dark root colour lifts toward the tip colour,
// by far_root_lift at root_lift_end and beyond: thinned far grass shows its
// lower parts through the gaps, which would otherwise read as dark speckle.
// Plants only: the ground keeps its own root colour.
uniform float root_lift_start = 12.0;
uniform float root_lift_end = 60.0;
uniform float far_root_lift : hint_range(0.0, 1.0, 0.01) = 0.6;

group_uniforms;

// Root colour of a plant at this distance from the viewer (see root_fade).
vec3 grass_far_root(vec3 root, vec3 tip, float dist) {
	return mix(root, tip, far_root_lift * smoothstep(root_lift_start, root_lift_end, dist));
}

struct GrassShading {
	vec3 normal;      // world space
	float roughness;
	float specular;
	vec3 emission;
	float rim;
	vec3 backlight;
	float ao;
};

// t: height fraction up the plant (0 root, 1 tip). plant_n: the plant's own
// world normal, already facing the viewer; field_n: the smooth field normal
// (grass_field_normal); view: world direction from the surface to the eye.
// roughness: the plant's own; transmit: colour of light through it;
// dist: distance from the viewer (for the specular fade).
GrassShading grass_shading(float t, vec3 plant_n, vec3 field_n, float far, vec3 view, float roughness, vec3 transmit, float dist) {
	GrassShading s;
	float blend = mix(ground_normal_blend, far_normal_blend, far);
	vec3 n = normalize(mix(plant_n, field_n, blend));
	float sky_visibility = grass_sky_visibility(t);

	s.normal = n;
	s.roughness = mix(roughness, far_roughness, far);
	s.specular = blade_specular * sky_visibility * (1.0 - smoothstep(specular_fade_start, specular_fade_end, dist));
	s.emission = grass_fuzz(n, view, sky_visibility);
	s.rim = fuzz_sun * sky_visibility;
	s.backlight = translucency * transmit * 2.5 * t;
	s.ao = mix(0.45, 1.0, t);
	return s;
}

#endif
