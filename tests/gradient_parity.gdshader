// Test-only: evaluates the analytic slope of world_height_d on the GPU for a
// grid of sample points and writes one component (0: d/dx, 1: d/dz) as raw
// float bits into RGBA8, so tests can compare it with finite differences of
// the CPU mirror in scripts/WorldNoise.cs.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/world.gdshaderinc"

uniform vec2 sample_origin;
uniform float sample_spacing;
uniform float grid_size;
uniform int component;

void fragment() {
	vec2 cell = floor(UV * grid_size);
	vec3 h = world_height_d(sample_origin + cell * sample_spacing);
	uint bits = floatBitsToUint(component == 0 ? h.y : h.z);
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
