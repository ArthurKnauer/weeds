// Test-only: follows the sun ray from a grid of points on a receiver card
// (x, y: card-local -1..1, cell centres) to an occluder card with
// six_way_shadow_hit (six_way.gdshaderinc) and writes one component of the
// hit's card-local coordinates as raw float bits into RGBA8, for comparison
// with CardShadow.Hit.
shader_type canvas_item;
render_mode blend_disabled, unshaded;

#include "res://shaders/six_way.gdshaderinc"

uniform vec3 receiver_dir;
uniform vec3 receiver_size; // xy: half size (tangents), z: range (m)
uniform vec3 occluder_dir;
uniform vec3 occluder_size;
uniform vec3 sun;
uniform int component;
uniform float grid_size;

void fragment() {
	vec2 local = (floor(UV * grid_size) + 0.5) / grid_size * 2.0 - 1.0;
	vec3 right = normalize(cross(receiver_dir, vec3(0.0, 1.0, 0.0)));
	vec3 up = cross(right, receiver_dir);
	vec3 p = receiver_size.z * (receiver_dir + right * local.x * receiver_size.x + up * local.y * receiver_size.y);
	vec2 hit = six_way_shadow_hit(p, sun, occluder_dir, occluder_size.z, occluder_size.xy).xy;
	uint bits = floatBitsToUint(component == 0 ? hit.x : hit.y);
	COLOR = vec4(
			float(bits & 255u),
			float((bits >> 8u) & 255u),
			float((bits >> 16u) & 255u),
			float(bits >> 24u)) / 255.0;
}
