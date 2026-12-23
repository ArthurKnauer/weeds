// Test-only: the number of the glint cell that holds each of a grid of scene positions (under whatever world_origin the
// test set), as raw float bits in RGBA8.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/glints.gdshaderinc"

uniform vec2 sample_origin;
uniform float sample_spacing;
uniform float grid_size;
uniform float level;

void fragment() {
	vec2 at = floor(UV * grid_size);
	ivec2 cell = glint_cell_of(sample_origin + at * sample_spacing, level);
	uint bits = floatBitsToUint(float((cell.x & 4095) * 4096 + (cell.y & 4095)));
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
