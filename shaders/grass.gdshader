// Procedural grass blades, instanced via MultiMesh chunks (see GrassField.cs).
//
// Each instance only carries its XZ position and a density rank; everything
// else (terrain height, shape, colour, wind, LOD thinning) is derived here.
shader_type spatial;
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"
#include "res://shaders/grass_common.gdshaderinc"
#include "res://shaders/sky_common.gdshaderinc"

global uniform vec3 sun_direction;

group_uniforms blade;
uniform float blade_height = 0.825;
uniform float blade_height_variation : hint_range(0.0, 0.9) = 0.35;
uniform float blade_width = 0.035;
// Width profile (1 - t)^blade_taper from root (t = 0) to tip (t = 1):
// below 1 keeps the blade full through the middle, 1 is a straight
// triangle, above 1 a needle.
uniform float blade_taper : hint_range(0.1, 3.0) = 0.4;
uniform float blade_lean = 0.35;
uniform float normal_rounding = 0.6;

group_uniforms shading;
uniform vec3 translucency : source_color = vec3(0.55, 0.65, 0.25);
uniform float wind_sheen = 0.45;
uniform float ground_normal_blend : hint_range(0.0, 1.0) = 0.45;
// Waxy blades: glossier than a diffuse leaf, so sky and sun reflect in sheets.
uniform float blade_roughness : hint_range(0.0, 1.0) = 0.46;
uniform float blade_specular : hint_range(0.0, 1.0) = 0.0;
// How far gusts tilt the field normal (travelling waves of shine).
uniform float field_tilt = 0.8;
// Highlights stretched along the blade (parallel veins), as streaks.
uniform float blade_anisotropy : hint_range(-1.0, 1.0) = 0.6;

group_uniforms fuzz;
// Fine hairs scatter light toward grazing angles (a sheen lobe, as on velvet
// or peach skin). Lit by the analytic sky (sky_common) for the dome and by
// RIM for the sun, so blades glow at their edges away from the sun too.
uniform vec3 fuzz_color : source_color = vec3(0.85, 0.95, 0.72);
uniform float fuzz_strength = 0.35;
uniform float fuzz_power = 3.25;
uniform float fuzz_sun = 0.2;

group_uniforms occlusion;
// Neighbouring blades hide the sky from the lower blade: reflections and
// fuzz fade toward the root (full above blade fraction occlusion_top).
uniform float root_occlusion : hint_range(0.0, 1.0) = 0.55;
uniform float occlusion_top : hint_range(0.05, 1.0) = 0.5;

group_uniforms distance_filter;
// Past these distances per-blade normals are blended into the smooth field
// normal and roughness rises: blades are sub-pixel there, and their
// individual highlights only alias (specular aliasing, see G5).
uniform float filter_start = 12.0;
uniform float filter_end = 60.0;
uniform float far_normal_blend : hint_range(0.0, 1.0) = 0.85;
uniform float far_roughness : hint_range(0.0, 1.0) = 0.55;

varying float v_height;
varying vec3 v_root_color;
varying vec3 v_tip_color;
varying float v_sheen;
varying vec3 v_blade_normal;
varying vec3 v_field_normal;
varying float v_far;

// World cell of this chunk, set per chunk by GrassField.cs.
instance uniform ivec2 chunk_cell;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	ivec2 seed = grass_seed(chunk_cell, INSTANCE_ID);
	float r0 = world_hash(seed);
	float r1 = world_hash(seed + ivec2(911, 37));
	float r2 = world_hash(seed + ivec2(-71, 513));
	float rank = INSTANCE_CUSTOM.r;

	origin.xz += grass_scatter(seed, rank);
	vec2 world_xz = origin.xz + world_origin;
	origin.y = world_height(world_xz);
	float dist = length(origin.xz - player_position.xz);

	// Distance thinning: blades shrink away just before they are culled, and
	// survivors widen to keep the field looking full.
	float frac = density_fraction(dist);
	float keep = lod_keep(rank, frac, dist);

	float dryness = world_dryness(world_xz);
	float clump = world_value_noise(world_xz * 0.13 + vec2(3.1, 8.7));
	float height = blade_height
			* (1.0 + (r0 - 0.5) * 2.0 * blade_height_variation)
			* grass_height_noise(origin.xz)
			* mix(1.0, 1.15, dryness)
			* keep;
	// Widen against the base density only: the extra near blades stay thin.
	float width = blade_width * mix(0.7, 1.3, r1) * min(inversesqrt(density_base(dist)), max_widen);

	float angle = r2 * TAU;
	vec3 facing = vec3(sin(angle), 0.0, cos(angle));
	vec3 side = vec3(facing.z, 0.0, -facing.x);

	float gust;
	vec2 bend = grass_bend(origin.xz, origin.y, facing.xz * blade_lean * (0.4 + r1), r0, r1, gust);

	float t = UV.y;
	float taper = pow(1.0 - t, blade_taper);
	VERTEX = grass_bent_point(origin, height, bend, t) + side * (UV.x - 0.5) * width * taper;

	vec3 along = normalize(grass_bent_tangent(bend, t));
	vec3 blade_n = normalize(cross(side, along));
	TANGENT = along;
	BINORMAL = side;
	blade_n = normalize(blade_n + side * (UV.x - 0.5) * 2.0 * normal_rounding);
	v_blade_normal = blade_n;
	v_field_normal = grass_field_normal(world_normal(world_xz), gust, field_tilt);
	v_far = smoothstep(filter_start, filter_end, dist);
	NORMAL = blade_n;

	// Per plant, so the palette (hue shifts are costly) is worked out per vertex.
	vec3 meadow = meadow_variation(origin.xz);
	v_root_color = meadow_root_color(meadow);
	v_tip_color = meadow_tip_color(dryness, r1 * 0.6 + clump * 0.4, meadow);
	v_height = t;
	v_sheen = clamp(gust * gust * wind_strength, 0.0, 1.5);
}

void fragment() {
	float t = v_height;
	vec3 col = mix(v_root_color, v_tip_color, smoothstep(-0.15, 0.7, t));
	// Gusts flatten blades and expose their lighter sides: visible waves.
	col *= 1.0 + v_sheen * wind_sheen * t;

	vec3 bn = FRONT_FACING ? v_blade_normal : -v_blade_normal;
	float blend = mix(ground_normal_blend, far_normal_blend, v_far);
	vec3 n = normalize(mix(bn, v_field_normal, blend));
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	float sky_visibility = 1.0 - root_occlusion * (1.0 - smoothstep(0.0, occlusion_top, t));

	ALBEDO = col;
	ROUGHNESS = mix(blade_roughness, far_roughness, v_far);
	SPECULAR = blade_specular * sky_visibility;
	ANISOTROPY = blade_anisotropy * (1.0 - v_far);

	// Sky fuzz: the sky seen around the blade's silhouette, strongest where
	// the blade is seen edge-on. The direction is kept above the horizon.
	vec3 v = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
	float edge = 1.0 - clamp(abs(dot(n, v)), 0.0, 1.0);
	vec3 r = reflect(-v, n);
	vec3 sky_dir = normalize(vec3(r.x, max(r.y, 0.05), r.z));
	vec3 sky = sky_gradient(sky_dir, sky_horizon(sky_dir, sun_direction));
	EMISSION = sky * fuzz_color * fuzz_strength * pow(edge, fuzz_power) * sky_visibility;
	RIM = fuzz_sun * sky_visibility;
	RIM_TINT = 0.5;
	AO = mix(0.45, 1.0, t);
	AO_LIGHT_AFFECT = 0.35;
	BACKLIGHT = translucency * col * 2.5 * t;
}
