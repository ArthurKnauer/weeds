// Test-only: evaluates world_height on the GPU for a grid of sample points and
// writes the raw float bits into RGBA8, so tests can compare them exactly with
// the CPU mirror in scripts/WorldNoise.cs.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/world.gdshaderinc"

uniform vec2 sample_origin;
uniform float sample_spacing;
uniform float grid_size;

void fragment() {
	vec2 cell = floor(UV * grid_size);
	uint bits = floatBitsToUint(world_height(sample_origin + cell * sample_spacing));
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
