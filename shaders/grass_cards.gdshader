// Alpha-tested plant cards: the flowers. Instanced by GrassField.cs with the
// mesh from GrassCardMesh.cs; LOD thinning, wind, player interaction, height
// noise, meadow colour variation and lighting are shared with the blades via
// grass_common, meadow and grass_shading (which brings grass_canopy).
shader_type spatial;
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx, alpha_to_coverage;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/world_data.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"

group_uniforms height_noise;
// The flowers' own growth in dry patches (grass_canopy.gdshaderinc has the
// grass's, a global): up to this share taller at dryness 1.
uniform float dry_growth : hint_range(0.0, 0.5, 0.01) = 0.15;
group_uniforms;
#define CANOPY_OWN_DRY_GROWTH
#include "res://shaders/grass_common.gdshaderinc"
#include "res://shaders/grass_shading.gdshaderinc"
#include "res://shaders/haze.gdshaderinc"

group_uniforms card;
uniform sampler2D strips : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
// Each plant's random size is between these multiples of the card height
// (GrassField.CardHeight), before the height noise and dryness.
uniform float scale_min : hint_range(0.1, 4.0, 0.05) = 0.8;
uniform float scale_max : hint_range(0.1, 4.0, 0.05) = 1.2;
uniform float card_lean = 0.15;
// Card normals bent toward up, so the flat planes don't light like walls.
uniform float normal_up : hint_range(0.0, 1.0) = 0.55;
uniform float alpha_cutoff : hint_range(0.05, 0.95) = 0.5;
// Mipmapping averages alpha toward zero, so alpha-tested cards thin out with
// distance; this scales alpha up per mip level to keep their coverage
// (Golus, "Anti-aliased Alpha Test"). 0 lets small details (flower heads)
// melt away instead of turning into bright single pixels.
uniform float alpha_mip_boost : hint_range(0.0, 0.5, 0.01) = 0.25;
// 0: the texture's own colours. 1: the meadow palette (as on the blades),
// modulated by the texture's brightness so individual blades still read.
// Either way the meadow's hue, saturation and lightness variation applies.
uniform float palette_amount : hint_range(0.0, 1.0) = 0.75;

// Optional maps from a photographed texture set (tools/build_plant_cards.py).
group_uniforms material_maps;
uniform bool use_material_maps = false;
// Card normal map: x along the card, y up it.
uniform sampler2D strips_normal : hint_default_black, filter_linear_mipmap_anisotropic, repeat_disable;
// RGB: colour of light passing through (sRGB), A: roughness.
uniform sampler2D strips_material : hint_default_white, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float normal_map_strength : hint_range(0.0, 2.0, 0.05) = 1.0;

// Patches (e.g. drifts of flowers): cards only grow where a world noise
// exceeds 1 - patch_cover; 1 covers everywhere. Toward a patch's edge plants
// thin out (over patch_softness), they do not shrink.
group_uniforms patches;
uniform float patch_cover : hint_range(0.0, 1.0) = 1.0;
uniform float patch_scale = 0.04; // noise per metre: larger, smaller patches
uniform float patch_softness : hint_range(0.01, 0.5) = 0.08;

// Plants fade out (alpha, dithered by alpha-to-coverage) between these
// distances; fade_end <= fade_start turns the fade off.
group_uniforms distance_fade;
uniform float fade_start : hint_range(0.0, 300.0, 1.0) = 0.0;
uniform float fade_end : hint_range(0.0, 300.0, 1.0) = 0.0;

// Edge-on culling: a quad seen nearly edge-on covers few pixels but still
// costs overdraw and shimmers. Past edge_cull_near, quads whose horizontal
// facing |n.v| falls below a threshold (growing to edge_cull_max at
// edge_cull_far) fade out and then collapse to a point, so they produce no
// fragments at all. With three quads 60 degrees apart, one always faces the
// view within 30 degrees (|n.v| >= 0.87), so a clump never vanishes entirely.
group_uniforms edge_cull;
uniform float edge_cull_near = 12.0;
uniform float edge_cull_far = 60.0;
uniform float edge_cull_max : hint_range(0.0, 0.85) = 0.5;
// Fraction of the threshold over which a quad fades before it is culled.
uniform float edge_cull_fade : hint_range(0.01, 1.0) = 0.3;

group_uniforms;

// Varyings are grouped into vectors (each varying takes a whole slot, and
// Metal allows 31; see CLAUDE.md) and named through the defines below.
// vertex() reads its own values from locals: Godot refuses to read a grouped
// varying back in vertex() ("cannot be used within the 'vertex' processor").
varying vec4 v_root_color_height;
varying vec4 v_tip_color_sheen;
varying vec4 v_meadow_edge_visibility;
varying vec4 v_card_normal_dist;
varying vec4 v_card_along_far;
varying vec4 v_field_normal_depth;
#define v_root_color v_root_color_height.xyz
#define v_height v_root_color_height.w
#define v_tip_color v_tip_color_sheen.xyz
#define v_sheen v_tip_color_sheen.w
#define v_meadow v_meadow_edge_visibility.xyz
#define v_edge_visibility v_meadow_edge_visibility.w
#define v_card_normal v_card_normal_dist.xyz
#define v_dist v_card_normal_dist.w
#define v_card_along v_card_along_far.xyz
#define v_far v_card_along_far.w
#define v_field_normal v_field_normal_depth.xyz
// Metres below the top of the surrounding grass (negative above it).
#define v_depth v_field_normal_depth.w

// World cell of this chunk, set per chunk by GrassField.cs.
instance uniform ivec2 chunk_cell;

float patch_mask(vec2 world_xz) {
	if (patch_cover >= 1.0) {
		return 1.0;
	}
	float n = world_value_noise(world_xz * patch_scale + vec2(-17.3, 41.9)) * 0.75
			+ world_value_noise(world_xz * patch_scale * 3.1 + vec2(8.1, -3.7)) * 0.25;
	float edge = 1.0 - patch_cover;
	return smoothstep(edge - patch_softness, edge + patch_softness, n);
}

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	ivec2 seed = grass_seed(chunk_cell, int(INSTANCE_CUSTOM.g));
	vec3 r = grass_randoms(seed);
	float r0 = r.x, r1 = r.y, r2 = r.z;
	float rank = INSTANCE_CUSTOM.r;

	float dist = length(origin.xz - player_position.xz);
	float frac = density_fraction(dist);
	vec2 world_xz = origin.xz + world_origin;
	float keep = lod_keep(rank, frac, dist)
			* step(world_hash(seed + ivec2(1777, -2671)), patch_mask(world_xz))
			* grass_shadow_keep(seed, dist, PROJECTION_MATRIX);

	vec4 field = world_field(origin.xz);
	float dryness = meadow_dryness_of(field.z);
	float clump = field.w;
	float height_noise = grass_height_noise(origin.xz, dryness);
	float scale = mix(scale_min, scale_max, r0) * height_noise;

	// Random yaw per card; each column of the card is rooted on the terrain
	// separately so wide cards drape over slopes instead of floating.
	float yaw = r2 * TAU;
	mat2 rot = mat2(vec2(cos(yaw), sin(yaw)), vec2(-sin(yaw), cos(yaw)));
	vec3 local = VERTEX - origin;
	origin.xz += grass_scatter(seed, rank);
	vec2 root_xz = origin.xz + rot * local.xz * scale;
	WorldSample ground = world_sample(root_xz);
	float root_y = ground.height;

	float t = UV2.x;
	float height = UV2.y * scale * keep;
	vec2 facing = vec2(sin(yaw), cos(yaw));

	// One bend per card, sampled at its centre: per-column bends would twist
	// wide cards into zig-zags where the player pushes through them.
	float gust;
	vec2 bend = grass_bend(origin.xz, root_y, UV2.y * scale, facing * card_lean * (0.4 + r1), r0, r1, 1.0, gust);
	VERTEX = grass_bent_point(vec3(root_xz.x, root_y, root_xz.y), height, bend, t);

	vec2 n_xz = rot * NORMAL.xz;

	// Every vertex of a quad shares its normal and the card origin, so the
	// whole quad makes the same decision. Orthographic (directional shadow)
	// cameras look along CAMERA_DIRECTION_WORLD; quads edge-on to the sun cast
	// next to no shadow either.
	vec3 to_card = is_shadow_pass(PROJECTION_MATRIX) ? CAMERA_DIRECTION_WORLD : origin - CAMERA_POSITION_WORLD;
	float view_facing = abs(dot(n_xz, normalize(to_card.xz + vec2(1e-6, 0.0))));
	float threshold = edge_cull_max * smoothstep(edge_cull_near, edge_cull_far, dist);
	float edge_visibility = threshold > 0.0 ? smoothstep(threshold * (1.0 - edge_cull_fade), threshold, view_facing) : 1.0;
	v_edge_visibility = edge_visibility;
	v_card_normal = normalize(mix(vec3(n_xz.x, 0.0, n_xz.y), vec3(0.0, 1.0, 0.0), normal_up));
	// The card's u direction (GrassCardMesh: normal = along x up).
	v_card_along = vec3(n_xz.y, 0.0, -n_xz.x);
	v_field_normal = world_slope_normal(ground.slope);
	NORMAL = v_card_normal;

	vec3 meadow = meadow_variation(origin.xz);
	v_meadow = meadow;
	v_far = grass_far(dist);
	vec3 tip_color = meadow_tip_color(dryness, r1 * 0.6 + clump * 0.4, meadow);
	v_tip_color = tip_color;
	v_root_color = grass_far_root(meadow_root_color(meadow), tip_color, dist);
	v_height = t;
	// The grass around shares the patch noise (the card's own dry growth is close).
	v_depth = blade_height * height_noise - t * height;
	v_sheen = wind_sheen_term(gust * gust, wind_wave_detail(dist));
	v_dist = dist;

	if (edge_visibility <= 0.0) {
		VERTEX = origin; // degenerate: rasterises nothing
	}
}

void fragment() {
	vec4 tex = texture(strips, UV);

	vec2 texel = UV * vec2(textureSize(strips, 0));
	vec2 dx = dFdx(texel);
	vec2 dy = dFdy(texel);
	float mip = max(0.0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
	float fade = fade_end > fade_start ? 1.0 - smoothstep(fade_start, fade_end, v_dist) : 1.0;
	ALPHA = tex.a * (1.0 + mip * alpha_mip_boost) * v_edge_visibility * fade;
	ALPHA_SCISSOR_THRESHOLD = alpha_cutoff;
	ALPHA_ANTIALIASING_EDGE = alpha_cutoff * 0.6;
	ALPHA_TEXTURE_COORDINATE = texel;

	float t = grass_height_fraction(v_height);
	vec3 palette = grass_plant_gradient(v_root_color, v_tip_color, t);
	// The smallest mip is the atlas average (colour under transparency is
	// bled from the blades), a stable reference for the texture's brightness.
	const vec3 LUMA = vec3(0.2126, 0.7152, 0.0722);
	float mean_luma = max(dot(textureLod(strips, vec2(0.5), 16.0).rgb, LUMA), 1e-3);
	vec3 own = meadow_tone(meadow_hue_shift(tex.rgb, v_meadow.x), v_meadow);
	vec3 col = mix(own, palette * dot(tex.rgb, LUMA) / mean_luma, palette_amount);
	col *= grass_sheen_factor(v_sheen, t);

	// Back faces mirror only the horizontal part; the upward bend stays up.
	vec3 cn = FRONT_FACING ? v_card_normal : v_card_normal * vec3(-1.0, 1.0, -1.0);
	float roughness = blade_roughness;
	vec3 transmit = vec3(1.0);
	if (use_material_maps) {
		vec2 nm = (texture(strips_normal, UV).xy * 2.0 - 1.0) * normal_map_strength;
		vec3 along = FRONT_FACING ? v_card_along : -v_card_along;
		cn = normalize(cn * sqrt(max(1.0 - dot(nm, nm), 0.0)) + along * nm.x + vec3(0.0, nm.y, 0.0));
		vec4 material = texture(strips_material, UV);
		roughness = material.a;
		// The material map's transmission colour, relative to the albedo.
		vec3 through = meadow_tone(meadow_hue_shift(material.rgb, v_meadow.x), v_meadow);
		transmit = min(through / max(col, vec3(1e-3)), vec3(2.0));
	}

	vec3 view = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
	GrassShading s = grass_shading(grass_light_at_fraction(t), cn, v_field_normal, v_far, view, roughness, transmit, v_dist);
	GRASS_SHADING_OUTPUT(s, col);
	GRASS_CLOUD_SUN;
#ifndef DEBUG_VIEW
	FOG = scene_haze(VERTEX, INV_VIEW_MATRIX, CAMERA_POSITION_WORLD.y);
#endif
	DEBUG_VIEW_FRAGMENT(s.plant_normal);
}

void light() {
	GRASS_LIGHT(grass_sun_through(v_depth), 0.0, vec3(0.0, 0.0, 1.0));
}
