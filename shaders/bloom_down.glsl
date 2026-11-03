#[compute]
#version 450

// Bloom, step 2 (BloomEffect.cs): each level half the size of the one
// before, four bilinear taps over its 4 x 4 texels.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D source;
layout(rgba16f, set = 0, binding = 1) uniform restrict writeonly image2D target;

layout(push_constant, std430) uniform Params {
	vec2 inv_source_size;
	vec2 pad;
} params;

void main() {
	ivec2 texel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(target);
	if (any(greaterThanEqual(texel, size))) {
		return;
	}
	vec2 uv = (vec2(texel) + 0.5) / vec2(size);
	vec2 d = params.inv_source_size;
	vec3 c = textureLod(source, uv + vec2(-d.x, -d.y), 0.0).rgb
			+ textureLod(source, uv + vec2(d.x, -d.y), 0.0).rgb
			+ textureLod(source, uv + vec2(-d.x, d.y), 0.0).rgb
			+ textureLod(source, uv + vec2(d.x, d.y), 0.0).rgb;
	imageStore(target, texel, vec4(c * 0.25, 1.0));
}
