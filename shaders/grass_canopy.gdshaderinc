// The part of plant shading the far ground shares so it blends into the
// grass: sky fuzz, root occlusion, the height noise and canopy height, and
// the distance filter.
// Requires world.gdshaderinc and meadow.gdshaderinc first (the height noise).
// Included by grass_shading.gdshaderinc and terrain.gdshader. Its uniforms
// are global shader parameters (project.godot [shader_globals], tuned in the
// F7 panel with the ranges in TuningLayout.cs), one value for the blades, the
// flowers and the ground, so tuning the grass moves the ground with it.
// A shader that defines CANOPY_OWN_DRY_GROWTH before the include declares its
// own dry_growth uniform instead (the flowers grow less in dry patches).
#ifndef GRASS_CANOPY_GDSHADERINC
#define GRASS_CANOPY_GDSHADERINC

#include "res://shaders/sky_common.gdshaderinc"

global uniform vec3 sun_direction;

// Fine hairs scatter light toward grazing angles (a sheen lobe, as on velvet
// or peach skin). Lit by the analytic sky (sky_common) for the dome and by
// RIM for the sun, so plants glow at their edges away from the sun too.
// fuzz_color is linear RGB (sRGB 0.85, 0.95, 0.72), unlike the other colour
// globals: no conversion per pixel. The F7 picker shows it in sRGB.
global uniform vec3 fuzz_color;
global uniform float fuzz_strength;
global uniform float fuzz_power;
global uniform float fuzz_sun;

// Thin plants scatter the light through them mostly forward: looking toward
// the sun, the light through a blade or the far canopy is brighter by up to
// 1 + forward_scatter (canopy_forward_scatter); forward_scatter_power narrows
// the glow around the sun. 0 leaves the light through the plants as it is.
global uniform float forward_scatter;
global uniform float forward_scatter_power;

// Neighbouring plants hide the sky from the lower parts: reflections and
// fuzz fade toward the root, by root_occlusion where no sky is left.
global uniform float root_occlusion;
// Grass blades: light falls to 1/e this many metres below the top of the
// surrounding grass (grass_canopy_openness), so a short blade among tall ones
// is shaded all the way up, and short grass hardly at all.
global uniform float occlusion_depth;
// Flower cards, which know only their own height: fully lit above this
// height fraction.
global uniform float occlusion_top;

// Plants grow taller and shorter in patches: their height is multiplied by
// 1 + height_spread * n, n a smooth Gaussian noise (meadow_noise alpha) with
// height_noise_size metres per texel, about the size of a patch.
global uniform float height_noise_size;
// Standard deviation of that factor (its variance is the square).
global uniform float height_spread;
// Plants in dry patches grow taller by up to this share (at dryness 1).
#ifndef CANOPY_OWN_DRY_GROWTH
global uniform float dry_growth;
#endif

// Grass blade height (m) before the per-blade random and the patch factor
// (grass_height_noise): the canopy height is blade_height x that factor.
global uniform float blade_height;

// Past these distances per-plant normals are blended into the smooth field
// normal and roughness rises: plants are sub-pixel there, and their
// individual highlights only alias (specular aliasing).
global uniform float filter_start;
global uniform float filter_end;
global uniform float far_normal_blend;
global uniform float far_roughness;

// Factor on the light through the plants (BACKLIGHT, grass_transmission)
// by how directly the viewer looks toward the light: 1 with the light to the
// side or behind the viewer. v: surface to eye, l: surface to light, any
// one space.
float canopy_forward_scatter(vec3 v, vec3 l) {
	return 1.0 + forward_scatter * pow(max(-dot(v, l), 0.0), forward_scatter_power);
}

// Bounds of the height noise factor; GrassField.MaxHeightNoiseFactor mirrors
// the maximum for the chunk bounds.
const float HEIGHT_NOISE_MIN = 0.3;
const float HEIGHT_NOISE_MAX = 1.6;

// Height factor of the plants rooted at a scene position: the patch noise
// (see height_spread) and the growth in dry patches. The same for every plant
// there, so blade_height times it is the canopy height. dryness: meadow_dryness_of.
// lod: mip of the noise, to average patches smaller than the sampling.
float grass_height_noise_lod(vec2 scene_xz, float dryness, float lod) {
	vec2 uv = world_tile_uv(scene_xz, height_noise_size * float(textureSize(meadow_noise, 0).x));
	float n = meadow_gaussian(textureLod(meadow_noise, uv, lod).a);
	return clamp(1.0 + height_spread * n, HEIGHT_NOISE_MIN, HEIGHT_NOISE_MAX) * (1.0 + dry_growth * dryness);
}

float grass_height_noise(vec2 scene_xz, float dryness) {
	return grass_height_noise_lod(scene_xz, dryness, 0.0);
}

// Distance filter amount (0 near, 1 far) for a plant at this distance.
float grass_far(float dist) {
	return smoothstep(filter_start, filter_end, dist);
}

// Share of the light from above that gets depth metres down into the grass
// (Beer-Lambert: each layer of blades takes the same share).
float grass_canopy_openness(float depth) {
	return exp(-max(depth, 0.0) / occlusion_depth);
}

// Share of the sky seen by a plant with this openness.
float grass_sky_visibility_at(float openness) {
	return 1.0 - root_occlusion * (1.0 - openness);
}

// Share of the sun reaching depth metres down: a low sun crosses more blades.
float grass_sun_through(float depth) {
	return exp(-max(depth, 0.0) / (occlusion_depth * max(sun_direction.y, 0.25)));
}

// Share of the sky seen at height fraction t up a flower card (no canopy depth).
float grass_sky_visibility(float t) {
	return 1.0 - root_occlusion * (1.0 - smoothstep(0.0, occlusion_top, t));
}

// Sky visibility averaged over a blade as tall as the canopy (depth from
// blade_height down to 0; the mean of exp(-depth / d) over it is
// d / H * (1 - exp(-H / d))): for the ground, which shows a whole canopy at once.
float grass_mean_sky_visibility() {
	float h = max(blade_height, 1e-3);
	return grass_sky_visibility_at(occlusion_depth / h * (1.0 - exp(-h / occlusion_depth)));
}

// Sky fuzz (emission): the sky seen around the silhouette, strongest where the
// surface with world normal n is seen edge-on from view (direction to the eye).
// The direction is kept above the horizon.
vec3 grass_fuzz(vec3 n, vec3 view, float sky_visibility) {
	float edge = 1.0 - clamp(abs(dot(n, view)), 0.0, 1.0);
	vec3 r = reflect(-view, n);
	vec3 sky_dir = normalize(vec3(r.x, max(r.y, 0.05), r.z));
	// The sun's glow side, not the light's: once the moon is the light (dusk) the glow stays with the sun
	// (it swung to the moon's side in one frame before, docs/perf/2026-12-22-sky-cubemap-moving-sun).
	vec3 sky = sky_gradient(sky_dir, sky_horizon(sky_dir, atmo_sun_direction));
	return sky * fuzz_color * fuzz_strength * pow(edge, fuzz_power) * sky_visibility;
}

#endif
