// Test-only: evaluates wind_amount on the GPU on a grid of world positions
// and writes the raw float bits into RGBA8, for comparison with WindField.Amount
// (with output_sheen: wind_sheen_lightness of it, for WindField.SheenLightness).
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/wind.gdshaderinc"

uniform vec2 sample_origin;
uniform float sample_spacing;
uniform float grid_size;
uniform bool output_sheen = false;

void fragment() {
	vec2 cell = floor(UV * grid_size);
	float gust;
	float amount = wind_amount(sample_origin + cell * sample_spacing, gust);
	uint bits = floatBitsToUint(output_sheen ? wind_sheen_lightness(wind_strength * gust * gust) : amount);
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
