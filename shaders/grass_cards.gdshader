// Alpha-tested grass cards: the classic alternative to geometric blades,
// kept for side-by-side comparison (F6 cycles grass variants). Instanced by
// GrassField.cs with the mesh from GrassCardMesh.cs; LOD thinning, wind and
// player interaction are shared with the blades via grass_common.
shader_type spatial;
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx, alpha_to_coverage;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/grass_common.gdshaderinc"

group_uniforms card;
uniform sampler2D strips : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float card_scale_variation : hint_range(0.0, 0.9) = 0.2;
uniform float card_lean = 0.15;
// Card normals bent toward up, so the flat planes don't light like walls.
uniform float normal_up : hint_range(0.0, 1.0) = 0.55;
uniform float alpha_cutoff : hint_range(0.05, 0.95) = 0.5;
// 0: the texture's own colours. 1: the meadow palette (as on the blades),
// modulated by the texture's brightness so individual blades still read.
uniform float palette_amount : hint_range(0.0, 1.0) = 0.75;

// Patches (e.g. drifts of flowers): cards only grow where a world noise
// exceeds 1 - patch_cover; 1 covers everywhere.
group_uniforms patches;
uniform float patch_cover : hint_range(0.0, 1.0) = 1.0;
uniform float patch_scale = 0.04; // noise per metre: larger, smaller patches
uniform float patch_softness : hint_range(0.01, 0.5) = 0.08;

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

group_uniforms shading;
uniform vec3 translucency : source_color = vec3(0.55, 0.65, 0.25);
uniform float wind_sheen = 0.45;
uniform float ground_normal_blend : hint_range(0.0, 1.0) = 0.45;

varying float v_height;
varying float v_dryness;
varying float v_variation;
varying float v_sheen;
varying float v_edge_visibility;
varying vec3 v_card_normal;
varying vec3 v_ground_normal;
varying vec3 v_meadow; // hue, saturation, lightness offsets (meadow_variation)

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
	ivec2 seed = grass_seed(chunk_cell, INSTANCE_ID);
	float r0 = world_hash(seed);
	float r1 = world_hash(seed + ivec2(911, 37));
	float r2 = world_hash(seed + ivec2(-71, 513));
	float rank = INSTANCE_CUSTOM.r;

	float dist = length(origin.xz - player_position.xz);
	float frac = density_fraction(dist);
	vec2 world_xz = origin.xz + world_origin;
	float keep = lod_keep(rank, frac, dist) * patch_mask(world_xz);

	float dryness = world_dryness(world_xz);
	float clump = world_value_noise(world_xz * 0.13 + vec2(3.1, 8.7));
	float scale = (1.0 + (r0 - 0.5) * 2.0 * card_scale_variation)
			* mix(0.85, 1.15, clump)
			* mix(1.0, 1.1, dryness);

	// Random yaw per card; each column of the card is rooted on the terrain
	// separately so wide cards drape over slopes instead of floating.
	float yaw = r2 * TAU;
	mat2 rot = mat2(vec2(cos(yaw), sin(yaw)), vec2(-sin(yaw), cos(yaw)));
	vec3 local = VERTEX - origin;
	origin.xz += grass_scatter(seed, rank);
	vec2 root_xz = origin.xz + rot * local.xz * scale;
	float root_y = world_height(root_xz + world_origin);

	float t = UV2.x;
	float height = UV2.y * scale * keep;
	vec2 facing = vec2(sin(yaw), cos(yaw));

	// One bend per card, sampled at its centre: per-column bends would twist
	// wide cards into zig-zags where the player pushes through them.
	float gust;
	vec2 bend = grass_bend(origin.xz, root_y, facing * card_lean * (0.4 + r1), r0, r1, gust);
	VERTEX = grass_bent_point(vec3(root_xz.x, root_y, root_xz.y), height, bend, t);

	vec2 n_xz = rot * NORMAL.xz;

	// Every vertex of a quad shares its normal and the card origin, so the
	// whole quad makes the same decision. Orthographic (directional shadow)
	// cameras look along CAMERA_DIRECTION_WORLD; quads edge-on to the sun cast
	// next to no shadow either.
	vec3 to_card = PROJECTION_MATRIX[3][3] == 1.0 ? CAMERA_DIRECTION_WORLD : origin - CAMERA_POSITION_WORLD;
	float view_facing = abs(dot(n_xz, normalize(to_card.xz + vec2(1e-6, 0.0))));
	float threshold = edge_cull_max * smoothstep(edge_cull_near, edge_cull_far, dist);
	v_edge_visibility = threshold > 0.0 ? smoothstep(threshold * (1.0 - edge_cull_fade), threshold, view_facing) : 1.0;
	v_card_normal = normalize(mix(vec3(n_xz.x, 0.0, n_xz.y), vec3(0.0, 1.0, 0.0), normal_up));
	v_ground_normal = world_normal(root_xz + world_origin);
	NORMAL = v_card_normal;

	v_meadow = meadow_variation(world_xz);
	v_height = t;
	v_dryness = dryness;
	v_variation = r1 * 0.6 + clump * 0.4;
	v_sheen = clamp(gust * gust * wind_strength, 0.0, 1.5);

	if (v_edge_visibility <= 0.0) {
		VERTEX = origin; // degenerate: rasterises nothing
	}
}

void fragment() {
	vec4 tex = texture(strips, UV);

	// Mipmapping averages alpha toward zero, so alpha-tested cards thin out and
	// vanish with distance. Scale alpha up with the mip level to keep coverage
	// (Golus, "Anti-aliased Alpha Test"), then let alpha-to-coverage smooth edges.
	vec2 texel = UV * vec2(textureSize(strips, 0));
	vec2 dx = dFdx(texel);
	vec2 dy = dFdy(texel);
	float mip = max(0.0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
	ALPHA = tex.a * (1.0 + mip * 0.25) * v_edge_visibility;
	ALPHA_SCISSOR_THRESHOLD = alpha_cutoff;
	ALPHA_ANTIALIASING_EDGE = alpha_cutoff * 0.6;
	ALPHA_TEXTURE_COORDINATE = texel;

	float t = v_height;
	vec3 tip = meadow_tip_color(v_dryness, v_variation);
	vec3 palette = meadow_apply_variation(mix(MEADOW_ROOT, tip, smoothstep(-0.15, 0.7, t)), v_meadow);
	// The smallest mip is the atlas average (colour under transparency is
	// bled from the blades), a stable reference for the texture's brightness.
	const vec3 LUMA = vec3(0.2126, 0.7152, 0.0722);
	float mean_luma = max(dot(textureLod(strips, vec2(0.5), 16.0).rgb, LUMA), 1e-3);
	vec3 col = mix(tex.rgb, palette * dot(tex.rgb, LUMA) / mean_luma, palette_amount);
	col *= 1.0 + v_sheen * wind_sheen * t;

	// Back faces mirror only the horizontal part; the upward bend stays up.
	vec3 cn = FRONT_FACING ? v_card_normal : v_card_normal * vec3(-1.0, 1.0, -1.0);
	vec3 n = normalize(mix(cn, v_ground_normal, ground_normal_blend));
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	ALBEDO = col;
	ROUGHNESS = 0.55;
	SPECULAR = 0.35;
	AO = mix(0.45, 1.0, t);
	AO_LIGHT_AFFECT = 0.35;
	BACKLIGHT = translucency * col * 2.5 * t;
}
