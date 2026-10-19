#[compute]
#version 450

// Sun shafts, step 1 of 3 (SunShaftsEffect.cs): the light that can stream
// toward the camera, at half resolution. Only the sky emits, so the ground,
// boulders and grass are the occluders, however bright they are lit; clouds
// hide the sun because the sky shader already darkens it behind them. Each
// texel averages its 2x2 full-resolution pixels, keeping the part of each
// sky pixel brighter than a threshold, weighted by its angle to the sun: the
// sun, its glow and the cloud edges around it emit, the open sky does not
// (it would only add an even haze, not rays).

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D color_texture;
layout(set = 0, binding = 1) uniform sampler2D depth_texture;
layout(rgba16f, set = 0, binding = 2) uniform restrict writeonly image2D emission;

layout(push_constant, std430) uniform Params {
	vec2 full_size;     // full-resolution pixels
	float threshold;    // sky luminance that emits nothing; above it, the excess emits
	float max_emission; // luminance cap, so the sun disc doesn't drown its glow
	vec3 sun_view;      // unit vector toward the sun, view space
	float focus;        // cos(angle to the sun)^focus weighs the sky
	mat4 inv_projection; // NDC (Vulkan, reverse Z) -> view
} params;

void main() {
	ivec2 texel = ivec2(gl_GlobalInvocationID.xy);
	if (any(greaterThanEqual(texel, imageSize(emission)))) {
		return;
	}
	vec2 uv = (vec2(texel) * 2.0 + 1.0) / params.full_size; // the centre of the 2x2 pixels
	vec4 view = params.inv_projection * vec4(uv * 2.0 - 1.0, 1.0, 1.0);
	float to_sun = max(dot(normalize(view.xyz / view.w), params.sun_view), 0.0);
	float focus = pow(to_sun, params.focus);
	if (focus < 1e-3) {
		imageStore(emission, texel, vec4(0.0));
		return;
	}
	ivec2 last = ivec2(params.full_size) - 1;
	vec3 sum = vec3(0.0);
	for (int i = 0; i < 4; i++) {
		ivec2 pixel = min(texel * 2 + ivec2(i & 1, i >> 1), last);
		if (texelFetch(depth_texture, pixel, 0).r > 0.0) {
			continue; // a surface (reverse Z: the sky is at depth 0)
		}
		vec3 sky = texelFetch(color_texture, pixel, 0).rgb;
		float luminance = dot(sky, vec3(0.2126, 0.7152, 0.0722));
		float excess = min(luminance - params.threshold, params.max_emission);
		if (excess > 0.0) {
			sum += sky * (excess / luminance); // the excess, in the sky's own colour
		}
	}
	imageStore(emission, texel, vec4(sum * (0.25 * focus), 1.0));
}
