#[vertex]
#version 450

// One triangle covering the screen.
void main() {
	vec2 corner = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2);
	gl_Position = vec4(corner * 2.0 - 1.0, 0.0, 1.0);
}

#[fragment]
#version 450

// Sun shafts, step 3 of 3 (SunShaftsEffect.cs): the half-resolution rays
// (sun_shafts_gather.glsl), upsampled bilinearly and added to the image by
// the blend state (one + one, alpha kept). Before glow and tonemapping, so
// bright rays bloom and roll off like the rest of the HDR image. A raster
// pass: with MSAA the resolved image is only a colour attachment.

layout(set = 0, binding = 0) uniform sampler2D shafts;

layout(push_constant, std430) uniform Params {
	vec2 inv_size; // 1 / full-resolution pixels
	vec2 pad;
} params;

layout(location = 0) out vec4 frag_color;

void main() {
	frag_color = vec4(textureLod(shafts, gl_FragCoord.xy * params.inv_size, 0.0).rgb, 0.0);
}
