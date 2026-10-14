// The part of plant shading the far ground copies so it blends into the
// grass: sky fuzz, root occlusion, the distance filter and the root fade.
// Included by grass_shading.gdshaderinc and terrain.gdshader; Terrain.cs
// copies these uniforms from the grass material every frame
// (Terrain.CanopyParameters), so tuning the grass moves the ground with it.
#ifndef GRASS_CANOPY_GDSHADERINC
#define GRASS_CANOPY_GDSHADERINC

#include "res://shaders/sky_common.gdshaderinc"

global uniform vec3 sun_direction;

group_uniforms fuzz;
// Fine hairs scatter light toward grazing angles (a sheen lobe, as on velvet
// or peach skin). Lit by the analytic sky (sky_common) for the dome and by
// RIM for the sun, so plants glow at their edges away from the sun too.
uniform vec3 fuzz_color : source_color = vec3(0.85, 0.95, 0.72);
uniform float fuzz_strength = 0.35;
uniform float fuzz_power = 3.25;
uniform float fuzz_sun = 0.2;

group_uniforms occlusion;
// Neighbouring plants hide the sky from the lower parts: reflections and
// fuzz fade toward the root (full above height fraction occlusion_top).
uniform float root_occlusion : hint_range(0.0, 1.0) = 0.55;
uniform float occlusion_top : hint_range(0.05, 1.0) = 0.5;

group_uniforms distance_filter;
// Past these distances per-plant normals are blended into the smooth field
// normal and roughness rises: plants are sub-pixel there, and their
// individual highlights only alias (specular aliasing).
uniform float filter_start = 12.0;
uniform float filter_end = 60.0;
uniform float far_normal_blend : hint_range(0.0, 1.0) = 0.85;
uniform float far_roughness : hint_range(0.0, 1.0) = 0.55;

group_uniforms root_fade;
// Between these distances the dark root colour lifts toward the tip colour,
// by far_root_lift at root_lift_end and beyond: thinned far grass shows its
// lower parts through the gaps, which would otherwise read as dark speckle.
uniform float root_lift_start = 12.0;
uniform float root_lift_end = 60.0;
uniform float far_root_lift : hint_range(0.0, 1.0, 0.01) = 0.6;

group_uniforms;

// Distance filter amount (0 near, 1 far) for a plant at this distance.
float grass_far(float dist) {
	return smoothstep(filter_start, filter_end, dist);
}

// Root colour of a plant (or of the ground standing in for plants) at this
// distance from the viewer (see root_fade).
vec3 grass_far_root(vec3 root, vec3 tip, float dist) {
	return mix(root, tip, far_root_lift * smoothstep(root_lift_start, root_lift_end, dist));
}

// Share of the sky seen at height fraction t up a plant.
float grass_sky_visibility(float t) {
	return 1.0 - root_occlusion * (1.0 - smoothstep(0.0, occlusion_top, t));
}

// grass_sky_visibility averaged over the plant's height (the smoothstep
// averages to one half over [0, occlusion_top]): for the ground, which shows
// a whole canopy at once.
float grass_mean_sky_visibility() {
	return 1.0 - root_occlusion * occlusion_top * 0.5;
}

// Sky fuzz (emission): the sky seen around the silhouette, strongest where the
// surface with world normal n is seen edge-on from view (direction to the eye).
// The direction is kept above the horizon.
vec3 grass_fuzz(vec3 n, vec3 view, float sky_visibility) {
	float edge = 1.0 - clamp(abs(dot(n, view)), 0.0, 1.0);
	vec3 r = reflect(-view, n);
	vec3 sky_dir = normalize(vec3(r.x, max(r.y, 0.05), r.z));
	vec3 sky = sky_gradient(sky_dir, sky_horizon(sky_dir, sun_direction));
	return sky * fuzz_color * fuzz_strength * pow(edge, fuzz_power) * sky_visibility;
}

#endif
