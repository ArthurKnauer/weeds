// Test-only: SCENE_HAZE_OUTPUT itself at the points tests/TestRunner.Haze.cs asks for, one value a pixel,
// the raw float bits in RGBA8. The spatial built-ins the macro uses are plain variables here; what it
// leaves of a surface is composed as Godot does: mix(lit colour, FOG.rgb, FOG.a).
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/haze.gdshaderinc"

uniform float grid_size;
uniform mat4 camera_to_world;
uniform vec3 directions[16];
uniform float distances[96]; // m

#define INV_VIEW_MATRIX camera_to_world
#define VERTEX test_vertex
#define FOG test_fog
#define ALBEDO test_albedo
#define EMISSION test_emission

void fragment() {
	ivec2 cell = ivec2(floor(UV * grid_size));
	// Columns: the distances. Rows: 16 directions x (transmittance rgb, in-scatter rgb).
	vec3 to_point = directions[cell.y / 6] * distances[cell.x];
	vec3 test_vertex = transpose(mat3(camera_to_world)) * to_point;
	vec4 test_fog;
	vec3 test_albedo = vec3(1.0);
	vec3 test_emission = vec3(1.0);
	SCENE_HAZE_OUTPUT;
	vec3 through = test_albedo * (1.0 - test_fog.a);
	vec3 light = test_fog.rgb * test_fog.a;
	int k = cell.y % 6;
	float value = test_emission == test_albedo ? (k < 3 ? through[k] : light[k - 3]) : -1.0;
	uint bits = floatBitsToUint(value);
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
