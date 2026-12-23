#[compute]
#version 450

// Bloom, step 3 (BloomEffect.cs): back up the levels, each the same level on
// the way down (times its weight) plus the coarser sum blurred: a 1-2-1 tent
// down, a Gaussian across, spread times as wide as the tent (sampled every
// texel, so a bright point doesn't break into dots): round at 1, else the glow
// reaches about spread times farther sideways than up and down.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D coarse; // the coarser level's sum
layout(set = 0, binding = 1) uniform sampler2D level;  // this level on the way down
layout(rgba16f, set = 0, binding = 2) uniform restrict writeonly image2D target;

layout(push_constant, std430) uniform Params {
	vec2 inv_coarse_size;
	float spread; // how many times wider across than down the blur is
	float weight; // this level's share of the sum (Bloom.Tight for the small ones)
} params;

void main() {
	ivec2 texel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(target);
	if (any(greaterThanEqual(texel, size))) {
		return;
	}
	vec2 uv = (vec2(texel) + 0.5) / vec2(size);
	vec2 d = params.inv_coarse_size;
	const float down[3] = float[](0.25, 0.5, 0.25);
	float sigma = max(params.spread, 1.0) * 0.70710678; // of the tent: its variance is 1/2
	int reach = int(ceil(2.0 * sigma));
	vec3 blur = vec3(0.0);
	float weights = 0.0;
	for (int x = -reach; x <= reach; x++) {
		float w = exp(-0.5 * float(x * x) / (sigma * sigma));
		for (int y = 0; y < 3; y++) {
			blur += textureLod(coarse, uv + vec2(float(x), float(y - 1)) * d, 0.0).rgb * (w * down[y]);
		}
		weights += w;
	}
	blur /= weights;
	vec3 c = textureLod(level, uv, 0.0).rgb * params.weight + blur;
	imageStore(target, texel, vec4(c, 1.0));
}
