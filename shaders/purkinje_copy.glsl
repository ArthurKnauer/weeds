#[vertex]
#version 450

// One triangle covering the screen.
void main() {
	vec2 corner = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2);
	gl_Position = vec4(corner * 2.0 - 1.0, 0.0, 1.0);
}

#[fragment]
#version 450

// The night's Purkinje shift, step 2 (PurkinjeEffect.cs): draws the shifted image over the
// source. A raster pass: with MSAA the resolved image is only a colour attachment.

layout(set = 0, binding = 0) uniform sampler2D shifted;

layout(location = 0) out vec4 frag_color;

void main() {
	frag_color = texelFetch(shifted, ivec2(gl_FragCoord.xy), 0);
}
