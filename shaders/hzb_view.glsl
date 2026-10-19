#[compute]
#version 450

// HZB view (HzbEffect.cs, Shift+H): one level of the depth pyramid as an
// image. Each texel's farthest depth becomes a distance, shaded light near
// to dark far on a log scale (1 m to 400 m); the sky (nothing drawn) is blue.
// Texels are shown as blocks, as the culling test reads them.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D pyramid;
layout(rgba8, set = 0, binding = 1) uniform restrict writeonly image2D destination;

layout(push_constant, std430) uniform Params {
	mat4 inv_projection; // NDC (reverse Z) -> view, of the frame the pyramid was built from
	ivec4 level;         // x: pyramid level to show
} params;

void main() {
	ivec2 pixel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(destination);
	if (any(greaterThanEqual(pixel, size))) {
		return;
	}
	int level = params.level.x;
	ivec2 level_size = textureSize(pyramid, level);
	vec2 uv = (vec2(pixel) + 0.5) / vec2(size);
	float depth = texelFetch(pyramid, min(ivec2(uv * vec2(level_size)), level_size - 1), level).r;
	vec3 color;
	if (depth <= 0.0) {
		color = vec3(0.15, 0.25, 0.6);
	} else {
		vec4 view = params.inv_projection * vec4(uv * 2.0 - 1.0, depth, 1.0);
		float dist = -view.z / view.w;
		float t = clamp(log(max(dist, 1.0)) / log(400.0), 0.0, 1.0);
		color = mix(vec3(1.0, 0.95, 0.8), vec3(0.15, 0.1, 0.05), t);
	}
	imageStore(destination, pixel, vec4(color, 1.0));
}
