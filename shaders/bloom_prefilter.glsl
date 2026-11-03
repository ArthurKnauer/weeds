#[compute]
#version 450

// Bloom, step 1 (BloomEffect.cs): the HDR image at half resolution, only what
// is brighter than the threshold (a soft knee below it). Four bilinear taps
// cover each texel's 4 x 4 source pixels; each weighs 1 / (1 + luminance)
// (Karis), so a lone very bright pixel doesn't flicker as a big blotch.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D source;
layout(rgba16f, set = 0, binding = 1) uniform restrict writeonly image2D target;

layout(push_constant, std430) uniform Params {
	vec2 inv_source_size;
	float threshold;
	float knee;      // the soft ramp's half width below and above the threshold
	float clamp_max; // brightest a texel may bloom with
	float pad0, pad1, pad2;
} params;

float luminance(vec3 c) {
	return dot(c, vec3(0.2126, 0.7152, 0.0722));
}

void main() {
	ivec2 texel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(target);
	if (any(greaterThanEqual(texel, size))) {
		return;
	}
	vec2 uv = (vec2(texel) + 0.5) / vec2(size);
	vec2 d = params.inv_source_size;
	vec3 sum = vec3(0.0);
	float weights = 0.0;
	for (int i = 0; i < 4; i++) {
		vec2 offset = vec2((i & 1) == 0 ? -1.0 : 1.0, (i & 2) == 0 ? -1.0 : 1.0) * d;
		vec3 c = min(textureLod(source, uv + offset, 0.0).rgb, vec3(params.clamp_max));
		float w = 1.0 / (1.0 + luminance(c));
		sum += c * w;
		weights += w;
	}
	vec3 c = sum / weights;
	float bright = max(c.r, max(c.g, c.b));
	float knee = max(params.knee, 1e-4);
	float soft = clamp(bright - params.threshold + knee, 0.0, 2.0 * knee);
	soft = soft * soft / (4.0 * knee);
	c *= max(soft, bright - params.threshold) / max(bright, 1e-4);
	imageStore(target, texel, vec4(c, 1.0));
}
