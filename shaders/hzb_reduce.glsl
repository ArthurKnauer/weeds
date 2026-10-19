#[compute]
#version 450

// Depth pyramid for occlusion culling (HzbEffect.cs): each destination texel
// keeps the farthest depth (reverse Z: the smallest value) of the source
// texels it covers. Level 0 is reduced from the depth buffer, each further
// level from the one above. Any sizes: where a source size is odd, a
// destination texel covers up to 3 source texels along that axis, so no
// source texel is skipped.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D source;
layout(r32f, set = 0, binding = 1) uniform restrict writeonly image2D destination;

void main() {
	ivec2 pixel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(destination);
	if (any(greaterThanEqual(pixel, size))) {
		return;
	}
	ivec2 src = textureSize(source, 0);
	ivec2 lo = pixel * src / size;
	ivec2 hi = min(((pixel + 1) * src + size - 1) / size, src);
	float farthest = 1.0;
	for (int y = lo.y; y < hi.y; y++) {
		for (int x = lo.x; x < hi.x; x++) {
			farthest = min(farthest, texelFetch(source, ivec2(x, y), 0).r);
		}
	}
	imageStore(destination, pixel, vec4(farthest));
}
