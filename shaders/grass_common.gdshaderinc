// Shared by every grass representation (grass.gdshader blades and
// grass_cards.gdshader alpha cards) so they thin, sway and part identically.
// Requires world.gdshaderinc and meadow.gdshaderinc to be included first.

#include "res://shaders/wind.gdshaderinc"

global uniform vec3 player_position;

// Driven by GrassField.cs so CPU chunk LOD and GPU thinning always agree
// (GrassField.DrivenShaderParameters); the defaults here only mirror its own.
group_uniforms lod;
uniform float lod_full_distance = 16.0;
uniform float lod_min_fraction = 0.03;
uniform float max_distance = 180.0;
// Cap on blade widening; at sqrt(1 / lod_min_fraction) (5.8 for 0.03) blades keep
// widening for as long as they thin, so the cover holds out to the density floor.
uniform float max_widen = 5.8;
// Extra density close to the viewer: lod_near_multiplier times the base
// density up to lod_near_distance, blending back to the base by 1.5x that.
uniform float lod_near_multiplier = 1.0;
uniform float lod_near_distance = 5.0;
// Instances per square metre of the full set (GrassField.cs), for scatter.
uniform float instance_density = 88.0;
// Cap on scatter jitter; GrassField.BoundsMargin must cover it.
uniform float scatter_jitter_max = 0.6;
// GrassField.Seed: fields sharing chunk cells still get their own randoms.
uniform int instance_seed = 0;
// Shadow casters thin out between these distances, one random plant at a
// time, so the grass shadows end without an edge (GrassField.ShadowDistance
// and ShadowFadeLength; chunks that may hold plants nearer cast shadows).
uniform float shadow_fade_start = 6.0;
uniform float shadow_fade_end = 10.0;

group_uniforms wind;
// How far gusts and flutter bend the plants: 1 for grass, less for stiffer
// stems (flowers). The plant's own lean and the player's push are separate.
uniform float wind_bend : hint_range(0.0, 2.0, 0.05) = 1.0;
uniform float flutter = 0.1;

group_uniforms height_noise;
// Plants grow taller and shorter in patches: their height is multiplied by
// 1 + height_spread * n, n a smooth Gaussian noise (meadow_noise alpha) with
// height_noise_size metres per texel, about the size of a patch.
uniform float height_noise_size : hint_range(0.05, 20.0, 0.05) = 1.5;
// Standard deviation of that factor (its variance is the square).
uniform float height_spread : hint_range(0.0, 0.5, 0.01) = 0.35;
// Plants in dry patches grow taller by up to this share (at dryness 1).
uniform float dry_growth : hint_range(0.0, 0.5, 0.01) = 0.15;

group_uniforms interaction;
uniform float push_radius = 1.3;
uniform float push_strength = 1.0;

group_uniforms;

// Bounds of the height noise factor; GrassField.MaxHeightNoiseFactor mirrors
// the maximum for the chunk bounds.
const float HEIGHT_NOISE_MIN = 0.3;
const float HEIGHT_NOISE_MAX = 1.6;

// Plants fade out from this fraction of max_distance to all of it
// (mirrored by GrassLod.FadeStartFraction).
const float FADE_START = 0.7;

// Height factor of the plants rooted at a scene position: the patch noise
// (see height_spread) and the growth in dry patches. The same for every plant
// there, so blade_height times it is the canopy height. dryness: meadow_dryness_of.
float grass_height_noise(vec2 scene_xz, float dryness) {
	vec2 uv = world_tile_uv(scene_xz, height_noise_size * float(textureSize(meadow_noise, 0).x));
	float n = meadow_gaussian(textureLod(meadow_noise, uv, 0.0).a);
	return clamp(1.0 + height_spread * n, HEIGHT_NOISE_MIN, HEIGHT_NOISE_MAX) * (1.0 + dry_growth * dryness);
}

// Base density (relative to the far-field reference): full up close, then
// ~1/d^2 so the on-screen density stays roughly constant.
float density_base(float d) {
	float f = lod_full_distance / max(d, lod_full_distance);
	return max(f * f, lod_min_fraction);
}

// Fraction of all instances kept at a given distance (the full instance set
// carries the near multiplier). Mirrored by GrassLod.DensityFraction.
float density_fraction(float d) {
	float near = 1.0 - smoothstep(lod_near_distance, lod_near_distance * 1.5 + 1e-3, d);
	return density_base(d) * (1.0 + (lod_near_multiplier - 1.0) * near) / lod_near_multiplier;
}

// Random seed of one instance, made only of exact integers: the chunk's
// world cell (an instance uniform set by GrassField.cs), the field's seed and
// the instance's index in the shared layout (INSTANCE_ID). Hashing positions
// instead would re-roll instances near cell edges whenever the floating
// origin shifts and float rounding of their position changes.
ivec2 grass_seed(ivec2 chunk_cell, int instance_id) {
	uint chunk = world_hash_bits(chunk_cell + ivec2(instance_seed * 7919, instance_seed * -4513));
	return ivec2(instance_id, int(chunk >> 1u));
}

// Offset of an instance from its point in the shared low-discrepancy layout.
// A sparse prefix of that layout is nearly a lattice and every chunk repeats
// it, which reads as crop rows in the distance. Jitter each instance by about
// half the spacing of the sparsest LOD level containing it (rank ~ its
// fraction): far survivors move freely, the dense near set barely changes,
// and since it depends on rank, not distance, nothing swims as you walk.
vec2 grass_scatter(ivec2 seed, float rank) {
	float angle = world_hash(seed + ivec2(4271, -887)) * TAU;
	float radius = sqrt(world_hash(seed + ivec2(-3301, 1597)));
	float spacing = inversesqrt(instance_density * max(rank, 1e-4));
	return vec2(cos(angle), sin(angle)) * radius * min(0.5 * spacing, scatter_jitter_max);
}

// Smooth normal of the grass surface as a whole: the ground normal tilted by
// the travelling gusts only (no per-blade flutter), so it varies slowly and
// cannot alias. Bent blades expose their upper sides, tilted upwind.
vec3 grass_field_normal(vec3 ground_n, float gust, float tilt) {
	vec2 wdir = normalize(wind_direction + vec2(1e-5, 0.0));
	float bend = clamp(wind_strength * gust * gust, 0.0, 1.5) * tilt;
	return normalize(ground_n - vec3(wdir.x, 0.0, wdir.y) * bend);
}

// 0 for plants that cast no shadow at this distance, in shadow passes
// (orthographic projection); 1 otherwise.
float grass_shadow_keep(ivec2 seed, float dist, mat4 projection) {
	if (projection[3][3] != 1.0) {
		return 1.0;
	}
	float fade = smoothstep(shadow_fade_start, max(shadow_fade_end, shadow_fade_start + 1e-3), dist);
	return step(fade, world_hash(seed + ivec2(-6113, 2333)));
}

// 1 for instances the LOD keeps, falling to 0 just before one is culled.
float lod_keep(float rank, float frac, float dist) {
	float keep = clamp((frac - rank) / (frac * 0.3), 0.0, 1.0);
	return keep * (1.0 - smoothstep(max_distance * FADE_START, max_distance, dist));
}

// Horizontal tip displacement (in units of plant height) at a root position
// (scene coordinates, like player_position): the plant's own lean, travelling
// gusts, a per-plant flutter and the player parting the grass. r0, r1 are
// per-plant randoms; gust returns the gust strength for wind sheen.
vec2 grass_bend(vec2 root_xz, float root_y, vec2 lean, float r0, float r1, out float gust) {
	vec2 wdir = normalize(wind_direction + vec2(1e-5, 0.0));
	vec2 world_xz = root_xz + world_origin;
	float wind = wind_amount(world_xz, gust);
	float flick = sin(TIME * (2.0 + r1 * 1.6) + r0 * TAU + dot(world_xz, wdir) * 0.8)
			* flutter * (0.35 + wind_strength * 0.65);

	vec2 bend = lean + (wdir * (wind + flick) + vec2(-wdir.y, wdir.x) * flick * 0.35) * wind_bend;

	vec2 away = root_xz - player_position.xz;
	float away_len = length(away);
	float vertical = abs(root_y - player_position.y);
	float push = (1.0 - smoothstep(push_radius * 0.25, push_radius, away_len))
			* (1.0 - smoothstep(0.5, 1.5, vertical)) * push_strength;
	bend += away / max(away_len, 1e-3) * push * 1.4;

	float len = length(bend);
	return len > 1.25 ? bend * (1.25 / len) : bend;
}

// Position along a bent stem at height fraction t, roughly preserving length.
vec3 grass_bent_point(vec3 root, float height, vec2 bend, float t) {
	float sag = 0.28 * dot(bend, bend);
	return root + vec3(0.0, height * t * (1.0 - sag * t * t), 0.0)
			+ vec3(bend.x, 0.0, bend.y) * height * 0.75 * t * t;
}

// Tangent of grass_bent_point (unnormalised, per unit height).
vec3 grass_bent_tangent(vec2 bend, float t) {
	float sag = 0.28 * dot(bend, bend);
	return vec3(0.0, 1.0 - 3.0 * sag * t * t, 0.0) + vec3(bend.x, 0.0, bend.y) * 1.5 * t;
}
