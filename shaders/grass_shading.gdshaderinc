// Lighting shared by every plant (grass.gdshader blades, grass_cards.gdshader
// cards and flowers), so they all respond to sun, sky and wind alike.
// Requires grass_common.gdshaderinc to be included first.
#ifndef GRASS_SHADING_GDSHADERINC
#define GRASS_SHADING_GDSHADERINC

#include "res://shaders/grass_canopy.gdshaderinc"
#include "res://shaders/canopy_light.gdshaderinc"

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

group_uniforms ambient_occlusion;
// Ambient light reaching a plant, from root_ao where the canopy lets none
// through to all of it; ao_light_affect lets that occlusion darken sun light too.
uniform float root_ao : hint_range(0.0, 1.0, 0.01) = 0.45;
uniform float ao_light_affect : hint_range(0.0, 1.0, 0.01) = 0.35;

group_uniforms root_fade;
// Between these distances the dark root colour lifts toward the tip colour,
// by far_root_lift at root_lift_end and beyond: thinned far grass shows its
// lower parts through the gaps, which would otherwise read as dark speckle.
// Plants only: the ground keeps its own root colour.
uniform float root_lift_start = 12.0;
uniform float root_lift_end = 60.0;
uniform float far_root_lift : hint_range(0.0, 1.0, 0.01) = 0.6;

group_uniforms;

// What GRASS_LIGHT needs from fragment(): light() cannot read RIM, SPECULAR
// or the anisotropy. GRASS_SHADING_OUTPUT sets v_anisotropy to 0; blades
// set the anisotropy after it.
varying float v_rim;
varying float v_f0;
varying vec3 v_aniso_tangent;
varying vec3 v_aniso_binormal;
varying float v_anisotropy;

// Writes a plant's shading (a GrassShading s) and colour to the fragment
// outputs. A macro: functions cannot write the built-ins.
#define GRASS_SHADING_OUTPUT(s, col) \
	NORMAL = normalize((VIEW_MATRIX * vec4((s).normal, 0.0)).xyz); \
	ALBEDO = (col); \
	ROUGHNESS = (s).roughness; \
	SPECULAR = (s).specular; \
	EMISSION = (s).emission; \
	RIM = (s).rim; \
	RIM_TINT = 0.5; \
	AO = (s).ao; \
	AO_LIGHT_AFFECT = ao_light_affect; \
	BACKLIGHT = (s).backlight; \
	v_rim = (s).rim; \
	v_f0 = 0.16 * (s).specular * (s).specular; \
	v_anisotropy = 0.0

// The body of a plant's light(): Godot's lighting with the sun dimmed by the
// canopy above (canopy_light.gdshaderinc); sun_through as grass_sun_through.
// A macro: functions cannot write the built-ins.
#define GRASS_LIGHT(sun_through) \
	{ \
		vec3 diffuse = DIFFUSE_LIGHT; \
		vec3 specular = SPECULAR_LIGHT; \
		float attenuation = ATTENUATION * (LIGHT_IS_DIRECTIONAL ? canopy_sun(sun_through) : 1.0); \
		canopy_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, attenuation, LIGHT_IS_DIRECTIONAL, ROUGHNESS, ALBEDO, \
				BACKLIGHT, v_rim, 0.5, v_f0, SPECULAR_AMOUNT, \
				v_aniso_tangent, v_aniso_binormal, v_anisotropy, diffuse, specular); \
		DIFFUSE_LIGHT = diffuse; \
		SPECULAR_LIGHT = specular; \
	}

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

// How much light reaches a point of a plant: sky_visibility (fuzz, rim,
// specular), openness (ambient occlusion, 0 none reaches, 1 all) and
// sun_through (light shining through it). Blades derive them from their
// depth in the canopy (grass_canopy_openness), cards from their height fraction.
struct GrassLight {
	float sky_visibility;
	float openness;
	float sun_through;
};

GrassLight grass_light_at_depth(float depth) {
	float openness = grass_canopy_openness(depth);
	return GrassLight(grass_sky_visibility_at(openness), openness, grass_sun_through(depth));
}

GrassLight grass_light_at_fraction(float t) {
	return GrassLight(grass_sky_visibility(t), t, t);
}

// plant_n: the plant's own world normal, already facing the viewer; field_n:
// the smooth field normal (grass_field_normal); view: world direction from
// the surface to the eye. roughness: the plant's own; transmit: colour of
// light through it; dist: distance from the viewer (for the specular fade).
GrassShading grass_shading(GrassLight light, vec3 plant_n, vec3 field_n, float far, vec3 view, float roughness, vec3 transmit, float dist) {
	GrassShading s;
	float blend = mix(ground_normal_blend, far_normal_blend, far);
	vec3 n = normalize(mix(plant_n, field_n, blend));
	float sky_visibility = light.sky_visibility;

	s.normal = n;
	s.roughness = mix(roughness, far_roughness, far);
	s.specular = blade_specular * sky_visibility * (1.0 - smoothstep(specular_fade_start, specular_fade_end, dist));
	s.emission = grass_fuzz(n, view, sky_visibility);
	s.rim = fuzz_sun * sky_visibility;
	s.backlight = translucency * transmit * 2.5 * light.sun_through;
	s.ao = mix(root_ao, 1.0, light.openness);
	return s;
}

#endif
