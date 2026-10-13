// Test-only: evaluates world_tile_uv on the GPU for a grid of scene positions
// (under whatever world_origin the test set) and writes the fractional part of
// one UV component as raw float bits into RGBA8.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/world.gdshaderinc"

uniform vec2 sample_origin;
uniform float sample_spacing;
uniform float grid_size;
uniform float period;
uniform int component;

void fragment() {
	vec2 cell = floor(UV * grid_size);
	vec2 uv = world_tile_uv(sample_origin + cell * sample_spacing, period);
	uint bits = floatBitsToUint(fract(component == 0 ? uv.x : uv.y));
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
