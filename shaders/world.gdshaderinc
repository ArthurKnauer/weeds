// Shared world functions used by the terrain, grass and sky-facing shaders.
//
// IMPORTANT: the height function is mirrored on the CPU in scripts/WorldNoise.cs
// so the player can walk on the GPU-displaced terrain. Keep both in sync;
// tests/run_tests.tscn compares them sample by sample and fails on drift.
//
// Every function here takes WORLD coordinates. Vertex positions are scene
// coordinates around a floating origin (scripts/WorldOrigin.cs):
// world xz = scene xz + world_origin.

global uniform vec2 world_origin;

// Integer hash -> 32 random bits.
uint world_hash_bits(ivec2 p) {
	uint h = uint(p.x) * 2376512323u ^ uint(p.y) * 3625107521u;
	h ^= h >> 13u;
	h *= 1274126177u;
	h ^= h >> 16u;
	return h;
}

// Integer hash -> [0, 1). Exact on CPU and GPU (24-bit mantissa).
float world_hash(ivec2 p) {
	return float(world_hash_bits(p) >> 8u) * (1.0 / 16777216.0);
}

// Quintic-interpolated value noise in [0, 1].
float world_value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = p - i;
	ivec2 c = ivec2(i);
	float a = world_hash(c);
	float b = world_hash(c + ivec2(1, 0));
	float d = world_hash(c + ivec2(0, 1));
	float e = world_hash(c + ivec2(1, 1));
	vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	return mix(mix(a, b, u.x), mix(d, e, u.x), u.y);
}

// Four-octave fractal noise, roughly in [0, 1].
float world_fbm(vec2 p) {
	float sum = 0.0;
	float amp = 0.5;
	for (int i = 0; i < 4; i++) {
		sum += world_value_noise(p) * amp;
		p = p * 2.03 + vec2(17.13, 9.71);
		amp *= 0.5;
	}
	return sum / 0.9375;
}

// Terrain elevation in metres for a world-space XZ position.
float world_height(vec2 xz) {
	float hills = world_fbm(xz * 0.0045) - 0.5;
	float swell = world_value_noise(xz * 0.025 + vec2(31.7, 7.3)) - 0.5;
	return hills * 34.0 + swell * 1.6;
}

vec3 world_normal(vec2 xz) {
	const float e = 0.6;
	float hx = world_height(xz + vec2(e, 0.0)) - world_height(xz - vec2(e, 0.0));
	float hz = world_height(xz + vec2(0.0, e)) - world_height(xz - vec2(0.0, e));
	return normalize(vec3(-hx, 2.0 * e, -hz));
}

// Meadow colour variation, as global shader parameters (project.godot,
// live in the F7 tuning panel), shared by grass, cards and terrain.
global uniform float meadow_dryness;            // strength of the green -> gold patches (1: full)
global uniform float meadow_variation_scale_low;  // noise per metre of the large layer
global uniform float meadow_variation_scale_high; // noise per metre of the small layer
global uniform float meadow_hue_low;            // +- hue shift (turns of the colour wheel) per layer
global uniform float meadow_hue_high;
global uniform float meadow_saturation_low;     // +- relative saturation per layer
global uniform float meadow_saturation_high;
global uniform float meadow_lightness_low;      // +- relative lightness per layer
global uniform float meadow_lightness_high;

// Large-scale meadow variation: 0 = lush green, 1 = dry, golden grass.
float world_dryness(vec2 xz) {
	float n = world_value_noise(xz * 0.018 + vec2(-53.1, 11.9)) * 0.7
			+ world_value_noise(xz * 0.07 + vec2(5.3, -21.7)) * 0.3;
	return smoothstep(0.42, 0.78, n) * meadow_dryness;
}

// Hue, saturation and lightness offsets at a world position: three
// independent noise maps, each a large and a small layer, in [-amount, amount].
vec3 meadow_variation(vec2 xz) {
	vec2 low = xz * meadow_variation_scale_low;
	vec2 high = xz * meadow_variation_scale_high;
	float hue = (world_value_noise(low + vec2(71.3, -12.9)) - 0.5) * 2.0 * meadow_hue_low
			+ (world_value_noise(high + vec2(-5.1, 33.7)) - 0.5) * 2.0 * meadow_hue_high;
	float saturation = (world_value_noise(low + vec2(-44.7, 90.2)) - 0.5) * 2.0 * meadow_saturation_low
			+ (world_value_noise(high + vec2(18.9, -61.3)) - 0.5) * 2.0 * meadow_saturation_high;
	float lightness = (world_value_noise(low + vec2(12.4, 57.8)) - 0.5) * 2.0 * meadow_lightness_low
			+ (world_value_noise(high + vec2(-83.6, -7.2)) - 0.5) * 2.0 * meadow_lightness_high;
	return vec3(hue, saturation, lightness);
}

// Applies meadow_variation offsets to a linear colour: hue turns about the
// grey axis, saturation moves away from or toward grey, lightness scales.
vec3 meadow_apply_variation(vec3 col, vec3 variation) {
	float angle = variation.x * TAU;
	const vec3 GREY = vec3(0.57735027);
	col = col * cos(angle) + cross(GREY, col) * sin(angle) + GREY * dot(GREY, col) * (1.0 - cos(angle));
	float luma = dot(col, vec3(0.2126, 0.7152, 0.0722));
	col = max(mix(vec3(luma), col, 1.0 + variation.y), vec3(0.0));
	return col * max(1.0 + variation.z, 0.0);
}

// Meadow palette (linear albedo). Shared so distant terrain blends seamlessly
// into the grass blades that fade out over distance.
const vec3 MEADOW_ROOT = vec3(0.03, 0.07, 0.015);
const vec3 MEADOW_LUSH = vec3(0.09, 0.28, 0.025);
const vec3 MEADOW_LUSH_ALT = vec3(0.17, 0.33, 0.035);
const vec3 MEADOW_DRY = vec3(0.50, 0.42, 0.16);

vec3 meadow_tip_color(float dryness, float variation) {
	vec3 lush = mix(MEADOW_LUSH, MEADOW_LUSH_ALT, variation);
	return mix(lush, MEADOW_DRY, dryness * mix(0.75, 1.0, variation));
}
