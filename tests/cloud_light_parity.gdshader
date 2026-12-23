// Test-only: cloud_light.gdshaderinc at the points tests/TestRunner.CloudLight.cs asks for, one value a pixel, the raw
// float bits in RGBA8.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/atmosphere_maths.gdshaderinc"
#include "res://shaders/cloud_light.gdshaderinc"

uniform float grid_size;
uniform sampler2D transmittance : filter_linear, repeat_disable;
uniform float sines[96]; // columns: the light's cos(zenith)
uniform float heights[32]; // rows / 3: km, times the channels
uniform vec4 droplets[96]; // rows, instead of the above when phase is set
uniform bool phase = false;

void fragment() {
	ivec2 cell = ivec2(floor(UV * grid_size));
	float value = cloud_sunlight(transmittance, heights[cell.y / 3], sines[cell.x])[cell.y % 3];
	if (phase) {
		value = cloud_droplet_phase(sines[cell.x], droplets[cell.y]);
	}
	uint bits = floatBitsToUint(value);
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
