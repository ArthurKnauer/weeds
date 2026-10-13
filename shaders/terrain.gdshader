// Endless ground: a grid mesh that follows the player (see Terrain.cs) and is
// displaced by the shared world height function.
shader_type spatial;
render_mode world_vertex_coords, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/world.gdshaderinc"

global uniform vec3 player_position;
#include "res://shaders/wind.gdshaderinc"

uniform float wind_sheen = 0.45;
// Distance band over which the ground goes from "seen between blades" to
// "seen as a carpet of blade tips".
uniform float blend_start = 8.0;
uniform float blend_end = 150.0;

varying vec2 v_world_xz;
varying vec2 v_scene_xz;

void vertex() {
	vec2 world_xz = VERTEX.xz + world_origin;
	VERTEX.y = world_height(world_xz);
	NORMAL = world_normal(world_xz);
	v_world_xz = world_xz;
	v_scene_xz = VERTEX.xz;
}

void fragment() {
	vec2 xz = v_world_xz;
	float dryness = world_dryness(xz);
	float variation = world_value_noise(xz * 0.13 + vec2(3.1, 8.7));
	vec3 tip = meadow_tip_color(dryness, variation);

	float dist = length(v_scene_xz - player_position.xz);
	float far = smoothstep(blend_start, blend_end, dist);

	// Up close: dark, mossy soil between the roots.
	float speckle = world_value_noise(xz * 3.1) * 0.5 + world_value_noise(xz * 0.9) * 0.5;
	vec3 near_col = mix(MEADOW_ROOT * 1.6, mix(MEADOW_ROOT, tip, 0.35), speckle);
	// Far away: the average colour of a grass canopy seen at a grazing angle.
	float mottle = world_value_noise(xz * 0.35) * 0.6 + world_value_noise(xz * 1.7) * 0.4;
	vec3 far_col = mix(MEADOW_ROOT, tip, mix(0.35, 0.6, mottle));

	// Mipmapped (texture, not textureLod): the far terrain needs filtering.
	float gust = texture(wind_noise, wind_uv(xz)).r;
	far_col *= 1.0 + clamp(gust * gust * wind_strength, 0.0, 1.5) * wind_sheen * 0.75;

	ALBEDO = meadow_apply_variation(mix(near_col, far_col, far), meadow_variation(xz));
	ROUGHNESS = mix(0.95, 0.85, far);
	SPECULAR = mix(0.2, 0.15, far);
	BACKLIGHT = vec3(0.3, 0.38, 0.12) * far_col * far;
}
