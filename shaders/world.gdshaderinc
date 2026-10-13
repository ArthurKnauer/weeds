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
	const float e = 0.6;
	float hx = world_height(xz + vec2(e, 0.0)) - world_height(xz - vec2(e, 0.0));
	float hz = world_height(xz + vec2(0.0, e)) - world_height(xz - vec2(0.0, e));
	return normalize(vec3(-hx, 2.0 * e, -hz));
}
