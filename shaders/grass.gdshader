// Procedural grass blades, instanced via MultiMesh chunks (see GrassField.cs).
//
// Each instance only carries its XZ position and a density rank; everything
// else (terrain height, shape, colour, wind, LOD thinning) is derived here,
// the world data mostly fetched (world_data.gdshaderinc).
shader_type spatial;
// NEAR_FADE_COVERAGE: GrassField.NearFadeCoverage compiles a second shader
// from this code with it defined (key 7). Writing ALPHA puts that variant in
// Godot's alpha pass; depth_prepass_alpha keeps its depth prepass and shadows
// (docs/perf/2026-10-16-blade-alpha-to-coverage). Keep both lists the same
// but for those two modes.
#ifdef NEAR_FADE_COVERAGE
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx, alpha_to_coverage, depth_prepass_alpha;
#else
render_mode cull_disabled, world_vertex_coords, diffuse_burley, specular_schlick_ggx;
#endif

#include "res://shaders/world.gdshaderinc"
#include "res://shaders/world_data.gdshaderinc"
#include "res://shaders/meadow.gdshaderinc"
#include "res://shaders/grass_common.gdshaderinc"
#include "res://shaders/grass_shading.gdshaderinc"

group_uniforms blade;
// blade_height: a global in grass_canopy.gdshaderinc (the ground needs it too).
uniform float blade_height_variation : hint_range(0.0, 0.9) = 0.35;
uniform float blade_width = 0.035;
// Width profile (1 - t)^blade_taper from root (t = 0) to tip (t = 1):
// below 1 keeps the blade full through the middle, 1 is a straight
// triangle, above 1 a needle.
uniform float blade_taper : hint_range(0.1, 3.0) = 0.4;
// Width follows the blade's height as (height / blade_height)^this: short
// blades are narrower, tall ones wider. 0 keeps every blade blade_width wide,
// 1 keeps the blade's shape whatever its height. The distance shrink before
// culling is left out: fading blades keep their width.
uniform float width_follows_height : hint_range(0.0, 1.0, 0.05) = 0.5;
uniform float blade_lean = 0.35;
uniform float normal_rounding = 0.6;
// Blades seen edge-on turn their width toward the camera by up to this share
// (view-space thickening), so they never go paper-thin and shimmer. Only the
// width axis turns: lean and wind keep the blade's own facing.
uniform float view_thicken : hint_range(0.0, 1.0, 0.05) = 0.5;
// Blades narrower on screen than quad_width_px pixels lose their taper and
// become strips of the same area (Jahrmann & Wimmer's width correction), so
// far blades never end in sub-pixel tips that flicker; fully a strip below
// quad_width_px, untouched above quad_width_px + quad_width_span.
// Off by default: in a first test it added flicker after view_thicken
// (docs/visual/2026-10-14-pixel-width-strips); on for a second look.
// The blade mesh ends in a single tip vertex (GrassBladeMesh), so strips
// keep a pointed last segment.
uniform bool width_strips = false;
uniform float quad_width_px : hint_range(0.0, 8.0, 0.1) = 1.0;
uniform float quad_width_span : hint_range(0.1, 8.0, 0.1) = 2.0;
// Blades that only the near density boost adds fade out by dropping pixels
// (a screen-space dither, or MSAA coverage with NEAR_FADE_COVERAGE) at full
// height instead of shrinking, so nothing visibly grows as you walk. Other
// thinning still shrinks.
uniform bool near_fade_dither = true;

group_uniforms clumping;
// Grass grows in tufts: the blades nearest one jittered point per cell of
// clump_size metres (a Voronoi cell, grass_tuft) share traits. Heights vary
// by up to +-40 % x clump_height per tuft; clump_facing turns blades to face
// out from the tuft's centre; clump_splay leans them outward; clump_color
// gives each tuft its own tip colour.
// Off: blades ignore tufts and skip the tuft lookup (to compare).
uniform bool tufts = true;
uniform float clump_size : hint_range(0.1, 3.0, 0.05) = 0.6;
uniform float clump_height : hint_range(0.0, 1.0, 0.05) = 0.5;
uniform float clump_facing : hint_range(0.0, 1.0, 0.05) = 0.6;
uniform float clump_splay : hint_range(0.0, 1.0, 0.05) = 0.25;
uniform float clump_color : hint_range(0.0, 1.0, 0.05) = 0.5;
// Tuft colours fade out over this distance band. Their shape (height,
// facing, splay) does not: fading it turned and leaned the blades as you
// walked towards or away from them, a wiggle in this band.
uniform float clump_fade_start = 25.0;
uniform float clump_fade_end = 40.0;

group_uniforms blade_shading;
// Highlights stretched along the blade (parallel veins), as streaks.
uniform float blade_anisotropy : hint_range(-1.0, 1.0) = 0.6;

group_uniforms;

varying float v_height;
varying vec3 v_root_color;
varying vec3 v_tip_color;
varying float v_sheen;
varying vec3 v_blade_normal;
varying vec3 v_field_normal;
varying float v_far;
varying float v_dist;
// Metres below the top of the surrounding grass (negative above it).
varying float v_depth;
// Share of the blade's pixels drawn (near_fade_dither); 1 for most blades.
varying flat float v_dither_keep;

// World cell of this chunk, set per chunk by GrassField.cs.
instance uniform ivec2 chunk_cell;

// The tuft a blade at world_xz belongs to: xy the world position of its
// centre (the nearest of one jittered point per clump_size cell), z a random
// value per tuft.
vec3 grass_tuft(vec2 world_xz) {
	vec2 p = world_xz / clump_size;
	vec2 base = floor(p);
	float best = 1e9;
	vec2 centre = p;
	ivec2 best_cell = ivec2(base);
	for (int y = -1; y <= 1; y++) {
		for (int x = -1; x <= 1; x++) {
			ivec2 cell = ivec2(base) + ivec2(x, y);
			uint bits = world_hash_bits(cell + ivec2(5113, -771)); // 16 bits per axis
			vec2 q = vec2(cell) + vec2(float(bits & 65535u), float(bits >> 16u)) * (1.0 / 65536.0);
			float d = dot(q - p, q - p);
			if (d < best) {
				best = d;
				centre = q;
				best_cell = cell;
			}
		}
	}
	return vec3(centre * clump_size, world_hash(best_cell + ivec2(77, 1999)));
}

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	ivec2 seed = grass_seed(chunk_cell, int(INSTANCE_CUSTOM.g));
	float rank = INSTANCE_CUSTOM.r;

	origin.xz += grass_scatter(seed, rank);
	float dist = length(origin.xz - player_position.xz);

	// Distance thinning: blades shrink away just before they are culled, and
	// survivors widen to keep the field looking full. A thinned-out blade
	// collapses to a point (zero-area triangles, nothing rasterised) before
	// any of the costly work below. ('return' is not allowed in vertex().)
	float frac = density_fraction(dist);
	float lod = lod_keep(rank, frac, dist);
	v_dither_keep = 1.0;
	// With the dither, the near boost changes no blade's height: blades the base
	// density keeps take their base height, the ones only the boost adds dither out.
	if (near_fade_dither && lod > 0.0) {
		float base_keep = lod_keep(rank, density_base(dist) / lod_near_multiplier, dist);
		if (base_keep > 0.0) {
			lod = base_keep;
		} else {
			// Its window ends at frac = 1 (lod_keep's does not for ranks above 0.7), so up
			// close every blade is solid; it still reaches 0 where the LOD may drop it.
			v_dither_keep = clamp((frac - rank) / max(min(frac * 0.3, 1.0 - rank), 1e-4), 0.0, 1.0);
			lod = 1.0;
		}
	}
	float keep = lod * grass_shadow_keep(seed, dist, PROJECTION_MATRIX);
	if (keep <= 0.0) {
		VERTEX = origin;
	} else {
		vec3 r = grass_randoms(seed);
		float r0 = r.x, r1 = r.y, r2 = r.z;
		WorldSample world = world_sample(origin.xz);
		origin.y = world.height;

		float dryness = meadow_dryness_of(world.dryness_noise);
		float clump = world.clump;
		// The surrounding blades' height: they share the patch and dryness factors.
		float canopy = blade_height * grass_height_noise(origin.xz, dryness);
		// Tufts: z the tuft's random, 0.5 is neutral. Only their colour fades with distance.
		float tufted = tufts ? 1.0 : 0.0;
		float tuft_color = tufted * (1.0 - smoothstep(clump_fade_start, clump_fade_end, dist));
		vec3 tuft = vec3(0.0, 0.0, 0.5);
		vec2 out_dir = vec2(0.0);
		if (tufts) {
			vec2 world_xz = origin.xz + world_origin;
			tuft = grass_tuft(world_xz);
			vec2 from_centre = world_xz - tuft.xy;
			out_dir = from_centre / max(length(from_centre), 1e-4);
		}
		// Taller and shorter tufts stand out of the canopy (the canopy height stays the patch's).
		float grown = canopy * (1.0 + (r0 - 0.5) * 2.0 * blade_height_variation)
				* (1.0 + (tuft.z - 0.5) * 0.8 * clump_height);
		float height = grown * keep;
		// Widen against the base density only: the extra near blades stay thin.
		float width = blade_width * mix(0.7, 1.3, r1) * min(inversesqrt(density_base(dist)), max_widen)
				* pow(grown / max(blade_height, 1e-3), width_follows_height);

		// Facing out from the tuft's centre (either side: blades are double-sided).
		float angle = r2 * TAU;
		vec2 own = vec2(sin(angle), cos(angle));
		vec2 out_facing = (dot(own, out_dir) < 0.0 ? -out_dir : out_dir) + own * (1.0 - tufted);
		vec2 facing_xz = normalize(mix(own, out_facing, clump_facing) + vec2(1e-5, 0.0));
		vec3 facing = vec3(facing_xz.x, 0.0, facing_xz.y);
		vec3 side = vec3(facing.z, 0.0, -facing.x);

		float gust;
		vec2 lean = facing.xz * blade_lean * (0.4 + r1) + out_dir * clump_splay;
		vec2 bend = grass_bend(origin.xz, origin.y, grown, lean, r0, r1, gust);

		// Not in shadow passes: shadows keep the real blade.
		bool shadow_pass = is_shadow_pass(PROJECTION_MATRIX);
		if (!shadow_pass) {
			vec2 to_eye = normalize(CAMERA_POSITION_WORLD.xz - origin.xz + vec2(1e-5, 0.0));
			float edge_on = abs(dot(side.xz, to_eye));
			vec2 across = vec2(-to_eye.y, to_eye.x);
			across *= dot(across, side.xz) < 0.0 ? -1.0 : 1.0;
			side.xz = normalize(mix(side.xz, across, view_thicken * smoothstep(0.5, 1.0, edge_on)));
		}

		float t = UV.y;
		float taper = pow(1.0 - t, blade_taper);
		if (width_strips && !shadow_pass) {
			float view_depth = max(-(VIEW_MATRIX * vec4(origin, 1.0)).z, 0.05);
			// abs: the projection flips y on some backends.
			float pixels = width * abs(PROJECTION_MATRIX[1][1]) * 0.5 * VIEWPORT_SIZE.y / view_depth;
			float strip = 1.0 - clamp((pixels - quad_width_px) / quad_width_span, 0.0, 1.0);
			// The mean of (1 - t)^taper over the blade: the strip keeps the area
			// (bar the pointed last segment: the mesh has one tip vertex).
			taper = mix(taper, 1.0 / (blade_taper + 1.0), strip);
		}
		VERTEX = grass_bent_point(origin, height, bend, t) + side * (UV.x - 0.5) * width * taper;

		vec3 along = normalize(grass_bent_tangent(bend, t));
		vec3 blade_n = normalize(cross(side, along));
		TANGENT = along;
		BINORMAL = side;
		blade_n = normalize(blade_n + side * (UV.x - 0.5) * 2.0 * normal_rounding);
		v_blade_normal = blade_n;
		v_field_normal = grass_field_normal(world_slope_normal(world.slope), gust, field_tilt);
		v_far = grass_far(dist);
		v_dist = dist;
		NORMAL = blade_n;

		// Per plant, so the palette (hue shifts are costly) is worked out per vertex.
		vec3 meadow = meadow_variation(origin.xz);
		v_tip_color = meadow_tip_color(dryness, mix(r1, tuft.z, clump_color * tuft_color) * 0.6 + clump * 0.4, meadow);
		v_root_color = grass_far_root(meadow_root_color(meadow), v_tip_color, dist);
		v_height = t;
		v_depth = canopy - t * height;
		v_sheen = clamp(gust * gust * wind_strength, 0.0, 1.5);
	}
}

void fragment() {
#ifdef NEAR_FADE_COVERAGE
	// The share of MSAA samples covered: a see-through blade (none without MSAA).
	ALPHA = v_dither_keep;
#else
	// Interleaved gradient noise (Jimenez 2014): an even screen-space threshold in [0, 1).
	if (v_dither_keep < 1.0 && v_dither_keep <= fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))))) {
		discard;
	}
#endif
	float t = grass_height_fraction(v_height);
	vec3 col = mix(v_root_color, v_tip_color, smoothstep(-0.15, 0.7, t));
	// Gusts flatten blades and expose their lighter sides: visible waves.
	col *= 1.0 + v_sheen * wind_sheen * t;

	vec3 bn = FRONT_FACING ? v_blade_normal : -v_blade_normal;
	vec3 view = normalize((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
	GrassShading s = grass_shading(grass_light_at_depth(v_depth), bn, v_field_normal, v_far, view, blade_roughness, vec3(1.0), v_dist);
	GRASS_SHADING_OUTPUT(s, col);
	ANISOTROPY = blade_anisotropy * (1.0 - v_far);
	// For light(): Godot's anisotropy frame (the default flow) and amount.
	v_aniso_tangent = normalize(TANGENT);
	v_aniso_binormal = normalize(BINORMAL);
	v_light.z = ANISOTROPY;
}

void light() {
	GRASS_LIGHT(grass_sun_through(v_depth));
}
