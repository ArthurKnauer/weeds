#[compute]
#version 450

// Motion blur source (MotionBlurEffect.cs): copies the rendered image into
// level 0 of a mip chain, then each level from the one above, as 2x2 averages
// (a bilinear tap at the centre of each destination texel). The blur reads
// wide taps from these levels.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D source;
layout(rgba16f, set = 0, binding = 1) uniform restrict writeonly image2D destination;

void main() {
	ivec2 pixel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(destination);
	if (any(greaterThanEqual(pixel, size))) {
		return;
	}
	vec2 uv = (vec2(pixel) + 0.5) / vec2(size);
	imageStore(destination, pixel, textureLod(source, uv, 0.0));
}
