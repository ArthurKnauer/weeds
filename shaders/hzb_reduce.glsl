#[compute]
#version 450

// Depth pyramid for occlusion culling (HzbEffect.cs): each destination texel
// keeps the farthest depth (reverse Z: the smallest value) of the source
// texels it covers. One dispatch writes up to LEVELS levels: the first from
// `source`, the rest from a 16 x 16 tile in shared memory, so the ten levels
// of a 1080p pyramid take two dispatches (each costs ~2 µs, mostly the
// barrier). Level sizes halve rounding up, and texel q of level k covers
// texels q * 2^k to (q + 1) * 2^k - 1 of level 0 (grass_cull's behind_hzb
// relies on it). Level 0 itself, from the depth buffer, takes any ratio:
// where the depth's size is odd, a texel covers up to 3 depth texels along
// that axis, so none is skipped.

#define TILE 16
#define LEVELS 5

layout(local_size_x = TILE, local_size_y = TILE, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D source;
// The levels this dispatch writes; unused entries repeat the last one.
layout(r32f, set = 0, binding = 1) uniform restrict writeonly image2D destination[LEVELS];

layout(push_constant, std430) uniform Params {
	int levels;     // levels to write, 1 to LEVELS
	int from_depth; // 1: source is the depth buffer (any ratio), 0: the level above (2 x 2)
	int pad0;
	int pad1;
} params;

shared float tile[TILE][TILE];

void main() {
	ivec2 t = ivec2(gl_LocalInvocationID.xy);
	ivec2 pixel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(destination[0]);
	ivec2 src = textureSize(source, 0);
	// 1.0 is the nearest depth: outside the level it changes no minimum.
	float farthest = 1.0;
	if (all(lessThan(pixel, size))) {
		ivec2 lo, hi;
		if (params.from_depth != 0) {
			lo = pixel * src / size;
			hi = min(((pixel + 1) * src + size - 1) / size, src);
		} else {
			lo = pixel * 2;
			hi = min(lo + 2, src);
		}
		for (int y = lo.y; y < hi.y; y++) {
			for (int x = lo.x; x < hi.x; x++) {
				farthest = min(farthest, texelFetch(source, ivec2(x, y), 0).r);
			}
		}
		imageStore(destination[0], pixel, vec4(farthest));
	}
	tile[t.y][t.x] = farthest;

	int n = TILE;
	for (int k = 1; k < params.levels; k++) {
		barrier();
		n >>= 1;
		bool inside = all(lessThan(t, ivec2(n)));
		float v = 1.0;
		if (inside) {
			ivec2 s = t * 2;
			v = min(min(tile[s.y][s.x], tile[s.y][s.x + 1]), min(tile[s.y + 1][s.x], tile[s.y + 1][s.x + 1]));
		}
		barrier();
		if (inside) {
			tile[t.y][t.x] = v;
			ivec2 q = ivec2(gl_WorkGroupID.xy) * n + t;
			if (all(lessThan(q, imageSize(destination[k])))) {
				imageStore(destination[k], q, vec4(v));
			}
		}
	}
}
