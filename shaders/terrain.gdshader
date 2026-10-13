// Endless ground: a grid mesh that follows the player (see Terrain.cs) and is
// displaced by the shared world height function.
//
// Up close the ground between the grass shows a detail texture (soil, moss
// cushions and dead thatch from tools/build_ground_textures.py): its masks are
// coloured with the meadow palette, so the moss takes the meadow's varying
// green, the thatch yellows where the meadow is dry, and saturation and
// lightness vary like the grass above. With distance it blends into the
// colour of a grass carpet seen from afar.
shader_type spatial;
render_mode world_vertex_coords, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"

global uniform vec3 player_position;
#include "res://shaders/wind.gdshaderinc"

uniform float wind_sheen = 0.45;
// Distance band over which the ground goes from "seen between blades" to
// "seen as a carpet of blade tips".
uniform float blend_start = 8.0;
uniform float blend_end = 150.0;

group_uniforms ground_detail;
// RGBA: brightness, thatch cover, moss priority, height (see the tool).
uniform sampler2D ground_detail : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D ground_detail_normal : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
// Metres covered by one tile of the detail texture (DETAIL_TILE_M in the tool).
uniform float detail_tile = 2.0;
// A second, larger and turned sample of the texture blends in by height
// where a 1 m noise says so, so the tile does not repeat visibly.
uniform float detail_second_scale = 1.28;
uniform vec3 soil_color : source_color = vec3(0.30, 0.25, 0.20);
uniform vec3 thatch_color : source_color = vec3(0.62, 0.55, 0.40);
// Share of the soil covered by moss in lush meadow; dry ground has less.
uniform float moss_cover : hint_range(0.0, 1.0, 0.01) = 0.45;
uniform float detail_normal_strength : hint_range(0.0, 2.0, 0.05) = 1.0;
// Light the grass keeps from the ground between it, up close.
uniform float ground_occlusion : hint_range(0.0, 1.0, 0.01) = 0.65;

varying vec2 v_world_xz;
varying vec2 v_scene_xz;

void vertex() {
	vec2 world_xz = VERTEX.xz + world_origin;
	VERTEX.y = world_height(world_xz);
	NORMAL = world_normal(world_xz);
	v_world_xz = world_xz;
	v_scene_xz = VERTEX.xz;
}

// Unpacks a detail normal into a horizontal offset (world xz) for a sample
// whose texture u runs along u_dir and v along v_dir; z is the up part.
vec3 detail_normal(vec2 uv, vec2 u_dir, vec2 v_dir) {
	vec2 n = texture(ground_detail_normal, uv).xy * 2.0 - 1.0;
	vec2 xz = u_dir * n.x + v_dir * n.y;
	return vec3(xz.x, sqrt(max(1.0 - dot(n, n), 0.0)), xz.y);
}

void fragment() {
	vec2 xz = v_world_xz;
	vec3 meadow = meadow_variation(v_scene_xz);
	float dryness = world_dryness(xz);
	float variation = world_value_noise(xz * 0.13 + vec2(3.1, 8.7));
	vec3 tip = meadow_tip_color(dryness, variation, meadow);
	vec3 root = meadow_root_color(meadow);

	float dist = length(v_scene_xz - player_position.xz);
	float far = smoothstep(blend_start, blend_end, dist);

	// Up close: soil, moss and thatch. Two samples (the second turned 90
	// degrees and larger) blended where one stands higher than the other.
	vec2 uv1 = world_tile_uv(v_scene_xz, detail_tile);
	vec2 uv2 = world_tile_uv(v_scene_xz, detail_tile * detail_second_scale);
	uv2 = vec2(uv2.y, -uv2.x); // u along +z, v along -x
	vec4 d1 = texture(ground_detail, uv1);
	vec4 d2 = texture(ground_detail, uv2);
	float mask = meadow_noise_at(v_scene_xz, 1.0, 2).a;
	float pick = smoothstep(-0.06, 0.06, d2.a - d1.a + mask * 0.25);
	vec4 d = mix(d1, d2, pick);
	vec3 bump = mix(detail_normal(uv1, vec2(1.0, 0.0), vec2(0.0, 1.0)),
			detail_normal(uv2, vec2(0.0, 1.0), vec2(-1.0, 0.0)), pick);

	float moss_threshold = 1.0 - moss_cover * (1.0 - 0.7 * dryness);
	float moss = smoothstep(moss_threshold - 0.05, moss_threshold + 0.05, d.b);
	vec3 straw = mix(thatch_color, MEADOW_DRY, 0.5 * dryness);
	vec3 near_col = mix(soil_color, mix(root, tip, 0.45), moss);
	near_col = mix(near_col, straw, d.g);
	near_col = meadow_tone(near_col, vec3(0.0, meadow.yz)) * d.r * 2.0;

	// Far away: the average colour of a grass canopy seen at a grazing angle.
	float mottle = world_value_noise(xz * 0.35) * 0.6 + world_value_noise(xz * 1.7) * 0.4;
	vec3 far_col = mix(root, tip, mix(0.35, 0.6, mottle));

	// Mipmapped (texture, not textureLod): the far terrain needs filtering.
	float gust = texture(wind_noise, wind_uv(xz)).r;
	far_col *= 1.0 + clamp(gust * gust * wind_strength, 0.0, 1.5) * wind_sheen * 0.75;

	// Detail relief on the smooth terrain normal (gentle slopes: tilting by
	// the horizontal offset is close enough to a full tangent frame).
	vec3 n = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	float relief = detail_normal_strength * (1.0 - far);
	n = normalize(n * mix(1.0, bump.y, relief) + vec3(bump.x, 0.0, bump.z) * relief);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	ALBEDO = mix(near_col, far_col, far);
	ROUGHNESS = mix(mix(0.95, 0.75, d.g), 0.85, far);
	SPECULAR = mix(0.2, 0.15, far);
	AO = mix(ground_occlusion, 1.0, far);
	AO_LIGHT_AFFECT = 0.3 * (1.0 - far);
	BACKLIGHT = vec3(0.3, 0.38, 0.12) * far_col * far;
}
