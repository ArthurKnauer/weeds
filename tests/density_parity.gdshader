// Test-only: evaluates density_fraction on the GPU at distances
// sample_origin + cell.x * sample_spacing (one row per cell.y offset of
// sample_spacing * grid_size) and writes the raw float bits into RGBA8, so
// tests can compare them with GrassField.DensityFraction.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"
#include "res://shaders/grass_common.gdshaderinc"

uniform float sample_origin;
uniform float sample_spacing;
uniform float grid_size;

void fragment() {
	vec2 cell = floor(UV * grid_size);
	float d = sample_origin + (cell.y * grid_size + cell.x) * sample_spacing;
	uint bits = floatBitsToUint(density_fraction(d));
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
