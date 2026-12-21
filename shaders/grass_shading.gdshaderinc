// Lighting shared by every plant (grass.gdshader blades, grass_cards.gdshader
// cards and flowers), so they all respond to sun, sky and wind alike.
// Requires grass_common.gdshaderinc to be included first.
#ifndef GRASS_SHADING_GDSHADERINC
#define GRASS_SHADING_GDSHADERINC

#include "res://shaders/grass_canopy.gdshaderinc"
#include "res://shaders/canopy_light.gdshaderinc"
#include "res://shaders/cloud_shadow.gdshaderinc"
#include "res://shaders/debug_view.gdshaderinc"
#include "res://shaders/glints.gdshaderinc"

group_uniforms shading;
// Sun shining through a blade, relative to what its lit side reflects: the
// side away from the sun gets the plant's own albedo x translucency x the sun
// at the same angle (grass_transmission). A lightness factor, not a colour:
// the albedo already carries each plant's hue, dryness and noise. 1 makes
// both sides alike, as on real grass, which transmits about as much as it
// reflects.
uniform float translucency : hint_range(0.0, 2.0, 0.01) = 1.0;
// How much lighter plants lying flat look than upright ones, scaled by the
// gust sheen around its mean (wind_sheen_term, wind.gdshaderinc).
uniform float wind_sheen = 0.5;
uniform float ground_normal_blend : hint_range(0.0, 1.0) = 0.45;
// Waxy blades: glossier than a diffuse leaf, so sky and sun reflect in sheets.
uniform float blade_roughness : hint_range(0.0, 1.0) = 0.46;
uniform float blade_specular : hint_range(0.0, 1.0) = 0.0;
// Specular fades out between these distances: up close it gives the blades
// their sheen, far away it would only shimmer on sub-pixel plants, so the
// glints (glints.gdshaderinc) take over over the same distances.
uniform float specular_fade_start = 10.0;
uniform float specular_fade_end = 60.0;

group_uniforms ambient_occlusion;
// Ambient light reaching a plant, from root_ao where the canopy lets none
// through to all of it; ao_light_affect lets that occlusion darken sun light too.
uniform float root_ao : hint_range(0.0, 1.0, 0.01) = 0.45;
uniform float ao_light_affect : hint_range(0.0, 1.0, 0.01) = 0.35;

group_uniforms;

// What GRASS_LIGHT needs from fragment(): light() cannot read RIM, SPECULAR
// or the anisotropy. Varyings are grouped into vectors (each varying takes a
// whole slot, and Metal allows 31; see CLAUDE.md) and named through the
// defines below: RIM (v_light_rim) and f0 (v_light_f0) share a vec2, the
// anisotropy amount (v_light_anisotropy) rides in the plant normal's w.
// GRASS_SHADING_OUTPUT sets the anisotropy to 0; blades set it after. Its
// direction, along the blade, canopy_light derives from the flat normal
// (GRASS_LIGHT's flat_normal).
varying vec2 v_light_rim_f0;
varying vec4 v_plant_normal_anisotropy;
#define v_light_rim v_light_rim_f0.x
#define v_light_f0 v_light_rim_f0.y
// The plant's own normal (view space, facing the viewer), before the field
// normal blend: which side of the plant the sun shines on.
#define v_plant_normal v_plant_normal_anisotropy.xyz
#define v_light_anisotropy v_plant_normal_anisotropy.w

// A plant's colour at height fraction t (grass_height_fraction): the root
// colour blending into the tip colour, which holds over the top third.
vec3 grass_plant_gradient(vec3 root, vec3 tip, float t) {
	return mix(root, tip, smoothstep(-0.15, 0.7, t));
}

// The gust sheen's lightness factor at height fraction t (sheen from
// wind_sheen_term): gusts flatten plants and expose their lighter sides,
// lulls let them stand darker; visible waves, the same average brightness
// in any wind.
float grass_sheen_factor(float sheen, float t) {
	return 1.0 + sheen * wind_sheen * t;
}

// GrassBench's breakdown: BENCH_NO_FUZZ drops the sky fuzz and rim,
// BENCH_NO_TRANSMISSION the light through the plant (grass.gdshader).
#ifdef BENCH_NO_FUZZ
#define GRASS_RIM_OUTPUT(rim)
#else
#define GRASS_RIM_OUTPUT(rim) RIM = (rim); RIM_TINT = 0.5;
#endif

// Writes a plant's shading (a GrassShading s) and colour to the fragment
// outputs. A macro: functions cannot write the built-ins.
#define GRASS_SHADING_OUTPUT(s, col) \
	NORMAL = normalize((VIEW_MATRIX * vec4((s).normal, 0.0)).xyz); \
	ALBEDO = (col); \
	ROUGHNESS = (s).roughness; \
	SPECULAR = (s).specular; \
	EMISSION = (s).emission; \
	GRASS_RIM_OUTPUT((s).rim) \
	AO = (s).ao; \
	AO_LIGHT_AFFECT = ao_light_affect; \
	BACKLIGHT = (s).backlight; \
	v_light_rim = (s).rim; \
	v_light_f0 = 0.16 * (s).specular * (s).specular; \
	v_light_anisotropy = 0.0; \
	v_plant_normal = normalize((VIEW_MATRIX * vec4((s).plant_normal, 0.0)).xyz)

// Light through a thin plant (BACKLIGHT carries its strength relative to the
// albedo, see translucency): Lambert on the side away from the light, by the plant's own
// normal, so a plant is lit alike from both sides whichever side the viewer
// sees, and brighter looking toward the light (scatter:
// canopy_forward_scatter). Godot's own BACKLIGHT term adds the same light at any
// angle and none where the field normal blend tilts the normal toward the sun.
vec3 grass_transmission(vec3 plant_n, vec3 l, vec3 light_color, float attenuation, vec3 transmission, float scatter) {
	return light_color * (max(-dot(plant_n, l), 0.0) / PI) * scatter * transmission * attenuation;
}

// The sun the clouds let through at this pixel (cloud_shadow.gdshaderinc), for
// light(): set by GRASS_CLOUD_SUN in fragment() (a fragment-to-light varying,
// no interpolator).
varying float v_cloud_sun;
#define GRASS_CLOUD_SUN v_cloud_sun = cloud_sun((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz)

#ifdef BENCH_NO_TRANSMISSION
#define GRASS_TRANSMISSION(attenuation, scatter) vec3(0.0)
#else
#define GRASS_TRANSMISSION(attenuation, scatter) grass_transmission(v_plant_normal, LIGHT, LIGHT_COLOR, (attenuation), BACKLIGHT, (scatter))
#endif

// The body of a plant's light(): Godot's lighting with the sun dimmed by the
// canopy above (canopy_light.gdshaderinc) and grass_transmission in place of
// BACKLIGHT; sun_through as grass_sun_through; glint: the sun's glints
// (glints.gdshaderinc: factor x strength x where they apply), 0 for none;
// flat_normal: the flat blade's world normal, for the anisotropy's direction
// (any vector where the anisotropy is 0). A macro: functions cannot write
// the built-ins.
#define GRASS_LIGHT(sun_through, glint, flat_normal) GRASS_LIGHT_SUN(sun_through, glint, flat_normal, false, vec2(0.0), 1.0)

// GRASS_LIGHT with the sun's specular and forward scatter worked out per
// vertex where sun_per_vertex: sun_shine is canopy_specular_terms for the
// sun, sun_scatter canopy_forward_scatter (both from vertex(), for
// sun_direction; every directional light shines from there). Other lights
// stay per pixel. The shadow, the diffuse and the edge terms stay per pixel.
// Both are clamped: under MSAA a thin blade's edge pixels read the varyings
// at their centre, outside the triangle, and where the shine peaks at one
// vertex that extrapolates far below 0 (black specks without the clamp).
#define GRASS_LIGHT_SUN(sun_through, glint, flat_normal, sun_per_vertex, sun_shine, sun_scatter) \
	{ \
		vec3 diffuse = DIFFUSE_LIGHT; \
		vec3 specular = SPECULAR_LIGHT; \
		float attenuation = ATTENUATION * (LIGHT_IS_DIRECTIONAL ? canopy_sun(sun_through) * v_cloud_sun : 1.0); \
		bool vertex_sun = LIGHT_IS_DIRECTIONAL && (sun_per_vertex); \
		canopy_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, attenuation, LIGHT_IS_DIRECTIONAL, ROUGHNESS, ALBEDO, \
				vec3(0.0), v_light_rim, 0.5, vertex_sun ? 0.0 : v_light_f0, SPECULAR_AMOUNT, \
				VIEW_MATRIX[1].xyz, mat3(VIEW_MATRIX) * (flat_normal), v_light_anisotropy, diffuse, specular); \
		if (vertex_sun && v_light_f0 > 0.0) { \
			specular += canopy_specular(max(sun_shine, vec2(0.0)), v_light_f0) * LIGHT_COLOR * attenuation * SPECULAR_AMOUNT; \
		} \
		vec3 through = GRASS_TRANSMISSION(attenuation, vertex_sun ? max(sun_scatter, 0.0) : canopy_forward_scatter(VIEW, LIGHT)); \
		diffuse += through; \
		if (LIGHT_IS_DIRECTIONAL && (glint) > 0.0) { \
			specular += glint_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, attenuation, (glint)); \
		} \
		DEBUG_VIEW_LIGHT(DIFFUSE_LIGHT, SPECULAR_LIGHT, through, diffuse, specular); \
		DIFFUSE_LIGHT = diffuse; \
		SPECULAR_LIGHT = specular; \
	}

struct GrassShading {
	vec3 normal;      // world space
	vec3 plant_normal; // world space, before the field normal blend
	float roughness;
	float specular;
	vec3 emission;
	float rim;
	vec3 backlight;
	float ao;
};

// How much light reaches a point of a plant: sky_visibility (fuzz, rim,
// specular) and openness (ambient occlusion, 0 none reaches, 1 all). Blades
// derive them from their depth in the canopy (grass_canopy_openness), cards
// from their height fraction. The sun's share is light()'s (GRASS_LIGHT).
struct GrassLight {
	float sky_visibility;
	float openness;
};

GrassLight grass_light_at_depth(float depth) {
	float openness = grass_canopy_openness(depth);
	return GrassLight(grass_sky_visibility_at(openness), openness);
}

GrassLight grass_light_at_fraction(float t) {
	return GrassLight(grass_sky_visibility(t), t);
}

// plant_n: the plant's own world normal, already facing the viewer; field_n:
// the smooth field normal (the ground's); view: world direction from
// the surface to the eye. roughness: the plant's own; transmit: colour of
// light through it relative to the albedo (1: like the lit side); dist: distance from the viewer (for the specular fade).
GrassShading grass_shading(GrassLight light, vec3 plant_n, vec3 field_n, float far, vec3 view, float roughness, vec3 transmit, float dist) {
	GrassShading s;
	float blend = mix(ground_normal_blend, far_normal_blend, far);
	vec3 n = normalize(mix(plant_n, field_n, blend));
	float sky_visibility = light.sky_visibility;

	s.normal = n;
	s.plant_normal = plant_n;
	s.roughness = mix(roughness, far_roughness, far);
	s.specular = blade_specular * sky_visibility * (1.0 - smoothstep(specular_fade_start, specular_fade_end, dist));
#ifdef BENCH_NO_FUZZ
	s.emission = vec3(0.0);
	s.rim = 0.0;
#else
	s.emission = grass_fuzz(n, view, sky_visibility);
	s.rim = fuzz_sun * sky_visibility;
#endif
	s.backlight = translucency * transmit;
	s.ao = mix(root_ao, 1.0, light.openness);
	return s;
}

#endif
