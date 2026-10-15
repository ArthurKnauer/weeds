// Test-only: evaluates world_sample (world_data.gdshaderinc) for a grid of
// scene positions and writes one component as raw float bits into RGBA8:
// 0 height, 1 dh/dx, 2 dh/dz, 3 dryness noise, 4 clump; 5 world_node_height. With nothing baked it
// gives the analytic functions, so it also checks those against WorldNoise.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/world_data.gdshaderinc"

uniform vec2 sample_origin;
uniform float sample_spacing;
uniform float grid_size;
uniform int component;

void fragment() {
	vec2 cell = floor(UV * grid_size);
	vec2 p = sample_origin + cell * sample_spacing;
	WorldSample s = world_sample(p);
	float value = component == 5 ? world_node_height(p)
			: component == 0 ? s.height
			: component == 1 ? s.slope.x
			: component == 2 ? s.slope.y
			: component == 3 ? s.dryness_noise
			: s.clump;
	uint bits = floatBitsToUint(value);
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
