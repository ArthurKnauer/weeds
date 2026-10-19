#[compute]
#version 450

// Sun shafts, step 2 of 3 (SunShaftsEffect.cs): each half-resolution texel
// gathers the emission (sun_shafts_emission.glsl) along the line toward the
// sun's screen position, nearest samples weighted most (screen-space light
// scattering, Mitchell, GPU Gems 3 ch. 13). Where a hill crest or the grass
// stands between the texel and the sun, its samples find no sky: a darker
// streak between the rays.

layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D emission;
layout(rgba16f, set = 0, binding = 1) uniform restrict writeonly image2D shafts;

layout(push_constant, std430) uniform Params {
	vec2 sun_uv;     // the sun's position on screen (may lie outside it)
	float strength;  // ray brightness, faded by the sun's elevation and off-screen distance
	float samples;
	float reach;     // share of the way to the sun the samples cover
	float decay;     // each sample further toward the sun weighs this much less
	vec2 pad;
} params;

void main() {
	ivec2 texel = ivec2(gl_GlobalInvocationID.xy);
	ivec2 size = imageSize(shafts);
	if (any(greaterThanEqual(texel, size))) {
		return;
	}
	vec2 uv = (vec2(texel) + 0.5) / vec2(size);
	int samples = max(int(params.samples), 1);
	vec2 step_uv = (params.sun_uv - uv) * params.reach / float(samples);
	// A fixed per-texel offset (interleaved gradient noise) turns the banding
	// of widely spaced samples into fine grain; fixed, so a still view stays still.
	float jitter = fract(52.9829189 * fract(dot(vec2(texel), vec2(0.06711056, 0.00583715))));
	vec2 position = uv + step_uv * jitter;
	vec3 sum = vec3(0.0);
	float weight = 1.0, weights = 0.0;
	for (int i = 0; i < samples; i++) {
		sum += textureLod(emission, position, 0.0).rgb * weight;
		weights += weight;
		weight *= params.decay;
		position += step_uv;
	}
	imageStore(shafts, texel, vec4(sum / weights * params.strength, 1.0));
}
