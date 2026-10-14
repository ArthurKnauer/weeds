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

// Quintic-interpolated value noise in [0, 1] and its gradient:
// vec3(value, d/dp.x, d/dp.y). The value is computed exactly as the CPU mirror.
vec3 world_value_noise_d(vec2 p) {
	vec2 i = floor(p);
	vec2 f = p - i;
	ivec2 c = ivec2(i);
	float a = world_hash(c);
	float b = world_hash(c + ivec2(1, 0));
	float d = world_hash(c + ivec2(0, 1));
	float e = world_hash(c + ivec2(1, 1));
	vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
	vec2 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);
	float value = mix(mix(a, b, u.x), mix(d, e, u.x), u.y);
	float k = a - b - d + e;
	return vec3(value, du * vec2(b - a + k * u.y, d - a + k * u.x));
}

// The gradient is dropped by the compiler wherever only the value is used.
float world_value_noise(vec2 p) {
	return world_value_noise_d(p).x;
}

// Four-octave fractal noise, roughly in [0, 1], and its gradient.
vec3 world_fbm_d(vec2 p) {
	vec3 sum = vec3(0.0);
	float amp = 0.5;
	float scale = 1.0; // d(octave p) / d(p)
	for (int i = 0; i < 4; i++) {
		vec3 n = world_value_noise_d(p);
		sum += vec3(n.x, n.yz * scale) * amp;
		p = p * 2.03 + vec2(17.13, 9.71);
		amp *= 0.5;
		scale *= 2.03;
	}
	return sum / 0.9375;
}

// Terrain elevation in metres for a world-space XZ position, and its slope:
// vec3(height, dh/dx, dh/dz). One evaluation gives the normal too
// (world_slope_normal) instead of four more heights for finite differences.
vec3 world_height_d(vec2 xz) {
	vec3 hills = world_fbm_d(xz * 0.0045);
	vec3 swell = world_value_noise_d(xz * 0.025 + vec2(31.7, 7.3));
	float height = (hills.x - 0.5) * 34.0 + (swell.x - 0.5) * 1.6;
	return vec3(height, hills.yz * (0.0045 * 34.0) + swell.yz * (0.025 * 1.6));
}

float world_height(vec2 xz) {
	return world_height_d(xz).x;
}

// Large-scale meadow dryness before its curve (meadow.gdshaderinc), roughly
// in [0, 1]. Mirrored by WorldNoise.DrynessNoise.
float world_dryness_noise(vec2 xz) {
	return world_value_noise(xz * 0.018 + vec2(-53.1, 11.9)) * 0.7
			+ world_value_noise(xz * 0.07 + vec2(5.3, -21.7)) * 0.3;
}

// Clumps of plants sharing a tip colour, in [0, 1]. Mirrored by WorldNoise.Clump.
float world_clump(vec2 xz) {
	return world_value_noise(xz * 0.13 + vec2(3.1, 8.7));
}

// Surface normal from a slope (world_height_d(xz).yz).
vec3 world_slope_normal(vec2 slope) {
	return normalize(vec3(-slope.x, 1.0, -slope.y));
}

// UV (in tiles; sample with repeat) of a texture that tiles every period_m
// metres, at a SCENE position. World xz itself loses precision far from the
// start (1.6 cm steps at 250 km), too coarse for fine textures, so instead the
// floating origin (whole metres) is reduced modulo the period in integer
// centimetres: exact up to about 21,000 km. period_m is rounded to whole cm.
vec2 world_tile_uv(vec2 scene_xz, float period_m) {
	int period_cm = max(int(round(period_m * 100.0)), 1);
	ivec2 origin_cm = ivec2(world_origin) * 100;
	ivec2 wrapped = abs(origin_cm) % period_cm; // % is only defined for non-negative operands
	wrapped.x = origin_cm.x < 0 ? (period_cm - wrapped.x) % period_cm : wrapped.x;
	wrapped.y = origin_cm.y < 0 ? (period_cm - wrapped.y) % period_cm : wrapped.y;
	float period = float(period_cm) * 0.01;
	return (scene_xz + vec2(wrapped) * 0.01) / period;
}

vec3 world_normal(vec2 xz) {
	return world_slope_normal(world_height_d(xz).yz);
}
