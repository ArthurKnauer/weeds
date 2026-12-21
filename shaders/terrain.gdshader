// Endless ground: a grid mesh that follows the player (see Terrain.cs) and is
// displaced by the shared world height function.
//
// Up close the ground between the grass shows a detail texture (soil, moss
// cushions and dead thatch from tools/build_ground_textures.py): its masks are
// coloured with the meadow palette, so the moss takes the meadow's varying
// green, the thatch yellows where the meadow is dry, and saturation and
// lightness vary like the grass above. With distance it blends into the
// colour of a grass carpet seen from afar, lit like one: the far ground gets
// the plants' sky fuzz and occlusion (grass_canopy.gdshaderinc, whose
// global uniforms the ground shares with the plants).
shader_type spatial;
// BENCH_UNSHADED: GrassBench's breakdown draws the ground unshaded and
// flat (no fragment work), to time its pixel shader; not set in the game.
#ifdef BENCH_UNSHADED
render_mode unshaded, world_vertex_coords;
#else
render_mode world_vertex_coords, diffuse_burley, specular_schlick_ggx;
#endif

// The glints view: the far ground's glint factor, without the strength.
#define DEBUG_VIEW_GLINT (v_glint / max(glint_strength, 1e-6))
#include "res://shaders/world.gdshaderinc"
#include "res://shaders/world_data.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"

global uniform vec3 player_position;
#include "res://shaders/wind.gdshaderinc"
#include "res://shaders/canopy_sim.gdshaderinc"
#include "res://shaders/grass_canopy.gdshaderinc"
#include "res://shaders/canopy_light.gdshaderinc"
#include "res://shaders/cloud_shadow.gdshaderinc"
#include "res://shaders/debug_view.gdshaderinc"
#include "res://shaders/glints.gdshaderinc"
#include "res://shaders/haze.gdshaderinc"

// How much lighter the far canopy looks lying flat (x 0.75; see grass_shading).
uniform float wind_sheen = 0.7;
// Distance band over which the ground goes from "seen between blades" to
// "seen as a carpet of blade tips". Past the grass's full-density distance
// blades thin out and gaps open, so the soil must be gone by then or it
// shows through as brown speckle (compare with the grass distance markers).
uniform float blend_start = 6.0;
uniform float blend_end = 40.0;
// Brightness and saturation of the far ground's canopy colour (the plain
// root/tip mix below), matched by eye against the grass: toggle the grass
// with 1 and compare.
uniform float far_brightness : hint_range(0.5, 2.0, 0.01) = 1.35;
uniform float far_saturation : hint_range(0.0, 2.0, 0.01) = 1.2;
// Strength of the plants' sky fuzz and sun rim on the far ground, relative to
// the grass's own (the shared fuzz_* globals).
uniform float ground_fuzz : hint_range(0.0, 2.0, 0.01) = 1.0;
// Sun through the far canopy, relative to its albedo (Godot's BACKLIGHT): a
// lightness factor like the plants' translucency, so the hue stays the
// ground's own noise-varied canopy colour.
uniform float far_translucency : hint_range(0.0, 1.0, 0.01) = 0.08;
// Debug view (key 2, AppCommands.cs): the ground shows the wind field
// unlit. By default the bend the grass feels (times wind_strength: lulls
// darken, strong wind brightens; strength 1 shows the pattern as is);
// wind_view_pattern leaves the strength out, so the gust pattern and its
// travel stay readable in light air.
uniform bool wind_view = false;
uniform bool wind_view_pattern = false;
// Debug view (key 0, AppCommands.cs): the ground shows the trampled canopy
// unlit, as the plants read it: hue by the direction the plants are pressed
// (red: +x, then yellow, green, cyan towards +z...), brightness by the bend,
// over the 0.25 m cells of the simulation grid.
uniform bool trample_view = false;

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

group_uniforms far_relief;
// The far ground stands for a canopy with relief: the tall and short patches
// the blades grow by (height_noise_size, height_spread) and clumps of deep
// grass (far_clump_size metres per noise texel, far_clump_depth metres
// standard deviation). Its hollows are darker, its slopes tilt the normal and
// taller patches shade the ground behind them from the sun. All samples are
// mipmapped, so relief smaller than a pixel averages out instead of
// shimmering; the darkening is centred on 0, so the mean colour stays.
// meadow_noise again, filtered anisotropically: at a grazing angle the
// isotropic mip blurs the relief sideways into streaks. Terrain.cs sets it.
uniform sampler2D far_relief_noise : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float far_clump_size : hint_range(0.1, 4.0, 0.05) = 0.5;
uniform float far_clump_depth : hint_range(0.0, 1.0, 0.01) = 0.25;
// Darkening of hollows (and lightening of tops) per standard deviation.
uniform float far_cavity : hint_range(0.0, 1.0, 0.01) = 0.3;
// Factor on the relief's slope in the normal.
uniform float far_relief_normal : hint_range(0.0, 4.0, 0.05) = 1.0;
// Share of the sun a taller patch takes from the ground behind it.
uniform float far_relief_shadow : hint_range(0.0, 1.0, 0.01) = 0.7;
// How far toward the sun (m) the shadow test looks for taller patches.
uniform float far_shadow_reach : hint_range(0.1, 8.0, 0.1) = 1.5;

group_uniforms canopy_shadow;
// The canopy caster (CanopyShadow.cs): a shadow-only copy of this grid near
// the player, lifted to canopy_lift x the canopy height (blade_height x
// grass_height_noise, shared with the grass). Only the canopy sun sees it,
// so the canopy takes away just its share of the sunlight. Full lift up to
// canopy_shadow_start metres from the player, none past _end
// (canopy_shadow_end is set by CanopyShadow.FadeEnd, which also ends that
// light's shadows there).
uniform float canopy_lift : hint_range(0.0, 1.0, 0.01) = 0.78;
uniform float canopy_shadow_start = 20.0;
uniform float canopy_shadow_end = 100.0;
// Set on the caster only.
instance uniform bool canopy_caster = false;
// The fine grid (Terrain.cs): x = half its side (m), y = the far ring's node step (m); 0: no ring.
instance uniform vec2 terrain_stitch = vec2(0.0);
// Set on the far ring (Terrain.cs): it lies wholly past blend_end, so it skips
// the near ground's detail layers (same per draw: the branch costs nothing).
instance uniform bool far_ring = false;

// Varyings are grouped into vectors (each varying takes a whole slot, and
// Metal allows 31; see CLAUDE.md) and named through the defines below.
varying vec4 v_world_scene_xz;
#define v_world_xz v_world_scene_xz.xy
#define v_scene_xz v_world_scene_xz.zw
// For light() (canopy_light.gdshaderinc), set in fragment().
varying vec4 v_light;
#define v_sun_through v_light.x
#define v_rim v_light.y
#define v_f0 v_light.z
// Sun share left by the far relief's shadow (1: none).
#define v_relief_sun v_light.w
// The sun's glints on the far ground (glints.gdshaderinc). On its own: the
// other fragment() varyings fill v_light, and a vec3 + vec2 would also take two slots.
varying float v_glint;

void vertex() {
	vec2 world_xz = VERTEX.xz + world_origin;
	// The vertices are grid nodes (Terrain.cs snaps the mesh to the grid), so
	// near the player their heights are baked (WorldData.cs).
	VERTEX.y = world_node_height(VERTEX.xz);
	if (terrain_stitch.y > 0.0) {
		// The grid's outer edge meets the far ring's coarser nodes: between two
		// of them, an edge vertex takes the straight line the ring draws.
		vec2 local = VERTEX.xz - MODEL_MATRIX[3].xz;
		vec2 on_edge = step(vec2(terrain_stitch.x - 0.01), abs(local));
		if (on_edge.x + on_edge.y > 0.0) {
			vec2 along = on_edge.x > 0.0 ? vec2(0.0, 1.0) : vec2(1.0, 0.0);
			float a = dot(local, along);
			float a0 = floor(a / terrain_stitch.y + 1e-4) * terrain_stitch.y;
			float f = (a - a0) / terrain_stitch.y;
			if (f > 1e-3) {
				vec2 p0 = VERTEX.xz + along * (a0 - a);
				VERTEX.y = mix(world_node_height(p0), world_node_height(p0 + along * terrain_stitch.y), f);
			}
		}
	}
	if (canopy_caster) {
		float fade = 1.0 - smoothstep(canopy_shadow_start, max(canopy_shadow_end, canopy_shadow_start + 1e-3),
				length(VERTEX.xz - player_position.xz));
		if (fade > 0.0) {
			// Mip 1.5: the 3 m grid would alias the 1.5 m height patches.
			float canopy = blade_height * grass_height_noise_lod(VERTEX.xz, world_dryness(world_xz), 1.5);
			VERTEX.y += canopy * canopy_lift * fade;
		}
	}
	// Only the colour pass needs the slope: depth and shadow passes skip the
	// noise for baked vertices. (The baked slope, a fetch from the larger
	// field texture, measured slower than evaluating it here.)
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

// The far relief (see far_relief) at uv offsets from its two samples' uvs:
// vec2(canopy height above its mean in metres, the same in standard deviations).
// sharp: through the anisotropic sampler (else the cheaper isotropic one).
vec2 far_relief_at(vec2 patch_uv, vec2 clump_uv, vec2 offset_m, float dryness, float patch_period, float clump_period, bool sharp) {
	vec2 at_patch = patch_uv + offset_m / patch_period;
	vec2 at_clump = clump_uv + offset_m / clump_period;
	float patch_n = meadow_gaussian(sharp ? texture(far_relief_noise, at_patch).a : texture(meadow_noise, at_patch).a);
	float clump_n = meadow_gaussian(sharp ? texture(far_relief_noise, at_clump).b : texture(meadow_noise, at_clump).b);
	float patch_m = blade_height * (1.0 + dry_growth * dryness)
			* (clamp(1.0 + height_spread * patch_n, HEIGHT_NOISE_MIN, HEIGHT_NOISE_MAX) - 1.0);
	float sigma = length(vec2(blade_height * height_spread, far_clump_depth));
	float h = patch_m + far_clump_depth * clamp(clump_n, -3.0, 3.0);
	return vec2(h, h / max(sigma, 1e-3));
}

void fragment() {
#ifdef BENCH_UNSHADED
	ALBEDO = vec3(0.1, 0.12, 0.05);
#else
	vec2 xz = v_world_xz;
	vec3 meadow = meadow_variation(v_scene_xz);
	float dryness = world_dryness(xz);
	float variation = world_clump(xz);
	vec3 tip = meadow_tip_color(dryness, variation, meadow);
	vec3 root = meadow_root_color(meadow);

	float dist = length(v_scene_xz - player_position.xz);
	float far = smoothstep(blend_start, blend_end, dist);

	// Up close: soil, moss and thatch. Two samples (the second turned 90
	// degrees and larger) blended where one stands higher than the other.
	// The far ring sees none of it (far is 1 there): flat defaults.
	vec4 d = vec4(0.5, 0.0, 0.0, 0.0);
	vec3 bump = vec3(0.0, 1.0, 0.0);
	vec3 near_col = vec3(0.0);
	if (!far_ring) {
		vec2 uv1 = world_tile_uv(v_scene_xz, detail_tile);
		vec2 uv2 = world_tile_uv(v_scene_xz, detail_tile * detail_second_scale);
		uv2 = vec2(uv2.y, -uv2.x); // u along +z, v along -x
		vec4 d1 = texture(ground_detail, uv1);
		vec4 d2 = texture(ground_detail, uv2);
		float mask = meadow_noise_at(v_scene_xz, 1.0, 2).a;
		float pick = smoothstep(-0.06, 0.06, d2.a - d1.a + mask * 0.25);
		d = mix(d1, d2, pick);
		bump = mix(detail_normal(uv1, vec2(1.0, 0.0), vec2(0.0, 1.0)),
				detail_normal(uv2, vec2(0.0, 1.0), vec2(-1.0, 0.0)), pick);

		float moss_threshold = 1.0 - moss_cover * (1.0 - 0.7 * dryness);
		float moss = smoothstep(moss_threshold - 0.05, moss_threshold + 0.05, d.b);
		vec3 straw = mix(thatch_color, MEADOW_DRY, 0.5 * dryness);
		near_col = mix(soil_color, mix(root, tip, 0.45), moss);
		near_col = mix(near_col, straw, d.g);
		near_col = meadow_tone(near_col, vec3(0.0, meadow.yz)) * d.r * 2.0;
	}

	// Far away: the average colour of a grass canopy seen at a grazing angle.
	float mottle = world_value_noise(xz * 0.35) * 0.6 + world_value_noise(xz * 1.7) * 0.4;
	vec3 far_col = mix(root, tip, mix(0.35, 0.6, mottle));

	// Mipmapped (texture, not textureLod): the far terrain needs filtering.
	float gust = wind_envelope_filtered(xz);
	// The far ground has no waves (detail 0). Mipmapping evens the gusts out
	// far away, which moves the lightness a little off the field's mean there.
	far_col *= 1.0 + wind_sheen_term(gust * gust, 0.0) * wind_sheen * 0.75;
	float far_luma = dot(far_col, vec3(0.2126, 0.7152, 0.0722));
	far_col = max(mix(vec3(far_luma), far_col, far_saturation), vec3(0.0)) * far_brightness;

	// Far relief: its height here, its slope (differences over a texel or a
	// pixel, whichever is larger, so the slope fades with the mipmapped
	// height) and whether a taller patch toward the sun shades this spot.
	float patch_period = height_noise_size * float(textureSize(meadow_noise, 0).x);
	float clump_period = far_clump_size * float(textureSize(meadow_noise, 0).x);
	vec2 patch_uv = world_tile_uv(v_scene_xz, patch_period);
	vec2 clump_uv = world_tile_uv(v_scene_xz, clump_period) + vec2(0.37, 0.71);
	float pixel_m = max(length(dFdx(v_scene_xz)), length(dFdy(v_scene_xz)));
	float step_m = max(min(height_noise_size, far_clump_size), pixel_m);
	vec2 relief_here = far_relief_at(patch_uv, clump_uv, vec2(0.0), dryness, patch_period, clump_period, true);
	vec2 relief_slope = far_ring ? vec2(0.0) : vec2(
			far_relief_at(patch_uv, clump_uv, vec2(step_m, 0.0), dryness, patch_period, clump_period, true).x,
			far_relief_at(patch_uv, clump_uv, vec2(0.0, step_m), dryness, patch_period, clump_period, true).x)
			- relief_here.x;
	relief_slope /= step_m;
	far_col *= max(1.0 + far_cavity * clamp(relief_here.y, -2.0, 2.0) * 0.5, 0.0);
	v_relief_sun = 1.0;
	// Uniform conditions only: the mipmapped samples need their derivatives.
	vec2 sun_xz = sun_direction.xz;
	float sun_run = length(sun_xz);
	if (far_relief_shadow > 0.0 && sun_run > 1e-3 && sun_direction.y > 0.0) {
		float rise = sun_direction.y / sun_run; // sun ray's climb per metre
		vec2 toward = sun_xz / sun_run;
		float above = far_relief_at(patch_uv, clump_uv, toward * far_shadow_reach, dryness, patch_period, clump_period, false).x
				- relief_here.x - far_shadow_reach * rise;
		v_relief_sun = 1.0 - far_relief_shadow * smoothstep(0.0, 0.1, above) * far;
	}
	// The clouds' shadow (cloud_shadow.gdshaderinc) dims the sun with the relief's.
	v_relief_sun *= cloud_sun((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);

	// Detail relief on the smooth terrain normal (gentle slopes: tilting by
	// the horizontal offset is close enough to a full tangent frame).
	vec3 n = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec3 view = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
	// Glints where the ground stands for the canopy, on its smooth normal.
	v_glint = 0.0;
	if (!far_ring && glint_strength > 0.0 && far > 0.0) {
		v_glint = glint_factor(v_scene_xz, dist, view, n, sun_direction, glint_pixel_angle(PROJECTION_MATRIX, VIEWPORT_SIZE), TIME)
				* glint_strength * far;
	}
	float relief = detail_normal_strength * (1.0 - far);
	n = normalize(n * mix(1.0, bump.y, relief) + vec3(bump.x, 0.0, bump.z) * relief);
	n = normalize(n - vec3(relief_slope.x, 0.0, relief_slope.y) * far_relief_normal * far);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	// Far away the plants' shading normals are mostly the field normal, so the
	// ground's own normal gives their fuzz; occlusion averages over the canopy.
	float canopy_sky = grass_mean_sky_visibility();
	EMISSION = grass_fuzz(n, view, canopy_sky) * far * ground_fuzz;
	RIM = fuzz_sun * canopy_sky * far * ground_fuzz;
	RIM_TINT = 0.5;
	v_rim = RIM;

	// Sun through the grass: the soil sits under the whole canopy, the far
	// ground stands for the canopy itself.
	float canopy = blade_height * grass_height_noise(v_scene_xz, dryness);
	v_sun_through = mix(grass_sun_through(canopy), canopy_mean_sun_through(canopy), far);

	ALBEDO = mix(near_col, far_col, far);
	ROUGHNESS = mix(mix(0.95, 0.75, d.g), 0.85, far);
	SPECULAR = mix(0.2, 0.15, far);
	v_f0 = 0.16 * SPECULAR * SPECULAR;
	AO = mix(ground_occlusion, 1.0, far);
	AO_LIGHT_AFFECT = 0.3 * (1.0 - far);
	BACKLIGHT = vec3(far_translucency * far);

	if (wind_view) {
		// Gusts mipmapped like the far sheen above; the waves fade out with
		// distance as on the grass.
		// Near the player, the simulated canopy when it runs (key 3).
		vec2 f = wind_frame(xz);
		float wave = wind_wave(f, texture(wind_noise, wind_group_uv(f)).r) * wind_wave_detail(dist);
		float field = wind_field(wind_envelope_filtered(xz), wave);
		float sim = canopy_sim_weight(v_scene_xz);
		if (sim > 0.0) {
			field = mix(field, length(canopy_sim_bend(xz)) / max(wind_strength, 1e-3), sim);
		}
		field *= wind_view_pattern ? 1.0 : wind_strength;
		ALBEDO = vec3(0.0);
		EMISSION = vec3(field / (WIND_GUST_GAIN + wind_shape.y));
		RIM = 0.0;
		v_rim = 0.0;
		BACKLIGHT = vec3(0.0);
		SPECULAR = 0.0;
		v_f0 = 0.0;
	}
	if (trample_view) {
		vec2 bend = canopy_trample_bend(xz, 0.0) * canopy_sim_weight(v_scene_xz);
		float hue = atan(bend.y, bend.x) / TAU;
		vec3 colour = clamp(abs(fract(hue + vec3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
		// Cell borders, one pixel wide at any distance.
		vec2 cell = xz / CANOPY_SIM_CELL;
		vec2 border = abs(fract(cell - 0.5) - 0.5) / max(fwidth(cell), vec2(1e-4));
		float grid = 1.0 - clamp(min(border.x, border.y), 0.0, 1.0);
		ALBEDO = vec3(0.0);
		EMISSION = colour * length(bend) + vec3(0.04) * grid;
		RIM = 0.0;
		v_rim = 0.0;
		BACKLIGHT = vec3(0.0);
		SPECULAR = 0.0;
		v_f0 = 0.0;
	}
#ifndef DEBUG_VIEW
	FOG = scene_haze(VERTEX, INV_VIEW_MATRIX, CAMERA_POSITION_WORLD.y);
#endif
	DEBUG_VIEW_FRAGMENT(n);
#endif
}

void light() {
	if (wind_view || trample_view) {
		DIFFUSE_LIGHT = vec3(0.0);
		SPECULAR_LIGHT = vec3(0.0);
	} else {
		float attenuation = ATTENUATION * (LIGHT_IS_DIRECTIONAL ? canopy_sun(v_sun_through) * v_relief_sun : 1.0);
		vec3 diffuse = DIFFUSE_LIGHT;
		vec3 specular = SPECULAR_LIGHT;
		// The far ground stands for the canopy: its light through glows
		// toward the sun as on the blades, or they would end in a seam.
		canopy_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, attenuation, LIGHT_IS_DIRECTIONAL, ROUGHNESS, ALBEDO,
				BACKLIGHT * canopy_forward_scatter(VIEW, LIGHT), v_rim, 0.5, v_f0, SPECULAR_AMOUNT, vec3(0.0), vec3(0.0), 0.0, diffuse, specular);
		if (LIGHT_IS_DIRECTIONAL && v_glint > 0.0) {
			specular += glint_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, attenuation, v_glint);
		}
#ifdef DEBUG_VIEW_TRANSMISSION
		// The far canopy's light through it: the same light without BACKLIGHT, taken away.
		vec3 opaque = DIFFUSE_LIGHT;
		vec3 opaque_specular = SPECULAR_LIGHT;
		canopy_light(NORMAL, LIGHT, VIEW, LIGHT_COLOR, attenuation, LIGHT_IS_DIRECTIONAL, ROUGHNESS, ALBEDO,
				vec3(0.0), v_rim, 0.5, v_f0, SPECULAR_AMOUNT, vec3(0.0), vec3(0.0), 0.0, opaque, opaque_specular);
		vec3 through = diffuse - opaque;
#else
		vec3 through = vec3(0.0);
#endif
		DEBUG_VIEW_LIGHT(DIFFUSE_LIGHT, SPECULAR_LIGHT, through, diffuse, specular);
		DIFFUSE_LIGHT = diffuse;
		SPECULAR_LIGHT = specular;
	}
}
