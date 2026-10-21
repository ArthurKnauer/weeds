// Test-only: relights a six-way card texel (six_way.gdshaderinc) for a grid of
// sun directions (x: azimuth, y: elevation, cell centres) and writes the raw
// float bits into RGBA8, for comparison with SixWayCard.SunInCard and Light.
// With `sky_mode`, the grid is skies instead (x: sky radiance, y: ground
// radiance, 0..2), compared with SixWayCard.Sky.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/six_way.gdshaderinc"

uniform vec3 to_card;
uniform vec4 lights_pos;
uniform vec4 lights_neg;
uniform float grid_size;
uniform bool sky_mode;

void fragment() {
	vec2 cell = floor(UV * grid_size) + 0.5;
	float azimuth = cell.x / grid_size * 6.2831853;
	float elevation = (cell.y / grid_size - 0.5) * 3.1415927;
	vec3 sun = vec3(cos(elevation) * sin(azimuth), sin(elevation), -cos(elevation) * cos(azimuth));
	float value = six_way_light(lights_pos, lights_neg, six_way_sun(to_card, sun));
	if (sky_mode) {
		vec2 radiance = cell / grid_size * 2.0;
		value = six_way_sky(lights_pos, lights_neg, vec3(radiance.x), vec3(radiance.y), 1.0).r;
	}
	uint bits = floatBitsToUint(value);
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
