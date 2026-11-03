#[vertex]
#version 450

// One triangle covering the screen.
void main() {
	vec2 corner = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2);
	gl_Position = vec4(corner * 2.0 - 1.0, 0.0, 1.0);
}

#[fragment]
#version 450

// Bloom, step 4 (BloomEffect.cs): the sum of all levels, upsampled
// bilinearly, added to the image by the blend state (one + one, alpha kept),
// before tonemapping. A raster pass: with MSAA the resolved image is only a
// colour attachment (as in sun_shafts_composite.glsl).

layout(set = 0, binding = 0) uniform sampler2D bloom;

layout(push_constant, std430) uniform Params {
	vec2 inv_size;   // 1 / full-resolution pixels
	float intensity; // already divided by the number of levels summed
	float pad;
} params;

layout(location = 0) out vec4 frag_color;

void main() {
	frag_color = vec4(textureLod(bloom, gl_FragCoord.xy * params.inv_size, 0.0).rgb * params.intensity, 0.0);
}
