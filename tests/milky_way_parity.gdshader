// Test-only: the Milky Way over the whole sky as the sky shader reads it (star_basis, milky_way_light), over a
// white texel's, as raw float bits in RGBA8 (TestRunner.MilkyWay.cs compares it with the C# reading).
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/milky_way.gdshaderinc"

global uniform mat4 star_basis;
uniform float grid_size;

void fragment() {
	vec2 cell = (floor(UV * grid_size) + 0.5) / grid_size;
	float azimuth = cell.x * TAU, elevation = (cell.y - 0.5) * PI;
	vec3 dir = vec3(cos(elevation) * sin(azimuth), sin(elevation), -cos(elevation) * cos(azimuth));
	uint bits = floatBitsToUint(milky_way_light(mat3(star_basis) * dir).g / milky_way_peak.g);
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
